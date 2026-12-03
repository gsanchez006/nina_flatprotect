using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Xunit;

namespace NINA.Plugin.FlatPanelProtect.Tests;

public class OptionsTemplateTests {
    private static string OptionsXaml() {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "NINA.Plugin.FlatPanelProtect.csproj")))
            dir = dir.Parent;
        var root = dir?.FullName ?? throw new InvalidOperationException("repo root not found");
        return File.ReadAllText(Path.Combine(root, "Options.xaml"));
    }

    [Fact]
    public void Options_template_key_matches_assembly_title() {
        // NINA looks the options page up as "<AssemblyTitle>_Options"; a mismatch silently shows no settings.
        var title = typeof(FlatPanelProtectPlugin).Assembly.GetCustomAttribute<AssemblyTitleAttribute>()!.Title;
        Assert.Contains($"x:Key=\"{title}_Options\"", OptionsXaml());
    }

    [Fact]
    public void Every_binding_path_exists_on_the_plugin() {
        // The template's DataContext is the plugin; a typo in a path only shows up as an empty control in NINA.
        var paths = Regex.Matches(OptionsXaml(), @"\{Binding (?!RelativeSource)([\w.]+)")
            .Select(m => m.Groups[1].Value)
            .Distinct()
            .ToList();
        Assert.NotEmpty(paths);
        foreach (var path in paths) {
            var type = typeof(FlatPanelProtectPlugin);
            foreach (var part in path.Split('.')) {
                var property = type.GetProperty(part, BindingFlags.Public | BindingFlags.Instance);
                Assert.True(property != null, $"Options.xaml binds to '{path}', but '{part}' is not a public property of {type.Name}");
                type = property!.PropertyType;
            }
        }
    }
}
