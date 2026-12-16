# Release checklist (1.0.0)

Work through it in order. Nothing is published until the owner says so.

## 1. Gates (the owner)

- [ ] Plan 3 Task 11: the in-game drive with the Windows app passed.
- [ ] A calibration is in the map package (`package ... --calibration <calibration.json>`).
- [ ] `data/playable-area.json` is no longer the provisional rectangle; a new map package is built
      (`out\acevo-mapdata-<v>.zip`) and its `mapdata-<v>` release is ready.
- [ ] The map package is version 12 (with the background): `2026.12.16-1` or a newer one built after the gates above.
      Earlier packages (version 11) are refused by every app of this release.
- [ ] The Android app was checked on a real phone during a drive.

## 2. Build

```
powershell -File build-installer.ps1
```
→ `installer\Output\AcEvoGpsSetup-1.0.0.exe` (with the newest `out\acevo-mapdata-*.zip`).

In `C:\Users\User\ACEVO-GPS`:

```
gradle -p android assembleDebug
copy android\app\build\outputs\apk\debug\app-debug.apk acevo-gps-1.0.0.apk
powershell -File sync-web.ps1 -Check
```

All tests:

```
dotnet test
node --test "web/test/*.test.mjs"
gradle -p android testDebugUnitTest
```

## 3. Publish (only on the owner's word)

```
gh repo create johnevansau320/AC-EVO-GPS-ANDROID --public --source C:\Users\User\ACEVO-GPS
git -C C:\Users\User\ACEVO-GPS-Win push origin main
git -C C:\Users\User\ACEVO-GPS push -u origin main
gh release create mapdata-<v> out\acevo-mapdata-<v>.zip --repo johnevansau320/AC-EVO-GPS-WIN --title "Map data <v>"
gh release create v1.0.0 installer\Output\AcEvoGpsSetup-1.0.0.exe --repo johnevansau320/AC-EVO-GPS-WIN --title "AC EVO GPS 1.0.0" --notes-file <notes>
gh release create v1.0.0 acevo-gps-1.0.0.apk --repo johnevansau320/AC-EVO-GPS-ANDROID --title "AC EVO GPS for Android 1.0.0" --notes-file <notes>
```

The `main` branches are the plan branches merged first. Release notes: the "What it does" and install parts of each README.
