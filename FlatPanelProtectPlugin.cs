using System;
using System.ComponentModel;
using System.ComponentModel.Composition;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using NINA.Core.Utility;
using NINA.Core.Utility.Notification;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Plugin.FlatPanelProtect.Devices;
using NINA.Plugin.FlatPanelProtect.Guard;
using NINA.Plugin.FlatPanelProtect.Nina;
using NINA.Plugin.Interfaces;
using NINA.Profile;
using NINA.Profile.Interfaces;

namespace NINA.Plugin.FlatPanelProtect;

/// <summary>
/// Composition root: wires settings, observatory reads, the zenith gate and the device installer.
/// </summary>
[Export(typeof(IPluginManifest))]
public sealed class FlatPanelProtectPlugin : PluginBase, INotifyPropertyChanged {
    private readonly IProfileService _profileService;
    private readonly MediatorObservatory? _observatory;

    [ImportingConstructor]
    public FlatPanelProtectPlugin(IProfileService profileService, IFlatDeviceMediator flatDeviceMediator,
                                  ITelescopeMediator telescopeMediator, IDomeMediator domeMediator,
                                  ISafetyMonitorMediator safetyMonitorMediator, IGuiderMediator guiderMediator) {
        _profileService = profileService;
        var notifier = new NinaGuardNotifier();
        Settings = new GuardSettings(new PluginOptionsAccessor(profileService, Guid.Parse(Identifier)), notifier);
        profileService.ProfileChanged += OnProfileChanged;
        try {
            _observatory = new MediatorObservatory(telescopeMediator, domeMediator, safetyMonitorMediator, guiderMediator, notifier);
            GuardInstaller? installer = null;
            var gate = new ZenithGate(Settings, _observatory,
                () => GuardSignals.TelescopeGuardMissing(installer),
                () => GuardSignals.TelescopeMotionInFlight(telescopeMediator),
                notifier);
            installer = new GuardInstaller(flatDeviceMediator, telescopeMediator,
                d => new GuardedFlatDevice(d, gate, Settings, notifier),
                t => new GuardedTelescope(t, () => GuardSignals.SwingInProgress(gate, Settings, flatDeviceMediator), notifier),
                notifier);
            GuardInstance = installer;
            installer.PropertyChanged += OnInstallerPropertyChanged;
            installer.InstallOnAlreadyConnected();
        } catch (Exception ex) {
            // Do not rethrow: MEF would drop the plugin and the user would see nothing.
            Logger.Error($"Flat Panel Protect: guard NOT active: {ex}");
            Notification.ShowError($"Flat Panel Protect: guard NOT active: {ex.Message}");
        }
    }

    public GuardSettings Settings { get; }

    /// <summary>Named GuardInstance because PluginBase already has an Installer. Null when wiring failed; the options page then shows "Failed".</summary>
    public GuardInstaller? GuardInstance { get; }

    public RequiredPierSide[] PierSideOptions { get; } = Enum.GetValues<RequiredPierSide>();

    public string PanelStatusText => StatusText(GuardInstance?.PanelState);

    public string TelescopeStatusText => StatusText(GuardInstance?.TelescopeState);

    /// <summary>True when the guard is not installed on the panel or the telescope; the options page then shows an error banner.</summary>
    public bool GuardFailed => IsFailed(GuardInstance?.PanelState) || IsFailed(GuardInstance?.TelescopeState);

    private static bool IsFailed(GuardInstallState? state)
        => state is not (GuardInstallState.Installed or GuardInstallState.NotConnected);

    private static string StatusText(GuardInstallState? state) => state switch {
        GuardInstallState.Installed => "Installed",
        GuardInstallState.NotConnected => "Not connected",
        _ => "Failed",
    };

    public override Task Teardown() {
        _profileService.ProfileChanged -= OnProfileChanged;
        if (GuardInstance != null) {
            GuardInstance.PropertyChanged -= OnInstallerPropertyChanged;
            GuardInstance.Dispose();
        }
        _observatory?.Dispose();
        return base.Teardown();
    }

    private void OnInstallerPropertyChanged(object? sender, PropertyChangedEventArgs e) {
        Raise(nameof(PanelStatusText));
        Raise(nameof(TelescopeStatusText));
        Raise(nameof(GuardFailed));
    }

    private void OnProfileChanged(object? sender, EventArgs e) => Settings.RaiseAllChanged();

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
