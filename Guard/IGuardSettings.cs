namespace NINA.Plugin.FlatPanelProtect.Guard;

public interface IGuardSettings {
    bool GuardEnabled { get; }
    double ZenithToleranceDegrees { get; }
    bool AutoZenithEnabled { get; }
    RequiredPierSide RequiredPierSide { get; }
    bool AllowRawCommands { get; }
}
