# AirBridge

Windows 11 x64 tray app for AirPods. [Controls and tracker notes](outputs/README.md).

## Build from a clean checkout

Use Windows PowerShell or PowerShell 7 with the .NET 9 SDK and Windows .NET Framework 4.x. Close an existing AirBridge instance before building.

    .\Build-All.ps1
    .\outputs\AirBridge.exe

The tracker is a separate console process. Its modified GPL-3.0-only source, license and upstream notes are in [TrackerSource](outputs/TrackerSource). The app and tracker use local UDP on port 4242. No driver installation is part of this build.

## Release 0.11.1

Head Mouse ships in this version, with Head Dial from 0.10.0. This patch fixes up and down steering to match live tracker pitch and adds a Space hold: hold Space to freeze the pointer, nod once to click there, then release Space to steer again. Head Dial and the nod down / nod up gestures now use the same live pitch sign. People still on [v0.9.1](https://github.com/pdog47/AirBridge/releases/tag/v0.9.1) quit AirBridge and replace `AirBridge.exe` by hand once. That build only opens a download page. Official builds from 0.10.0 on use Check for updates, then Install and restart. Install uses the asset named `AirBridge.exe`, and only when its SHA256 matches the digest GitHub publishes for that asset. Other files on the release are not installed.

`Build-All.ps1` is the local release build. There is no pack script and no GitHub Actions workflow. The public release has two files: `AirBridge.exe`, and the optional `AirBridge-Tracker.zip`. Extract the zip beside the exe so `Tracker\aap-headtracker.exe` sits next to it. Leave out `AirBridge.Test.exe`, preferences, logs, and `work`. The tracker binary is GPL-3.0-only. Keep its source in `outputs/TrackerSource`.

## Current handoff

- Keep AirPods playback and Yeti Orb recording as the defaults. AirPods recording is a temporary user choice.
- Home, tray and routing live in outputs/AirBridge.cs and Home.cs. Gestures are in Macros.cs. Tracker.cs starts and stops the receiver. WPodsTransport.cs connects to a local WPods service if present.
- Tested the simulated nod and the private WPods pipe simulator. AirPods Pro 3 (A3064) delivered live yaw, pitch and roll over WPods using --start-format devmotion6 (service 16). The default Max 2 profile returned zero samples. AAP Head Tracker upstream only confirms Max 2. The MagicAAP driver is absent. Keep Secure Boot on.
- Next checks include sleep/resume and longer sessions. Do not install a Bluetooth service as part of a normal build or test. WPods replaces the native adapter binding. [Reviewed WPods source](https://github.com/FPNDev/wpods/tree/30dc36db1c45aa4dbdfea1dbe67354eba6bac6ef).
- Preferences, local hardware inventories, binaries, logs, SDK and third-party checkouts stay outside Git.

## WPods preflight

Release v0.4.5 has the same service and installer source as the reviewed checkout. Realtek 0BDA:B85C passed initial playback and motion tests on one PC. The service reinitializes Realtek radios after sleep. The automatic guard and uninstaller attempt native-driver restoration, but [issue 62](https://github.com/FPNDev/wpods/issues/62) documents a timeout on a different Realtek adapter. WPods 0.4.5 is installed on the test PC. Secure Boot remains enabled.

The original PC has a verified recovery archive in ignored work/Realtek-Recovery.zip, including the signed driver export and saved audio routes. It is machine-specific and unavailable to a fresh clone. Before a live trial verify a usable non-Bluetooth keyboard and mouse, an offline copy of the archive and an actual Windows recovery checkpoint. Recheck input, playback, microphone and sleep/resume after any changes. Keep Secure Boot enabled.
