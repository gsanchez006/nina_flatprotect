using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NINA.Astrometry;
using NINA.Core.Enum;
using NINA.Equipment.Interfaces;
using NINA.Plugin.FlatPanelProtect.Guard;
using NINA.Plugin.FlatPanelProtect.Tests.Fakes;
using Xunit;

namespace NINA.Plugin.FlatPanelProtect.Tests;

public class ZenithGateAutoZenithTests {
    private readonly FakeSettings _settings = new() { AutoZenithEnabled = true };
    private readonly FakeObservatory _obs = new();
    private readonly RecordingNotifier _notifier = new();
    private int _panelMoves;

    private bool _motionInFlight;

    private ZenithGate CreateGate() => new(_settings, _obs, () => false, () => _motionInFlight, _notifier);

    private static readonly Coordinates Home = new(Angle.ByHours(3), Angle.ByDegree(20), Epoch.JNOW);

    private static ScopeState Scope(double alt = 40, bool tracking = true, bool park = false, bool connected = true,
        PierSide side = PierSide.pierEast, Coordinates? pos = null)
        => new(connected, false, park, tracking, alt, 123, side, pos ?? (tracking ? Home : null), 40, -3);

    private Task<bool> Panel(CancellationToken _) { _panelMoves++; return Task.FromResult(true); }

    private Task<bool> Run(CoverMove move = CoverMove.Open, Func<CoverState>? cover = null, CancellationToken token = default)
        => CreateGate().RunAsync(move, Panel, cover ?? (() => move == CoverMove.Open ? CoverState.Open : CoverState.Closed), token);

    /// <summary>After any equatorial slew the scope reports being at zenith.</summary>
    private void SlewArrivesAtZenith() {
        _obs.SlewToCoordinatesResult = (_, _) => {
            _obs.State = Scope(alt: 89.8, tracking: true);
            return Task.FromResult(true);
        };
    }

    [Fact]
    public async Task Tracking_scope_goes_to_zenith_moves_panel_and_returns_to_same_RA_Dec() {
        _obs.State = Scope();
        var targets = new List<Coordinates>();
        _obs.SlewToCoordinatesResult = (t, _) => {
            targets.Add(t);
            _obs.State = Scope(alt: 89.8);
            return Task.FromResult(true);
        };

        Assert.True(await Run());

        Assert.Equal(new[] { "slew:eq", "tracking:false", "tracking:true", "slew:eq" }, _obs.Calls);
        Assert.Equal(1, _panelMoves);
        Assert.Same(Home, targets[1]);
        Assert.Empty(_notifier.Errors);
    }

    [Fact]
    public async Task Parked_scope_is_unparked_then_reparked() {
        _obs.State = Scope(park: true, tracking: false);
        SlewArrivesAtZenith();

        await Run();

        Assert.Equal(new[] { "unpark", "slew:eq", "tracking:false", "park" }, _obs.Calls);
    }

    [Fact]
    public async Task Stationary_alt_az_mount_returns_by_alt_az() {
        _obs.State = Scope(alt: 55, tracking: false, pos: Home) with { AltAzMount = true };
        SlewArrivesAtZenith();
        double? alt = null, az = null;
        _obs.SlewToAltAzResult = (a, z, _) => {
            alt = a; az = z;
            _obs.State = _obs.State with { AltitudeDeg = a, AzimuthDeg = z };
            return Task.FromResult(true);
        };

        await Run();

        Assert.Equal("slew:altaz", _obs.Calls[^1]);
        Assert.Equal(55, alt);
        Assert.Equal(123, az);
        Assert.Empty(_notifier.Errors);
    }

    [Fact]
    public async Task Stationary_scope_without_position_returns_by_alt_az() {
        _obs.State = Scope(alt: 55, tracking: false);
        SlewArrivesAtZenith();

        await Run();

        Assert.Equal("slew:altaz", _obs.Calls[^1]);
        Assert.Empty(_notifier.Errors);
    }

    /// <summary>
    /// The reported bug: a German equatorial mount at its home position (pointing at the pole, not tracking) came back
    /// by altitude/azimuth to the pole with the RA axis turned and the pier side flipped. It must use find home.
    /// </summary>
    [Fact]
    public async Task Scope_at_home_returns_with_find_home() {
        var pole = new Coordinates(Angle.ByHours(10.85), Angle.ByDegree(90), Epoch.JNOW);
        _obs.State = Scope(alt: 32.75, tracking: false, pos: pole) with { AtHome = true, AzimuthDeg = 0 };
        SlewArrivesAtZenith();

        Assert.True(await Run(CoverMove.Close));

        Assert.Equal(new[] { "slew:eq", "tracking:false", "findhome" }, _obs.Calls);
        Assert.Empty(_notifier.Errors);
    }

    [Fact]
    public async Task Find_home_failure_is_reported() {
        _obs.State = Scope(tracking: false, pos: Home) with { AtHome = true };
        SlewArrivesAtZenith();
        _obs.FindHomeResult = _ => Task.FromResult(true); // NINA says done, but the mount never reports at home

        Assert.True(await Run());

        Assert.Contains(_notifier.Errors, e => e.Contains("returning the telescope failed: find home"));
    }

    [Fact]
    public async Task Stationary_equatorial_scope_returns_to_same_hour_angle_with_tracking_off() {
        _obs.State = Scope(tracking: false, pos: Home);
        _obs.LstHours = 10;
        var targets = new List<Coordinates>();
        _obs.SlewToCoordinatesResult = (t, _) => {
            targets.Add(t);
            if (targets.Count == 1) {
                _obs.State = Scope(alt: 89.8);
                _obs.LstHours = 10.5; // half an hour passes during the swing
            } else {
                _obs.State = Scope(alt: 40, tracking: true, pos: t);
            }
            return Task.FromResult(true);
        };

        Assert.True(await Run());

        Assert.Equal(new[] { "slew:eq", "tracking:false", "slew:eq", "tracking:false" }, _obs.Calls);
        Assert.Equal(3.5, targets[1].RA, 6);
        Assert.Equal(20, targets[1].Dec, 6);
        Assert.Equal(Home.Epoch, targets[1].Epoch);
        Assert.Empty(_notifier.Errors);
    }

    [Fact]
    public async Task Stationary_equatorial_return_that_would_flip_the_pier_side_leaves_scope_at_zenith() {
        _obs.State = Scope(tracking: false, pos: Home, side: PierSide.pierEast);
        SlewArrivesAtZenith();
        _obs.DestinationPierSide = PierSide.pierWest;

        Assert.True(await Run());

        Assert.Equal(new[] { "slew:eq", "tracking:false" }, _obs.Calls);
        Assert.Contains(_notifier.Errors, e => e.Contains("side of pier pierWest instead of pierEast") && e.EndsWith("telescope left at zenith"));
    }

    /// <summary>NINA reports a slew as done even when the driver refused it (for example below the horizon limit).</summary>
    [Fact]
    public async Task Return_slew_that_does_not_arrive_is_reported() {
        _obs.State = Scope(alt: 55, tracking: false) with { AltAzMount = true };
        SlewArrivesAtZenith();
        _obs.SlewToAltAzResult = (_, _, _) => Task.FromResult(true); // the scope stays at zenith

        Assert.True(await Run());

        Assert.Contains(_notifier.Errors, e => e.Contains("returning the telescope failed: slew back (the telescope is 34.8° from where it started)"));
    }

    [Fact]
    public async Task Reparked_scope_that_does_not_report_parked_is_reported() {
        _obs.State = Scope(park: true, tracking: false);
        SlewArrivesAtZenith();
        _obs.ParkResult = _ => Task.FromResult(true);

        Assert.True(await Run());

        Assert.Contains(_notifier.Errors, e => e.Contains("returning the telescope failed: park"));
    }

    [Fact]
    public async Task Auto_zenith_logs_the_start_state_target_and_return() {
        _obs.State = Scope();
        SlewArrivesAtZenith();

        await Run();

        Assert.Contains(_notifier.Infos, m => m.StartsWith("Flat Panel Protect: auto-zenith: flat panel open away from zenith; telescope tracking"));
        Assert.Contains(_notifier.Infos, m => m.StartsWith("Flat Panel Protect: auto-zenith: slewing to zenith target"));
        Assert.Contains(_notifier.Infos, m => m.StartsWith("Flat Panel Protect: auto-zenith: telescope returned"));
    }

    [Fact]
    public async Task Closed_roof_refuses_before_any_motion() {
        _obs.State = Scope();
        _obs.Shutter = ShutterState.ShutterClosed;

        var ex = await Assert.ThrowsAsync<GuardRefusedException>(() => Run());

        Assert.Empty(_obs.Calls);
        Assert.Equal(0, _panelMoves);
        Assert.Equal("Auto-zenith refused: roof shutter is ShutterClosed", ex.Message);
        Assert.Equal(new[] { ex.Message }, _notifier.Errors);
    }

    [Fact]
    public async Task Unsafe_refuses_before_any_motion() {
        _obs.State = Scope();
        _obs.IsSafe = false;

        var ex = await Assert.ThrowsAsync<GuardRefusedException>(() => Run());

        Assert.Empty(_obs.Calls);
        Assert.Equal("Auto-zenith refused: safety monitor reports unsafe", ex.Message);
    }

    [Fact]
    public async Task Missing_dome_and_safety_monitor_are_not_checked() {
        _obs.State = Scope();
        _obs.Shutter = null;
        _obs.IsSafe = null;
        SlewArrivesAtZenith();

        Assert.True(await Run());
        Assert.Equal(1, _panelMoves);
    }

    [Fact]
    public async Task Disconnected_scope_keeps_plain_refusal() {
        _obs.State = ScopeState.Disconnected;

        var ex = await Assert.ThrowsAsync<GuardRefusedException>(() => Run());

        Assert.Equal("Flat panel open refused: no telescope connected", ex.Message);
        Assert.Empty(_obs.Calls);
    }

    [Fact]
    public async Task Failed_slew_refuses_and_never_moves_panel() {
        _obs.State = Scope();
        _obs.SlewToCoordinatesResult = (_, _) => Task.FromResult(false);

        var ex = await Assert.ThrowsAsync<GuardRefusedException>(() => Run());

        Assert.Equal("Auto-zenith refused: slew to zenith failed", ex.Message);
        Assert.Equal(0, _panelMoves);
        Assert.Equal(new[] { "slew:eq" }, _obs.Calls);
    }

    [Fact]
    public async Task Failed_unpark_refuses() {
        _obs.State = Scope(park: true, tracking: false);
        _obs.UnparkResult = _ => Task.FromResult(false);

        var ex = await Assert.ThrowsAsync<GuardRefusedException>(() => Run());

        Assert.Equal("Auto-zenith refused: unpark failed", ex.Message);
        Assert.Equal(new[] { "unpark" }, _obs.Calls);
    }

    [Fact]
    public async Task Telescope_disconnect_after_slew_refuses_and_never_moves_panel() {
        _obs.State = Scope();
        _obs.SlewToCoordinatesResult = (_, _) => {
            _obs.State = ScopeState.Disconnected;
            return Task.FromResult(true);
        };

        var ex = await Assert.ThrowsAsync<GuardRefusedException>(() => Run());

        Assert.Equal("Auto-zenith refused: scope not at zenith after slew (no telescope connected)", ex.Message);
        Assert.Equal(0, _panelMoves);
    }

    [Fact]
    public async Task Partial_panel_move_leaves_scope_at_zenith() {
        _obs.State = Scope();
        SlewArrivesAtZenith();

        Assert.False(await Run(cover: () => CoverState.NeitherOpenNorClosed));

        Assert.Equal(new[] { "slew:eq", "tracking:false" }, _obs.Calls);
        Assert.Contains(_notifier.Errors, e => e.Contains("telescope left at zenith"));
    }

    [Fact]
    public async Task Required_pier_side_picks_matching_candidate() {
        _settings.RequiredPierSide = RequiredPierSide.West;
        _obs.State = Scope();
        _obs.LstHours = 5;
        _obs.DestinationPierSideFor = c => c.RA > 5 ? PierSide.pierWest : PierSide.pierEast;
        Coordinates? first = null;
        _obs.SlewToCoordinatesResult = (t, _) => {
            first ??= t;
            _obs.State = Scope(alt: 89.8, side: PierSide.pierWest);
            return Task.FromResult(true);
        };

        await Run();

        Assert.True(first!.RA > 5);
    }

    [Fact]
    public async Task Required_pier_side_with_no_match_refuses() {
        _settings.RequiredPierSide = RequiredPierSide.East;
        _obs.State = Scope();
        _obs.DestinationPierSide = PierSide.pierUnknown;

        var ex = await Assert.ThrowsAsync<GuardRefusedException>(() => Run());

        Assert.Equal("Auto-zenith refused: no zenith target lands on the East side of pier", ex.Message);
        Assert.Empty(_obs.Calls);
    }

    [Fact]
    public async Task Guiding_is_stopped_and_restarted_unless_reparked() {
        _obs.State = Scope();
        _obs.Guiding = true;
        SlewArrivesAtZenith();

        await Run();
        Assert.Equal(new[] { "guide:stop", "slew:eq", "tracking:false", "tracking:true", "slew:eq", "guide:start" }, _obs.Calls);

        _obs.Calls.Clear();
        _obs.State = Scope(park: true, tracking: false);
        await Run();
        Assert.Equal(new[] { "unpark", "guide:stop", "slew:eq", "tracking:false", "park" }, _obs.Calls);
    }

    [Fact]
    public async Task Cancellation_before_panel_move_never_moves_panel() {
        _obs.State = Scope();
        using var cts = new CancellationTokenSource();
        _obs.SlewToCoordinatesResult = (_, t) => {
            cts.Cancel();
            t.ThrowIfCancellationRequested();
            return Task.FromResult(true);
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Run(token: cts.Token));

        Assert.Equal(0, _panelMoves);
        Assert.Equal(new[] { "slew:eq" }, _obs.Calls);
    }

    [Fact]
    public async Task Cancellation_after_slew_returns_before_panel_move() {
        _obs.State = Scope();
        using var cts = new CancellationTokenSource();
        _obs.SlewToCoordinatesResult = (_, _) => {
            _obs.State = Scope(alt: 89.8);
            cts.Cancel();
            return Task.FromResult(true);
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Run(token: cts.Token));

        Assert.Equal(0, _panelMoves);
    }

    [Fact]
    public async Task Already_at_zenith_moves_without_slewing() {
        _obs.State = Scope(alt: 89.5);

        Assert.True(await Run());

        Assert.Empty(_obs.Calls);
        Assert.Equal(1, _panelMoves);
    }

    [Fact]
    public async Task Roof_closing_during_move_reports_return_failure_without_throwing() {
        _obs.State = Scope();
        SlewArrivesAtZenith();
        var gate = CreateGate();

        var result = await gate.RunAsync(CoverMove.Open, _ => {
            _obs.Shutter = ShutterState.ShutterClosed;
            return Task.FromResult(true);
        }, () => CoverState.Open, CancellationToken.None);

        Assert.True(result);
        Assert.Equal(new[] { "slew:eq", "tracking:false" }, _obs.Calls);
        Assert.Contains(_notifier.Errors, e => e.EndsWith("returning the telescope failed: roof closed"));
    }

    [Fact]
    public async Task Slewing_scope_refuses_without_motion() {
        _obs.State = Scope() with { Slewing = true };

        var ex = await Assert.ThrowsAsync<GuardRefusedException>(() => Run());

        Assert.Equal("Flat panel open refused: telescope is slewing", ex.Message);
        Assert.Empty(_obs.Calls);
        Assert.Equal(0, _panelMoves);
    }

    [Fact]
    public async Task Tracking_resume_failure_reports_return_failure_and_does_not_slew_back() {
        _obs.State = Scope();
        SlewArrivesAtZenith();
        _obs.SetTrackingResult = on => !on ? true : false;

        Assert.True(await Run());

        Assert.Equal(new[] { "slew:eq", "tracking:false", "tracking:true" }, _obs.Calls);
        Assert.Contains(_notifier.Errors, e => e.EndsWith("returning the telescope failed: slew back"));
    }

    [Fact]
    public async Task Park_exception_after_move_is_reported_not_thrown() {
        _obs.State = Scope(park: true, tracking: false);
        SlewArrivesAtZenith();
        _obs.ParkResult = _ => throw new InvalidOperationException("boom");

        Assert.True(await Run());
        Assert.Contains(_notifier.Errors, e => e.EndsWith("returning the telescope failed: park"));
        Assert.Equal("boom", Assert.Single(_notifier.LoggedErrors).Exception.Message);
    }

    [Fact]
    public async Task Slew_back_exception_after_move_is_reported_not_thrown() {
        _obs.State = Scope();
        var calls = 0;
        _obs.SlewToCoordinatesResult = (_, _) => {
            if (++calls == 2) throw new InvalidOperationException("boom");
            _obs.State = Scope(alt: 89.8);
            return Task.FromResult(true);
        };

        Assert.True(await Run());
        Assert.Contains(_notifier.Errors, e => e.EndsWith("returning the telescope failed: slew back"));
        Assert.Equal("boom", Assert.Single(_notifier.LoggedErrors).Exception.Message);
    }

    [Fact]
    public async Task AltAz_return_exception_after_move_is_reported_not_thrown() {
        _obs.State = Scope(tracking: false);
        SlewArrivesAtZenith();
        _obs.SlewToAltAzResult = (_, _, _) => throw new InvalidOperationException("boom");

        Assert.True(await Run());
        Assert.Contains(_notifier.Errors, e => e.EndsWith("returning the telescope failed: slew back"));
        Assert.Equal("boom", Assert.Single(_notifier.LoggedErrors).Exception.Message);
    }

    [Fact]
    public async Task Own_slews_run_with_flag_down_and_the_post_slew_recheck_reads_with_flag_up() {
        _obs.State = Scope();
        var gate = CreateGate();
        var flagAtReads = new List<bool>();
        var flagAtSlews = new List<bool>();
        bool? flagAtTrackingOff = null;
        _obs.OnGetScopeState = () => flagAtReads.Add(gate.PanelMoveInProgress);
        _obs.SlewToCoordinatesResult = (_, _) => {
            flagAtSlews.Add(gate.PanelMoveInProgress);
            _obs.State = Scope(alt: 89.8);
            return Task.FromResult(true);
        };
        _obs.SetTrackingResult = on => { if (!on) flagAtTrackingOff = gate.PanelMoveInProgress; return true; };
        bool? flagInMove = null;

        Assert.True(await gate.RunAsync(CoverMove.Open, _ => { flagInMove = gate.PanelMoveInProgress; return Task.FromResult(true); },
            () => CoverState.Open, CancellationToken.None));

        // Guard-path read (flag up, refused, lowered), auto-zenith start read (flag down), post-slew re-check (flag up),
        // then the arrival check and the "returned" log line after the return slew (flag down).
        Assert.Equal(new[] { true, false, true, false, false }, flagAtReads);
        Assert.Equal(new[] { false, false }, flagAtSlews); // zenith slew and return slew
        Assert.True(flagAtTrackingOff);
        Assert.True(flagInMove);
        Assert.False(gate.PanelMoveInProgress);
    }

    [Fact]
    public async Task Post_slew_recheck_refusal_lowers_the_flag() {
        _obs.State = Scope();
        _obs.SlewToCoordinatesResult = (_, _) => { _obs.State = Scope(alt: 60); return Task.FromResult(true); };
        var gate = CreateGate();

        var ex = await Assert.ThrowsAsync<GuardRefusedException>(() =>
            gate.RunAsync(CoverMove.Open, Panel, () => CoverState.Open, CancellationToken.None));

        Assert.StartsWith("Auto-zenith refused: scope not at zenith after slew (telescope altitude 60.0°", ex.Message);
        Assert.Equal(0, _panelMoves);
        Assert.False(gate.PanelMoveInProgress);
    }

    [Fact]
    public async Task Cancellation_after_recheck_lowers_the_flag() {
        _obs.State = Scope();
        using var cts = new CancellationTokenSource();
        _obs.SlewToCoordinatesResult = (_, _) => { _obs.State = Scope(alt: 89.8); return Task.FromResult(true); };
        _obs.SetTrackingResult = _ => { cts.Cancel(); return true; };
        var gate = CreateGate();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            gate.RunAsync(CoverMove.Open, Panel, () => CoverState.Open, cts.Token));

        Assert.Equal(0, _panelMoves);
        Assert.False(gate.PanelMoveInProgress);
    }

    [Fact]
    public async Task Telescope_motion_in_flight_refuses_as_slewing_without_motion() {
        _obs.State = Scope();
        _motionInFlight = true;

        var ex = await Assert.ThrowsAsync<GuardRefusedException>(() => Run());

        Assert.Equal("Flat panel open refused: telescope is slewing", ex.Message);
        Assert.Empty(_obs.Calls);
        Assert.Equal(0, _panelMoves);
    }

    [Fact]
    public async Task Telescope_motion_in_flight_after_the_zenith_slew_refuses_before_panel_move() {
        _obs.State = Scope();
        _obs.SlewToCoordinatesResult = (_, _) => {
            _obs.State = Scope(alt: 89.8);
            _motionInFlight = true; // someone else started a slew right after ours finished
            return Task.FromResult(true);
        };

        var ex = await Assert.ThrowsAsync<GuardRefusedException>(() => Run());

        Assert.Equal("Auto-zenith refused: scope not at zenith after slew (telescope is slewing)", ex.Message);
        Assert.Equal(0, _panelMoves);
        Assert.Equal(new[] { "slew:eq" }, _obs.Calls);
    }
}
