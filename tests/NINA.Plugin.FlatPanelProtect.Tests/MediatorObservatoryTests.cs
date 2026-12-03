using System;
using System.Threading.Tasks;
using NINA.Core.Enum;
using NINA.Equipment.Equipment.MyDome;
using NINA.Equipment.Equipment.MySafetyMonitor;
using NINA.Equipment.Equipment.MyTelescope;
using NINA.Equipment.Interfaces;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Plugin.FlatPanelProtect.Devices;
using NINA.Plugin.FlatPanelProtect.Guard;
using NINA.Plugin.FlatPanelProtect.Nina;
using NINA.Plugin.FlatPanelProtect.Tests.Fakes;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace NINA.Plugin.FlatPanelProtect.Tests;

public class MediatorObservatoryTests {
    private readonly ITelescopeMediator _telescope = Substitute.For<ITelescopeMediator>();
    private readonly IDomeMediator _dome = Substitute.For<IDomeMediator>();
    private readonly ISafetyMonitorMediator _safety = Substitute.For<ISafetyMonitorMediator>();
    private readonly IGuiderMediator _guider = Substitute.For<IGuiderMediator>();

    private readonly RecordingNotifier _notifier = new();

    private MediatorObservatory Create() => new(_telescope, _dome, _safety, _guider, _notifier);

    [Fact]
    public void Scope_state_reads_live_device_not_cached_info() {
        _telescope.GetInfo().Returns(new TelescopeInfo { Connected = true, Altitude = 10 });
        var live = Substitute.For<ITelescope>();
        live.Connected.Returns(true);
        live.Altitude.Returns(89.7);
        live.Azimuth.Returns(180.0);
        live.SiteLatitude.Returns(45.0);
        live.SiteLongitude.Returns(-100.0);
        live.TrackingEnabled.Returns(true);
        live.AtHome.Returns(true);
        live.AlignmentMode.Returns(AlignmentMode.GermanPolar);
        var guarded = new GuardedTelescope(live, () => false, Substitute.For<IGuardNotifier>());
        _telescope.GetDevice().Returns(guarded);

        var state = Create().GetScopeState();

        Assert.True(state.Connected);
        Assert.Equal(89.7, state.AltitudeDeg);
        Assert.Equal(180.0, state.AzimuthDeg);
        Assert.Equal(45.0, state.SiteLatitudeDeg);
        Assert.Equal(-100.0, state.SiteLongitudeDeg);
        Assert.True(state.Tracking);
        Assert.True(state.AtHome);
        Assert.False(state.AltAzMount);
    }

    [Fact]
    public void Disconnected_or_missing_telescope_gives_Disconnected_state() {
        var sut = Create();
        _telescope.GetDevice().Returns((IDevice)null);
        Assert.Same(ScopeState.Disconnected, sut.GetScopeState());

        var live = Substitute.For<ITelescope>();
        live.Connected.Returns(false);
        _telescope.GetDevice().Returns(live);
        Assert.Same(ScopeState.Disconnected, sut.GetScopeState());
    }

    [Fact]
    public void Failing_live_read_gives_Disconnected_state() {
        var live = Substitute.For<ITelescope>();
        live.Connected.Returns(true);
        live.Altitude.Throws(new InvalidOperationException("driver error"));
        _telescope.GetDevice().Returns(live);

        Assert.Same(ScopeState.Disconnected, Create().GetScopeState());
        var logged = Assert.Single(_notifier.LoggedErrors);
        Assert.Equal("driver error", logged.Exception.Message);
    }

    [Fact]
    public void Shutter_and_safety_are_null_when_devices_not_connected() {
        var sut = Create();
        _dome.GetInfo().Returns(new DomeInfo { Connected = false, ShutterStatus = ShutterState.ShutterOpen });
        _safety.GetInfo().Returns(new SafetyMonitorInfo { Connected = false, IsSafe = true });
        Assert.Null(sut.GetShutterState());
        Assert.Null(sut.GetIsSafe());

        _dome.GetInfo().Returns(new DomeInfo { Connected = true, ShutterStatus = ShutterState.ShutterOpen });
        _safety.GetInfo().Returns(new SafetyMonitorInfo { Connected = true, IsSafe = true });
        Assert.Equal(ShutterState.ShutterOpen, sut.GetShutterState());
        Assert.True(sut.GetIsSafe());
    }

    [Fact]
    public async Task Guiding_flag_follows_guider_events() {
        using var sut = Create();
        Assert.False(sut.IsGuiding);

        _guider.GuidingStarted += Raise.Event<Func<object, EventArgs, Task>>(_guider, EventArgs.Empty);
        Assert.True(sut.IsGuiding);

        _guider.GuidingStopped += Raise.Event<Func<object, EventArgs, Task>>(_guider, EventArgs.Empty);
        Assert.False(sut.IsGuiding);
        await Task.CompletedTask;
    }

    private ITelescope LiveScope(bool connected = true, bool canSetTracking = true) {
        var live = Substitute.For<ITelescope>();
        live.Connected.Returns(connected);
        live.CanSetTrackingEnabled.Returns(canSetTracking);
        var guarded = new GuardedTelescope(live, () => false, Substitute.For<IGuardNotifier>());
        _telescope.GetDevice().Returns(guarded);
        return live;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SetTracking_reports_the_command_sent_whatever_NINA_reads_back(bool staleReadBack) {
        // NINA returns the tracking state it reads back, which can be a cached value from before the command.
        LiveScope();
        _telescope.SetTrackingEnabled(false).Returns(staleReadBack);

        Assert.True(Create().SetTracking(false));
        _telescope.Received(1).SetTrackingEnabled(false);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void SetTracking_fails_without_sending_when_disconnected_or_not_supported(bool connected, bool canSetTracking) {
        LiveScope(connected, canSetTracking);

        Assert.False(Create().SetTracking(false));
        _telescope.DidNotReceive().SetTrackingEnabled(Arg.Any<bool>());
    }
}
