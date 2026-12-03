using System;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Enum;
using NINA.Equipment.Equipment.MyFlatDevice;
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

public class GuardSignalsTests {
    private readonly FakeSettings _settings = new();
    private readonly FakeObservatory _observatory = new();
    private readonly RecordingNotifier _notifier = new();
    private readonly IFlatDeviceMediator _flat = Substitute.For<IFlatDeviceMediator>();
    private readonly ITelescopeMediator _telescope = Substitute.For<ITelescopeMediator>();
    private readonly IFlatDevice _cover = Substitute.For<IFlatDevice>();

    public GuardSignalsTests() {
        _observatory.State = new ScopeState(true, false, false, true, 89.8, 180, PierSide.pierEast, null, 40, -3);
        _cover.Connected.Returns(true);
        _cover.SupportsOpenClose.Returns(true);
        _cover.CoverState.Returns(CoverState.Closed);
    }

    private ZenithGate CreateGate() => new(_settings, _observatory, () => false, () => false, _notifier);

    private bool Swing(ZenithGate gate) => GuardSignals.SwingInProgress(gate, _settings, _flat);

    /// <summary>NINA's view model holds our wrapper; the predicate must read the live inner device.</summary>
    private void LiveDeviceIsWrapped(ZenithGate gate) {
        var wrapper = new GuardedFlatDevice(_cover, gate, _settings, _notifier); // build before Returns (NSubstitute)
        _flat.GetDevice().Returns(wrapper);
    }

    [Fact]
    public async Task Swing_is_true_while_the_gate_moves_the_panel() {
        var gate = CreateGate();
        LiveDeviceIsWrapped(gate);
        bool? inside = null;

        await gate.RunAsync(CoverMove.Open, _ => { inside = Swing(gate); return Task.FromResult(true); }, () => CoverState.Open, CancellationToken.None);

        Assert.True(inside);
        Assert.False(Swing(gate));
    }

    [Fact]
    public async Task Panel_move_that_throws_while_cover_reports_moving_keeps_swing_true_until_cover_settles() {
        // I2: the gate flag clears on throw, but the cover still swinging keeps the telescope blocked.
        var gate = CreateGate();
        LiveDeviceIsWrapped(gate);

        await Assert.ThrowsAsync<OperationCanceledException>(() => gate.RunAsync(CoverMove.Open, _ => {
            _cover.CoverState.Returns(CoverState.NeitherOpenNorClosed); // NINA's "cover moving"
            throw new OperationCanceledException();
        }, () => _cover.CoverState, CancellationToken.None));

        Assert.False(gate.PanelMoveInProgress); // deferred T3 check: flag reset on throw
        Assert.True(Swing(gate));

        _cover.CoverState.Returns(CoverState.Open);

        Assert.False(Swing(gate));
    }

    [Fact]
    public void Cover_moving_is_ignored_when_the_guard_is_off() {
        var gate = CreateGate();
        LiveDeviceIsWrapped(gate);
        _cover.CoverState.Returns(CoverState.NeitherOpenNorClosed);
        _settings.GuardEnabled = false;

        Assert.False(Swing(gate));
    }

    [Fact]
    public void Cover_moving_counts_for_an_unwrapped_live_device() {
        var gate = CreateGate();
        _flat.GetDevice().Returns(_cover);
        _cover.CoverState.Returns(CoverState.NeitherOpenNorClosed);

        Assert.True(Swing(gate));
    }

    [Fact]
    public void Device_without_a_cover_never_counts_as_moving() {
        // e.g. NINA's Spike-a-Flat reports NeitherOpenNorClosed forever because it has no cover.
        var gate = CreateGate();
        LiveDeviceIsWrapped(gate);
        _cover.SupportsOpenClose.Returns(false);
        _cover.CoverState.Returns(CoverState.NeitherOpenNorClosed);

        Assert.False(Swing(gate));
    }

    [Fact]
    public void Disconnected_device_never_counts_as_moving() {
        var gate = CreateGate();
        LiveDeviceIsWrapped(gate);
        _cover.Connected.Returns(false);
        _cover.CoverState.Returns(CoverState.NeitherOpenNorClosed);

        Assert.False(Swing(gate));
    }

    [Fact]
    public void Falls_back_to_mediator_info_when_no_live_device() {
        var gate = CreateGate();
        _flat.GetDevice().Returns((IDevice?)null);
        _flat.GetInfo().Returns(new FlatDeviceInfo { Connected = true, SupportsOpenClose = true, CoverState = CoverState.NeitherOpenNorClosed });

        Assert.True(Swing(gate));
    }

    [Fact]
    public void Cover_read_exceptions_count_as_not_moving() {
        var gate = CreateGate();
        _flat.GetDevice().Throws(new InvalidOperationException("driver gone"));

        Assert.False(Swing(gate));
    }

    [Fact]
    public async Task Gate_flag_wins_even_when_cover_read_throws() {
        var gate = CreateGate();
        _flat.GetDevice().Throws(new InvalidOperationException("driver gone"));
        bool? inside = null;

        await gate.RunAsync(CoverMove.Open, _ => { inside = Swing(gate); return Task.FromResult(true); }, () => CoverState.Open, CancellationToken.None);

        Assert.True(inside);
    }

    [Fact]
    public void Motion_in_flight_is_false_without_a_guarded_telescope() {
        _telescope.GetDevice().Returns(Substitute.For<ITelescope>());
        Assert.False(GuardSignals.TelescopeMotionInFlight(_telescope));

        _telescope.GetDevice().Returns((IDevice?)null);
        Assert.False(GuardSignals.TelescopeMotionInFlight(_telescope));
    }

    [Fact]
    public async Task Motion_in_flight_reads_the_installed_guarded_telescope() {
        var inner = Substitute.For<ITelescope>();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        inner.Park(default).ReturnsForAnyArgs(_ => release.Task);
        var guarded = new GuardedTelescope(inner, () => false, _notifier);
        _telescope.GetDevice().Returns(guarded);

        Assert.False(GuardSignals.TelescopeMotionInFlight(_telescope));
        var park = guarded.Park(CancellationToken.None);
        Assert.True(GuardSignals.TelescopeMotionInFlight(_telescope));
        release.SetResult();
        await park;
        Assert.False(GuardSignals.TelescopeMotionInFlight(_telescope));
    }

    [Fact]
    public void Motion_in_flight_fails_closed_when_the_device_read_throws() {
        _telescope.GetDevice().Throws(new InvalidOperationException("x"));

        Assert.True(GuardSignals.TelescopeMotionInFlight(_telescope));
    }

    [Fact]
    public void Telescope_guard_counts_as_missing_before_the_installer_exists() {
        // T9: the gate may be asked before the plugin finished wiring the installer.
        Assert.True(GuardSignals.TelescopeGuardMissing(null));
    }
}
