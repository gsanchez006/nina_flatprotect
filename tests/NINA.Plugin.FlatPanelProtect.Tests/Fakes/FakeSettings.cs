using NINA.Plugin.FlatPanelProtect.Guard;

namespace NINA.Plugin.FlatPanelProtect.Tests.Fakes;

public sealed class FakeSettings : IGuardSettings {
    public bool GuardEnabled { get; set; } = true;
    public double ZenithToleranceDegrees { get; set; } = 1.0;
    public bool AutoZenithEnabled { get; set; }
    public RequiredPierSide RequiredPierSide { get; set; } = RequiredPierSide.Either;
    public bool AllowRawCommands { get; set; }
}
