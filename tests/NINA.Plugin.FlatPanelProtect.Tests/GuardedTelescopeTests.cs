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

    /// <summary>Fast, deterministic timings: 1 ms poll, cap as given.</summary>
    private GuardedTelescope CreateFast(Func<bool> swing, TimeSpan? maxWait = null)
        => new(_inner, swing, _notifier, TimeSpan.FromMilliseconds(1), maxWait ?? TimeSpan.FromSeconds(30));

    private static readonly Coordinates Coords = new(Angle.ByDegree(10), Angle.ByDegree(20), Epoch.J2000);

    public static IEnumerable<object[]> AsyncMotionCalls() {
        yield return Case("SlewToCoordinates", (t, ct) => t.SlewToCoordinates(Coords, ct));
        yield return Case("SlewToAltAz", (t, ct) => t.SlewToAltAz(new TopocentricCoordinates(Angle.ByDegree(1), Angle.ByDegree(2), Angle.ByDegree(3), Angle.ByDegree(4)), ct));
        yield return Case("Park", (t, ct) => t.Park(ct));
        yield return Case("Unpark", (t, ct) => t.Unpark(ct));
        yield return Case("FindHome", (t, ct) => t.FindHome(ct));
        yield return Case("MeridianFlip", (t, ct) => t.MeridianFlip(Coords, ct));
    }

    private static object[] Case(string member, Func<ITelescope, CancellationToken, Task> call) => new object[] { member, call };

    /// <summary>Makes every async motion member of the inner telescope run <paramref name="inner"/>.</summary>
    private void InnerMotionReturns(Func<Task> inner) {
        _inner.SlewToCoordinates(default!, default).ReturnsForAnyArgs(async _ => { await inner(); return true; });
        _inner.SlewToAltAz(default!, default).ReturnsForAnyArgs(async _ => { await inner(); return true; });
        _inner.MeridianFlip(default!, default).ReturnsForAnyArgs(async _ => { await inner(); return true; });
        _inner.Park(default).ReturnsForAnyArgs(_ => inner());
        _inner.Unpark(default).ReturnsForAnyArgs(_ => inner());
        _inner.FindHome(default).ReturnsForAnyArgs(_ => inner());
    }

    private void AssertNoInnerMotion() {
        Assert.DoesNotContain(_inner.ReceivedCalls(), c => c.GetMethodInfo().Name is
            "SlewToCoordinates" or "SlewToAltAz" or "Park" or "Unpark" or "FindHome" or "MeridianFlip" or "MoveAxis");
    }

    [Fact]
    public void Defaults_are_250ms_poll_and_120s_cap() {
        var sut = Create();

        Assert.Equal(TimeSpan.FromMilliseconds(250), sut.PollInterval);
        Assert.Equal(TimeSpan.FromSeconds(120), sut.MaxWait);
    }

    [Theory]
    [MemberData(nameof(AsyncMotionCalls))]
    public async Task Async_motion_waits_for_swing_to_end_then_forwards(string member, Func<ITelescope, CancellationToken, Task> call) {
        var checks = 0;
        int? checksWhenForwarded = null;
        InnerMotionReturns(() => { checksWhenForwarded = checks; return Task.CompletedTask; });
        var sut = CreateFast(() => ++checks <= 3);

        await call(sut, CancellationToken.None);

        Assert.Equal(4, checksWhenForwarded);
        Assert.Single(_inner.ReceivedCalls(), c => c.GetMethodInfo().Name == member);
        Assert.Empty(_notifier.Errors);
        Assert.False(sut.MotionInFlight);
    }

    [Theory]
    [MemberData(nameof(AsyncMotionCalls))]
    public async Task Async_motion_times_out_and_is_refused_while_swing_persists(string member, Func<ITelescope, CancellationToken, Task> call) {
        var sut = CreateFast(() => true, maxWait: TimeSpan.FromMilliseconds(20));

        var ex = await Assert.ThrowsAsync<GuardRefusedException>(() => call(sut, CancellationToken.None));

        Assert.Equal($"Telescope {member} blocked: flat panel still moving after 0.02 s", ex.Message);
        Assert.Equal(ex.Message, Assert.Single(_notifier.Errors));
        AssertNoInnerMotion();
        Assert.False(sut.MotionInFlight);
    }

    [Theory]
    [MemberData(nameof(AsyncMotionCalls))]
    public async Task Cancelling_during_the_wait_throws_and_never_forwards(string member, Func<ITelescope, CancellationToken, Task> call) {
        using var cts = new CancellationTokenSource();
        var checks = 0;
        var sut = CreateFast(() => {
            if (++checks == 3) cts.Cancel();
            return true;
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call(sut, cts.Token));

        Assert.True(checks >= 3, member);
        Assert.Empty(_notifier.Errors);
        AssertNoInnerMotion();
        Assert.False(sut.MotionInFlight);
    }

    [Theory]
    [MemberData(nameof(AsyncMotionCalls))]
    public async Task Async_motion_forwards_when_panel_idle(string member, Func<ITelescope, CancellationToken, Task> call) {
        InnerMotionReturns(() => Task.CompletedTask);
        var sut = Create();

        await call(sut, CancellationToken.None);

        Assert.Empty(_notifier.Errors);
        Assert.Single(_inner.ReceivedCalls(), c => c.GetMethodInfo().Name == member);
    }

    [Theory]
    [MemberData(nameof(AsyncMotionCalls))]
    public async Task MotionInFlight_is_true_until_the_inner_motion_completes(string member, Func<ITelescope, CancellationToken, Task> call) {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        InnerMotionReturns(() => release.Task);
        var sut = Create();
        Assert.False(sut.MotionInFlight);

        var running = call(sut, CancellationToken.None);

        Assert.True(sut.MotionInFlight, member);
        Assert.False(running.IsCompleted);
        release.SetResult();
        await running;
        Assert.False(sut.MotionInFlight);
    }

    [Theory]
    [MemberData(nameof(AsyncMotionCalls))]
    public async Task MotionInFlight_is_cleared_when_the_inner_motion_fails(string member, Func<ITelescope, CancellationToken, Task> call) {
        InnerMotionReturns(() => throw new InvalidOperationException("driver error"));
        var sut = Create();

        await Assert.ThrowsAsync<InvalidOperationException>(() => call(sut, CancellationToken.None));

        Assert.False(sut.MotionInFlight, member);
    }

    [Fact]
    public async Task Motion_counter_is_raised_before_the_swing_check() {
        // Handshake with the zenith gate: the gate raises its flag, then reads MotionInFlight;
        // the telescope raises MotionInFlight, then reads the swing flag. One always sees the other.
        GuardedTelescope? sut = null;
        bool? inFlightDuringCheck = null;
        InnerMotionReturns(() => Task.CompletedTask);
        sut = CreateFast(() => { inFlightDuringCheck ??= sut!.MotionInFlight; return false; });

        await sut.Park(CancellationToken.None);

        Assert.True(inFlightDuringCheck);
        Assert.False(sut.MotionInFlight);
    }

    [Fact]
    public void MoveAxis_is_ignored_with_an_error_while_panel_moves_and_never_throws() {
        _panelMoving = true;
        var sut = Create();

        var ex = Record.Exception(() => sut.MoveAxis(TelescopeAxes.Primary, 1.0));

        Assert.Null(ex);
        Assert.Equal("Telescope MoveAxis blocked: flat panel is moving", Assert.Single(_notifier.Errors));
        AssertNoInnerMotion();
    }

    [Fact]
    public void MoveAxis_forwards_when_panel_idle() {
        var sut = Create();

        sut.MoveAxis(TelescopeAxes.Primary, 1.0);

        _inner.Received(1).MoveAxis(TelescopeAxes.Primary, 1.0);
        Assert.Empty(_notifier.Errors);
    }

    [Fact]
    public void Panel_state_is_checked_per_call() {
        var sut = Create();
        _panelMoving = true;
        sut.MoveAxis(TelescopeAxes.Secondary, -2);
        _inner.DidNotReceive().MoveAxis(TelescopeAxes.Secondary, -2);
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
