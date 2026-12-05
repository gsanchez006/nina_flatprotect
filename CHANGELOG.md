# Changelog

All notable changes to the Flat Panel Protect plugin are documented here.

## 1.0.1.1
- **Changed**: Two error messages in the NINA log (a failed telescope return after auto-zenith, and a failed read of the telescope state) now start with "Flat Panel Protect", like the plugin's other log lines.
- **Changed**: The tests no longer write log files into the real NINA log folder.

## 1.0.1
- **Fixed**: Auto-zenith sent a German equatorial mount that started at its home position to a different position: still pointing at the pole, but with the RA axis turned and the pier side flipped. A telescope at home now goes back with Find Home, and a stationary equatorial mount goes back to the same hour angle and declination on the same side of the pier (left at zenith with an error if that side would change). Only alt-az mounts return by altitude and azimuth.
- **Fixed**: A slew back that the mount driver refused (for example below its horizon limit) was not reported, because NINA reports the slew as done. The plugin now checks that the telescope is back (parked, at home, or within 1°) and shows an error if not.
- **Fixed**: A false "could not stop tracking" log message after an auto-zenith return. NINA's `SetTrackingEnabled` returns the tracking state it reads back (sometimes from before the command), not whether the command worked.
- **Added**: The NINA log now shows every flat panel move the plugin sees (checked at zenith, auto-zenith step by step, or not checked because the guard is off) and every change to the plugin's settings, prefixed "Flat Panel Protect".

## 1.0.0
- **Added**: A guard that lets the flat panel open or close only while the telescope is at zenith. It covers the Equipment tab buttons, the sequencer's Open Cover and Close Cover, the cover moves inside Auto Exposure Flat, Auto Brightness Flat, Trained Flat and Trained Dark Flat, the Flat Wizard, other plugins and the Advanced API. A refused move says why, and a sequence step that depended on it fails.
- **Added**: Raw driver commands (`Action`, `SendCommand*`) to the panel are blocked while the guard is on, unless "Allow raw driver commands" is on.
- **Added**: While the panel is opening or closing, NINA cannot slew, park, unpark, home or move-axis the telescope.
- **Added**: Optional "Required pier side" (Either, East or West) for German equatorial mounts.
- **Added**: Optional auto-zenith (off by default). Instead of refusing, the plugin slews to zenith, moves the panel, then puts the telescope back (re-parks it, returns to the target and resumes tracking, or returns to its old altitude and azimuth). It checks the roof or dome shutter and the safety monitor first, and stops and restarts guiding.
- **Added**: Options page shows whether the guard is installed on the panel and on the telescope; a failed install shows "Failed", an error banner on the page and a red "guard NOT active" error. A warning banner shows while the guard is off. The page uses NINA theme colours only and follows profile switches.
- **Added**: Homepage, changelog, licence link and long description on NINA's plugin page.
