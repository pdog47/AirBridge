# AirBridge

Windows 11 x64 tray app for AirPods. [Controls and tracker notes](outputs/README.md).

## Build from a clean checkout

Use Windows PowerShell or PowerShell 7 with the .NET 9 SDK and Windows .NET Framework 4.x. Close an existing AirBridge instance before building.

    .\Build-All.ps1
    .\outputs\AirBridge.exe

The tracker is a separate console process. Its modified GPL-3.0-only source, license and upstream notes are in [TrackerSource](outputs/TrackerSource). The app and tracker use local UDP on port 4242. No driver installation is part of this build.

## Current handoff

- Keep AirPods playback and Yeti Orb recording as the defaults. AirPods recording is a temporary user choice.
- Home, tray and routing live in outputs/AirBridge.cs and Home.cs. Gestures are in Macros.cs. Tracker.cs starts and stops the receiver. WPodsTransport.cs connects to a local WPods service if present.
- Tested the simulated nod and the private WPods pipe simulator. Physical AirPods Pro 3 motion is unverified. AAP Head Tracker upstream only confirms Max 2. The MagicAAP driver is absent. Keep Secure Boot on.
- Next milestone is a reversible Realtek compatibility test. Do not install a Bluetooth service as part of a normal build or test. WPods replaces the native adapter binding. [Reviewed WPods source](https://github.com/FPNDev/wpods/tree/30dc36db1c45aa4dbdfea1dbe67354eba6bac6ef).
- Preferences, local hardware inventories, binaries, logs, SDK and third-party checkouts stay outside Git.
