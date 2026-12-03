using System;
using System.Collections.Generic;
using NINA.Astrometry;
using NINA.Core.Enum;

namespace NINA.Plugin.FlatPanelProtect.Guard;

public static class ZenithMath {
    public const double MinTolerance = 0.1;
    public const double MaxTolerance = 10.0;
    public const double DefaultTolerance = 1.0;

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
