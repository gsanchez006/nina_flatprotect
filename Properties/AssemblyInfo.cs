using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

[assembly: InternalsVisibleTo("NINA.Plugin.FlatPanelProtect.Tests")]

[assembly: AssemblyTitle("Flat Panel Protect")]
[assembly: AssemblyDescription("Only lets the flat panel open or close while the telescope is at zenith, with optional automatic slew to zenith and back.")]
[assembly: AssemblyConfiguration("")]
[assembly: AssemblyCompany("Gus Sanchez")]
[assembly: AssemblyProduct("Flat Panel Protect")]
[assembly: AssemblyCopyright("Copyright © 2026 - MIT License")]
[assembly: AssemblyTrademark("")]
[assembly: AssemblyCulture("")]

[assembly: ComVisible(false)]

// Plugin identity. NINA uses this GUID as the plugin ID and as the key for every setting stored in user profiles.
// Never change it: existing users would lose their settings. If it ever has to change, ship a migration first.
[assembly: Guid("566f4260-0f8e-48b9-a9a1-8e3bcba6286a")]

[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

// Plugin metadata
[assembly: AssemblyMetadata("MinimumApplicationVersion", "3.2.0.0")]
[assembly: AssemblyMetadata("License", "MIT")]
