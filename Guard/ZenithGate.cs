using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using NINA.Astrometry;
using NINA.Core.Enum;
using NINA.Equipment.Interfaces;

namespace NINA.Plugin.FlatPanelProtect.Guard;

public sealed class ZenithGate {
    private readonly IGuardSettings _settings;
    private readonly IObservatory _observatory;
    private readonly Func<bool> _telescopeGuardMissing;
    private readonly Func<bool> _telescopeMotionInFlight;
    private readonly IGuardNotifier _notifier;
    private readonly SemaphoreSlim _moveLock = new(1, 1);
    private int _panelMoveInProgress;

    public ZenithGate(IGuardSettings settings, IObservatory observatory, Func<bool> telescopeGuardMissing,
                      Func<bool> telescopeMotionInFlight, IGuardNotifier notifier) {
        _settings = settings;
        _observatory = observatory;
        _telescopeGuardMissing = telescopeGuardMissing;
        _telescopeMotionInFlight = telescopeMotionInFlight;
        _notifier = notifier;
    }

    /// <summary>
    /// True from just before the final at-zenith read that precedes a panel move until that move ends.
    /// Never raised while the gate's own auto-zenith slews run.
    /// </summary>
    public bool PanelMoveInProgress => Volatile.Read(ref _panelMoveInProgress) == 1;

    public async Task<bool> RunAsync(CoverMove move, Func<CancellationToken, Task<bool>> panelMove, Func<CoverState> coverState, CancellationToken token) {
        // Snapshot once so a mid-call settings change cannot mix values.
        var guardEnabled = _settings.GuardEnabled;
        var tolerance = ZenithMath.ClampTolerance(_settings.ZenithToleranceDegrees);
        var requiredPierSide = _settings.RequiredPierSide;
        var autoZenith = _settings.AutoZenithEnabled;

        if (!guardEnabled) {
            _notifier.Info($"Flat Panel Protect: guard is off; flat panel {Op(move)} not checked");
            return await panelMove(token).ConfigureAwait(false);
        }

        await _moveLock.WaitAsync(token).ConfigureAwait(false);
        try {
            if (_telescopeGuardMissing()) {
                throw Refuse(move, "telescope guard is not installed, so the scope could move during the swing");
            }

            // Raise the flag before the read: a telescope motion that starts after this point waits for the
            // swing, and one that started before it shows up as slewing in the read.
            RaiseFlag();
            string? reason;
            try {
                reason = CheckAtZenith(ReadScope(), tolerance, requiredPierSide);
            } catch {
                LowerFlag();
                throw;
            }
            if (reason != null) {
                LowerFlag();
                if (!autoZenith) {
                    throw Refuse(move, reason);
                }
                return await RunAutoZenithAsync(move, panelMove, coverState, tolerance, requiredPierSide, token).ConfigureAwait(false);
            }

            _notifier.Info($"Flat Panel Protect: telescope at zenith; flat panel {Op(move)} allowed");
            try {
                return await panelMove(token).ConfigureAwait(false);
            } finally {
                LowerFlag();
            }
        } finally {
            _moveLock.Release();
        }
    }

    /// <summary>Refusal reason, or null at zenith. Takes the per-call settings snapshot; never reads settings itself.</summary>
    internal static string? CheckAtZenith(ScopeState s, double tolerance, RequiredPierSide required) {
        if (!s.Connected) {
            return "no telescope connected";
        }
        if (s.Slewing) {
            return "telescope is slewing";
        }
        if (!ZenithMath.IsAltitudeAtZenith(s.AltitudeDeg, tolerance)) {
            return $"telescope altitude {Fmt(s.AltitudeDeg)}°, zenith requires ≥ {Fmt(90.0 - tolerance)}°";
        }
        if (!ZenithMath.PierSideMatches(required, s.SideOfPier)) {
            return $"telescope is on side of pier {s.SideOfPier}, {required} required";
        }
        return null;
    }

    private async Task<bool> RunAutoZenithAsync(CoverMove move, Func<CancellationToken, Task<bool>> panelMove, Func<CoverState> coverState,
        double tolerance, RequiredPierSide required, CancellationToken token) {
        var op = Op(move);

        // 1. A missing telescope keeps the plain refusal wording; then roof and safety.
        var before = ReadScope();
        if (!before.Connected) {
            throw Refuse(move, "no telescope connected");
        }
        if (before.Slewing) {
            throw Refuse(move, "telescope is slewing");
        }
        var blocked = CheckRoofAndSafety();
        if (blocked != null) {
            throw RefuseAuto(blocked.Value.Refusal);
        }

        // 2-3. Record the starting state, unpark if needed. The sidereal time goes with the position, so a stationary
        // equatorial mount can go back to the same hour angle.
        var lstBefore = _observatory.LocalSiderealTimeHours();
        var wasGuiding = _observatory.IsGuiding;
        Log($"flat panel {op} away from zenith; telescope {Describe(before)}");
        if (before.AtPark && !await _observatory.UnparkAsync(token).ConfigureAwait(false)) {
            throw RefuseAuto("unpark failed");
        }

        // 4. Pick the zenith target.
        var target = PickTarget(before, tolerance, required);

        // 5-6. Stop guiding, re-check roof and safety, slew.
        if (wasGuiding) {
            await _observatory.StopGuidingAsync(token).ConfigureAwait(false);
        }
        blocked = CheckRoofAndSafety();
        if (blocked != null) {
            throw RefuseAuto(blocked.Value.Refusal);
        }
        Log($"slewing to zenith target RA {Hours(target.RA)} h, Dec {Fmt(target.Dec)}°");
        if (!await _observatory.SlewToCoordinatesAsync(target, token).ConfigureAwait(false)) {
            throw RefuseAuto("slew to zenith failed");
        }

        // 7. Our slew is done: raise the flag, then never move the panel unless the scope really is at zenith now.
        bool result;
        RaiseFlag();
        try {
            var recheck = CheckAtZenith(ReadScope(), tolerance, required);
            if (recheck != null) {
                throw RefuseAuto($"scope not at zenith after slew ({recheck})");
            }

            // 8. Stop tracking so the scope does not drift off zenith during the swing (not a blocked member).
            if (!_observatory.SetTracking(false)) {
                _notifier.Info("Flat Panel Protect: auto-zenith: could not stop tracking before the flat panel move (the mount cannot switch tracking); continuing");
            }

            // 9. Never move the panel once cancelled.
            token.ThrowIfCancellationRequested();
            result = await panelMove(token).ConfigureAwait(false);
        } finally {
            LowerFlag();
        }

        // 10. A partial move leaves the scope where it is and counts as a failed move (spec 3, step 8).
        var expected = move == CoverMove.Open ? CoverState.Open : CoverState.Closed;
        var state = coverState();
        if (state != expected) {
            _notifier.Error($"Flat panel {op} did not complete (cover state {state}); telescope left at zenith");
            return false;
        }

        // 11-12. Return the scope. The panel move succeeded, so nothing here may throw out of RunAsync.
        string? failure;
        try {
            failure = await ReturnScopeAsync(before, lstBefore, token).ConfigureAwait(false);
            if (failure == null && wasGuiding && !before.AtPark) {
                await _observatory.StartGuidingAsync(token).ConfigureAwait(false);
            }
        } catch (Exception ex) when (ex is not OperationCanceledException) {
            _notifier.LogError($"Flat Panel Protect: returning the telescope after the flat panel {op} failed", ex);
            failure = before.AtPark ? "park" : before.AtHome && !before.Tracking ? "find home" : "slew back";
        }
        if (failure != null) {
            _notifier.Error($"Flat panel {op} done, but returning the telescope failed: {failure}");
        } else {
            Log($"telescope returned; now {Describe(ReadScope())}");
        }

        // 13.
        return result;
    }

    /// <summary>
    /// Failure text for the return trip, or null on success. NINA reports a slew as done even when the driver refused
    /// it, so every return is checked against what the telescope reports afterwards.
    /// </summary>
    private async Task<string?> ReturnScopeAsync(ScopeState before, double lstBefore, CancellationToken token) {
        var blocked = CheckRoofAndSafety();
        if (blocked != null) {
            return blocked.Value.Short;
        }
        if (before.AtPark) {
            Log("parking the telescope again");
            if (!await _observatory.ParkAsync(token).ConfigureAwait(false)) {
                return "park";
            }
            return ReadScope().AtPark ? null : "park (the telescope does not report parked)";
        }
        if (before.Tracking && before.Position != null) {
            Log($"slewing back to RA {Hours(before.Position.RA)} h, Dec {Fmt(before.Position.Dec)}° and resuming tracking");
            if (!_observatory.SetTracking(true)) {
                return "slew back";
            }
            if (!await _observatory.SlewToCoordinatesAsync(before.Position, token).ConfigureAwait(false)) {
                return "slew back";
            }
            return CheckArrivedEquatorial(before.Position, null);
        }
        if (before.AtHome) {
            // Home is a mechanical position: going back by coordinates cannot restore it (at the pole the RA axis
            // angle is undefined in altitude/azimuth and the mount can pick either side of the pier).
            Log("returning the telescope to its home position");
            if (!await _observatory.FindHomeAsync(token).ConfigureAwait(false)) {
                return "find home";
            }
            return ReadScope().AtHome ? null : "find home (the telescope does not report at home)";
        }
        if (!before.AltAzMount && before.Position != null) {
            return await ReturnToHourAngleAsync(before, lstBefore, token).ConfigureAwait(false);
        }
        Log($"slewing back to altitude {Fmt(before.AltitudeDeg)}°, azimuth {Fmt(before.AzimuthDeg)}°");
        if (!await _observatory.SlewToAltAzAsync(before.AltitudeDeg, before.AzimuthDeg, token).ConfigureAwait(false)) {
            return "slew back";
        }
        var now = ReadScope();
        var off = ZenithMath.AltAzSeparationDeg(before.AltitudeDeg, before.AzimuthDeg, now.AltitudeDeg, now.AzimuthDeg);
        return off <= ZenithMath.ArrivalToleranceDeg ? null : NotArrived(off);
    }

    /// <summary>
    /// A stationary equatorial mount goes back to the same hour angle and declination, on the same side of the pier:
    /// that is the same axis position. Altitude/azimuth does not fix the RA axis near the pole.
    /// </summary>
    private async Task<string?> ReturnToHourAngleAsync(ScopeState before, double lstBefore, CancellationToken token) {
        var position = before.Position!;
        var ra = ZenithMath.NormalizeHours(position.RA + (_observatory.LocalSiderealTimeHours() - lstBefore));
        var target = new Coordinates(Angle.ByHours(ra), Angle.ByDegree(position.Dec), position.Epoch);

        var side = _observatory.DestinationSideOfPier(target);
        if (before.SideOfPier != PierSide.pierUnknown && side != PierSide.pierUnknown && side != before.SideOfPier) {
            return $"slew back would end on side of pier {side} instead of {before.SideOfPier}; telescope left at zenith";
        }

        Log($"slewing back to the same hour angle: RA {Hours(target.RA)} h, Dec {Fmt(target.Dec)}°, tracking off");
        if (!await _observatory.SlewToCoordinatesAsync(target, token).ConfigureAwait(false)) {
            return "slew back";
        }
        // NINA turns tracking on for an equatorial slew; the telescope was not tracking before.
        if (!_observatory.SetTracking(false)) {
            _notifier.Info("Flat Panel Protect: auto-zenith: could not stop tracking after the slew back (the mount cannot switch tracking); it is tracking now");
        }
        return CheckArrivedEquatorial(target, before.SideOfPier);
    }

    private string? CheckArrivedEquatorial(Coordinates target, PierSide? side) {
        var now = ReadScope();
        if (now.Position == null) {
            return "slew back (the telescope reports no position)";
        }
        var off = ZenithMath.EquatorialSeparationDeg(target.RA, target.Dec, now.Position.RA, now.Position.Dec);
        if (off > ZenithMath.ArrivalToleranceDeg) {
            return NotArrived(off);
        }
        if (side is { } wanted && wanted != PierSide.pierUnknown && now.SideOfPier != PierSide.pierUnknown && now.SideOfPier != wanted) {
            return $"slew back ended on side of pier {now.SideOfPier} instead of {wanted}";
        }
        return null;
    }

    private static string NotArrived(double offDeg)
        => $"slew back (the telescope is {Fmt(offDeg)}° from where it started)";

    private static string Describe(ScopeState s) {
        var mode = s.AtPark ? "parked" : s.AtHome ? "at home" : s.Tracking ? "tracking" : "not tracking";
        var position = s.Position == null ? "" : $", RA {Hours(s.Position.RA)} h, Dec {Fmt(s.Position.Dec)}°";
        return $"{mode}, altitude {Fmt(s.AltitudeDeg)}°, azimuth {Fmt(s.AzimuthDeg)}°{position}, side of pier {s.SideOfPier}";
    }

    private void Log(string message) => _notifier.Info($"Flat Panel Protect: auto-zenith: {message}");

    private Coordinates PickTarget(ScopeState before, double tolerance, RequiredPierSide required) {
        var candidates = ZenithMath.ZenithCandidates(_observatory.LocalSiderealTimeHours(), before.SiteLatitudeDeg, required, tolerance);
        if (required == RequiredPierSide.Either) {
            return candidates[0];
        }
        var wanted = required == RequiredPierSide.East ? PierSide.pierEast : PierSide.pierWest;
        foreach (var candidate in candidates) {
            if (_observatory.DestinationSideOfPier(candidate) == wanted) {
                return candidate;
            }
        }
        throw RefuseAuto($"no zenith target lands on the {required} side of pier");
    }

    private (string Refusal, string Short)? CheckRoofAndSafety() {
        var shutter = _observatory.GetShutterState();
        if (shutter != null && shutter != ShutterState.ShutterOpen) {
            return ($"roof shutter is {shutter}", "roof closed");
        }
        if (_observatory.GetIsSafe() == false) {
            return ("safety monitor reports unsafe", "unsafe");
        }
        return null;
    }

    private GuardRefusedException RefuseAuto(string reason) {
        var message = $"Auto-zenith refused: {reason}";
        _notifier.Error(message);
        return new GuardRefusedException(message);
    }

    /// <summary>Full fence (Interlocked), so the following telescope-motion read cannot be reordered before it.</summary>
    private void RaiseFlag() => Interlocked.Exchange(ref _panelMoveInProgress, 1);

    private void LowerFlag() => Interlocked.Exchange(ref _panelMoveInProgress, 0);

    /// <summary>Live scope state; a motion running through the guarded telescope counts as slewing.</summary>
    private ScopeState ReadScope() {
        var state = _observatory.GetScopeState();
        return _telescopeMotionInFlight() ? state with { Slewing = true } : state;
    }

    private static string Op(CoverMove move) => move == CoverMove.Open ? "open" : "close";

    private GuardRefusedException Refuse(CoverMove move, string reason) {
        var message = $"Flat panel {Op(move)} refused: {reason}";
        _notifier.Error(message);
        return new GuardRefusedException(message);
    }

    private static string Fmt(double value) => value.ToString("F1", CultureInfo.InvariantCulture);

    private static string Hours(double value) => value.ToString("F3", CultureInfo.InvariantCulture);
}
