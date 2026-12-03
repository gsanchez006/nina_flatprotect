using System;
using System.Threading;
using System.Threading.Tasks;
using NINA.Astrometry;
using NINA.Core.Enum;
using NINA.Equipment.Interfaces;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Plugin.FlatPanelProtect.Devices;
using NINA.Plugin.FlatPanelProtect.Guard;

namespace NINA.Plugin.FlatPanelProtect.Nina;

/// <summary>Production <see cref="IObservatory"/> over NINA's mediators.</summary>
public sealed class MediatorObservatory : IObservatory, IDisposable {
    private readonly ITelescopeMediator _telescope;
    private readonly IDomeMediator _dome;
    private readonly ISafetyMonitorMediator _safety;
    private readonly IGuiderMediator _guider;
    private readonly IGuardNotifier _notifier;
    private volatile bool _isGuiding;

    public MediatorObservatory(ITelescopeMediator telescope, IDomeMediator dome, ISafetyMonitorMediator safety, IGuiderMediator guider,
                               IGuardNotifier notifier) {
        _telescope = telescope;
        _notifier = notifier;
        _dome = dome;
        _safety = safety;
        _guider = guider;
        _guider.GuidingStarted += OnGuidingStarted;
        _guider.GuidingStopped += OnGuidingStopped;
    }

    public void Dispose() {
        _guider.GuidingStarted -= OnGuidingStarted;
        _guider.GuidingStopped -= OnGuidingStopped;
    }

    private Task OnGuidingStarted(object sender, EventArgs e) {
        _isGuiding = true;
        return Task.CompletedTask;
    }

    private Task OnGuidingStopped(object sender, EventArgs e) {
        _isGuiding = false;
        return Task.CompletedTask;
    }

    public bool IsGuiding => _isGuiding;

    // NINA's cached TelescopeInfo can be stale (e.g. hand controller moved the scope), so read the device.
    private ITelescope? LiveTelescope() {
        var device = _telescope.GetDevice() as ITelescope;
        return device is GuardedTelescope guarded ? guarded.Inner : device;
    }

    public ScopeState GetScopeState() {
        try {
            var scope = LiveTelescope();
            if (scope == null || !scope.Connected) {
                return ScopeState.Disconnected;
            }
            return new ScopeState(
                Connected: true,
                Slewing: scope.Slewing,
                AtPark: scope.AtPark,
                Tracking: scope.TrackingEnabled,
                AltitudeDeg: scope.Altitude,
                AzimuthDeg: scope.Azimuth,
                SideOfPier: scope.SideOfPier,
                Position: scope.Coordinates,
                SiteLatitudeDeg: scope.SiteLatitude,
                SiteLongitudeDeg: scope.SiteLongitude,
                AtHome: scope.AtHome,
                AltAzMount: scope.AlignmentMode == AlignmentMode.AltAz);
        } catch (Exception ex) {
            // Fail closed: the gate refuses when no telescope is connected.
            _notifier.LogError("Flat Panel Protect: reading the live telescope state failed", ex);
            return ScopeState.Disconnected;
        }
    }

    public ShutterState? GetShutterState() {
        var info = _dome.GetInfo();
        return info is { Connected: true } ? info.ShutterStatus : null;
    }

    public bool? GetIsSafe() {
        var info = _safety.GetInfo();
        return info is { Connected: true } ? info.IsSafe : null;
    }

    public double LocalSiderealTimeHours() => AstroUtil.GetLocalSiderealTimeNow(LiveTelescope()!.SiteLongitude);

    public PierSide DestinationSideOfPier(Coordinates target) => _telescope.DestinationSideOfPier(target);

    public Task<bool> UnparkAsync(CancellationToken token) => _telescope.UnparkTelescope(null, token);

    public Task<bool> ParkAsync(CancellationToken token) => _telescope.ParkTelescope(null, token);

    public Task<bool> FindHomeAsync(CancellationToken token) => _telescope.FindHome(null, token);

    public Task<bool> SlewToCoordinatesAsync(Coordinates target, CancellationToken token)
        => _telescope.SlewToCoordinatesAsync(target, token);

    public Task<bool> SlewToAltAzAsync(double altitudeDeg, double azimuthDeg, CancellationToken token) {
        var scope = LiveTelescope()!;
        var coords = new TopocentricCoordinates(
            Angle.ByDegree(azimuthDeg),
            Angle.ByDegree(altitudeDeg),
            Angle.ByDegree(scope.SiteLatitude),
            Angle.ByDegree(scope.SiteLongitude));
        return _telescope.SlewToTopocentricCoordinates(coords, token);
    }

    /// <summary>
    /// NINA's SetTrackingEnabled returns the tracking state it reads back, not success, and that read can come from a
    /// cache polled before the command (GSServer: tracking off returned "off" once and "on" once, both times the mount
    /// had stopped). So report only whether the command could be sent.
    /// </summary>
    public bool SetTracking(bool enabled) {
        var scope = LiveTelescope();
        if (scope == null || !scope.Connected || !scope.CanSetTrackingEnabled) {
            return false;
        }
        _telescope.SetTrackingEnabled(enabled);
        return true;
    }

    public Task<bool> StopGuidingAsync(CancellationToken token) => _guider.StopGuiding(token);

    public Task<bool> StartGuidingAsync(CancellationToken token) => _guider.StartGuiding(false, null, token);
}
