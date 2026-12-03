using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using NINA.Astrometry;
using NINA.Core.Enum;
using NINA.Core.Utility;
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
        var op = move == CoverMove.Open ? "open" : "close";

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

        // 2-3. Record the starting state, unpark if needed.
        var wasGuiding = _observatory.IsGuiding;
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
                _notifier.Info("Could not stop telescope tracking before the flat panel move; continuing.");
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
            failure = await ReturnScopeAsync(before, token).ConfigureAwait(false);
            if (failure == null && wasGuiding && !before.AtPark) {
                await _observatory.StartGuidingAsync(token).ConfigureAwait(false);
            }
        } catch (Exception ex) when (ex is not OperationCanceledException) {
            Logger.Error($"Returning the telescope after the flat panel {op} failed", ex);
            failure = before.AtPark ? "park" : "slew back";
        }
        if (failure != null) {
            _notifier.Error($"Flat panel {op} done, but returning the telescope failed: {failure}");
        }

        // 13.
        return result;
    }

    /// <summary>Failure text for the return trip, or null on success.</summary>
    private async Task<string?> ReturnScopeAsync(ScopeState before, CancellationToken token) {
        var blocked = CheckRoofAndSafety();
        if (blocked != null) {
            return blocked.Value.Short;
        }
        if (before.AtPark) {
            return await _observatory.ParkAsync(token).ConfigureAwait(false) ? null : "park";
        }
        if (before.Tracking && before.Position != null) {
            if (!_observatory.SetTracking(true)) {
                return "slew back";
            }
            return await _observatory.SlewToCoordinatesAsync(before.Position, token).ConfigureAwait(false) ? null : "slew back";
        }
        var ok = await _observatory.SlewToAltAzAsync(before.AltitudeDeg, before.AzimuthDeg, token).ConfigureAwait(false);
        return ok ? null : "slew back";
    }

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

    private GuardRefusedException Refuse(CoverMove move, string reason) {
        var message = $"Flat panel {(move == CoverMove.Open ? "open" : "close")} refused: {reason}";
        _notifier.Error(message);
        return new GuardRefusedException(message);
    }

    private static string Fmt(double value) => value.ToString("F1", CultureInfo.InvariantCulture);
}
