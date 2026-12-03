using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NINA.Astrometry;
using NINA.Core.Enum;
using NINA.Equipment.Interfaces;
using NINA.Plugin.FlatPanelProtect.Guard;

namespace NINA.Plugin.FlatPanelProtect.Tests.Fakes;

public sealed class FakeObservatory : IObservatory {
    public List<string> Calls { get; } = new();

    public ScopeState State { get; set; } = ScopeState.Disconnected;
    public ShutterState? Shutter { get; set; }
    public bool? IsSafe { get; set; }
    public bool Guiding { get; set; }
    public double LstHours { get; set; }
    public PierSide DestinationPierSide { get; set; } = PierSide.pierUnknown;

    /// <summary>When set, overrides <see cref="DestinationPierSide"/> per target.</summary>
    public Func<Coordinates, PierSide>? DestinationPierSideFor { get; set; }

    public Func<CancellationToken, Task<bool>> UnparkResult { get; set; } = _ => Task.FromResult(true);
    /// <summary>Default: succeeds and the scope then reports parked.</summary>
    public Func<CancellationToken, Task<bool>> ParkResult { get; set; }
    /// <summary>Default: succeeds and the scope then reports at home.</summary>
    public Func<CancellationToken, Task<bool>> FindHomeResult { get; set; }
    public Func<Coordinates, CancellationToken, Task<bool>> SlewToCoordinatesResult { get; set; } = (_, _) => Task.FromResult(true);
    /// <summary>Default: succeeds and the scope then reports that altitude and azimuth.</summary>
    public Func<double, double, CancellationToken, Task<bool>> SlewToAltAzResult { get; set; }
    public Func<bool, bool> SetTrackingResult { get; set; } = _ => true;
    public Func<CancellationToken, Task<bool>> StopGuidingResult { get; set; } = _ => Task.FromResult(true);
    public Func<CancellationToken, Task<bool>> StartGuidingResult { get; set; } = _ => Task.FromResult(true);

    public FakeObservatory() {
        ParkResult = _ => { State = State with { AtPark = true, Tracking = false }; return Task.FromResult(true); };
        FindHomeResult = _ => { State = State with { AtHome = true, Tracking = false }; return Task.FromResult(true); };
        SlewToAltAzResult = (alt, az, _) => { State = State with { AltitudeDeg = alt, AzimuthDeg = az }; return Task.FromResult(true); };
    }

    /// <summary>Runs at every <see cref="GetScopeState"/> read, before the state is returned.</summary>
    public Action? OnGetScopeState { get; set; }

    public ScopeState GetScopeState() {
        OnGetScopeState?.Invoke();
        return State;
    }
    public ShutterState? GetShutterState() => Shutter;
    public bool? GetIsSafe() => IsSafe;
    public bool IsGuiding => Guiding;
    public double LocalSiderealTimeHours() => LstHours;
    public PierSide DestinationSideOfPier(Coordinates target) => DestinationPierSideFor?.Invoke(target) ?? DestinationPierSide;

    public Task<bool> UnparkAsync(CancellationToken token) {
        Calls.Add("unpark");
        return UnparkResult(token);
    }

    public Task<bool> ParkAsync(CancellationToken token) {
        Calls.Add("park");
        return ParkResult(token);
    }

    public Task<bool> FindHomeAsync(CancellationToken token) {
        Calls.Add("findhome");
        return FindHomeResult(token);
    }

    public Task<bool> SlewToCoordinatesAsync(Coordinates target, CancellationToken token) {
        Calls.Add("slew:eq");
        return SlewToCoordinatesResult(target, token);
    }

    public Task<bool> SlewToAltAzAsync(double altitudeDeg, double azimuthDeg, CancellationToken token) {
        Calls.Add("slew:altaz");
        return SlewToAltAzResult(altitudeDeg, azimuthDeg, token);
    }

    public bool SetTracking(bool enabled) {
        Calls.Add(enabled ? "tracking:true" : "tracking:false");
        return SetTrackingResult(enabled);
    }

    public Task<bool> StopGuidingAsync(CancellationToken token) {
        Calls.Add("guide:stop");
        return StopGuidingResult(token);
    }

    public Task<bool> StartGuidingAsync(CancellationToken token) {
        Calls.Add("guide:start");
        return StartGuidingResult(token);
    }
}
