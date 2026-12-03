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
- [ ] Turn the guard off: the "Slew to zenith automatically" checkbox is greyed out. Turn it back on.
- [ ] If you can force a failed install (for example a NINA build with different internals): the line reads **Failed** in red and a "guard NOT active" error notification appears.

## How to read the items below

"Refused" means: the panel does not move, the cover state does not change, NINA shows an error saying why (altitude too low, no telescope, and so on), and a sequence step fails. "Moves" means the panel opens or closes with no error.

"Auto-zenith ON" items assume: guard on, "Slew to zenith automatically" on, dome or roof not connected (or open), and safety monitor not connected (or safe).

## B. Auto-zenith OFF

### Start: parked (telescope simulator parked)

- [ ] **Equipment tab** (Equipment > Flat Device: click Open, then Close): Open and Close are **refused**; the telescope does not move.
- [ ] **Sequencer Open/Close Cover** (sequence with an Open Cover step then a Close Cover step): Open and Close are **refused**; the telescope does not move.
- [ ] **Auto Exposure Flat** (sequence with an Auto Exposure Flat step; it moves the cover itself): Open and Close are **refused**; the telescope does not move.
- [ ] **Trained Flat** (sequence with a Trained Flat step): Open and Close are **refused**; the telescope does not move.
- [ ] **Flat Wizard** (Imaging > Flat Wizard, run it): Open and Close are **refused**; the telescope does not move.

### Start: tracking (telescope slewed to a target, tracking on)

- [ ] **Equipment tab** (Equipment > Flat Device: click Open, then Close): Open and Close are **refused**; the telescope does not move.
- [ ] **Sequencer Open/Close Cover** (sequence with an Open Cover step then a Close Cover step): Open and Close are **refused**; the telescope does not move.
- [ ] **Auto Exposure Flat** (sequence with an Auto Exposure Flat step; it moves the cover itself): Open and Close are **refused**; the telescope does not move.
- [ ] **Trained Flat** (sequence with a Trained Flat step): Open and Close are **refused**; the telescope does not move.
- [ ] **Flat Wizard** (Imaging > Flat Wizard, run it): Open and Close are **refused**; the telescope does not move.

### Start: stationary (telescope unparked, tracking off, well below zenith)

- [ ] **Equipment tab** (Equipment > Flat Device: click Open, then Close): Open and Close are **refused**; the telescope does not move.
- [ ] **Sequencer Open/Close Cover** (sequence with an Open Cover step then a Close Cover step): Open and Close are **refused**; the telescope does not move.
- [ ] **Auto Exposure Flat** (sequence with an Auto Exposure Flat step; it moves the cover itself): Open and Close are **refused**; the telescope does not move.
- [ ] **Trained Flat** (sequence with a Trained Flat step): Open and Close are **refused**; the telescope does not move.
- [ ] **Flat Wizard** (Imaging > Flat Wizard, run it): Open and Close are **refused**; the telescope does not move.

### Start: at zenith

- [ ] Slew the telescope to zenith (altitude within 1 degree of 90). Equipment tab Open and Close **move** the panel and the telescope does not move.
- [ ] Same for the sequencer Open Cover / Close Cover, Auto Exposure Flat, Trained Flat and the Flat Wizard: all **move** with no error.

## C. Auto-zenith ON

### Start: parked (telescope simulator parked)

- [ ] **Equipment tab** (Equipment > Flat Device: click Open, then Close): Open and Close **move**; the telescope unparks, slews to zenith, the panel moves, then the telescope parks again.
- [ ] **Sequencer Open/Close Cover** (sequence with an Open Cover step then a Close Cover step): Open and Close **move**; the telescope unparks, slews to zenith, the panel moves, then the telescope parks again.
- [ ] **Auto Exposure Flat** (sequence with an Auto Exposure Flat step; it moves the cover itself): Open and Close **move**; the telescope unparks, slews to zenith, the panel moves, then the telescope parks again.
- [ ] **Trained Flat** (sequence with a Trained Flat step): Open and Close **move**; the telescope unparks, slews to zenith, the panel moves, then the telescope parks again.
- [ ] **Flat Wizard** (Imaging > Flat Wizard, run it): Open and Close **move**; the telescope unparks, slews to zenith, the panel moves, then the telescope parks again.

### Start: tracking (telescope slewed to a target, tracking on)

- [ ] **Equipment tab** (Equipment > Flat Device: click Open, then Close): Open and Close **move**; the telescope slews to zenith, the panel moves, then the telescope slews back to the same RA/Dec and tracking resumes.
- [ ] **Sequencer Open/Close Cover** (sequence with an Open Cover step then a Close Cover step): Open and Close **move**; the telescope slews to zenith, the panel moves, then the telescope slews back to the same RA/Dec and tracking resumes.
- [ ] **Auto Exposure Flat** (sequence with an Auto Exposure Flat step; it moves the cover itself): Open and Close **move**; the telescope slews to zenith, the panel moves, then the telescope slews back to the same RA/Dec and tracking resumes.
- [ ] **Trained Flat** (sequence with a Trained Flat step): Open and Close **move**; the telescope slews to zenith, the panel moves, then the telescope slews back to the same RA/Dec and tracking resumes.
- [ ] **Flat Wizard** (Imaging > Flat Wizard, run it): Open and Close **move**; the telescope slews to zenith, the panel moves, then the telescope slews back to the same RA/Dec and tracking resumes.

### Start: stationary (telescope unparked, tracking off, well below zenith)

- [ ] **Equipment tab** (Equipment > Flat Device: click Open, then Close): Open and Close **move**; the telescope slews to zenith, the panel moves, then the telescope returns to its old altitude/azimuth with tracking still off.
- [ ] **Sequencer Open/Close Cover** (sequence with an Open Cover step then a Close Cover step): Open and Close **move**; the telescope slews to zenith, the panel moves, then the telescope returns to its old altitude/azimuth with tracking still off.
- [ ] **Auto Exposure Flat** (sequence with an Auto Exposure Flat step; it moves the cover itself): Open and Close **move**; the telescope slews to zenith, the panel moves, then the telescope returns to its old altitude/azimuth with tracking still off.
- [ ] **Trained Flat** (sequence with a Trained Flat step): Open and Close **move**; the telescope slews to zenith, the panel moves, then the telescope returns to its old altitude/azimuth with tracking still off.
- [ ] **Flat Wizard** (Imaging > Flat Wizard, run it): Open and Close **move**; the telescope slews to zenith, the panel moves, then the telescope returns to its old altitude/azimuth with tracking still off.

## D. Other behaviour

- [ ] **Slew during the swing.** Make the panel move slowly (or use a long move), start Open from the Equipment tab with the telescope at zenith, and try a manual slew, Park and Unpark during the move: each is **blocked** with an error. After the move finishes, slews work again.
- [ ] **Stop during the swing.** A stop (MoveAxis with rate 0) during the move is not blocked.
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
