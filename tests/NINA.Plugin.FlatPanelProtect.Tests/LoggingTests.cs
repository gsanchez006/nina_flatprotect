using System;
using System.IO;
using System.Linq;
using Xunit;

namespace NINA.Plugin.FlatPanelProtect.Tests;

public class LoggingTests {
    /// <summary>
    /// NINA's static Logger writes a file into the real NINA log folder (under LOCALAPPDATA) the first time it is used, even
    /// from a test run, and those files look like real NINA sessions. Only the production notifier and the plugin's own
    /// start-up error handler (never constructed by the tests) may use it; everything else goes through IGuardNotifier.
    /// </summary>
    [Fact]
    public void Only_the_NINA_notifier_and_plugin_start_up_use_the_static_logger() {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "NINA.Plugin.FlatPanelProtect.csproj")))
            dir = dir.Parent;
        var root = dir?.FullName ?? throw new InvalidOperationException("repo root not found");

        var allowed = new[] { Path.Combine("Guard", "IGuardNotifier.cs"), "FlatPanelProtectPlugin.cs" };
        var offenders = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(root, f))
            .Where(f => !f.StartsWith("tests", StringComparison.OrdinalIgnoreCase)
                     && !f.StartsWith("bin", StringComparison.OrdinalIgnoreCase)
                     && !f.StartsWith("obj", StringComparison.OrdinalIgnoreCase)
                     && !allowed.Contains(f))
            .Where(f => File.ReadAllText(Path.Combine(root, f)).Contains("Logger."))
            .ToList();

        Assert.True(offenders.Count == 0, "Use IGuardNotifier instead of NINA's Logger in: " + string.Join(", ", offenders));
    }
}
