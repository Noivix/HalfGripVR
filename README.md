# Half Grip VR

> **Publication status / Статус публикации:** Documentation is online. Source files and release downloads are not yet uploaded. Please wait for the installer to appear in Releases; the automatic GitHub source archives are not installers. / Документация опубликована. Исходники и установочные файлы пока загружаются; дождитесь появления установщика в Releases.

**An unofficial, game-specific PCVR mod for Half Grip. Drive with your hands, not a mouse.**

[Русское руководство](README_RU.md) · [English guide](README_EN.md) · [Compatibility](COMPATIBILITY.md) · [Changelog](CHANGELOG.md)

> **1.0.0 — graphical installer candidate.** The runtime code is based on the user-tested RC2 Color build. Final Windows x64 DLLs have been built and verified against their manifest. The new graphical installer still needs a clean Windows installation test. Do not use the GitHub automatic source ZIP as a prebuilt installer.

Half Grip VR brings the game's distinctive one-hand driving mechanics into room-tracked PCVR. It is built specifically for Half Grip using a custom OpenXR / Direct3D 11 backend, BepInEx and Harmony integration. No universal VR injector is required. An original copy of the supported [Half Grip demo](https://store.steampowered.com/app/4163270/Half_Grip/) is required.

## Features

- Stereo rendering, 6DoF head and controller tracking, adjustable seating and world scale.
- Physical steering and gear shifting; analog throttle and brake; spatial interactions with installed equipment.
- In-game weapon interactions and spatial reticle; adjustable equipment and ammo positions, shared or per-weapon profiles.
- Optional 3D gloves, pixel-style fabric, cabin details and gear lever shaft; haptic feedback.
- Clear VR and Retro graphics; optional gamma, brightness, contrast and experimental linear-to-sRGB conversion with independent runtime profiles.
- Drone third-person driving camera, controller-operated game menus, upgrade drag-and-drop, English/Russian VR settings.
- Local settings, backup and removal scripts, diagnostic export.

## Requirements and compatibility

| Setup | Status |
|---|---|
| Windows 11 x64, Direct3D 11 | User-tested |
| Half Grip Demo 0.419 (exact supported assembly hash) | User-tested |
| Quest 3 + Virtual Desktop / VDXR | Recommended, user-tested |
| SteamVR OpenXR | Experimental; successful sessions but crashes reported |
| Other headsets, multiplayer, other game builds | Not verified |

Some optional equipment and transmission variants still require gameplay testing. No built-in OBS mirror is included. No FPS or broad headset compatibility guarantee is made.

## Installation

Download **HalfGripVR-Setup.exe** from the release assets when published.

1. Install the supported Half Grip demo in Steam and close it.
2. Run the installer; select the folder containing `HalfGrip.exe` if it is not detected.
3. Click **Install / update mod**, approve official dependency downloads, and wait for completion.
4. Connect your headset, select VDXR in Virtual Desktop Streamer, then click **Launch VR**.
5. Open **VR SETTINGS** to choose your language, calibrate seating and configure the mod.

No Visual Studio, compilation or manual DLL copying is needed. The game is not included. Windows x64, PowerShell 5.1 and an active OpenXR runtime are required; internet is needed for missing official dependencies. The EXE is unsigned: verify its origin and SHA-256. Alternatively, use the prebuilt `HalfGripVR_1.0.0_Windows_x64.zip` (`Install.cmd`, then `LaunchVR.cmd`).

Contributors can build using `Build_Release.cmd` with Windows developer tools. See the [English guide](README_EN.md), [Russian guide](README_RU.md), and [installer build guide](installer/README.md).

## Basic controls (right-handed default)

| Action | Control |
|---|---|
| Grab vehicle controls or equipment | Right Grip |
| Use held item | Right Trigger, where supported |
| Throttle / brake | Left stick up / down |
| Drone steering | Left stick left / right in drone mode |
| Pause | Left Y (right B for left-handed default) |
| Menu pointer / click / drag | Dominant controller / Trigger / hold Trigger |
| Recenter | F8 or Home; secondary Grip + Trigger hold with stick neutral |

All routine calibration can be performed in the VR settings menu. Start seated, pause if uncomfortable, and use a clear play area.

## Support and known limitations

Report the game version, mod version, headset, runtime, reproduction steps and sanitized diagnostics. Run `CollectLogs.cmd` from the binary ZIP after closing the game; review the archive before sharing. See [test report](TEST_REPORT.md) and [third-party notes](THIRD_PARTY.md).

This is an unofficial fan modification, not affiliated with or endorsed by the game's developer. Half Grip and its assets belong to their respective owners. No original game files are distributed here. The project's own license is not yet selected; do not treat the source as licensed for redistribution until the author specifies terms. Review game terms and dependency licenses before publishing.

**Project author:** Noivi. Developed with ChatGPT assistance.

---

## Half Grip VR — по-русски

Неофициальная PCVR-модификация Half Grip: полноценное стереоизображение, физический руль и КПП, виртуальные руки, управление оборудованием, графические настройки, вибрация и меню внутри шлема. Основная проверенная конфигурация — Quest 3 с Virtual Desktop / VDXR. SteamVR пока экспериментален.

[Подробная инструкция на русском](README_RU.md) включает установку, настройки, управление, обновление, удаление и решение проблем. Финальные DLL собраны; графический установщик ожидает контрольной установки на Windows. Для обычных игроков достаточно EXE: выбрать папку игры, установить мод и запустить VR.
