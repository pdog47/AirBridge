# AirBridge accessibility handoff

## Earbud tap update · 0.15.0

An optional finger tap on the earbud shell can now trigger one left click for people who can reach their ear. It is separate from the charging case, stem press, voice and dwell controls. During one 24-second Pro 3 test, six light taps produced six distinct motion impulses. Replaying that input through a simulated cursor gave six paired clicks at each tested polling interval. Everyday false positives and other wearers remain unverified. Use the preview first. This does not change the microphone experiment below.

## Earlier AirPods-only investigation

**Paused at [v0.14.0](https://github.com/pdog47/AirBridge/releases/tag/v0.14.0).** The goal is to let someone who can move their head and speak control a Windows PC using only AirPods. Head steering is usable on the test setup. Voice control with the AirPods' own microphone is still experimental. The simultaneous microphone and motion tests did not change the published app or tracker.

## What works today

On **Home**, choose **Start tracker**, **Calibrate screens**, then **Enable Head Mouse**. Precision mode helps with small targets. For hands-free clicking, choose dwell or voice. Both start off each launch. Try an empty part of the desktop first.

- **Dwell** needs no microphone. A green ring fills around the pointer. Hover time is adjustable from 0.5 to 5 seconds. Small movements within 18 pixels count toward the click. Brief excursions up to 28 pixels pause progress for up to 250 ms. Move more than 28 pixels after a click to rearm.
- **Voice** uses the Windows default microphone and the offline US English recognizer. Use a separate microphone with the released tracker. Say “mouse click” at a settled pointer. The shorter “click” is optional because similar words produced false matches in testing.
- **Stopping** uses “stop mouse” or Ctrl+Alt+H. Voice listening continues when steering stops or Home is hidden. Say “stop listening” to release the microphone. See the [full controls](../outputs/README.md) for spoken calibration and other commands.

## What changed and why

| Release | What we learned |
| --- | --- |
| [0.12.0](https://github.com/pdog47/AirBridge/releases/tag/v0.12.0) | Gaps between Windows displays could cause the app to mistake a cursor correction for manual movement. We separated head turns from tilt clicks, mapped the desktop around the primary screen and projected the pointer onto visible pixels. The tester reported that this made the mouse usable across monitors. |
| [0.13.0](https://github.com/pdog47/AirBridge/releases/tag/v0.13.0) | Looking right placed the pointer too high. Nine-point calibration added upper and lower targets on both sides. We added precision smoothing and adjustable dwell, and moved the main controls to Home. |
| [0.14.0](https://github.com/pdog47/AirBridge/releases/tag/v0.14.0) | The original dwell bar kept restarting with small head movements. We added the ring and movement tolerance, plus offline voice commands for tracking, calibration, clicking and stopping. |

The [speech benchmark](../tests/VoiceBench.cs) recognized 39 of 40 synthesized “mouse click” commands in one run. Recognition used about 0.11 CPU seconds for 63 seconds of generated audio. This does not measure live microphone overhead or accuracy with different voices. The WPods event parser we checked exposed case battery information but no usable case-tap event. Case clicking remains unresolved.

## AirPods microphone and motion tests

We tested AirPods Pro 3 (A3064) on Windows 11 with WPods, DEVMOTION6 service 16 and a requested 50 Hz rate. An isolated diagnostic kept the motion channel open during Windows Hands-Free audio. It counted audio frames and motion samples without saving audio, changing the default microphone or driving the pointer.

| Start order | Observation |
| --- | --- |
| Motion first, then microphone | 79 decoded poses in the initial 2.3 seconds including startup calibration. Once audio was flowing, we saw 4–6 decoded poses per second alongside audio frames. |
| Microphone first, then request 50 Hz motion | The raw motion stream still delivered about 5 packets per second. The decoder needs 25 samples to calibrate, so usable poses took roughly five seconds after motion began. |

**Both streams ran together.** The slower rate was already visible in incoming motion packets. Changing start order did not restore 50 Hz. We did not verify spoken clicks through the AirPods mic, long-session reliability or whether the rate limit comes from firmware, Windows, the adapter or WPods.

### Why the released app still stops

1. [WPodsTransport.cs](../outputs/TrackerSource/WPodsTransport.cs) throws when the WPods pipe reports Hands-Free audio starting (message 0x03, value 1). The WPods service's separate microphone conflict check concerns AAP mic commands (0x58). The tracker sends motion commands (0x17). Preserve the microphone protections.
2. [HeadMouseController.cs](../outputs/HeadMouseController.cs) rejects gaps over 150 ms in the voice-click history. At 5 Hz, normal gaps are about 200 ms. [Macros.cs](../outputs/Macros.cs) also checks the age of the newest pose. Dwell resets after 160 ms, and the [calibration guide](../outputs/AirBridge.cs) expects four samples in 240 ms. All need review for slow input.

An isolated timing simulation accepted three steady poses spaced 180–320 ms apart while keeping the newest pose at most 150 ms old. It rejected 340 ms spacing, stale data, too few samples and movement. This was a simulation only. The local experiments were in ignored `work/duplex/` and are unavailable in a fresh clone.

## Where to resume

1. Investigate whether WPods' stereo microphone path can coexist with the tracker's AAP connection. The service allows one AAP client per device. Do not assume a second client can share it.
2. If Hands-Free remains the viable path, test a separate low-rate mode for calibration, steering, dwell and voice. Interpolation may smooth visual movement. Only real sensor samples should establish freshness or authorize a click.
3. Validate on hardware with consent and a reliable way to stop. Check false clicks, speech accuracy, small targets, cross-screen travel, microphone transitions, tracking loss and recovery. Verify that someone can complete setup and recover without pressing a key.
4. Plan delivery for both components. The in-app updater replaces `AirBridge.exe` only. A tracker change also needs an updated tracker package and clear installation or migration steps.
