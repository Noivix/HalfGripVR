# Half Grip VR 1.0.0 — user guide
Unofficial game-specific PCVR mod for Half Grip. Project author: Noivi; developed with ChatGPT. Gameplay source is unchanged from user-tested RC2 Color. The final 1.0.0 Windows x64 binaries have been built. A single-file graphical installer is available for testing; its clean Windows installation has not yet been verified.

## Compatibility
Windows x64, D3D11, Half Grip Demo 0.419 (exact audited game assembly SHA-256). Primary user-tested setup: Quest 3 with Virtual Desktop / VDXR. SteamVR is experimental: it launched and allowed recording, but stability is not established. Other headsets, multiplayer and newer game builds are unverified.

## Installation (recommended)
1. Install the compatible Half Grip demo via Steam and close the game.
2. Download `HalfGripVR-Setup.exe` from this project's release assets. Do not download GitHub's automatic source ZIP if you only want to play.
3. Run the installer. It attempts to find the game automatically; otherwise select the folder containing `HalfGrip.exe` using Browse. Choose EN/RU as needed.
4. Click **Install / update mod** and approve official dependency downloads if prompted. Wait for the success message. The mod's prebuilt DLLs are embedded in the EXE; no compiler or Visual Studio is needed.
5. Connect the headset, select VDXR in Virtual Desktop Streamer and click **Launch VR** in the same window. The installer does not change your OpenXR runtime.
6. In the game, open **VR SETTINGS** to calibrate seating, hands, graphics and language. Start seated and in a clear play area.

Requires Windows x64 and built-in Windows PowerShell 5.1. Initial installation requires internet if BepInEx 5.4.23.3 and Khronos OpenXR Loader 1.1.47 are missing. The original game is not included. Unsupported game builds are rejected. The EXE is unsigned: check SHA-256 and the download source; do not disable security software. Graphical setup is cross-compiled and pending a real Windows clean-install test.

**Alternative:** extract the entire `HalfGripVR_1.0.0_Windows_x64.zip`, run `Install.cmd`, then `LaunchVR.cmd`. It contains the same mod binaries and does not require compilation.

## Controls
Dominant grip grabs wheel, shifter, weapon and equipment; trigger performs supported game actions. Secondary stick controls throttle/brake, and steering in drone mode. Secondary Y (B for left-handed default) toggles pause; pointer trigger clicks or holds to drag upgrades. F8/Home recenters; F11 toggles Clear VR/Retro; F3 opens VR settings. Ctrl+arrows adjusts seating; Ctrl+Page Up/Down adjusts height; Ctrl+plus/minus adjusts scale. All previous RC2 hotkeys remain available.

## Color correction
VR SETTINGS > COLOR contains independent VDXR, SteamVR and Other profiles. Auto selects based on active runtime; manual profile selection does not change the system runtime. Disabled by default. BRIGHT enables gamma 1.6; RESET restores unmodified output. Test experimental Linear-to-sRGB independently with gamma 1, brightness 0 and contrast 1. Correction affects submitted eye images and potentially the runtime mirror; it does not change system brightness or swapchain format. No built-in streaming window.

## Update, removal and rollback
Close the game before updating. Reinstall over the old version; settings (including color profiles) are retained and dated mod DLL/config backups created under HalfGripVR-backups. Installation attempts rollback of mod files on replacement failure; newly installed BepInEx remains. The **Remove mod** button (or `RemoveMod.cmd` in the ZIP) removes the mod DLLs only, retaining settings, BepInEx and saves. Restore the previous binary package or backed-up DLLs/config with the game closed.

## Diagnostics
The graphical installer’s **Installer logs** button opens its local working folder under LocalAppData. For game diagnostics, run `CollectLogs.cmd` from the separately downloaded Windows_x64 ZIP or collect `BepInEx/LogOutput.log` and Unity `Player.log` manually. Review for private paths before sharing. Enable VerboseSceneDiagnostics in the Diagnostics config section for detailed reporting when needed; it can add overhead.

## Developer build
Run Build_Release.cmd (or Install_Experimental_VR.cmd) from the source archive. Requires Windows .NET Framework C# compiler and MSVC x64/Windows SDK. The script builds, installs and exports dist/HalfGripVR_1.0.0_Windows_x64.zip. The RC2 Color startup label is retained intentionally to identify the unchanged tested core. Do not distribute proprietary game files or private configurations.

## Test status
See TEST_REPORT.md and COMPATIBILITY.md. RC2 color correction was confirmed by the user. The latest RC2 SteamVR session recorded 17,384 submitted frames and zero OpenXR errors at the final periodic sample; final graphical/binary clean install, long-run stability and some equipment variants remain unverified. Review game terms and dependency licenses before public distribution.

## Troubleshooting
| Symptom | Suggested action |
|---|---|
| VR does not start | Connect the headset first, select VDXR in Virtual Desktop Streamer and use Launch VR in the installer (or LaunchVR.cmd in the ZIP). |
| Unsupported game build | Do not bypass the hash check; wait for an updated mod. |
| Incorrect seating | Face forward, press F8/Home, then adjust seat offsets in CAMERA. |
| Hard to grab an item | Adjust reach, hand orientation or equipment placement in VR SETTINGS. |
| Dragging an upgrade fails | Hold Trigger throughout the movement. Ctrl+F5 switches the pointer backend. |
| Dark image | Select the runtime's COLOR profile; test one correction at a time. |
| SteamVR crash | Return to the tested VDXR setup. SteamVR remains experimental. |
| Flat hand in recordings | The original desktop window is not the VR mirror. Use external runtime capture if available. |

## Additional keyboard shortcuts
| Shortcut | Action |
|---|---|
| Ctrl+1 / 2 / 3 / 4 | Hands / dominant hand / secondary hand / original hand visibility |
| Ctrl+5/6, 7/8, 9/0 | Wrist pitch, yaw, roll; hold Shift for 1-degree steps |
| Ctrl+H / Ctrl+R | Aim or Grip direction / reset angles |
| Ctrl+G / E / B | Interactions / equipment / weapons |
| Ctrl+J/K | Grab reach; hold Shift for weapon reach |
| Ctrl+P / I / N/M | Pedals / invert / dead zone |
| Ctrl+T | Spatial reticle |
| Ctrl+Shift+F2 | Shared or per-weapon layout profiles |
| F4 / Ctrl+F4 / Ctrl+Shift+F4 | Menu image / pointer / settings orientation |
| F5 / Ctrl+F5 | VR menu / drag backend |
| Ctrl+F12 | Diagnostic eye capture |

Use VR SETTINGS for routine adjustments. Some shortcuts depend on game or XR focus.
