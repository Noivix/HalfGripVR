# Release test report — 1.0.0 graphical installer candidate

Evidence: user reports across the development conversation, source-package comparison, ZIP integrity checks. RC1 binary package was supplied by the user. RC2 color correction was reported working. The supplied RC2 SteamVR session log dated 2026-11-26 records 17,384 submitted frames, 42 empty frames and zero XR errors at the last periodic statistics entry. Runtime color profile updates are recorded. This is a single session, not a measured FPS benchmark or proof of long-run stability.

## Confirmed by user testing
- VR view, head/controller tracking, spatial cabin and scale/calibration.
- Clear VR/Retro, steering and H-pattern shifting, throttle/brake, weapon interactions, reticle.
- VR menu, Russian localization, controller pointer and upgrade drag/drop.
- Drone camera/steering, haptics, glove styling, optional cabin geometry.
- Steering lock fix (0.27). RC2 color correction.

## Source/package verification
- All C# and C++ runtime files are byte-identical to the delivered RC2 archive.
- Installer and exporter use the same 1.0.0 package manifest version.
- No proprietary game DLL, personal config, logs or compiled binaries in the source archive.
- ZIP integrity checked after creation.

## Graphical installer verification
- User supplied the final 1.0.0 Windows x64 package. ZIP integrity and the two DLL hashes match its manifest.
- The Windows x64 EXE was cross-compiled. Embedded archive and DLL bytes are checked against the supplied binary package. No gameplay code was rebuilt or modified.
- Installer itself remains untested on Windows; no claim of clean-install success.

## Pending
- Install the final binary archive (without compilers), launch, update, remove and verify retained settings.
- Long-session stability, independent runtime tests, remaining weapon/equipment/transmission combinations.
- Review licenses and game terms before public posting. SteamVR remains experimental; no guaranteed performance claims.
