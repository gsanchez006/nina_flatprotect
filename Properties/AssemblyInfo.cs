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

[assembly: AssemblyVersion("1.0.1.1")]
[assembly: AssemblyFileVersion("1.0.1.1")]

// Plugin metadata
[assembly: AssemblyMetadata("MinimumApplicationVersion", "3.2.0.0")]
[assembly: AssemblyMetadata("License", "MIT")]
[assembly: AssemblyMetadata("LicenseURL", "https://github.com/gsanchez006/nina_flatprotect/blob/main/LICENSE")]
// Plugin page link shown below the version number.
[assembly: AssemblyMetadata("Homepage", "https://github.com/gsanchez006/nina_flatprotect")]
// Plugin page link shown below the homepage, points to the changelog on GitHub.
[assembly: AssemblyMetadata("ChangelogURL", "https://github.com/gsanchez006/nina_flatprotect/blob/main/CHANGELOG.md")]
[assembly: AssemblyMetadata("LongDescription", "For observatories where a motorized flat panel's arm can only swing safely while the telescope points straight up. NINA opens or closes the flat panel only while the telescope is at zenith (Equipment tab, sequencer, flat instructions, Flat Wizard, other plugins and the Advanced API), blocks raw driver commands to the panel, and holds telescope slews, parks and homes until a panel swing has finished. Optional auto-zenith slews to zenith, moves the panel, then puts the telescope back, after checking the roof or dome shutter and the safety monitor. Settings are under Options > Plugins > Flat Panel Protect.")]
