# Changelog

All notable changes to the Flat Panel Protect plugin are documented here.

## 1.0.0
- **Added**: A guard that lets the flat panel open or close only while the telescope is at zenith. It covers the Equipment tab buttons, the sequencer's Open Cover and Close Cover, the cover moves inside Auto Exposure Flat, Auto Brightness Flat, Trained Flat and Trained Dark Flat, the Flat Wizard, other plugins and the Advanced API. A refused move says why, and a sequence step that depended on it fails.
- **Added**: Raw driver commands (`Action`, `SendCommand*`) to the panel are blocked while the guard is on, unless "Allow raw driver commands" is on.
- **Added**: While the panel is opening or closing, NINA cannot slew, park, unpark, home or move-axis the telescope.
- **Added**: Optional "Required pier side" (Either, East or West) for German equatorial mounts.
- **Added**: Optional auto-zenith (off by default). Instead of refusing, the plugin slews to zenith, moves the panel, then puts the telescope back (re-parks it, returns to the target and resumes tracking, or returns to its old altitude and azimuth). It checks the roof or dome shutter and the safety monitor first, and stops and restarts guiding.
- **Added**: Options page shows whether the guard is installed on the panel and on the telescope; a failed install shows "Failed", an error banner on the page and a red "guard NOT active" error. A warning banner shows while the guard is off. The page uses NINA theme colours only and follows profile switches.
- **Added**: Homepage, changelog, licence link and long description on NINA's plugin page.
