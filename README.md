# AirBridge

Windows 11 x64 tray app for AirPods. [Controls and tracker notes](outputs/README.md).

[Accessibility progress and AirPods-only test findings](accessibility/README.md)

## Build from a clean checkout

Use Windows PowerShell or PowerShell 7 with the .NET 9 SDK and Windows .NET Framework 4.x. Close an existing AirBridge instance before building.

    .\Build-All.ps1
    .\outputs\AirBridge.exe

The tracker is a separate console process. Its modified GPL-3.0-only source, license and upstream notes are in [TrackerSource](outputs/TrackerSource). The app and tracker use local UDP on port 4242. No driver installation is part of this build.

## Release 0.17.11

Air Mouse adds optional two-second steady capture (A) alongside the existing D shortcut. See [instructions and MousePods attribution](outputs/README.md).

## Release 0.17.10

Corrected vertical movement in the initial calibration preview. V reverses it for other grips. The guide shows the number of play/pause presses received and listens for Windows app commands. When available, the silent media session uses the AirPods stereo output. If the stem sends no command, press D to capture targets by holding still.

## Release 0.17.9

A mint ring now follows wrist movement from the first live sample on each monitor. During the first three points it shows approximate movement. Aim at gold even if the ring is off. Press C to center the provisional ring without changing any captures. The pointer stays free throughout calibration.

## Release 0.17.8

Air Mouse now learns five positions on each physical display. Choose your AirPod before aiming, then squeeze once or press Space at each gold target. The guide keeps the Windows cursor free and shows live motion and a separate aim ring. Recalibrate once to replace your old wrist profile. See [Air Mouse setup](outputs/README.md#air-mouse).

## Release 0.17.7

Air Mouse gets a Wii-remote feel: One Euro adaptive smoothing eats pinch-grip tremor at rest without lagging fast sweeps, in calibration and steering. Capture no longer demands statue-still: poses are a robust average of the last ~450 ms, tremor is accepted, and the guide ring/status show when you are steady enough for Space. The calibration preview no longer shows a vertical direction before the down pose is captured (a tilted pinch can read pitch inverted, which taught an upside-down pose); corner verification now says point AT the target and ignore the ring, and bottom-right must land within an eighth of the desktop.

## Release 0.17.6

Air Mouse calibration preview can no longer pin itself in a corner: the preview baseline settles over the first samples after choosing a bud (skipping the pickup moment), preview gains are softer, and a ring saturated at an edge for over 2.5 seconds auto-recenters. The guide shows live raw yaw/pitch/roll and motion state for diagnosing a wrong-bud stream.

## Release 0.17.1

Air Mouse no longer steals audio: selecting Air Mouse, calibrating, or steering snapshots the default output and restores it if AirPods claim it, so TV audio stays put. Calibration now starts by choosing the Left or Right AirPod (separate saved profile per bud; older profiles without a bud are ignored), the guide is transparent outside the primary monitor so other screens stay visible, and a final corner check flips any inverted axis so pointing bottom-right lands bottom-right. Hold the bud in your clicking pinch grip, fingertip on the stem, tilted is fine, same grip for every pose.

## Release 0.17.0

Air Mouse now points across every monitor, not just one. Calibration spans the whole Windows desktop, outlines each screen during the aim test, and projects the pointer onto visible pixels across gaps between displays. Recalibrate once after updating; a profile saved for a single screen is ignored on multi-monitor setups. While Air Mouse steers, squeezing the AirPod stem left-clicks and a double squeeze right-clicks (the play/pause and next-track commands are caught before media apps see them, and released when steering stops). Squeeze diagnostics land in `AirBridge.stem.txt` beside the app.

## Release 0.16.1

Air Mouse now learns three comfortable wrist poses, then lets you tune horizontal and vertical sensitivity while testing each corner. Choose Calibrate Air Mouse to use the new pointing model.

Opening AirBridge again brings Home back from the tray. The title bar shows the running version. Install and restart checks only AirBridge settings, so unrelated files in Downloads no longer delay the restart. The fix takes effect for updates started from 0.16.1 onward.

## Release 0.16.0

Choose **Air Mouse** on Home to point with an AirPod in your hand. [Setup and calibration](outputs/README.md#air-mouse) cover the live Windows cursor, five targets, and the final aim test. Head Mouse retains its own profile.

## Release 0.15.0

Home now offers Earbud tap (beta) for WPods. Preview a light tap on the earbud shell with Head Mouse off, then enable steering to use taps as left clicks. See [setup and limitations](outputs/README.md).

## Release 0.14.0

Voice click uses the local Windows US English recognizer. Enable it on Home and say “mouse click” with the pointer settled. The [command list and microphone notes](outputs/README.md) cover hands-free calibration and stopping. Dwell click now uses a green ring around the pointer and tolerates brief movement.

## Release 0.13.0

Home now has tracker, calibration, Head Mouse, precision, dwell click and Head Dial controls. Audio controls opens the listening and ear detection settings. For improved vertical alignment on side displays, run Calibrate screens again. See the [pointer settings](outputs/README.md) for dwell timing and cancellation.

## Release 0.12.0

With WPods running, choose Calibrate Head Mouse in the tray. Turn your head toward each of five targets and press Space when steady. The guide covers the primary center and the outer edges of the Windows desktop. Turn Head Mouse on after calibration. Recalibrate after changing display layout. Camera mode remains optional.

## Release 0.11.9

No behavior changes. This build exists to exercise Install and restart end to end on a real machine: update to it with the button, and if anything fails the next launch says exactly why.

## Release 0.11.8

Install and restart got hardened. The old copy now exits hard once the update helper has the replacement in hand, so a form that refuses to close can no longer make the helper wait out its 45 seconds and leave the old version running. And any failure a past update left behind now shows in a message box on the next launch, with the error also written under LocalAppData when the install folder refuses writes (for example controlled folder access on Downloads). Install this one by hand one last time; from here the button either works or tells you exactly why it did not.

## Release 0.11.7

The camera tracker's left and right were mirrored on the test webcam: OpenTrack's face tracker reports a right turn as positive yaw, opposite to the AirPods convention, so looking left moved the pointer right. Camera tracker (yaw) now flips that, and the pointer follows your nose. If another camera tracker ever comes out inverted, invert yaw in OpenTrack's Mapping window instead.

## Release 0.11.6

Head Mouse gets a Gaze range control in Gestures & macros: the percent of your calibrated sweep that maps onto the screen. At 100% the full captured range reaches edge to edge; lower it (say 50-60%) and half the neck travel crosses the whole screen, so the pointer keeps up with natural eye-head movement instead of craning. The setting is saved with your preferences. Recalibrating by looking only at the screen corners, not your full neck sweep, tightens the range the same way.

## Release 0.11.5

Head Mouse steering got snappier: the glide lag dropped from 70 ms to 20 ms, the glide speed cap rose from 1200 to 3500 pixels per second, and the target dead zone tightened from 6 to 4 pixels, so crossing a 1920 px screen takes about half a second instead of over one and a half. There is also a Camera tracker (yaw) checkbox in Gestures & macros: stop the bundled tracker, send any OpenTrack stream (for example the OpenTrack webcam/neuralnet tracker) to UDP 4242, check the box, and Head Mouse steers left and right from the sender's yaw. Use it to compare how much of the delay comes from the AirPods chain.

## Release 0.11.4

Calibrated steering is now absolute: your calibrated head range maps onto the screen, so where you look is where the pointer goes. It glides there and stops, with a pixel dead zone against resting jitter and no momentum, no tail, and no craning. Uncalibrated steering stays relative, like a trackpad. The Space clutch and the right tilt click are unchanged.

## Release 0.11.3

Calibrate Head Mouse now works before the mode is on, the way it should have from the start. Leave Head Mouse off, choose Calibrate Head Mouse from the tray, look all around your screen for a few seconds (the pointer stays put), then turn Head Mouse on. The stored range rescales steering to the full screen with edge gain. Steering, calibration and the tilt click are otherwise unchanged from 0.11.2.

## Release 0.11.2

Head Mouse gets a calibration pass and a new click gesture. Choose Calibrate Head Mouse from the tray while Head Mouse is on, then look all around your screen for a few seconds; the app stores your head range in `AirBridge.headmouse.txt` beside the exe and rescales steering so full travel reaches the whole screen, with extra gain near the edges. The click is now a right head tilt: hold Space to freeze the pointer, tilt your head right and back to click there, then release Space to steer again. The nod click is gone.

## Release 0.11.1

Head Mouse ships in this version, with Head Dial from 0.10.0. This patch fixed up and down steering to match live tracker pitch and added a Space hold with a nod click. People still on [v0.9.1](https://github.com/pdog47/AirBridge/releases/tag/v0.9.1) quit AirBridge and replace `AirBridge.exe` by hand once. That build only opens a download page. Official builds from 0.10.0 on use Check for updates, then Install and restart. Install uses the asset named `AirBridge.exe`, and only when its SHA256 matches the digest GitHub publishes for that asset. Other files on the release are not installed.

`Build-All.ps1` is the local release build. There is no pack script. Pushing a `v*` tag runs `.github/workflows/release.yml`, which builds on a Windows runner, runs the self-tests, and publishes the release. The public release has two files: `AirBridge.exe`, and the optional `AirBridge-Tracker.zip`. Extract the zip beside the exe so `Tracker\aap-headtracker.exe` sits next to it. Leave out `AirBridge.Test.exe`, preferences, logs, and `work`. The tracker binary is GPL-3.0-only. Keep its source in `outputs/TrackerSource`.

## Current handoff

- Keep AirPods playback and Yeti Orb recording as the defaults. AirPods recording is a temporary user choice.
- Home, tray and routing live in outputs/AirBridge.cs and Home.cs. Gestures are in Macros.cs. Tracker.cs starts and stops the receiver. WPodsTransport.cs connects to a local WPods service if present.
- Tested the simulated nod and the private WPods pipe simulator. AirPods Pro 3 (A3064) delivered live yaw, pitch and roll over WPods using --start-format devmotion6 (service 16). The default Max 2 profile returned zero samples. AAP Head Tracker upstream only confirms Max 2. The MagicAAP driver is absent. Keep Secure Boot on.
- Next checks include sleep/resume and longer sessions. Do not install a Bluetooth service as part of a normal build or test. WPods replaces the native adapter binding. [Reviewed WPods source](https://github.com/FPNDev/wpods/tree/30dc36db1c45aa4dbdfea1dbe67354eba6bac6ef).
- Preferences, local hardware inventories, binaries, logs, SDK and third-party checkouts stay outside Git.

## WPods preflight

Release v0.4.5 has the same service and installer source as the reviewed checkout. Realtek 0BDA:B85C passed initial playback and motion tests on one PC. The service reinitializes Realtek radios after sleep. The automatic guard and uninstaller attempt native-driver restoration, but [issue 62](https://github.com/FPNDev/wpods/issues/62) documents a timeout on a different Realtek adapter. WPods 0.4.5 is installed on the test PC. Secure Boot remains enabled.

The original PC has a verified recovery archive in ignored work/Realtek-Recovery.zip, including the signed driver export and saved audio routes. It is machine-specific and unavailable to a fresh clone. Before a live trial verify a usable non-Bluetooth keyboard and mouse, an offline copy of the archive and an actual Windows recovery checkpoint. Recheck input, playback, microphone and sleep/resume after any changes. Keep Secure Boot enabled.
