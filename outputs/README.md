# AirBridge 0.17.18 for Windows 11 x64

## Settings

Home and the tray open at 97% opacity. Use Settings to adjust opacity for the session or open Windows audio settings. High contrast remains fully opaque.

## Automatic ear detection during Air Mouse

Settings → Disable ear detection during Air Mouse enables an experimental WPods device command. The tracker requests off during calibration and steering, then on at stop or shutdown. If the device reported that detection was already off, it leaves that setting alone. If the starting state is unknown, it requests on at the end. Changes to the preference apply next session. The tracker retries a failed restore write on the next connection to the same device. A successful write does not prove that the AirPods applied it. Check AirBridge.stem.txt for ear requests and device reports. Firmware may still suppress out-of-ear squeezes.

AirBridge pauses its local wear-triggered playback and macros during calibration and steering regardless of the device option. Your prior Windows preference is retained.

## Air Mouse

Settings → Reverse Air Mouse left/right changes both the ring and steering within each monitor. H toggles the same saved preference at any calibration step. If the direction changes after learning your grip, use H during review. The ear status distinguishes a request from a reported state.

Aim the same end of the bud at each gold target with your wrist. Keep a fixed grip. For the first three points, follow the targets even if the preview ring is off. The fitted pointer tracks a direction and ignores twist around that direction. Press D for timed capture or Space for manual capture if no squeeze arrives. After calibration, Dwell click can select without a stem press. AirBridge.stem.txt records stem requests, reported wear states, stem-control replies and press codes when available. The last reported wear state may be stale.

Select Air Mouse before starting WPods tracking. The first start can download a 92 MiB tracker from the 0.17.18 release. AirBridge verifies its SHA-256 and caches it under LocalAppData. If unavailable, the existing tracker and media controls remain the fallback. Air Mouse prepares stem notifications before motion and releases them while idle. It re-arms them during calibration and steering and after a primary bud change. Direct counts recognized tracker events independently of capture. Long presses are diagnostic only. The former startup sequence is retried if no motion packet arrives within 2.2 seconds. Out-of-ear reporting depends on the device. Space or timed hold still works for calibration.

The direct report implementation uses protocol information from [MousePods by Matteo Gaudioso](https://github.com/starman-tech/Mousepods/blob/main/airpods_mouse_controller.py), adapted for C# and WPods. See MousePods/LICENSE and MousePods/NOTICE.

Press **A** during calibration for a stricter two-second hold, or **D** for the usual 1.4 seconds. Press the same key again for manual capture. Move between targets and confirm the final review yourself.

The two-second option adapts [MousePods calibration.py](https://github.com/starman-tech/Mousepods/blob/main/calibration.py) by Matteo Gaudioso to a quaternion window across all axes. [License](MousePods/LICENSE) and [notice](MousePods/NOTICE) are embedded in AirBridge.exe.

Use an AirPod in your hand as a Wii Remote-style pointer across every screen. This requires live motion from the bundled WPods tracker. Whether motion continues out of the ear can vary. Try turning the AirPod while watching the ring to check which bud is sending motion.

1. Connect your AirPods, select **Air Mouse** and choose **Start tracker** if needed. Air Mouse does not take over audio: the default output is snapshotted and restored if AirPods claim it while Air Mouse is selected, calibrating, or steering. Hold the AirPod exactly how you will click: pinch grip, index fingertip on the stem, speaker end toward the screens. Tilted in the pinch is fine; keep that same grip throughout calibration.
2. Choose **Calibrate Air Mouse**, then click the bud you are holding or press L or R. Point at the gold center and four corner targets on each monitor in sequence. Hold each aim briefly and squeeze once or press Space. Backspace undoes one capture. Esc cancels without saving.
3. Watch the motion readings as you rotate your wrist. The mint ring follows relative motion immediately. During the first three points on each screen, C centers the preview and V reverses its vertical motion. Neither changes your saved aim. Point directly at gold even if the ring is off. Once the center and two usable corners are recorded, the ring switches to the learned aim. After all targets, test every display and squeeze once or press Space to save. The real mouse stays free until you enable steering. Windows media controls from other devices can also trigger captures and clicks.
4. Choose **Enable Air Mouse**. Squeeze the AirPod stem once to left-click and twice to right-click; a triple squeeze (previous track) middle-clicks. While steering, those squeezes are caught before media apps see them, so music does not toggle; stopping steering releases them. Hold **Space** to freeze the pointer and release to resume absolute aiming. Space also reaches the focused app. Dwell click, Voice click and a regular mouse button also select. Earbud tap and head tilt clicks are disabled in Air Mouse.
5. Press **Ctrl+Alt+H** to stop. Changing modes, losing tracking or changing the display layout also stops steering. Air Mouse starts off each launch.

**If the stem does not register** watch the Presses count for play/pause commands received during calibration. The silent media session uses the AirPods stereo output when it can identify a single matching device. Your Windows default stays unchanged. If the count stays at zero, press Space at each point or press D once to enable automatic capture. Aim steadily for 1.4 seconds per target, moving between points. D toggles this off. Review the result and press Space or squeeze to save.

The tray menu also offers Air Mouse and calibration, which always spans the whole desktop. The saved desktop layout and grip are in `AirBridge.airmouse.txt` beside the app, separate from Head Mouse. A profile saved before 0.17.1 never named its bud and is ignored, so recalibrate once after updating. Every stem squeeze AirBridge receives while steering is logged to `AirBridge.stem.txt` beside the app; if clicks do nothing, check whether squeezes appear there. Recalibrate after changing displays, switching earbuds, or if aiming drifts after restarting tracking. If the guide says it is waiting for motion, check the WPods stream. A bud that stops reporting out of the ear cannot steer.

## Earbud tap (beta)

On Home, start the WPods tracker and check Earbud tap. Leave Head Mouse off to preview. Hold your head still for a moment and lightly tap the outside of one earbud with your finger. Check that the preview count increases once. Try the other earbud if needed. If taps do not register, use another click mode instead of tapping harder.

Enable Head Mouse and aim at an empty part of the desktop first. Pause briefly and tap once for one left click. The pointer holds its position during the impact. Wait at least 650 ms before tapping again. Ctrl+Alt+H stops Head Mouse. Uncheck Earbud tap to leave preview and restore head gestures.

This mode recognizes a quick motion and rebound. A bump or earbud adjustment could look like a tap. No microphone or stem remapping is needed. It starts off each launch and is mutually exclusive with voice and dwell. It requires the bundled tracker with WPods. Results may vary by fit and which earbud is sending motion.

## Voice click

On Home, check Voice click to listen through the Windows default microphone. This uses the local US English Windows speech recognizer. Listening stays on while Home is hidden and while steering is stopped. Uncheck Voice click, say “stop listening”, enable Dwell click or exit AirBridge to release the mic. Voice starts off each launch. A separate USB or built-in mic is recommended because WPods stops tracking when AirPods call audio activates.

After enabling voice, say “start tracker”, wait for motion, then say “start mouse”. Aim, settle briefly and say “mouse click” for a left click. Allow “click” also accepts the single word, with more risk of false clicks from speech or nearby audio. Try on an empty desktop first. Say “stop mouse” to stop steering. A moving pointer, stale signal, held mouse button, Space or modifier can block a click.

For WPods calibration, say “calibrate screens”, then “next point” at each target or “cancel calibration” to exit. Start the mouse after finishing. Space and Esc still work.

## Head Mouse

On Home, choose Start tracker, Calibrate screens, then Enable Head Mouse. With WPods and multiple screens, press Space at each of nine targets. The last four measure the upper and lower edges of the side screens. Existing five-point profiles still load. Recalibrate once for the new side corrections.

Precision mode smooths small movements. Dwell click is optional and starts off each run. Set Hover for to 0.5–5 seconds (default 1.5). After steering starts, move more than 28 pixels, then stay within 18 pixels of a point. A green ring around the pointer fills before a single left click. Brief movement within 28 pixels pauses progress for up to 250 ms. Move farther to cancel or move more than 28 pixels after clicking to rearm. A manual mouse move, tracking interruption, held mouse button, modifier or Space cancels the countdown. Test on an empty part of the desktop first. Ctrl+Alt+H stops Head Mouse. AirBridge.pointer.txt stores precision and delay.

Head Mouse moves the Windows pointer with your head. Hold Space to freeze the pointer, tilt your head right and back to send one left click, then release Space to steer again. It is opt-in for each run: the tray menu has Head Mouse (off), the setting is not saved, and it starts off after every restart.

Before turning it on, have a tracker sending OpenTrack data to 127.0.0.1 port 4242, the same stream Head Dial uses. In Gestures & macros, use Start tracker, or turn on Local head tracker and leave another sender running. Enable live macros can stay off. Head Mouse turns on Local head tracker by itself when needed. It will not start while port 4242 is closed, no tracker samples have arrived in the last half second, Head Dial is open, a simulated or desk test is running, or Ctrl+Alt+H is already in use.

To enable, face forward, then right-click the tray icon and choose Head Mouse (off). It changes to Head Mouse (on), and the tray text adds Head Mouse on. Calibrate first: with a saved range, steering is absolute, so where you look inside your calibrated frame is where the pointer goes. The pointer glides there and stops; there is no momentum and no tail. The Gaze range control in Gestures & macros sets how much of your calibrated sweep maps onto the screen: 100% uses the whole captured range, and lower values (say 50%) put the whole screen on half the neck travel, so the pointer keeps up with natural eye-head movement instead of craning. The setting is saved with your preferences. Recalibrating by looking only at the screen corners, not your full neck sweep, tightens the range the same way. Without a calibration, steering is relative: the first sample after enabling is neutral and moving your head from that resting pose pushes the pointer, like a trackpad. Left and right follow yaw minus roll with WPods, or roll only with another OpenTrack sender. Look up to move the pointer up and look down to move it down; up and down follow pitch. To recenter while Head Mouse stays on, use Recenter in Gestures & macros, or turn Head Mouse off and on again while facing forward. Ctrl+Alt+H stops Head Mouse. When Head Mouse is already off, Ctrl+Alt+H does nothing and does not reset gestures or the hold. If another program owns Ctrl+Alt+H, Head Mouse stays off and AirBridge says so.

Hold Space to freeze the pointer and get ready to click. The pointer holds its point; if a quick right swing already slipped the pointer, it steps back to where the pointer was before that swing. With Space held, a right head tilt and back sends one left click at the held point. Another tilt can click again once the detector resets. Release Space to steer again. Any tilt still in progress on release is cancelled and does not click, and steering resumes from where your head rests then without a jump. Space is read as a normal key, so the program you are typing in still receives it.

WPods calibration pauses steering. Press Esc to cancel. The profile is saved in AirBridge.headmouse.desktop.txt beside the app. Recalibrate after display layout changes. External trackers retain the six-second sweep.

While Head Mouse is on, the tilt, double nod, shake, nod down and nod up shortcuts are paused, so a movement is not also a gesture. Wear-sensor actions stay separate. Head Mouse and Head Dial do not run together. Turning on Head Mouse closes Head Dial, and Head Dial will not open while Head Mouse is on.

Head Mouse turns itself off if tracker samples pause for more than half a second, tracking is lost or turned off, the tracker type changes, or a simulated or desk test starts. Nothing resumes it on its own; turn it on again from the tray menu.

There is no case tap. The camera is optional and off by default: check Camera tracker (yaw) in Gestures & macros and Head Mouse steers left and right from an external OpenTrack sender's yaw (for example the OpenTrack webcam/neuralnet tracker) instead of the bundled tracker's roll. OpenTrack's face tracker reports a right turn as positive yaw, opposite to the AirPods convention, and AirBridge flips that so the pointer follows your nose; if another camera tracker comes out inverted, invert yaw in OpenTrack's Mapping window. Gestures and Head Dial keep the raw stream. This is the quick way to compare how much of the tracking delay comes from the AirPods chain: run the same calibrated range against the webcam sender and against the bundled tracker.

While Head Mouse is on, AirBridge requests a 10 ms polling interval. Calibrated steering filters small horizontal and vertical movements independently. Each axis has a speed limit of four screen spans per second or 3500 pixels per second, whichever is faster. A delayed sample can use at most 40 ms of that movement budget.

Live AirPods tracking and left and right steering have been tried on hardware. The Space hold, the right tilt click, the calibration range and the gaze steering are covered by simulated checks only. Check that the pointer follows your gaze edge to edge, calibrate once, then hold Space and try one deliberate right tilt before relying on it.

## Head Dial

Right-click the tray icon and choose Head Dial demo first. The wheel turns through the commands on its own. A highlighted choice stays on the wheel and is marked not sent, so volume and playback stay as they are.

Live mode needs a tracker already sending OpenTrack data to 127.0.0.1 port 4242. In Gestures & macros, use Start tracker, or turn on Local head tracker and leave another sender running. Enable live macros can stay off. Head Dial uses that same UDP socket. Face forward when the wheel opens. The first sample is center. If port 4242 is closed or no samples arrive, the tray says tracking is unavailable and the other head macros stay off.

Ctrl+Alt+D toggles the live wheel. The tray item is Head Dial (Ctrl+Alt+D). If another program already owns that shortcut, AirBridge says so. Open the live wheel from the tray menu.

Hold a look for 800 ms to choose once. A move under about 12 degrees does nothing. Return near center before the next choice. A gap longer than half a second drops the hold and does not choose.

Six wedges run clockwise from the top: volume up, next track, play/pause, volume down, previous track, and mute. Look up for volume up, up and right for next track, straight right for play/pause, down for volume down, down and left for previous track, and straight left for mute. The clockwise edge of a wedge belongs to the next command.

Left and right move one wedge. From a blank wheel, Right starts on Next track and Left starts on Mute. Up jumps to volume up. Down jumps to volume down. Enter, Space, or a click chooses. In live mode that sends the matching Windows media key.

Esc hides the wheel. Clicking another window hides it too. Press Ctrl+Alt+D again to close live mode.

If the tracker is quiet, the arrow keys, Enter, and a click still choose on the live wheel and still send the media key. Use the demo when you want the wheel with nothing sent. While the wheel is open, tilt, nod, and shake stay off so one motion is not also a macro. Wear-sensor actions stay separate. Head Dial does not change speaker or microphone routing.

Head Dial uses the same live pitch sign as Head Mouse, so look up is up and chin down is down. AirPods motion for the wheel itself was not rechecked on hardware. A bad or stale sample cannot choose. One hold chooses once. The demo never sends keys.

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

This copy is 0.17.7 (`Updates.Current` in Updates.cs). Home and the tray menu include Check for updates. The check reads https://api.github.com/repos/pdog47/AirBridge/releases/latest over HTTPS and sends no token. Another official URL is one HTTPS address on its own line in AirBridge.release.url beside AirBridge.exe.

The published 0.9.1 app cannot install a file. Quit that copy and replace `AirBridge.exe` by hand. That manual step happens once.

On 0.10.0 and later, Check for updates offers Install and restart for a newer official build. Install takes the release asset named `AirBridge.exe`. It continues only when that file's SHA256 matches the digest GitHub publishes, and the file is an AirBridge assembly at that version. It then replaces this copy and starts it again. A second asset, including `AirBridge-Tracker.zip`, is not installed. Two files both named `AirBridge.exe`, a digest mismatch, or a non-HTTPS link is refused. The optional tracker zip is a separate download. Extract it beside `AirBridge.exe`. If an update fails, the reason is shown in a message box the next time AirBridge starts; the same text is written to `AirBridge.update.error` beside the exe, or under LocalAppData when the install folder refuses writes.

When the release lists more than one file, the update window does not fill a direct download link. Open the release page for the tracker zip. Install and restart still uses `AirBridge.exe`.

