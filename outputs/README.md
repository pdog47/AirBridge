# AirBridge 0.9 for Windows 11 x64

## Hold to gesture

Start tracker and check Enable live macros. F8 is reserved system-wide while enabled. Hold it still for a beat (160 ms), then perform a gesture and return to neutral before releasing. One action per press, 3.5 seconds maximum. Let go and press again for another gesture. Choose F1 through F11 to change the key. Changing it disarms macros. An unavailable key prevents arming. Live macros start off.

The hold requirement applies to head movement only. Ear removal and insertion actions follow the live checkbox separately. Test buttons run explicitly. Desk test disables live macros for up to a minute and counts possible triggers without sending them. It leaves macros off. Compare desk counts and deliberate movements before adjusting sensitivity.

## AAP Head Tracker

Open Gestures & macros. Check AAP reads the interface status. Windows error 50 means Windows exposes a service but cannot open it with this driver setup. Test simulated nod exercises the bundled tracker and receiver without opening Bluetooth. It disarms live macros. It cannot verify physical gestures.

Start tracker requires either WPods.Aap (default) or MagicAAP (uncheck Use WPods service). The WPods option does not install WPods. Its service requires adapter takeover and is running on the test PC. Check AAP checks pipe availability only. A single Bluetooth pairing named AirPods is required for that option. Another client may own the channel. AirBridge never closes other clients. The implementation follows FPNDev/wpods commit 30dc36d, src/WPods.Service/Protocol.cs. Tracker\aap-headtracker.exe wpods-test exercises a private simulator only. The WPods path uses devmotion6 service 16 and local UDP 4242. Live motion was verified on A3064. Use Recenter while facing forward and wait half a second before moving. With WPods on Pro 3, tilt uses yaw plus roll and shake uses yaw minus roll. The sensitivity setting scales the tilt threshold by 0.55 and the shake swing by 0.75. Each tilt must return toward neutral. Shake requires two direction reversals. Double nod uses two pitch rises and falls within 1.55 seconds. Each must move at least 35% of the angle setting, with a 6 degree minimum. At the default 20 degrees this is 7 degrees per stroke. Pro 3 (A3064) has not been verified by the upstream author. Face forward for calibration. Verify the angles before enabling live macros. Stop tracker requests graceful shutdown. Closing the editor hides it. Use Stop tracker or exit AirBridge to stop the bridge. No driver is bundled.

TrackerSource contains FIocker/aap-head-tracker at 767bbd37b93979084bdcc3e4dc9b9f13c72f82ce, GPL-3.0-only, with AirBridge changes on 2026-12-26 for stdin cancellation, simulated double nod and the optional WPods pipe transport. See TrackerSource/LICENSE and https://github.com/FIocker/aap-head-tracker. Rebuild from outputs using .NET SDK 9 with the tracker stopped.

    dotnet publish TrackerSource -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o Tracker

## Controls
Choose Gestures & macros in Home or the tray menu. Test runs the chosen action immediately even when live macros are off. Custom shortcuts target the focused program. Click the shortcut field and press a combo with Ctrl or Alt, a function key, or Page Up / Page Down. For Handy choose the same key configured for Transcribe in Handy. Preferences are per PC. Preferences are saved beside the executable. Live macros and tracker listening reset to off on restart.

To use the existing wear sensor, assign Remove one bud or Put it back and enable live macros. Either assignment replaces normal pause/resume while armed. For a harmless first test try Show Home. Both wear triggers need AirPods selected for playback.

For another local motion source, leave the bundled tracker stopped. AirBridge does not read head pose directly from Bluetooth or install drivers. Turn on Local head tracker and send OpenTrack UDP data to 127.0.0.1 port 4242, six little-endian doubles in order X Y Z yaw pitch roll, angles in degrees. Center the source first. Start neutral for at least 200 ms. Tilt then center, nod twice, or turn both ways and center within 1.55 seconds. Default threshold is 20 degrees. Reverse left and right assignments if your tracker reverses roll. Review detected gestures before enabling live macros. Any local sender can supply pose data when listening.

Start at sign-in and connecting when both buds are inserted are optional. The latter may take audio from another device. Battery alerts trigger at 10% or below. Neither noise-mode switching from Windows nor a motion driver is included.

## Updates

Home and the tray menu include Check for updates. The check is one read-only HTTPS GET. It does not download, replace files, install, elevate, or send a token. The embedded version string is Updates.Current in Updates.cs (currently 0.6; this README titles the build 0.9). The default address is https://api.github.com/repos/pdog47/AirBridge/releases/latest for origin https://github.com/pdog47/AirBridge.git. To use a different official URL, put one HTTPS address on its own line in AirBridge.release.url beside AirBridge.exe. A GitHub release uses the tag, the release page, and a download link only when that release has one file. Any other URL can return {"version":"0.7","notes":"https://...","download":"https://..."}. Open release notes and Open download page only open those HTTPS links.

