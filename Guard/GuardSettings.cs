using System.ComponentModel;
using System.Runtime.CompilerServices;
using NINA.Profile.Interfaces;

namespace NINA.Plugin.FlatPanelProtect.Guard;

/// <summary>Per-profile plugin settings. Reads always go to the accessor, so profile switches are honoured.</summary>
public sealed class GuardSettings : IGuardSettings, INotifyPropertyChanged {
    private readonly IPluginOptionsAccessor _accessor;
    private readonly IGuardNotifier _notifier;

    public GuardSettings(IPluginOptionsAccessor accessor, IGuardNotifier notifier) {
        _accessor = accessor;
        _notifier = notifier;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool GuardEnabled {
        get => _accessor.GetValueBoolean(nameof(GuardEnabled), true);
        set {
            _accessor.SetValueBoolean(nameof(GuardEnabled), value);
            Log(nameof(GuardEnabled), value);
            Raise();
            Raise(nameof(AutoZenithEditable));
        }
    }

    public bool AutoZenithEditable => GuardEnabled;

    public double ZenithToleranceDegrees {
        get => ZenithMath.ClampTolerance(_accessor.GetValueDouble(nameof(ZenithToleranceDegrees), ZenithMath.DefaultTolerance));
        set {
            _accessor.SetValueDouble(nameof(ZenithToleranceDegrees), ZenithMath.ClampTolerance(value));
            Log(nameof(ZenithToleranceDegrees), ZenithMath.ClampTolerance(value));
            Raise();
        }
    }

    public bool AutoZenithEnabled {
        get => _accessor.GetValueBoolean(nameof(AutoZenithEnabled), false);
        set {
            _accessor.SetValueBoolean(nameof(AutoZenithEnabled), value);
            Log(nameof(AutoZenithEnabled), value);
            Raise();
        }
    }

    public RequiredPierSide RequiredPierSide {
        get => _accessor.GetValueEnum(nameof(RequiredPierSide), RequiredPierSide.Either);
        set {
            _accessor.SetValueEnum(nameof(RequiredPierSide), value);
            Log(nameof(RequiredPierSide), value);
            Raise();
        }
    }

    public bool AllowRawCommands {
        get => _accessor.GetValueBoolean(nameof(AllowRawCommands), false);
        set {
            _accessor.SetValueBoolean(nameof(AllowRawCommands), value);
            Log(nameof(AllowRawCommands), value);
            Raise();
        }
    }

    /// <summary>
    /// The values are read from the active profile on every access; after a profile switch only the options page
    /// needs to re-read them.
    /// </summary>
    public void RaiseAllChanged() {
        Raise(nameof(GuardEnabled));
        Raise(nameof(AutoZenithEditable));
        Raise(nameof(ZenithToleranceDegrees));
        Raise(nameof(AutoZenithEnabled));
        Raise(nameof(RequiredPierSide));
        Raise(nameof(AllowRawCommands));
    }

    private void Log(string setting, object value)
        => _notifier.Info($"Flat Panel Protect: {setting} = {System.Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)}");

    private void Raise([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
