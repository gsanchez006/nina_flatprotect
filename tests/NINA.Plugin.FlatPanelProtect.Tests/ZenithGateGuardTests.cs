using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Enum;
using NINA.Equipment.Interfaces;
using NINA.Plugin.FlatPanelProtect.Guard;
using NINA.Plugin.FlatPanelProtect.Tests.Fakes;
using Xunit;

namespace NINA.Plugin.FlatPanelProtect.Tests;

public class ZenithGateGuardTests {
    private readonly FakeSettings _settings = new();
    private readonly FakeObservatory _observatory = new();
    private readonly RecordingNotifier _notifier = new();
    private bool _guardMissing;

    private bool _motionInFlight;

    private ZenithGate CreateGate() => new(_settings, _observatory, () => _guardMissing, () => _motionInFlight, _notifier);

    private static ScopeState State(bool connected = true, bool slewing = false, double alt = 89.5, PierSide side = PierSide.pierEast)
        => new(connected, slewing, false, true, alt, 180, side, null, 40, -3);

    private static CoverState Closed() => CoverState.Closed;

    [Fact]
    public async Task Allows_move_at_zenith_and_flags_in_progress_only_during_move() {
        _observatory.State = State(alt: 89.5);
        var gate = CreateGate();
        bool? flagInside = null;

        var result = await gate.RunAsync(CoverMove.Open, _ => {
            flagInside = gate.PanelMoveInProgress;
            return Task.FromResult(true);
        }, Closed, CancellationToken.None);

        Assert.True(result);
        Assert.True(flagInside);
        Assert.False(gate.PanelMoveInProgress);
        Assert.Empty(_notifier.Errors);
        Assert.Equal(new[] { "Flat Panel Protect: telescope at zenith; flat panel open allowed" }, _notifier.Infos);
    }

    [Fact]
    public async Task Returns_delegate_result_false() {
        _observatory.State = State();
        var result = await CreateGate().RunAsync(CoverMove.Close, _ => Task.FromResult(false), Closed, CancellationToken.None);
        Assert.False(result);
    }

    [Theory]
    [InlineData(false, false, 89.5, "no telescope connected")]
    [InlineData(true, true, 89.5, "telescope is slewing")]
    [InlineData(true, false, 42.3, "telescope altitude 42.3°, zenith requires ≥ 89.0°")]
    public async Task Refuses_with_reason_and_never_moves_panel(bool connected, bool slewing, double alt, string reasonFragment) {
        _observatory.State = connected ? State(connected, slewing, alt) : ScopeState.Disconnected;
        var moved = false;

        var ex = await Assert.ThrowsAsync<GuardRefusedException>(() =>
            CreateGate().RunAsync(CoverMove.Open, _ => { moved = true; return Task.FromResult(true); }, Closed, CancellationToken.None));

        Assert.False(moved);
        var error = Assert.Single(_notifier.Errors);
        Assert.Contains("Flat panel open refused: " + reasonFragment, error);
        Assert.Equal(error, ex.Message);
    }

    [Fact]
    public async Task Refuses_when_required_pier_side_not_matched_including_unknown() {
        _settings.RequiredPierSide = RequiredPierSide.East;
        _observatory.State = State(alt: 89.9, side: PierSide.pierUnknown);
        var moved = false;

        await Assert.ThrowsAsync<GuardRefusedException>(() =>
            CreateGate().RunAsync(CoverMove.Close, _ => { moved = true; return Task.FromResult(true); }, Closed, CancellationToken.None));

        Assert.False(moved);
        var error = Assert.Single(_notifier.Errors);
        Assert.Contains("Flat panel close refused: telescope is on side of pier pierUnknown, East required", error);
    }

    [Fact]
    public async Task Refuses_when_telescope_guard_missing_even_at_zenith() {
        _observatory.State = State();
        _guardMissing = true;
        var moved = false;

        await Assert.ThrowsAsync<GuardRefusedException>(() =>
            CreateGate().RunAsync(CoverMove.Open, _ => { moved = true; return Task.FromResult(true); }, Closed, CancellationToken.None));

        Assert.False(moved);
        Assert.Contains("telescope guard is not installed, so the scope could move during the swing", Assert.Single(_notifier.Errors));
    }

    [Fact]
    public async Task Out_of_range_tolerance_is_clamped() {
        _settings.ZenithToleranceDegrees = 500; // clamps to 10 -> 80 deg is still too low, 80.5 passes
        _observatory.State = State(alt: 79.0);
        await Assert.ThrowsAsync<GuardRefusedException>(() =>
            CreateGate().RunAsync(CoverMove.Open, _ => Task.FromResult(true), Closed, CancellationToken.None));
        Assert.Contains("zenith requires ≥ 80.0°", Assert.Single(_notifier.Errors));
    }

    [Fact]
    public async Task Guard_disabled_passes_through_without_checks() {
        _settings.GuardEnabled = false;
        _observatory.State = ScopeState.Disconnected;
        _guardMissing = true;
        var gate = CreateGate();
        bool? flagInside = null;

        var result = await gate.RunAsync(CoverMove.Open, _ => {
            flagInside = gate.PanelMoveInProgress;
            return Task.FromResult(true);
        }, Closed, CancellationToken.None);

        Assert.True(result);
        Assert.False(flagInside);
        Assert.Empty(_notifier.Errors);
        // An unchecked move must be visible in the NINA log: the guard can be off without anyone noticing.
        Assert.Equal(new[] { "Flat Panel Protect: guard is off; flat panel open not checked" }, _notifier.Infos);
    }

    [Fact]
    public async Task Concurrent_open_and_close_never_overlap() {
        _observatory.State = State();
        var gate = CreateGate();
        var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondEntered = false;

        var first = gate.RunAsync(CoverMove.Open, async _ => {
            firstStarted.SetResult();
            return await releaseFirst.Task;
        }, Closed, CancellationToken.None);
        await firstStarted.Task;

        var second = gate.RunAsync(CoverMove.Close, _ => { secondEntered = true; return Task.FromResult(true); }, Closed, CancellationToken.None);

        // The second call must be parked on the move lock while the first is mid-move.
        Assert.False(second.IsCompleted);
        Assert.False(secondEntered);

        releaseFirst.SetResult(true);
        Assert.True(await first);
        Assert.True(await second);
        Assert.True(secondEntered);
    }

    [Fact]
    public async Task Flag_is_raised_before_the_zenith_read_that_precedes_the_move() {
        _observatory.State = State(alt: 89.5);
        var gate = CreateGate();
        var flagAtReads = new List<bool>();
        _observatory.OnGetScopeState = () => flagAtReads.Add(gate.PanelMoveInProgress);

        Assert.True(await gate.RunAsync(CoverMove.Open, _ => Task.FromResult(true), Closed, CancellationToken.None));

        Assert.Equal(new[] { true }, flagAtReads);
        Assert.False(gate.PanelMoveInProgress);
    }

    [Fact]
    public async Task Refusal_after_the_read_lowers_the_flag() {
        _observatory.State = State(alt: 42.3);
        var gate = CreateGate();
        var flagAtReads = new List<bool>();
        _observatory.OnGetScopeState = () => flagAtReads.Add(gate.PanelMoveInProgress);

        await Assert.ThrowsAsync<GuardRefusedException>(() =>
            gate.RunAsync(CoverMove.Open, _ => Task.FromResult(true), Closed, CancellationToken.None));

        Assert.Equal(new[] { true }, flagAtReads);
        Assert.False(gate.PanelMoveInProgress);
    }

    [Fact]
    public async Task Telescope_motion_in_flight_refuses_as_slewing_even_at_zenith() {
        _observatory.State = State(alt: 89.9);
        _motionInFlight = true;
        var gate = CreateGate();
        var moved = false;

        var ex = await Assert.ThrowsAsync<GuardRefusedException>(() =>
            gate.RunAsync(CoverMove.Open, _ => { moved = true; return Task.FromResult(true); }, Closed, CancellationToken.None));

        Assert.False(moved);
        Assert.Equal("Flat panel open refused: telescope is slewing", ex.Message);
        Assert.Equal(ex.Message, Assert.Single(_notifier.Errors));
        Assert.False(gate.PanelMoveInProgress);
    }

    [Fact]
    public async Task Panel_move_that_throws_lowers_the_flag() {
        _observatory.State = State();
        var gate = CreateGate();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            gate.RunAsync(CoverMove.Open, _ => throw new InvalidOperationException("driver"), Closed, CancellationToken.None));

        Assert.False(gate.PanelMoveInProgress);
    }
}
