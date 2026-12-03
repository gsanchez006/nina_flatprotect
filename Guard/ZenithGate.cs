using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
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

        if (!guardEnabled) {
            return await panelMove(token).ConfigureAwait(false);
        }

        await _moveLock.WaitAsync(token).ConfigureAwait(false);
        try {
            if (_telescopeGuardMissing()) {
                throw Refuse(move, "telescope guard is not installed, so the scope could move during the swing");
            }

            var reason = Check(move, _observatory.GetScopeState(), tolerance, requiredPierSide);
            if (reason != null) {
                // Task 4: the auto-zenith branch slots in here; until then a failed check always refuses.
                throw Refuse(move, reason);
            }

            return await RunPanelMoveAsync(panelMove, token).ConfigureAwait(false);
        } finally {
            _moveLock.Release();
        }
    }

    internal string? CheckAtZenith(CoverMove move, ScopeState s)
        => Check(move, s, ZenithMath.ClampTolerance(_settings.ZenithToleranceDegrees), _settings.RequiredPierSide);

    private static string? Check(CoverMove move, ScopeState s, double tolerance, RequiredPierSide required) {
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
