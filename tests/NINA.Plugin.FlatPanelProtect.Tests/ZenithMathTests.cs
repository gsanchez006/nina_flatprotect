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
}
