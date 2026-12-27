# SolidWorksFreeCam

A 64-bit C# add-in for the SOLIDWORKS 2026 part and assembly viewport. Menu enables a temporary perspective camera initialized from the current view. Movement is relative to its eye and heading. The add-in creates no model features or saved cameras.

## Install on Windows

1. Save your work and close SOLIDWORKS 2026.
2. In the GitHub release, download **SolidWorksFreeCam-1.0.2-x64.msi** under **Assets**. Double-click it, select **Install**, approve the Windows administrator prompt, and choose **Finish**.
3. Open SOLIDWORKS and go to **Tools > Add-Ins**. Check **SolidWorksFreeCam** in the **Active** column. Check **Start Up** too if you want it available every time.
4. Connect your controller in Xbox-compatible mode. Open a part or assembly, click the modeling area, center the sticks, and tap **Menu** (three horizontal lines). Try moving with the left stick and looking with the right.

Click **Settings** in the flight info window to customize the controls. A [printable quick start](installer/QuickStart.txt) is included in the release and installed beside the add-in.

**Requirements:** 64-bit Windows, desktop SOLIDWORKS 2026, an XInput-compatible controller, and administrator approval for installation. Setup uses the API libraries from the local SOLIDWORKS installation. The current community installer is unsigned.

**Remove:** Close SOLIDWORKS, open **Windows Settings > Apps > Installed apps**, find **SolidWorksFreeCam**, and choose **Uninstall**. Personal preferences are kept for later use.

**Earlier source install:** Use the original project's elevated 64-bit Windows PowerShell command, `powershell -NoProfile -ExecutionPolicy Bypass -File .\register.ps1 -Uninstall`, before switching to the MSI. To keep a custom profile, copy its `bin\FreeCam.ini` into `%LOCALAPPDATA%\SolidWorksFreeCam\FreeCam.ini`.


## Controls

| Control | Action |
| --- | --- |
| Left stick | Strafe and fly forward/back along the viewing direction |
| Right stick | Look right/left and up/down around the camera eye |
| LT / RT | Continuous left / right roll; pressure sets rate up to the configured roll speed |
| LB / RB | Snap to the next lower / higher multiple of 30° (from 38°, LB goes to 30°, RB to 60°) |
| Click left / right stick | Toggle fine movement / fine look independently at 20% speed. Click again to restore. |
| D-pad down / up | Move toward the bottom / top of the viewport, following camera bank and pitch; defaults to 35% of full stick speed |
| D-pad right | Hold for faster movement |
| X | Select the face under the crosshair and glide toward it; analog input interrupts the approach |
| View (overlapping squares) | Tap for a fitted isometric reset; hold 0.65 seconds for settings and preview |
| A | Fit the model and resume flying |
| Y | Return to a fitted isometric view and resume flying |
| Menu | Enter or leave the temporary camera view |

The add-in uses the first connected XInput slot. After enabling or returning from another app, center the analog controls once to resume movement. After a disconnect or viewport switch, press Menu to enable again. Exit any named camera view before enabling. Look follows the current viewport right and up axes, including camera roll.

Click **Settings** in the movable **FreeCam flight info** window, or hold View in a part or assembly. Click **Hide** to tuck the window away while flying. To restore it, click the SolidWorksFreeCam icon in the Windows notification area (check the hidden icons arrow), or hold View and enable **Show flight info window** under **Movement**. The info window shows flight state, controller connection, roll angle and both precision modes. Under **Movement**, toggle **Show flight info window** to hide or restore it. Under **Movement**, adjust translation speed, D-pad speed (% of stick), look and roll rates, deadzones, smoothing, or crosshair visibility. Under **Controls**, change button bindings, swap sticks or triggers, or invert horizontal and vertical look independently. Assigning an occupied button swaps the two actions. With **Live viewport preview** checked, try the draft settings on the model beside the window. **Save** writes them to `%LOCALAPPDATA%\SolidWorksFreeCam\FreeCam.ini`. **Cancel** discards the settings edits. Closing settings ends preview flight if flight was previously off.

## Verify on your hardware

1. Connect the G7 Pro in Xbox-compatible PC mode. Bring SOLIDWORKS to the foreground and check that the flight info window says **Controller connected**.
2. Activate the add-in and open a part with a hole or an assembly with a near and a far edge. Press Menu and release it. Check the status bar. Leave the sticks centered for five seconds and check for drift.
3. Strafe off-center. Use only the right stick to turn away from the model, then look back. The eye should stay where you strafed. Push the left stick forward past a nearby edge and check that it slides past faster than distant geometry. Pitch up and move forward to check that travel follows your gaze.
4. Try light and full trigger pressure. Hold one bumper and verify it stops on the next 30° mark and stays there until pressed again. Click each stick to compare fine and normal speeds. Aim at a visible face and tap X to select and approach it; aim into empty space to check that the eye stays put. Press A after flying off-model and Y after tilting. Check that both recover a fitted view. Press Menu again and verify that the sticks stop moving the view.
5. Re-enable. Hold a stick while switching to another app, then switch back with it still held. Movement should resume only after centering and moving again. Unplug while flying, reconnect, center, and press Menu. Check there is no jump. Switch documents and verify the new viewport requires Menu.
6. Disable and unload the add-in. Confirm ordinary mouse navigation works and that the document has no new camera features.

From a source build, to repeat the automated viewport test, run `.\bin\CameraProbe.exe`. It opens SOLIDWORKS, uses a uniquely named read-only temporary copy of the installed shaft sample, checks camera state and projected points, then closes and deletes the copy. It can leave SOLIDWORKS open. See [the camera probe](tests/CameraProbe.cs) for the individual checks.

## Build a GitHub release

From the source directory, run `powershell -NoProfile -ExecutionPolicy Bypass -File .\installer\package.ps1` in 64-bit Windows PowerShell on a SOLIDWORKS 2026 machine. The script builds the current source with the installed .NET Framework compiler and packages it using Windows Installer and MakeCab. The working development DLL can stay loaded.

Attach **release/SolidWorksFreeCam-1.0.2-x64.msi** and **release/QuickStart.txt** to the GitHub release. Users only need the MSI. Before publishing, use a clean SOLIDWORKS 2026 test PC to install, activate, save settings from a standard Windows account, and uninstall from Installed apps.
