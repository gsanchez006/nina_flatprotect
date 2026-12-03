using System;
using NINA.Astrometry;
using NINA.Core.Enum;

namespace NINA.Plugin.FlatPanelProtect.Guard;

public enum RequiredPierSide { Either, East, West }

public enum CoverMove { Open, Close }

public sealed record ScopeState(
    bool Connected,
    bool Slewing,
    bool AtPark,
    bool Tracking,
    double AltitudeDeg,
    double AzimuthDeg,
    PierSide SideOfPier,
    Coordinates? Position,
    double SiteLatitudeDeg,
    double SiteLongitudeDeg,
    bool AtHome = false,
    bool AltAzMount = false) {

    public static ScopeState Disconnected { get; } = new(
        Connected: false,
        Slewing: false,
        AtPark: false,
        Tracking: false,
        AltitudeDeg: 0,
        AzimuthDeg: 0,
        SideOfPier: PierSide.pierUnknown,
        Position: null,
        SiteLatitudeDeg: 0,
        SiteLongitudeDeg: 0);
}

public sealed class GuardRefusedException : Exception {
    public GuardRefusedException(string message) : base(message) { }
}
