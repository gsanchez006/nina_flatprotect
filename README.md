# Flat Panel Protect for NINA

Some observatories are so tight that a motorized flat panel's arm can only swing open or closed safely when the telescope points straight up (zenith). At any other angle the arm can strike a wall, a roof or other equipment.

**Flat Panel Protect** makes NINA enforce that rule. NINA will not open or close the flat panel unless the telescope is at zenith. Optionally, the plugin can move the telescope to zenith for you, move the panel, and then put the telescope back where it was.

## What it does

### The guard (on by default)
NINA refuses to open or close the panel unless the telescope is at zenith. This covers every way NINA can move the cover:

- the Open and Close buttons on the Equipment tab
- the sequencer's Open Cover and Close Cover steps
- the cover moves inside Auto Exposure Flat, Auto Brightness Flat, Trained Flat and Trained Dark Flat
- the Flat Wizard
- other plugins and the Advanced API

When a move is refused you get a message saying why (for example, the telescope altitude is too low, or no telescope is connected). A sequence step that depended on the move fails, so your sequence does not carry on with the cover in the wrong state.

"At zenith" means the telescope is connected, is not slewing, and points within the zenith tolerance of straight up. If you set a required pier side, the mount must also be on that side.

The guard also:

- **Blocks raw driver commands to the panel.** On many panels a raw command can open or close the cover, so these are blocked unless you turn on "Allow raw driver commands".
- **Keeps the telescope still while the panel moves.** While the panel is opening or closing (or the panel reports its cover as moving), the telescope does not move:
  - A slew, park, unpark, home or meridian flip requested during the swing **waits** until the panel finishes, then runs. If the panel is still moving after 2 minutes, the request is refused with an error.
  - The jog (direction) buttons are **ignored** during the swing, with an error message. NINA keeps running.
  - A Stop always gets through.
- **Never guards the light.** Turning the light on or off and setting brightness always work.
- **Fails safe on the telescope.** If a telescope is connected but the plugin's telescope guard is not in place (it failed to install, or NINA is using an unguarded telescope), panel moves are refused.

### Auto-zenith (off by default)
With auto-zenith on, a move that the guard would refuse is done for you instead:

1. The plugin remembers what the telescope is doing.
2. It slews to zenith and checks it got there.
3. It opens or closes the panel.
4. It puts the telescope back.

How it puts the telescope back:

- **Was parked:** it unparks first, then parks again afterwards.
- **Was tracking:** it slews back to the same target and tracking resumes.
- **Was at its home position:** it sends the mount home again (Find Home).
- **Was stationary (not tracking), equatorial mount:** it returns to the same hour angle and declination on the same side of the pier, which is the same axis position, and turns tracking off again. If the mount would end on the other side of the pier, it leaves the telescope at zenith and shows an error instead.
- **Was stationary, alt-az mount:** it returns to the old altitude and azimuth, with tracking left off.

After the return trip the plugin checks that the telescope really is back (parked, at home, or within 1° of its old position). NINA reports a slew as done even when the mount driver refused it, so without this check a refused slew back would go unnoticed. If the telescope is not back, you get an error. Each step is written to the NINA log, prefixed "Flat Panel Protect: auto-zenith".

The NINA log also shows every panel move the plugin sees (allowed at zenith, or "guard is off … not checked") and every change to the plugin's settings, prefixed "Flat Panel Protect".

Safety rules for auto-zenith:

- It never slews unless the roof or dome shutter is open and the safety monitor reports safe. Each check applies only if that device is connected.
- It stops tracking while at zenith so the telescope does not drift during a long panel move.
- If guiding is running, it stops guiding before the slew and restarts it afterwards (not if the telescope was parked again).
- If the panel does not reach the open or closed state you asked for, the telescope is not moved again, because the arm may be part-way through its swing. You get an error and the move counts as failed.
- If you cancel, it stops and leaves the telescope where it is. It never moves the panel after a cancel.
- Only one auto-zenith move runs at a time.

## Settings

Open NINA, then Options, then Plugins, then Flat Panel Protect. Settings are stored per profile.

| Setting | Default | Notes |
|---|---|---|
| Enable guard | On | Off means panel commands pass straight through. |
| Zenith tolerance (degrees) | 1.0 | How far from straight up still counts as zenith. Allowed range 0.1 to 10. |
| Slew to zenith automatically | Off | Greyed out while the guard is off. |
| Required pier side | Either | Either, East or West. Applies to the zenith check and to the auto-zenith target. Either means the pier side is not checked. |
| Allow raw driver commands | Off | On means raw driver commands reach the panel even while the guard is on. |

The page also has a Status box with two lines, "Flat panel guard" and "Telescope guard". Each shows **Installed**, **Not connected** (the device is not connected yet, so there is nothing to protect) or **Failed**. While either line shows Failed, an error banner above the box says what that means. While the guard is off, a warning banner says the panel moves at any telescope position. All colours come from the NINA theme, so the page is readable in light and dark themes.

When you switch NINA profiles, the page shows the new profile's settings straight away.

## Known limits

- Software outside NINA (other ASCOM clients, the driver's own setup dialog) is not guarded.
- Telescope motion is held only during the panel swing, not while the panel sits open or closed.
- NINA has no separate "cover moving" state: the plugin treats a cover that reports "neither open nor closed" as moving. A panel that stops part-way and keeps reporting that state holds every slew, park and home (each is refused after 2 minutes) until the cover is opened or closed fully, or the guard is turned off. Some simulators (for example the Alnitak Flip-Flat simulator) report this state after connecting until the first open or close. Panels that have no cover are never treated as moving.
- Guiding started outside NINA (or before the plugin loaded) is not detected, so auto-zenith won't stop or restart it.
- Raw driver commands (`Action`/`SendCommand*`) sent to the *telescope* are not blocked during the swing. Raw commands sent to the panel are blocked unless "Allow raw driver commands" is on.
- If the plugin can't install a guard (for example after a NINA update changes internals), it shows a red "guard NOT active" error, and the options page shows Failed for that device and an error banner:
  - **Flat panel guard Failed:** nothing about the panel can be blocked. NINA opens and closes the panel at any telescope position.
  - **Telescope guard Failed:** panel moves are refused (see "Fails safe on the telescope" above), because the telescope could move during the swing.
- Another plugin that opens or closes the cover in reaction to telescope park, unpark or slew events can deadlock with auto-zenith: auto-zenith's slew triggers that plugin's cover move, which waits for the move auto-zenith is making. Don't combine the two, or turn auto-zenith off.
- Before using auto-zenith, check that the mount's site latitude and longitude are right (in the mount driver and in NINA). The zenith target and the return trip are worked out from them.

## Installation

Requires NINA 3.2.0 or later.

1. Download `flatpanelprotect.zip` from the [latest release](https://github.com/gsanchez006/nina_flatprotect/releases/latest).
2. Close NINA.
3. Extract the zip into `%LOCALAPPDATA%\NINA\Plugins\3.0.0\` (paste that path into File Explorer's address bar). The zip already contains the `FlatPanelProtect` folder, so you should end up with:
   ```
   %LOCALAPPDATA%\NINA\Plugins\3.0.0\FlatPanelProtect\NINA.Plugin.FlatPanelProtect.dll
   ```
   Windows' "Extract All" suggests a new `flatpanelprotect` folder by default. Remove that part of the path, or the plugin ends up one folder too deep and NINA won't load it.
4. Start NINA and check that **Flat Panel Protect** is in the list of installed plugins, and that the two status lines show Installed (or Not connected until you connect the devices).

To update, close NINA, extract the new zip over the old file, and start NINA. Your settings are kept in your NINA profile.

## Building from source

Needs the .NET 8 SDK on Windows.

```powershell
.\build.ps1      # or build.bat
```

This builds in Release and creates `flatpanelprotect.zip` (containing `FlatPanelProtect\NINA.Plugin.FlatPanelProtect.dll`), then prints its size and SHA256.

For development, build straight into NINA's plugin folder (close NINA first):

```powershell
dotnet build NINA.Plugin.FlatPanelProtect.csproj -c Release -p:DeployToNina=true
```

Run the unit tests with `dotnet test FlatPanelProtect.sln`.

Before a release, work through [docs/manual-test-checklist.md](docs/manual-test-checklist.md) in NINA with simulators.

## License

See [LICENSE](LICENSE).
