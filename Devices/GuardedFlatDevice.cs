using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using NINA.Core.Enum;
using NINA.Equipment.Interfaces;
using NINA.Plugin.FlatPanelProtect.Guard;

namespace NINA.Plugin.FlatPanelProtect.Devices;

/// <summary>
/// Wraps NINA's flat device so cover moves go through the <see cref="ZenithGate"/>
/// and raw driver commands can be blocked. Everything else forwards to <see cref="Inner"/>.
/// </summary>
public sealed class GuardedFlatDevice : IFlatDevice {
    private readonly ZenithGate _gate;
    private readonly IGuardSettings _settings;
    private readonly IGuardNotifier _notifier;

    public GuardedFlatDevice(IFlatDevice inner, ZenithGate gate, IGuardSettings settings, IGuardNotifier notifier) {
        Inner = inner;
        _gate = gate;
        _settings = settings;
        _notifier = notifier;
        Inner.PropertyChanged += OnInnerPropertyChanged;
    }

    public IFlatDevice Inner { get; }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnInnerPropertyChanged(object? sender, PropertyChangedEventArgs e)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(e.PropertyName));

    private void BlockRawCommandIfGuarded(string what) {
        if (_settings.GuardEnabled && !_settings.AllowRawCommands) {
            var message = $"Raw driver command blocked by Flat Panel Protect: {what}";
            _notifier.Error(message);
            throw new GuardRefusedException(message);
        }
    }

    // IFlatDevice
    public CoverState CoverState => Inner.CoverState;
    public int MaxBrightness => Inner.MaxBrightness;
    public int MinBrightness => Inner.MinBrightness;
    public bool SupportsOpenClose => Inner.SupportsOpenClose;
    public bool SupportsOnOff => Inner.SupportsOnOff;

    public bool LightOn {
        get => Inner.LightOn;
        set => Inner.LightOn = value;
    }

    public int Brightness {
        get => Inner.Brightness;
        set => Inner.Brightness = value;
    }

    public string PortName {
        get => Inner.PortName;
        set => Inner.PortName = value;
    }

    public Task<bool> Open(CancellationToken ct, int delay = 300)
        => _gate.RunAsync(CoverMove.Open, t => Inner.Open(t, delay), () => Inner.CoverState, ct);

    public Task<bool> Close(CancellationToken ct, int delay = 300)
        => _gate.RunAsync(CoverMove.Close, t => Inner.Close(t, delay), () => Inner.CoverState, ct);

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

    public string Action(string actionName, string actionParameters) {
        BlockRawCommandIfGuarded(actionName);
        return Inner.Action(actionName, actionParameters);
    }

    public string SendCommandString(string command, bool raw = true) {
        BlockRawCommandIfGuarded(command);
        return Inner.SendCommandString(command, raw);
    }

    public bool SendCommandBool(string command, bool raw = true) {
        BlockRawCommandIfGuarded(command);
        return Inner.SendCommandBool(command, raw);
    }

    public void SendCommandBlind(string command, bool raw = true) {
        BlockRawCommandIfGuarded(command);
        Inner.SendCommandBlind(command, raw);
    }
}
