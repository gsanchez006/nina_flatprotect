using System;
using System.Collections.Generic;
using NINA.Astrometry;
using NINA.Core.Enum;

namespace NINA.Plugin.FlatPanelProtect.Guard;

public static class ZenithMath {
    public const double MinTolerance = 0.1;
    public const double MaxTolerance = 10.0;
    public const double DefaultTolerance = 1.0;

    /// <summary>How far from its old position the telescope may end after the return trip and still count as back.</summary>
    public const double ArrivalToleranceDeg = 1.0;

    public static double ClampTolerance(double deg) => Math.Clamp(deg, MinTolerance, MaxTolerance);

    public static bool IsAltitudeAtZenith(double altitudeDeg, double toleranceDeg)
        => altitudeDeg >= 90.0 - toleranceDeg;

    public static bool PierSideMatches(RequiredPierSide required, PierSide actual) => required switch {
        RequiredPierSide.Either => true,
        RequiredPierSide.East => actual == PierSide.pierEast,
        RequiredPierSide.West => actual == PierSide.pierWest,
        _ => false,
    };

    public static double NormalizeHours(double h) {
        var wrapped = h % 24.0;
        if (wrapped < 0) wrapped += 24.0;
        return wrapped >= 24.0 ? 0.0 : wrapped;
    }

    /// <summary>Approximate angular distance (the larger of the two axis offsets, the RA one scaled by cos Dec).</summary>
    public static double EquatorialSeparationDeg(double raHours1, double decDeg1, double raHours2, double decDeg2) {
        var dRaHours = NormalizeHours(raHours1 - raHours2 + 12.0) - 12.0;
        var dRaDeg = Math.Abs(dRaHours) * 15.0 * Math.Cos(decDeg1 * Math.PI / 180.0);
        return Math.Max(Math.Abs(decDeg1 - decDeg2), dRaDeg);
    }

    /// <summary>Approximate angular distance (the larger of the two axis offsets, the azimuth one scaled by cos alt).</summary>
    public static double AltAzSeparationDeg(double altDeg1, double azDeg1, double altDeg2, double azDeg2) {
        var dAz = (azDeg1 - azDeg2) % 360.0;
        if (dAz < -180.0) dAz += 360.0;
        if (dAz > 180.0) dAz -= 360.0;
        var dAzDeg = Math.Abs(dAz) * Math.Cos(altDeg1 * Math.PI / 180.0);
        return Math.Max(Math.Abs(altDeg1 - altDeg2), dAzDeg);
    }

    public static IReadOnlyList<Coordinates> ZenithCandidates(double lstHours, double latitudeDeg, RequiredPierSide required, double toleranceDeg) {
        if (required == RequiredPierSide.Either) {
            return new[] { Target(lstHours, latitudeDeg) };
        }

        // Aim half the tolerance either side of the meridian so the mount ends on the requested pier side.
        var halfHours = toleranceDeg / 2 / 15;
        return new[] {
            Target(lstHours + halfHours, latitudeDeg),
            Target(lstHours - halfHours, latitudeDeg),
        };
    }

    private static Coordinates Target(double raHours, double decDeg)
        => new(Angle.ByHours(NormalizeHours(raHours)), Angle.ByDegree(decDeg), Epoch.JNOW);
}
