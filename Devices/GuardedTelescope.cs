using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using NINA.Astrometry;
using NINA.Core.Enum;
using NINA.Equipment.Interfaces;
using NINA.Plugin.FlatPanelProtect.Guard;

namespace NINA.Plugin.FlatPanelProtect.Devices;

/// <summary>
/// Wraps NINA's telescope so nothing can slew, park or flip the mount while the flat panel
/// is mid-swing. Everything else forwards to <see cref="Inner"/>.
/// </summary>
/// <remarks>
/// Async motion requested during a swing waits for the swing to end (capped), then runs.
/// Jogging (<see cref="MoveAxis"/>) is ignored during a swing instead of throwing, because
/// NINA calls it on the UI thread where an exception opens the shut-down prompt.
/// </remarks>
public sealed class GuardedTelescope : ITelescope {
    private readonly Func<bool> _swingInProgress;
    private readonly IGuardNotifier _notifier;
    private int _motionInFlight;

    public GuardedTelescope(ITelescope inner, Func<bool> swingInProgress, IGuardNotifier notifier)
        : this(inner, swingInProgress, notifier, TimeSpan.FromMilliseconds(250), TimeSpan.FromSeconds(120)) { }

    internal GuardedTelescope(ITelescope inner, Func<bool> swingInProgress, IGuardNotifier notifier, TimeSpan pollInterval, TimeSpan maxWait) {
        Inner = inner;
        _swingInProgress = swingInProgress;
        _notifier = notifier;
        PollInterval = pollInterval;
        MaxWait = maxWait;
        Inner.PropertyChanged += OnInnerPropertyChanged;
    }

    /// <summary>How often a waiting motion request re-checks the swing.</summary>
    internal TimeSpan PollInterval { get; }

    /// <summary>How long a motion request waits for a swing before it is refused.</summary>
    internal TimeSpan MaxWait { get; }

    /// <summary>
    /// True from just before an async motion member checks the swing until the inner motion task completes.
    /// The zenith gate reads this after raising its own flag, so a slew and a swing can never both start.
    /// </summary>
    internal bool MotionInFlight => Volatile.Read(ref _motionInFlight) > 0;

    public ITelescope Inner { get; }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnInnerPropertyChanged(object? sender, PropertyChangedEventArgs e)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(e.PropertyName));

    /// <summary>
    /// Waits until no swing is in progress, leaving the in-flight counter raised on return.
    /// The counter is raised before each swing check (Interlocked is a full fence), so the gate,
    /// which raises its flag before reading the counter, and this method can never both proceed.
    /// </summary>
    private async Task EnterMotionAsync(string member, CancellationToken token) {
        var waited = Stopwatch.StartNew();
        while (true) {
            Interlocked.Increment(ref _motionInFlight);
            bool swing;
            try {
                swing = _swingInProgress();
            } catch {
                Interlocked.Decrement(ref _motionInFlight);
                throw;
            }
            if (!swing) {
                return;
            }
            Interlocked.Decrement(ref _motionInFlight);

            if (waited.Elapsed >= MaxWait) {
                var message = $"Telescope {member} blocked: flat panel still moving after {MaxWait.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture)} s";
                _notifier.Error(message);
                throw new GuardRefusedException(message);
            }
            await Task.Delay(PollInterval, token).ConfigureAwait(false);
        }
    }

    private async Task<T> RunMotionAsync<T>(string member, CancellationToken token, Func<Task<T>> forward) {
        await EnterMotionAsync(member, token).ConfigureAwait(false);
        try {
            return await forward().ConfigureAwait(false);
        } finally {
            Interlocked.Decrement(ref _motionInFlight);
        }
    }

    private Task RunMotionAsync(string member, CancellationToken token, Func<Task> forward)
        => RunMotionAsync(member, token, async () => { await forward().ConfigureAwait(false); return true; });

    // Motion: waits while the panel swings
    public Task<bool> MeridianFlip(Coordinates targetCoordinates, CancellationToken token)
        => RunMotionAsync(nameof(MeridianFlip), token, () => Inner.MeridianFlip(targetCoordinates, token));

    public Task<bool> SlewToCoordinates(Coordinates coordinates, CancellationToken token)
        => RunMotionAsync(nameof(SlewToCoordinates), token, () => Inner.SlewToCoordinates(coordinates, token));

    public Task<bool> SlewToAltAz(TopocentricCoordinates coordinates, CancellationToken token)
        => RunMotionAsync(nameof(SlewToAltAz), token, () => Inner.SlewToAltAz(coordinates, token));

    public Task Park(CancellationToken token)
        => RunMotionAsync(nameof(Park), token, () => Inner.Park(token));

    public Task Unpark(CancellationToken token)
        => RunMotionAsync(nameof(Unpark), token, () => Inner.Unpark(token));

    public Task FindHome(CancellationToken token)
        => RunMotionAsync(nameof(FindHome), token, () => Inner.FindHome(token));

    // Jogging: ignored while the panel swings. Never throws (UI thread, see remarks).
    public void MoveAxis(TelescopeAxes axis, double rate) {
        if (rate != 0 && _swingInProgress()) {
            _notifier.Error($"Telescope {nameof(MoveAxis)} blocked: flat panel is moving");
            return;
        }
        Inner.MoveAxis(axis, rate);
    }

    // Always allowed
    public void StopSlew() => Inner.StopSlew();
    public void PulseGuide(GuideDirections direction, int duration) => Inner.PulseGuide(direction, duration);
    public bool Sync(Coordinates coordinates) => Inner.Sync(coordinates);
    public void Setpark() => Inner.Setpark();
    public void SetCustomTrackingRate(double rightAscensionRate, double declinationRate)
        => Inner.SetCustomTrackingRate(rightAscensionRate, declinationRate);
    public IList<(double, double)> GetAxisRates(TelescopeAxes axis) => Inner.GetAxisRates(axis);
    public PierSide DestinationSideOfPier(Coordinates coordinates) => Inner.DestinationSideOfPier(coordinates);

    // ITelescope reads
    public Coordinates Coordinates => Inner.Coordinates;
    public double RightAscension => Inner.RightAscension;
    public string RightAscensionString => Inner.RightAscensionString;
    public double Declination => Inner.Declination;
    public string DeclinationString => Inner.DeclinationString;
    public double SiderealTime => Inner.SiderealTime;
    public string SiderealTimeString => Inner.SiderealTimeString;
    public double Altitude => Inner.Altitude;
    public string AltitudeString => Inner.AltitudeString;
    public double Azimuth => Inner.Azimuth;
    public string AzimuthString => Inner.AzimuthString;
    public double HoursToMeridian => Inner.HoursToMeridian;
    public string HoursToMeridianString => Inner.HoursToMeridianString;
    public double TimeToMeridianFlip => Inner.TimeToMeridianFlip;
    public string TimeToMeridianFlipString => Inner.TimeToMeridianFlipString;
    public PierSide SideOfPier => Inner.SideOfPier;
    public bool CanSetTrackingEnabled => Inner.CanSetTrackingEnabled;
    public IList<TrackingMode> TrackingModes => Inner.TrackingModes;
    public TrackingRate TrackingRate => Inner.TrackingRate;
    public bool AtHome => Inner.AtHome;
    public bool CanFindHome => Inner.CanFindHome;
    public bool AtPark => Inner.AtPark;
    public bool CanPark => Inner.CanPark;
    public bool CanUnpark => Inner.CanUnpark;
    public bool CanSetPark => Inner.CanSetPark;
    public Epoch EquatorialSystem => Inner.EquatorialSystem;
    public bool HasUnknownEpoch => Inner.HasUnknownEpoch;
    public Coordinates TargetCoordinates => Inner.TargetCoordinates;
    public PierSide? TargetSideOfPier => Inner.TargetSideOfPier;
    public bool Slewing => Inner.Slewing;
    public double GuideRateRightAscensionArcsecPerSec => Inner.GuideRateRightAscensionArcsecPerSec;
    public double GuideRateDeclinationArcsecPerSec => Inner.GuideRateDeclinationArcsecPerSec;
    public bool CanMovePrimaryAxis => Inner.CanMovePrimaryAxis;
    public bool CanMoveSecondaryAxis => Inner.CanMoveSecondaryAxis;
    public bool CanSetDeclinationRate => Inner.CanSetDeclinationRate;
    public bool CanSetRightAscensionRate => Inner.CanSetRightAscensionRate;
    public AlignmentMode AlignmentMode => Inner.AlignmentMode;
    public bool CanPulseGuide => Inner.CanPulseGuide;
    public bool IsPulseGuiding => Inner.IsPulseGuiding;
    public bool CanSetPierSide => Inner.CanSetPierSide;
    public bool CanSlew => Inner.CanSlew;
    public bool CanSlewAltAz => Inner.CanSlewAltAz;
    public DateTime UTCDate => Inner.UTCDate;

    // ITelescope read/write
    public double PrimaryMovingRate {
        get => Inner.PrimaryMovingRate;
        set => Inner.PrimaryMovingRate = value;
    }

    public double SecondaryMovingRate {
        get => Inner.SecondaryMovingRate;
        set => Inner.SecondaryMovingRate = value;
    }

    public bool TrackingEnabled {
        get => Inner.TrackingEnabled;
        set => Inner.TrackingEnabled = value;
    }

    public TrackingMode TrackingMode {
        get => Inner.TrackingMode;
        set => Inner.TrackingMode = value;
    }

    public double SiteLatitude {
        get => Inner.SiteLatitude;
        set => Inner.SiteLatitude = value;
    }

    public double SiteLongitude {
        get => Inner.SiteLongitude;
        set => Inner.SiteLongitude = value;
    }

    public double SiteElevation {
        get => Inner.SiteElevation;
        set => Inner.SiteElevation = value;
    }

    // IDevice
    public bool HasSetupDialog => Inner.HasSetupDialog;
    public string Id => Inner.Id;
    public string Name => Inner.Name;
    public string DisplayName => Inner.DisplayName;
    public string Category => Inner.Category;
    public bool Connected => Inner.Connected;
    public string Description => Inner.Description;
    public string DriverInfo => Inner.DriverInfo;
    public string DriverVersion => Inner.DriverVersion;
    public IList<string> SupportedActions => Inner.SupportedActions;

    public Task<bool> Connect(CancellationToken token) => Inner.Connect(token);
    public void Disconnect() => Inner.Disconnect();
    public void SetupDialog() => Inner.SetupDialog();
    public string Action(string actionName, string actionParameters) => Inner.Action(actionName, actionParameters);
    public string SendCommandString(string command, bool raw = true) => Inner.SendCommandString(command, raw);
    public bool SendCommandBool(string command, bool raw = true) => Inner.SendCommandBool(command, raw);
    public void SendCommandBlind(string command, bool raw = true) => Inner.SendCommandBlind(command, raw);
}
