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
    private readonly IGuardNotifier _notifier;
    private readonly SemaphoreSlim _moveLock = new(1, 1);
    private volatile bool _panelMoveInProgress;

    public ZenithGate(IGuardSettings settings, IObservatory observatory, Func<bool> telescopeGuardMissing, IGuardNotifier notifier) {
        _settings = settings;
        _observatory = observatory;
        _telescopeGuardMissing = telescopeGuardMissing;
        _notifier = notifier;
    }

    /// <summary>True only while the panel move delegate is running.</summary>
    public bool PanelMoveInProgress => _panelMoveInProgress;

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

            var reason = CheckAtZenith(_observatory.GetScopeState(), tolerance, requiredPierSide);
            if (reason != null) {
                if (!autoZenith) {
                    throw Refuse(move, reason);
                }
                return await RunAutoZenithAsync(move, panelMove, coverState, tolerance, requiredPierSide, token).ConfigureAwait(false);
            }

            return await RunPanelMoveAsync(panelMove, token).ConfigureAwait(false);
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
        var before = _observatory.GetScopeState();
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

        // 7. Never move the panel unless the scope really is at zenith now.
        var recheck = CheckAtZenith(_observatory.GetScopeState(), tolerance, required);
        if (recheck != null) {
            throw RefuseAuto($"scope not at zenith after slew ({recheck})");
        }

        // 8. Stop tracking so the scope does not drift off zenith during the swing.
        if (!_observatory.SetTracking(false)) {
            _notifier.Info("Could not stop telescope tracking before the flat panel move; continuing.");
        }

        // 9. Never move the panel once cancelled.
        token.ThrowIfCancellationRequested();
        var result = await RunPanelMoveAsync(panelMove, token).ConfigureAwait(false);

        // 10. A partial move leaves the scope where it is.
        var expected = move == CoverMove.Open ? CoverState.Open : CoverState.Closed;
        var state = coverState();
        if (state != expected) {
            _notifier.Error($"Flat panel {op} did not complete (cover state {state}); telescope left at zenith");
            return result;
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

    private async Task<bool> RunPanelMoveAsync(Func<CancellationToken, Task<bool>> panelMove, CancellationToken token) {
        _panelMoveInProgress = true;
        try {
            return await panelMove(token).ConfigureAwait(false);
        } finally {
            _panelMoveInProgress = false;
        }
    }

    private GuardRefusedException Refuse(CoverMove move, string reason) {
        var message = $"Flat panel {(move == CoverMove.Open ? "open" : "close")} refused: {reason}";
        _notifier.Error(message);
        return new GuardRefusedException(message);
    }

    private static string Fmt(double value) => value.ToString("F1", CultureInfo.InvariantCulture);
}
