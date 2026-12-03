using System;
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

    private ZenithGate CreateGate() => new(_settings, _observatory, () => _guardMissing, _notifier);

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
}
