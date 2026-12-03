using System;
using System.Collections.Generic;
using System.ComponentModel;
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
public sealed class GuardedTelescope : ITelescope {
    private readonly Func<bool> _panelMoveInProgress;
    private readonly IGuardNotifier _notifier;

    public GuardedTelescope(ITelescope inner, Func<bool> panelMoveInProgress, IGuardNotifier notifier) {
        Inner = inner;
        _panelMoveInProgress = panelMoveInProgress;
        _notifier = notifier;
        Inner.PropertyChanged += OnInnerPropertyChanged;
    }

    public ITelescope Inner { get; }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnInnerPropertyChanged(object? sender, PropertyChangedEventArgs e)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(e.PropertyName));

    private void BlockIfPanelMoving(string member) {
        if (_panelMoveInProgress()) {
            var message = $"Telescope {member} blocked: flat panel is moving";
            _notifier.Error(message);
            throw new GuardRefusedException(message);
        }
    }

    // Motion, blocked while the panel moves
    public Task<bool> MeridianFlip(Coordinates targetCoordinates, CancellationToken token) {
        BlockIfPanelMoving(nameof(MeridianFlip));
        return Inner.MeridianFlip(targetCoordinates, token);
    }

    public Task<bool> SlewToCoordinates(Coordinates coordinates, CancellationToken token) {
        BlockIfPanelMoving(nameof(SlewToCoordinates));
        return Inner.SlewToCoordinates(coordinates, token);
    }

    public Task<bool> SlewToAltAz(TopocentricCoordinates coordinates, CancellationToken token) {
        BlockIfPanelMoving(nameof(SlewToAltAz));
        return Inner.SlewToAltAz(coordinates, token);
    }

    public Task Park(CancellationToken token) {
        BlockIfPanelMoving(nameof(Park));
        return Inner.Park(token);
    }

    public Task Unpark(CancellationToken token) {
        BlockIfPanelMoving(nameof(Unpark));
        return Inner.Unpark(token);
    }

    public Task FindHome(CancellationToken token) {
        BlockIfPanelMoving(nameof(FindHome));
        return Inner.FindHome(token);
    }

    public void MoveAxis(TelescopeAxes axis, double rate) {
        if (rate != 0) {
            BlockIfPanelMoving(nameof(MoveAxis));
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
