using System;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Enum;
using NINA.Equipment.Interfaces;
using NINA.Plugin.FlatPanelProtect.Devices;
using NINA.Plugin.FlatPanelProtect.Guard;
using NINA.Plugin.FlatPanelProtect.Tests.Fakes;
using NSubstitute;
using Xunit;

namespace NINA.Plugin.FlatPanelProtect.Tests;

public class GuardedFlatDeviceTests {
    private readonly FakeSettings _settings = new();
    private readonly FakeObservatory _observatory = new();
    private readonly RecordingNotifier _notifier = new();
    private readonly IFlatDevice _inner = Substitute.For<IFlatDevice>();

    private static ScopeState State(double alt)
        => new(true, false, false, true, alt, 180, PierSide.pierEast, null, 40, -3);

    private GuardedFlatDevice Create() {
        var gate = new ZenithGate(_settings, _observatory, () => false, () => false, _notifier);
        return new GuardedFlatDevice(_inner, gate, _settings, _notifier);
    }

    [Fact]
    public async Task Open_away_from_zenith_never_reaches_inner() {
        _observatory.State = State(30);
        var sut = Create();

        await Assert.ThrowsAsync<GuardRefusedException>(() => sut.Open(CancellationToken.None, 500));

        await _inner.DidNotReceive().Open(Arg.Any<CancellationToken>(), Arg.Any<int>());
    }

    [Fact]
    public async Task Close_away_from_zenith_never_reaches_inner() {
        _observatory.State = State(30);
        var sut = Create();

        await Assert.ThrowsAsync<GuardRefusedException>(() => sut.Close(CancellationToken.None, 500));

        await _inner.DidNotReceive().Close(Arg.Any<CancellationToken>(), Arg.Any<int>());
    }

    [Fact]
    public async Task Open_at_zenith_reaches_inner_with_same_delay() {
        _observatory.State = State(89.5);
        _inner.Open(Arg.Any<CancellationToken>(), 500).Returns(Task.FromResult(true));
        var sut = Create();

        var result = await sut.Open(CancellationToken.None, 500);

        Assert.True(result);
        await _inner.Received(1).Open(Arg.Any<CancellationToken>(), 500);
    }

    [Fact]
    public async Task Close_at_zenith_reaches_inner_with_same_delay() {
        _observatory.State = State(89.5);
        _inner.Close(Arg.Any<CancellationToken>(), 700).Returns(Task.FromResult(true));
        var sut = Create();

        var result = await sut.Close(CancellationToken.None, 700);

        Assert.True(result);
        await _inner.Received(1).Close(Arg.Any<CancellationToken>(), 700);
    }

    [Fact]
    public void Brightness_and_LightOn_forward_both_ways() {
        var sut = Create();

        sut.Brightness = 42;
        sut.LightOn = true;
        sut.PortName = "COM7";
        _inner.Brightness.Returns(77);
        _inner.LightOn.Returns(false);

        _inner.Received().Brightness = 42;
        _inner.Received().LightOn = true;
        _inner.Received().PortName = "COM7";
        Assert.Equal(77, sut.Brightness);
        Assert.False(sut.LightOn);
    }

    [Fact]
    public void PropertyChanged_is_relayed_with_wrapper_as_sender() {
        var sut = Create();
        object? sender = null;
        string? name = null;
        sut.PropertyChanged += (s, e) => { sender = s; name = e.PropertyName; };

        _inner.PropertyChanged += Raise.Event<PropertyChangedEventHandler>(_inner, new PropertyChangedEventArgs("CoverState"));

        Assert.Same(sut, sender);
        Assert.Equal("CoverState", name);
    }

    private void Invoke(GuardedFlatDevice sut, string member) {
        switch (member) {
            case "Action": sut.Action("Foo", "bar"); break;
            case "SendCommandString": sut.SendCommandString("CMD"); break;
            case "SendCommandBool": sut.SendCommandBool("CMD"); break;
            case "SendCommandBlind": sut.SendCommandBlind("CMD"); break;
            default: throw new ArgumentException(member);
        }
    }

    [Theory]
    [InlineData("Action", "Foo")]
    [InlineData("SendCommandString", "CMD")]
    [InlineData("SendCommandBool", "CMD")]
    [InlineData("SendCommandBlind", "CMD")]
    public void Raw_commands_blocked_by_default(string member, string expectedName) {
        var sut = Create();

        Assert.Throws<GuardRefusedException>(() => Invoke(sut, member));

        Assert.Equal($"Raw driver command blocked by Flat Panel Protect: {expectedName}", Assert.Single(_notifier.Errors));
        _inner.DidNotReceiveWithAnyArgs().Action(default!, default!);
        _inner.DidNotReceiveWithAnyArgs().SendCommandString(default!, default);
        _inner.DidNotReceiveWithAnyArgs().SendCommandBool(default!, default);
        _inner.DidNotReceiveWithAnyArgs().SendCommandBlind(default!, default);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void Raw_commands_forward_when_allowed_or_guard_off(bool guardEnabled, bool allowRaw) {
        _settings.GuardEnabled = guardEnabled;
        _settings.AllowRawCommands = allowRaw;
        _inner.Action("Foo", "bar").Returns("ok");
        _inner.SendCommandString("CMD", true).Returns("resp");
        _inner.SendCommandBool("CMD", true).Returns(true);
        var sut = Create();

        Assert.Equal("ok", sut.Action("Foo", "bar"));
        Assert.Equal("resp", sut.SendCommandString("CMD"));
        Assert.True(sut.SendCommandBool("CMD"));
        sut.SendCommandBlind("CMD");

        _inner.Received(1).SendCommandBlind("CMD", true);
        Assert.Empty(_notifier.Errors);
    }

    [Fact]
    public void Raw_command_block_is_checked_per_call() {
        var sut = Create();
        Assert.Throws<GuardRefusedException>(() => sut.SendCommandBlind("CMD"));

        _settings.AllowRawCommands = true;
        sut.SendCommandBlind("CMD");

        _inner.Received(1).SendCommandBlind("CMD", true);
    }

    [Fact]
    public void SupportedActions_forward_even_when_raw_commands_blocked() {
        var actions = new System.Collections.Generic.List<string> { "A" };
        _inner.SupportedActions.Returns(actions);

        Assert.Same(actions, Create().SupportedActions);
    }
}
