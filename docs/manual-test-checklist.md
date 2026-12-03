# Manual test checklist

Run this in real NINA 3.2 with the **NINA telescope simulator** and the **ASCOM CoverCalibrator simulator** (connected as the flat device). Record any item that does not behave as written as a bug before release.

## Setup

1. Close NINA. Deploy the plugin (this writes to `%LOCALAPPDATA%\NINA\Plugins\3.0.0\FlatPanelProtect`):
   ```powershell
   dotnet build NINA.Plugin.FlatPanelProtect.csproj -c Release -p:DeployToNina=true
   ```
2. Start NINA. Connect the telescope simulator and the CoverCalibrator simulator.
3. Options > Plugins > Flat Panel Protect: guard on, tolerance 1.0, pier side Either, raw commands off.
4. Check the NINA log (`%LOCALAPPDATA%\NINA\Logs`) after each section for unexpected errors.

## A. Options page status

- [ ] With nothing connected: both lines read **Not connected**.
- [ ] Connect only the flat panel: panel line reads **Installed**, telescope line **Not connected**.
- [ ] Connect the telescope too: both lines read **Installed**.
- [ ] Disconnect and reconnect the panel: it reads Not connected, then Installed again, and the guard still works (see section B).
- [ ] Start NINA with both devices already connected (connect them before the plugin loads, for example with auto-connect): both lines read Installed.
- [ ] Turn the guard off: the "Slew to zenith automatically" checkbox is greyed out and a warning banner ("The guard is off") appears. Turn it back on: the banner goes away.
- [ ] If you can force a failed install (for example a NINA build with different internals): the line reads **Failed** in bold, an error banner appears above the Status box, and a "guard NOT active" error notification appears.
- [ ] Create a second profile with different plugin settings (for example guard off, tolerance 5). Switch between the profiles with the options page open: every control shows the active profile's value.
- [ ] Switch NINA to a light theme and to a dark theme: all text on the page, including both banners, is readable.
- [ ] Options > Plugins list: Flat Panel Protect shows its description, and the Homepage and Changelog links open the GitHub repository and CHANGELOG.md.

## How to read the items below

"Refused" means: the panel does not move, the cover state does not change, NINA shows an error saying why (altitude too low, no telescope, and so on), and a sequence step fails. "Moves" means the panel opens or closes with no error.

"Auto-zenith ON" items assume: guard on, "Slew to zenith automatically" on, dome or roof not connected (or open), and safety monitor not connected (or safe).

## B. Auto-zenith OFF

### Start: parked (telescope simulator parked)

- [ ] **Equipment tab** (Equipment > Flat Device: click Open, then Close): Open and Close are **refused**; the telescope does not move.
- [ ] **Sequencer Open/Close Cover** (sequence with an Open Cover step then a Close Cover step): Open and Close are **refused**; the telescope does not move.
- [ ] **Auto Exposure Flat** (sequence with an Auto Exposure Flat step; it moves the cover itself): Open and Close are **refused**; the telescope does not move.
- [ ] **Trained Flat** (sequence with a Trained Flat step): Open and Close are **refused**; the telescope does not move.
- [ ] **Trained Dark Flat** (sequence with a Trained Dark Flat step): Open and Close are **refused**; the telescope does not move.
- [ ] **Flat Wizard** (Imaging > Flat Wizard, run it): Open and Close are **refused**; the telescope does not move.

### Start: tracking (telescope slewed to a target, tracking on)

- [ ] **Equipment tab** (Equipment > Flat Device: click Open, then Close): Open and Close are **refused**; the telescope does not move.
- [ ] **Sequencer Open/Close Cover** (sequence with an Open Cover step then a Close Cover step): Open and Close are **refused**; the telescope does not move.
- [ ] **Auto Exposure Flat** (sequence with an Auto Exposure Flat step; it moves the cover itself): Open and Close are **refused**; the telescope does not move.
- [ ] **Trained Flat** (sequence with a Trained Flat step): Open and Close are **refused**; the telescope does not move.
- [ ] **Trained Dark Flat** (sequence with a Trained Dark Flat step): Open and Close are **refused**; the telescope does not move.
- [ ] **Flat Wizard** (Imaging > Flat Wizard, run it): Open and Close are **refused**; the telescope does not move.

### Start: stationary (telescope unparked, tracking off, well below zenith)

- [ ] **Equipment tab** (Equipment > Flat Device: click Open, then Close): Open and Close are **refused**; the telescope does not move.
- [ ] **Sequencer Open/Close Cover** (sequence with an Open Cover step then a Close Cover step): Open and Close are **refused**; the telescope does not move.
- [ ] **Auto Exposure Flat** (sequence with an Auto Exposure Flat step; it moves the cover itself): Open and Close are **refused**; the telescope does not move.
- [ ] **Trained Flat** (sequence with a Trained Flat step): Open and Close are **refused**; the telescope does not move.
- [ ] **Trained Dark Flat** (sequence with a Trained Dark Flat step): Open and Close are **refused**; the telescope does not move.
- [ ] **Flat Wizard** (Imaging > Flat Wizard, run it): Open and Close are **refused**; the telescope does not move.

### Start: at zenith

- [ ] Slew the telescope to zenith (altitude within 1 degree of 90). Equipment tab Open and Close **move** the panel and the telescope does not move.
- [ ] Same for the sequencer Open Cover / Close Cover, Auto Exposure Flat, Trained Flat, Trained Dark Flat and the Flat Wizard: all **move** with no error.

## C. Auto-zenith ON

### Start: parked (telescope simulator parked)

- [ ] **Equipment tab** (Equipment > Flat Device: click Open, then Close): Open and Close **move**; the telescope unparks, slews to zenith, the panel moves, then the telescope parks again.
- [ ] **Sequencer Open/Close Cover** (sequence with an Open Cover step then a Close Cover step): Open and Close **move**; the telescope unparks, slews to zenith, the panel moves, then the telescope parks again.
- [ ] **Auto Exposure Flat** (sequence with an Auto Exposure Flat step; it moves the cover itself): Open and Close **move**; the telescope unparks, slews to zenith, the panel moves, then the telescope parks again.
- [ ] **Trained Flat** (sequence with a Trained Flat step): Open and Close **move**; the telescope unparks, slews to zenith, the panel moves, then the telescope parks again.
- [ ] **Trained Dark Flat** (sequence with a Trained Dark Flat step): Open and Close **move**; the telescope unparks, slews to zenith, the panel moves, then the telescope parks again.
- [ ] **Flat Wizard** (Imaging > Flat Wizard, run it): Open and Close **move**; the telescope unparks, slews to zenith, the panel moves, then the telescope parks again.

### Start: tracking (telescope slewed to a target, tracking on)

- [ ] **Equipment tab** (Equipment > Flat Device: click Open, then Close): Open and Close **move**; the telescope slews to zenith, the panel moves, then the telescope slews back to the same RA/Dec and tracking resumes.
- [ ] **Sequencer Open/Close Cover** (sequence with an Open Cover step then a Close Cover step): Open and Close **move**; the telescope slews to zenith, the panel moves, then the telescope slews back to the same RA/Dec and tracking resumes.
- [ ] **Auto Exposure Flat** (sequence with an Auto Exposure Flat step; it moves the cover itself): Open and Close **move**; the telescope slews to zenith, the panel moves, then the telescope slews back to the same RA/Dec and tracking resumes.
- [ ] **Trained Flat** (sequence with a Trained Flat step): Open and Close **move**; the telescope slews to zenith, the panel moves, then the telescope slews back to the same RA/Dec and tracking resumes.
- [ ] **Trained Dark Flat** (sequence with a Trained Dark Flat step): Open and Close **move**; the telescope slews to zenith, the panel moves, then the telescope slews back to the same RA/Dec and tracking resumes.
- [ ] **Flat Wizard** (Imaging > Flat Wizard, run it): Open and Close **move**; the telescope slews to zenith, the panel moves, then the telescope slews back to the same RA/Dec and tracking resumes.

### Start: at home (equatorial mount at its home position, tracking off)

- [ ] **Equipment tab** (Equipment > Flat Device: click Open, then Close): Open and Close **move**; the telescope slews to zenith, the panel moves, then the mount goes home (Find Home) and reports At Home, with the same axis position as before (check the mount driver's axis readout). The NINA log shows "Flat Panel Protect: auto-zenith: returning the telescope to its home position".

### Start: stationary (telescope unparked, tracking off, well below zenith)

- [ ] **Equipment tab** (Equipment > Flat Device: click Open, then Close): Open and Close **move**; the telescope slews to zenith, the panel moves, then the telescope returns to the same position (same hour angle, Dec and side of pier on an equatorial mount) with tracking still off.
- [ ] **Sequencer Open/Close Cover** (sequence with an Open Cover step then a Close Cover step): Open and Close **move**; the telescope slews to zenith, the panel moves, then the telescope returns to the same position (same hour angle, Dec and side of pier on an equatorial mount) with tracking still off.
- [ ] **Auto Exposure Flat** (sequence with an Auto Exposure Flat step; it moves the cover itself): Open and Close **move**; the telescope slews to zenith, the panel moves, then the telescope returns to the same position (same hour angle, Dec and side of pier on an equatorial mount) with tracking still off.
- [ ] **Trained Flat** (sequence with a Trained Flat step): Open and Close **move**; the telescope slews to zenith, the panel moves, then the telescope returns to the same position (same hour angle, Dec and side of pier on an equatorial mount) with tracking still off.
- [ ] **Trained Dark Flat** (sequence with a Trained Dark Flat step): Open and Close **move**; the telescope slews to zenith, the panel moves, then the telescope returns to the same position (same hour angle, Dec and side of pier on an equatorial mount) with tracking still off.
- [ ] **Flat Wizard** (Imaging > Flat Wizard, run it): Open and Close **move**; the telescope slews to zenith, the panel moves, then the telescope returns to the same position (same hour angle, Dec and side of pier on an equatorial mount) with tracking still off.

## D. Other behaviour

**Getting a slow panel move for the mid-swing items.** The mid-swing items need a swing that lasts long enough to click during it (5 seconds or more). Use one of: a real panel; the ASCOM CoverCalibrator simulator, if its setup dialog lets you set the cover opening and closing time (set it to 10 seconds or more); or any driver/simulator with a configurable move delay. The swing starts when you click Open or Close with the telescope at zenith.

- [ ] **Slew during the swing.** Start Open from the Equipment tab with the telescope at zenith, and during the move click a manual slew: the slew **waits** and starts only after the panel finishes. No error.
- [ ] **Park during the swing.** Start Close with the telescope at zenith and click Park during the move: the park starts only after the panel finishes.
- [ ] **Jog during the swing.** Start Open and press a jog (direction) button during the move: the telescope does **not** move, an error toast says "Telescope MoveAxis blocked: flat panel is moving", and NINA keeps running (no crash or shut-down prompt).
- [ ] **Stop during the swing.** A stop (releasing a jog button, or the Stop button) during the move is not blocked.
- [ ] **Cancel mid-swing, then Park.** Run a sequence that opens the cover at zenith, cancel the sequence while the cover is moving, then click Park: the park **waits** until the cover stops reporting moving (Open or Closed), then parks. If the cover stays part-way for 2 minutes, Park is refused with "flat panel still moving after 120 s".
- [ ] **Telescope guard Failed.** If you can force the telescope guard to Failed (for example a NINA build with different internals): the options page shows Telescope guard **Failed**, and every panel Open and Close is **refused** ("telescope guard is not installed"), even at zenith.
- [ ] **Required pier side.** Set the simulator mount to German equatorial. Set Required pier side to West.
  - [ ] Auto-zenith off, telescope at zenith on the East side: Open is **refused** with a pier-side reason. Flip the mount to West: it **moves**.
  - [ ] Auto-zenith on: the telescope slews to zenith ending on the West side, then the panel moves.
  - [ ] Repeat with East, and with Either (any side works).
- [ ] **Closed shutter blocks auto-zenith.** Connect the simulated dome with the shutter closed and auto-zenith on: Open is **refused** ("roof shutter is Closed" or similar) and the telescope does not move. Open the shutter and retry: it works. Repeat with a safety monitor simulator reporting unsafe.
- [ ] **No telescope connected.** Disconnect the telescope, auto-zenith off: Open is **refused** with a "no telescope connected" reason.
- [ ] **Raw command blocked.** From the Advanced API, send an `Action` (or `SendCommandString`) to the flat device: it is **blocked** with a "blocked by Flat Panel Protect" message. Turn on "Allow raw driver commands": the same call reaches the driver. Turn it back off.
- [ ] **Light and brightness are not guarded.** With the telescope away from zenith, the light toggle and brightness control on the Equipment tab still work.
- [ ] **Guard off.** Turn the guard off: Open and Close work from any telescope position, and raw commands pass through. Turn it back on.
- [ ] **Failed panel move.** With auto-zenith on, make the panel fail or stop part-way (disconnect it mid-move): the telescope does **not** slew back, and an error is shown.
- [ ] **Cancel.** With auto-zenith on, cancel the sequence during the zenith slew: the telescope stops where it is and the panel does not move.
- [ ] **Guiding.** Start guiding (PHD2 or the guider simulator), run an auto-zenith Open: guiding stops before the slew and restarts after the return slew (not if the telescope was parked again).
