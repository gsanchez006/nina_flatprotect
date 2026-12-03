using System;
using System.IO;
using NINA.Plugin.FlatPanelProtect.Devices;
using Xunit;

namespace NINA.Plugin.FlatPanelProtect.Tests;

public class DeviceTemplatesTests {
    private static string RepoRoot() {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "NINA.Plugin.FlatPanelProtect.csproj")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }

    [Fact]
    public void Device_template_keys_match_wrapper_full_names() {
        var xaml = File.ReadAllText(Path.Combine(RepoRoot(), "DeviceTemplates.xaml"));
        Assert.Contains($"x:Key=\"{typeof(GuardedFlatDevice).FullName}_FlatDeviceSettings\"", xaml);
        Assert.Contains($"x:Key=\"{typeof(GuardedTelescope).FullName}_TelescopeSettings\"", xaml);
    }
}
