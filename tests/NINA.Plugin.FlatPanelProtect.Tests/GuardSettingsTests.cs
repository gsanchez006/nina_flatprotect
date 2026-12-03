using System.Collections.Generic;
using System.Linq;
using NINA.Plugin.FlatPanelProtect.Guard;
using NINA.Plugin.FlatPanelProtect.Tests.Fakes;
using NINA.Profile.Interfaces;
using NSubstitute;
using Xunit;

namespace NINA.Plugin.FlatPanelProtect.Tests;

public class GuardSettingsTests {
    private static IPluginOptionsAccessor Accessor() {
        var a = Substitute.For<IPluginOptionsAccessor>();
        a.GetValueBoolean(Arg.Any<string>(), Arg.Any<bool>()).Returns(c => c.ArgAt<bool>(1));
        a.GetValueDouble(Arg.Any<string>(), Arg.Any<double>()).Returns(c => c.ArgAt<double>(1));
        a.GetValueEnum(Arg.Any<string>(), Arg.Any<RequiredPierSide>()).Returns(c => c.ArgAt<RequiredPierSide>(1));
        return a;
    }

    [Fact]
    public void Defaults_match_spec() {
        var s = new GuardSettings(Accessor(), new RecordingNotifier());
        Assert.True(s.GuardEnabled);
        Assert.Equal(1.0, s.ZenithToleranceDegrees);
        Assert.False(s.AutoZenithEnabled);
        Assert.Equal(RequiredPierSide.Either, s.RequiredPierSide);
        Assert.False(s.AllowRawCommands);
    }

    [Theory]
    [InlineData(0.0, 0.1)]
    [InlineData(12.0, 10.0)]
    public void Tolerance_is_clamped_on_save(double input, double stored) {
        var a = Accessor();
        new GuardSettings(a, new RecordingNotifier()).ZenithToleranceDegrees = input;
        a.Received().SetValueDouble("ZenithToleranceDegrees", stored);
    }

    [Fact]
    public void Setters_persist_under_spec_keys() {
        var a = Accessor();
        var s = new GuardSettings(a, new RecordingNotifier());
        s.GuardEnabled = false;
        s.AutoZenithEnabled = true;
        s.AllowRawCommands = true;
        s.RequiredPierSide = RequiredPierSide.West;
        a.Received().SetValueBoolean("GuardEnabled", false);
        a.Received().SetValueBoolean("AutoZenithEnabled", true);
        a.Received().SetValueBoolean("AllowRawCommands", true);
        a.Received().SetValueEnum("RequiredPierSide", RequiredPierSide.West);
    }

    [Fact]
    public void AutoZenithEditable_follows_GuardEnabled_and_raises_PropertyChanged() {
        var a = Accessor();
        var s = new GuardSettings(a, new RecordingNotifier());
        var raised = new List<string?>();
        s.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        a.GetValueBoolean("GuardEnabled", Arg.Any<bool>()).Returns(false);
        s.GuardEnabled = false;

        Assert.Contains("GuardEnabled", raised);
        Assert.Contains("AutoZenithEditable", raised);
        Assert.False(s.AutoZenithEditable);
    }

    [Fact]
    public void Other_settings_raise_their_own_PropertyChanged() {
        var s = new GuardSettings(Accessor(), new RecordingNotifier());
        var raised = new List<string?>();
        s.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        s.ZenithToleranceDegrees = 2;
        s.AutoZenithEnabled = true;
        s.RequiredPierSide = RequiredPierSide.East;
        s.AllowRawCommands = true;
        Assert.Equal(new[] { "ZenithToleranceDegrees", "AutoZenithEnabled", "RequiredPierSide", "AllowRawCommands" }, raised);
    }

    [Fact]
    public void RaiseAllChanged_covers_every_public_property() {
        // Called on a profile switch: any property left out would show the previous profile's value on the options page.
        var s = new GuardSettings(Accessor(), new RecordingNotifier());
        var raised = new List<string?>();
        s.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        s.RaiseAllChanged();
        var expected = typeof(GuardSettings).GetProperties().Select(p => p.Name).OrderBy(n => n);
        Assert.Equal(expected, raised.OrderBy(n => n));
    }

    [Fact]
    public void Setting_changes_are_logged_through_the_notifier() {
        var notifier = new RecordingNotifier();
        var s = new GuardSettings(Accessor(), notifier);
        s.GuardEnabled = false;
        s.ZenithToleranceDegrees = 12; // logged as stored, after clamping
        s.RequiredPierSide = RequiredPierSide.West;
        Assert.Equal(new[] {
            "Flat Panel Protect: GuardEnabled = False",
            "Flat Panel Protect: ZenithToleranceDegrees = 10",
            "Flat Panel Protect: RequiredPierSide = West",
        }, notifier.Infos);
    }
}
