using System.Threading;
using System.Threading.Tasks;
using NINA.Astrometry;
using NINA.Core.Enum;
using NINA.Equipment.Interfaces;

namespace NINA.Plugin.FlatPanelProtect.Guard;

public interface IObservatory {
    /// <summary>Live read; <see cref="ScopeState.Disconnected"/> when no telescope.</summary>
    ScopeState GetScopeState();
    /// <summary>Null when no dome is connected.</summary>
    ShutterState? GetShutterState();
    /// <summary>Null when no safety monitor is connected.</summary>
    bool? GetIsSafe();
    bool IsGuiding { get; }
    double LocalSiderealTimeHours();
    PierSide DestinationSideOfPier(Coordinates target);
    Task<bool> UnparkAsync(CancellationToken token);
    Task<bool> ParkAsync(CancellationToken token);
    Task<bool> SlewToCoordinatesAsync(Coordinates target, CancellationToken token);
    Task<bool> SlewToAltAzAsync(double altitudeDeg, double azimuthDeg, CancellationToken token);
    bool SetTracking(bool enabled);
    Task<bool> StopGuidingAsync(CancellationToken token);
    Task<bool> StartGuidingAsync(CancellationToken token);
}
