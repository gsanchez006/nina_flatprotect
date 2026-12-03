using NINA.Astrometry;
using NINA.Core.Enum;
using NINA.Plugin.FlatPanelProtect.Guard;
using Xunit;

namespace NINA.Plugin.FlatPanelProtect.Tests;

public class ZenithMathTests {
    [Theory]
    [InlineData(89.0, 1.0, true)]
    [InlineData(88.99, 1.0, false)]
    [InlineData(90.0, 0.1, true)]
    [InlineData(85.0, 10.0, true)]
    public void IsAltitudeAtZenith_uses_90_minus_tolerance(double alt, double tol, bool expected)
        => Assert.Equal(expected, ZenithMath.IsAltitudeAtZenith(alt, tol));

    [Theory]
    [InlineData(0.01, 0.1)]
    [InlineData(25, 10)]
    [InlineData(1.0, 1.0)]
    public void ClampTolerance_limits_to_range(double input, double expected)
        => Assert.Equal(expected, ZenithMath.ClampTolerance(input));

    [Theory]
    [InlineData(RequiredPierSide.Either, PierSide.pierUnknown, true)]
    [InlineData(RequiredPierSide.East, PierSide.pierEast, true)]
    [InlineData(RequiredPierSide.East, PierSide.pierWest, false)]
    [InlineData(RequiredPierSide.West, PierSide.pierUnknown, false)]
    public void PierSideMatches_maps_required_to_ascom(RequiredPierSide r, PierSide a, bool expected)
        => Assert.Equal(expected, ZenithMath.PierSideMatches(r, a));

    [Fact]
    public void Either_gives_single_target_on_meridian() {
        var c = Assert.Single(ZenithMath.ZenithCandidates(5.5, 40.0, RequiredPierSide.Either, 1.0));
        Assert.Equal(5.5, c.RA, 6);
        Assert.Equal(40.0, c.Dec, 6);
        Assert.Equal(Epoch.JNOW, c.Epoch);
    }

    [Fact]
    public void East_or_West_gives_two_targets_offset_by_half_tolerance() {
        var cs = ZenithMath.ZenithCandidates(5.5, 40.0, RequiredPierSide.East, 1.0);
        Assert.Equal(2, cs.Count);
        Assert.Equal(5.5 + 0.5 / 15, cs[0].RA, 6);
        Assert.Equal(5.5 - 0.5 / 15, cs[1].RA, 6);
    }

    [Fact]
    public void Southern_site_and_LST_wrap_are_normalized() {
        var cs = ZenithMath.ZenithCandidates(0.01, -33.9, RequiredPierSide.West, 1.0);
        Assert.All(cs, c => Assert.InRange(c.RA, 0, 24));
        Assert.All(cs, c => Assert.Equal(-33.9, c.Dec, 6));
        Assert.Equal(ZenithMath.NormalizeHours(0.01 - 0.5 / 15), cs[1].RA, 6);
    }

    [Theory]
    [InlineData(23.9, 10, 0.1, 10, 3.0)]   // across 0h: 0.2 h = 3° at the equator
    [InlineData(5, 60, 5, 61, 1.0)]
    [InlineData(5, 89.99, 17, 89.99, 0.0)] // at the pole RA hardly matters
    public void Equatorial_separation_wraps_and_scales_with_dec(double ra1, double dec1, double ra2, double dec2, double expected)
        => Assert.Equal(expected, ZenithMath.EquatorialSeparationDeg(ra1, dec1, ra2, dec2), 1);

    [Theory]
    [InlineData(0, 359, 0, 1, 2.0)]        // across north
    [InlineData(60, 10, 60, 20, 5.0)]      // 10° of azimuth at altitude 60 is 5°
    [InlineData(55, 123, 89.8, 123, 34.8)]
    public void AltAz_separation_wraps_and_scales_with_altitude(double alt1, double az1, double alt2, double az2, double expected)
        => Assert.Equal(expected, ZenithMath.AltAzSeparationDeg(alt1, az1, alt2, az2), 1);
}
