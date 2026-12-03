using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using NINA.Astrometry;
using NINA.Core.Enum;
using NINA.Equipment.Interfaces;
using NINA.Plugin.FlatPanelProtect.Devices;
using NINA.Plugin.FlatPanelProtect.Guard;
using NINA.Plugin.FlatPanelProtect.Tests.Fakes;
using NSubstitute;
using Xunit;

namespace NINA.Plugin.FlatPanelProtect.Tests;

public class GuardedTelescopeTests {
    private readonly RecordingNotifier _notifier = new();
    private readonly ITelescope _inner = Substitute.For<ITelescope>();
    private bool _panelMoving;

    private GuardedTelescope Create() => new(_inner, () => _panelMoving, _notifier);

    private static readonly Coordinates Coords = new(Angle.ByDegree(10), Angle.ByDegree(20), Epoch.J2000);

    public static IEnumerable<object[]> BlockedCalls() {
        yield return Case("SlewToCoordinates", t => t.SlewToCoordinates(Coords, CancellationToken.None));
        yield return Case("SlewToAltAz", t => t.SlewToAltAz(new TopocentricCoordinates(Angle.ByDegree(1), Angle.ByDegree(2), Angle.ByDegree(3), Angle.ByDegree(4)), CancellationToken.None));
        yield return Case("Park", t => t.Park(CancellationToken.None));
        yield return Case("Unpark", t => t.Unpark(CancellationToken.None));
        yield return Case("FindHome", t => t.FindHome(CancellationToken.None));
        yield return Case("MeridianFlip", t => t.MeridianFlip(Coords, CancellationToken.None));
        yield return Case("MoveAxis", t => { t.MoveAxis(TelescopeAxes.Primary, 1.0); return Task.CompletedTask; });
    }

    private static object[] Case(string member, Func<ITelescope, Task> call) => new object[] { member, call };

    [Theory]
    [MemberData(nameof(BlockedCalls))]
    public async Task Motion_is_blocked_while_panel_moves(string member, Func<ITelescope, Task> call) {
        _panelMoving = true;
        var sut = Create();

        await Assert.ThrowsAsync<GuardRefusedException>(() => call(sut));

        Assert.Equal($"Telescope {member} blocked: flat panel is moving", Assert.Single(_notifier.Errors));
        _inner.DidNotReceiveWithAnyArgs().SlewToCoordinates(default!, default);
        _inner.DidNotReceiveWithAnyArgs().SlewToAltAz(default!, default);
        _inner.DidNotReceiveWithAnyArgs().Park(default);
        _inner.DidNotReceiveWithAnyArgs().Unpark(default);
        _inner.DidNotReceiveWithAnyArgs().FindHome(default);
        _inner.DidNotReceiveWithAnyArgs().MeridianFlip(default!, default);
        _inner.DidNotReceiveWithAnyArgs().MoveAxis(default, default);
    }

    [Theory]
    [MemberData(nameof(BlockedCalls))]
    public async Task Motion_forwards_when_panel_idle(string member, Func<ITelescope, Task> call) {
        _inner.SlewToCoordinates(default!, default).ReturnsForAnyArgs(true);
        _inner.SlewToAltAz(default!, default).ReturnsForAnyArgs(true);
        _inner.MeridianFlip(default!, default).ReturnsForAnyArgs(true);
        _inner.Park(default).ReturnsForAnyArgs(Task.CompletedTask);
        _inner.Unpark(default).ReturnsForAnyArgs(Task.CompletedTask);
        _inner.FindHome(default).ReturnsForAnyArgs(Task.CompletedTask);
        var sut = Create();

        await call(sut);

        Assert.Empty(_notifier.Errors);
        Assert.Single(_inner.ReceivedCalls(), c => c.GetMethodInfo().Name == member);
    }

    [Fact]
    public void Panel_state_is_checked_per_call() {
        var sut = Create();
        _panelMoving = true;
        Assert.Throws<GuardRefusedException>(() => sut.MoveAxis(TelescopeAxes.Secondary, -2));
        _panelMoving = false;

        sut.MoveAxis(TelescopeAxes.Secondary, -2);

        _inner.Received(1).MoveAxis(TelescopeAxes.Secondary, -2);
    }

    [Fact]
    public void Stop_pulse_guide_and_zero_rate_move_axis_always_forward() {
        _panelMoving = true;
        _inner.Sync(Coords).Returns(true);
        var sut = Create();

        sut.MoveAxis(TelescopeAxes.Primary, 0);
        sut.StopSlew();
        sut.PulseGuide(GuideDirections.guideNorth, 100);
        Assert.True(sut.Sync(Coords));
        sut.Setpark();
        sut.SetCustomTrackingRate(1, 2);
        sut.TrackingEnabled = true;
        sut.TrackingMode = TrackingMode.Lunar;

        _inner.Received(1).MoveAxis(TelescopeAxes.Primary, 0);
        _inner.Received(1).StopSlew();
        _inner.Received(1).PulseGuide(GuideDirections.guideNorth, 100);
        _inner.Received(1).Setpark();
        _inner.Received(1).SetCustomTrackingRate(1, 2);
        _inner.Received().TrackingEnabled = true;
        _inner.Received().TrackingMode = TrackingMode.Lunar;
        Assert.Empty(_notifier.Errors);
    }

    [Fact]
    public void Reads_forward_live_values() {
        var sut = Create();

        _inner.Altitude.Returns(10.0);
        Assert.Equal(10.0, sut.Altitude);
        _inner.Altitude.Returns(20.0);
        Assert.Equal(20.0, sut.Altitude);
        _inner.AtPark.Returns(true);
        Assert.True(sut.AtPark);
        _inner.SideOfPier.Returns(PierSide.pierWest);
        Assert.Equal(PierSide.pierWest, sut.SideOfPier);
        _inner.Connected.Returns(true);
        Assert.True(sut.Connected);
    }

    [Fact]
    public void Setters_forward() {
        var sut = Create();

        sut.PrimaryMovingRate = 1;
        sut.SecondaryMovingRate = 2;
        sut.SiteLatitude = 3;
        sut.SiteLongitude = 4;
        sut.SiteElevation = 5;

        _inner.Received().PrimaryMovingRate = 1;
        _inner.Received().SecondaryMovingRate = 2;
        _inner.Received().SiteLatitude = 3;
        _inner.Received().SiteLongitude = 4;
        _inner.Received().SiteElevation = 5;
    }

    [Fact]
    public void PropertyChanged_is_relayed_with_wrapper_as_sender() {
        var sut = Create();
        object? sender = null;
        string? name = null;
        sut.PropertyChanged += (s, e) => { sender = s; name = e.PropertyName; };

        _inner.PropertyChanged += Raise.Event<PropertyChangedEventHandler>(_inner, new PropertyChangedEventArgs("Altitude"));

        Assert.Same(sut, sender);
        Assert.Equal("Altitude", name);
    }
}
