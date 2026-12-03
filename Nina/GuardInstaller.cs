using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using NINA.Equipment.Interfaces;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Plugin.FlatPanelProtect.Devices;
using NINA.Plugin.FlatPanelProtect.Guard;

namespace NINA.Plugin.FlatPanelProtect.Nina;

public enum GuardInstallState { NotConnected, Installed, Failed }

/// <summary>
/// Installs the guard wrappers into NINA's view models when the flat panel or telescope connects.
/// A failed install is never silent: state becomes Failed and the user is notified.
/// </summary>
public sealed class GuardInstaller : INotifyPropertyChanged, IDisposable {
    private readonly IFlatDeviceMediator _flat;
    private readonly ITelescopeMediator _telescope;
    private readonly Func<IFlatDevice, IFlatDevice> _wrapFlat;
    private readonly Func<ITelescope, ITelescope> _wrapTelescope;
    private readonly IGuardNotifier _notifier;

    // One wrapper per inner device: wrappers subscribe to the inner device and never unsubscribe,
    // and NINA reuses the same device object across reconnects.
    private readonly ConditionalWeakTable<IFlatDevice, IFlatDevice> _flatWrappers = new();
    private readonly ConditionalWeakTable<ITelescope, ITelescope> _telescopeWrappers = new();

    private GuardInstallState _panelState;
    private GuardInstallState _telescopeState;

    public GuardInstaller(IFlatDeviceMediator flat, ITelescopeMediator telescope,
                          Func<IFlatDevice, IFlatDevice> wrapFlat, Func<ITelescope, ITelescope> wrapTelescope,
                          IGuardNotifier notifier) {
        _flat = flat;
        _telescope = telescope;
        _wrapFlat = wrapFlat;
        _wrapTelescope = wrapTelescope;
        _notifier = notifier;
        _flat.Connected += OnFlatConnected;
        _flat.Disconnected += OnFlatDisconnected;
        _telescope.Connected += OnTelescopeConnected;
        _telescope.Disconnected += OnTelescopeDisconnected;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public GuardInstallState PanelState {
        get => _panelState;
        private set {
            if (_panelState == value) return;
            _panelState = value;
            Raise(nameof(PanelState));
        }
    }

    public GuardInstallState TelescopeState {
        get => _telescopeState;
        private set {
            if (_telescopeState == value) return;
            _telescopeState = value;
            Raise(nameof(TelescopeState));
            Raise(nameof(TelescopeGuardMissing));
        }
    }

    /// <summary>
    /// Fails closed: also true while NINA reports the telescope connected but our install has not
    /// completed (the window before NINA raises Connected, or a missed event), and whenever NINA's
    /// live telescope is connected but is not our wrapper.
    /// </summary>
    public bool TelescopeGuardMissing
        => TelescopeState == GuardInstallState.Failed
           || (TelescopeState != GuardInstallState.Installed && TelescopeReportsConnected())
           || LiveTelescopeUnguarded();

    private bool LiveTelescopeUnguarded() {
        try {
            return _telescope.GetDevice() is ITelescope { Connected: true } device && device is not GuardedTelescope;
        } catch {
            return true;
        }
    }

    private bool TelescopeReportsConnected() {
        try {
            return _telescope.GetInfo()?.Connected == true;
        } catch {
            return true;
        }
    }

    /// <summary>Installs on devices that connected before the plugin was constructed.</summary>
    public void InstallOnAlreadyConnected() {
        try {
            if (_flat.GetInfo().Connected) InstallFlat(DeviceSwapper.FindRegisteredHandler(_flat));
        } catch (Exception ex) {
            FailFlat(ex.Message);
        }
        try {
            if (_telescope.GetInfo().Connected) InstallTelescope(DeviceSwapper.FindRegisteredHandler(_telescope));
        } catch (Exception ex) {
            FailTelescope(ex.Message);
        }
    }

    public void Dispose() {
        _flat.Connected -= OnFlatConnected;
        _flat.Disconnected -= OnFlatDisconnected;
        _telescope.Connected -= OnTelescopeConnected;
        _telescope.Disconnected -= OnTelescopeDisconnected;
    }

    private Task OnFlatConnected(object sender, EventArgs e) {
        try { InstallFlat(sender); } catch (Exception ex) { FailFlat(ex.Message); }
        return Task.CompletedTask;
    }

    private Task OnTelescopeConnected(object sender, EventArgs e) {
        try { InstallTelescope(sender); } catch (Exception ex) { FailTelescope(ex.Message); }
        return Task.CompletedTask;
    }

    private Task OnFlatDisconnected(object sender, EventArgs e) {
        PanelState = GuardInstallState.NotConnected;
        return Task.CompletedTask;
    }

    private Task OnTelescopeDisconnected(object sender, EventArgs e) {
        TelescopeState = GuardInstallState.NotConnected;
        return Task.CompletedTask;
    }

    private void InstallFlat(object? viewModel) {
        if (viewModel == null) { FailFlat("view model not found"); return; }
        var ok = DeviceSwapper.TrySwap<IFlatDevice>(viewModel, "FlatDevice",
            d => _flatWrappers.GetValue(d, k => _wrapFlat(k)), d => d is GuardedFlatDevice, out var error);
        if (ok) PanelState = GuardInstallState.Installed; else FailFlat(error);
    }

    private void InstallTelescope(object? viewModel) {
        if (viewModel == null) { FailTelescope("view model not found"); return; }
        var ok = DeviceSwapper.TrySwap<ITelescope>(viewModel, "Telescope",
            d => _telescopeWrappers.GetValue(d, k => _wrapTelescope(k)), d => d is GuardedTelescope, out var error);
        if (ok) TelescopeState = GuardInstallState.Installed; else FailTelescope(error);
    }

    private void FailFlat(string? error) {
        PanelState = GuardInstallState.Failed;
        _notifier.Error($"Flat Panel Protect: guard NOT active on the flat panel: {error}");
    }

    private void FailTelescope(string? error) {
        TelescopeState = GuardInstallState.Failed;
        _notifier.Error($"Flat Panel Protect: guard NOT active on the telescope: {error}");
    }

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
