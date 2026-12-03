using System.ComponentModel;
using System.Runtime.CompilerServices;
using NINA.Profile.Interfaces;

namespace NINA.Plugin.FlatPanelProtect.Guard;

/// <summary>Per-profile plugin settings. Reads always go to the accessor, so profile switches are honoured.</summary>
public sealed class GuardSettings : IGuardSettings, INotifyPropertyChanged {
    private readonly IPluginOptionsAccessor _accessor;

    public GuardSettings(IPluginOptionsAccessor accessor) {
        _accessor = accessor;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool GuardEnabled {
        get => _accessor.GetValueBoolean(nameof(GuardEnabled), true);
        set {
            _accessor.SetValueBoolean(nameof(GuardEnabled), value);
            Raise();
            Raise(nameof(AutoZenithEditable));
        }
    }

    public bool AutoZenithEditable => GuardEnabled;

    public double ZenithToleranceDegrees {
        get => ZenithMath.ClampTolerance(_accessor.GetValueDouble(nameof(ZenithToleranceDegrees), ZenithMath.DefaultTolerance));
        set {
            _accessor.SetValueDouble(nameof(ZenithToleranceDegrees), ZenithMath.ClampTolerance(value));
            Raise();
        }
    }

    public bool AutoZenithEnabled {
        get => _accessor.GetValueBoolean(nameof(AutoZenithEnabled), false);
        set {
            _accessor.SetValueBoolean(nameof(AutoZenithEnabled), value);
            Raise();
        }
    }

    public RequiredPierSide RequiredPierSide {
        get => _accessor.GetValueEnum(nameof(RequiredPierSide), RequiredPierSide.Either);
        set {
            _accessor.SetValueEnum(nameof(RequiredPierSide), value);
            Raise();
        }
    }

    public bool AllowRawCommands {
        get => _accessor.GetValueBoolean(nameof(AllowRawCommands), false);
        set {
            _accessor.SetValueBoolean(nameof(AllowRawCommands), value);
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

    private void Raise([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
