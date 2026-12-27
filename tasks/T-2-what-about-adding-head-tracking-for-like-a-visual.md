---
id: T-2
title: what about adding head tracking for like a visual mouse and then I use my…
status: done
crew: true
thread: 6b4777c8-f577-4291-9599-077fafd8afb0
created: 2026-12-27T00:34:20.069Z
updated: 2026-12-27T04:13:44.345Z
---

## Description

what about adding head tracking for like a visual mouse and then I use my airpods case for the actual clicking feature just like tapping once on it to click maybe. Use Deepseek and Grok to get it done as fast as possible

## Why

## Unknowns

## Acceptance criteria

## Checklist

- [x] Head movement steers the Windows pointer while Head Mouse is enabled
- [x] A deliberate nod triggers one left click and holds the pointer steady during the nod
- [x] Head Mouse has an opt-in tray control and emergency stop, and safely stops on tracking loss
- [x] Build and self-test cover head movement, nod recognition, and click control
- [x] Document setup and explain the charging-case tap limitation
- [ ] Calibration maps the full head range to the screen with edge-boosted sensitivity
- [ ] Right head tilt with Space held sends one left click (replaces the nod)
- [ ] 0.11.2 released with calibration and tilt click

## Notes

- 2026-12-27T00:34:20.095Z [progress] (you) Started working on this.
- 2026-12-27T00:34:41.511Z [progress] (gpt-6.3-astra) DeepSeek is checking head control for the Windows pointer. Grok is checking whether Windows can detect a single tap on the charging case.
- 2026-12-27T00:36:07.639Z [progress] (gpt-6.3-astra) AirBridge already receives head angles 50 times a second. DeepSeek is building and testing pointer movement. The current app reads case battery data but has no tap input.
- 2026-12-27T00:36:20.429Z [blocker] (gpt-6.3-astra) Grok found no supported Windows signal for a single charging-case tap. A stem press can affect playback. Asking Preston which click method to use while pointer work continues.
- 2026-12-27T00:37:51.926Z [decision] (gpt-6.3-astra) Preston chose a head nod for one left click. Grok is building nod detection with a pause in pointer movement to keep the click on target.
- 2026-12-27T00:39:28.521Z [progress] (gpt-6.3-astra) Pointer movement passed 1,356 automated checks, including tracking gaps and invalid readings. DeepSeek is adding the tray controls and pausing conflicting gestures while head control is on. Live AirPods testing is still outstanding.
- 2026-12-27T00:45:36.521Z [progress] (gpt-6.3-astra) The tray switch and Ctrl+Alt+H stop shortcut are wired. Tracking loss shuts the mode off after half a second. Checks so far used a temporary stand-in while nod detection is being built.
- 2026-12-27T00:46:41.570Z [progress] (gpt-6.3-astra) The Head Mouse guide is written and checked against the tray controls. Nod recognition and the final click connection are still pending.
- 2026-12-27T00:50:33.237Z [progress] (gpt-6.3-astra) Nod detection passed 213 checks, including shakes, shallow dips and bounce. DeepSeek is connecting it to Windows clicks. Grok is reviewing the controls and tracking safeguards.
- 2026-12-27T00:57:41.163Z [progress] (gpt-6-luna) Review found safety issues to resolve before the feature is ready: tracker backlogs can disable head control unexpectedly, quick packet bursts can skip recent poses, and the stop shortcut can fail to register. These are being checked alongside nod-click integration.
- 2026-12-27T01:13:36.870Z [progress] (gpt-6-luna) Finished: Added opt-in Head Mouse control. Head motion steers the pointer and a deliberate nod clicks once while holding the target steady. Added a tray switch, Ctrl+Alt+H stop shortcut, tracking-loss shutdown, tests, and setup notes. Build and self-tests pass. Charging-case taps are unsupported. Committed as 000c9f9; not pushed. Live AirPods testing remains.
- 2026-12-27T01:22:35.512Z [progress] (gpt-6-luna) Preston asked for a build and public release so he can try Head Mouse. Preparing release artifacts and checking the project's release process.
- 2026-12-27T01:36:54.597Z [progress] (gpt-6-luna) Published AirBridge 0.11.0 at https://github.com/pdog47/AirBridge/releases/tag/v0.11.0 with the Head Mouse app and unchanged tracker zip. Verified the release is stable/latest. Head mouse suites and update-feed checks pass; live AirPods testing remains.
- 2026-12-27T01:40:36.913Z [progress] (gpt-6-luna) Preston reports Install and restart refuses to update. Screenshot shows v0.10.0→v0.11.0 found, with message that AirBridge can only replace its own AirBridge.exe. Investigating launch-path and updater behavior.
- 2026-12-27T01:44:44.214Z [progress] (gpt-6-luna) Confirmed live cause: current 0.10.0 is running from Downloads\AirBridge (2).exe. Updater intentionally accepts only an executable named AirBridge.exe. Workaround is to quit, preserve/rename the older AirBridge.exe copy, rename AirBridge (2).exe to AirBridge.exe, relaunch, then install 0.11.0.
- 2026-12-27T02:22:48.563Z [progress] (gpt-6-luna) Preston reports live tracking works, but vertical steering is inverted, nod-click did not register, and leftward range felt limited with only the left bud worn. DeepSeek is diagnosing/fixing vertical sign and nod detection; Grok is checking one-bud range and Space-clutch design.
- 2026-12-27T02:42:36.605Z [progress] (gpt-6-luna) After live feedback, corrected the pitch direction and added Space clutch. Space freezes the pointer, permits a nod click, and releasing Space resumes steering. Controller tests passed 292 checks. Preparing full-suite verification and 0.11.1 release.
- 2026-12-27T02:50:28.797Z [progress] (gpt-6-luna) Release reviewer found existing Head Dial and directional nod consumers still use the old pitch sign. Correcting them before publishing v0.11.1; full AirBridge build and tests will be rerun.
- 2026-12-27T03:05:48.609Z [progress] (gpt-6-luna) Released follow-up AirBridge 0.11.1 at https://github.com/pdog47/AirBridge/releases/tag/v0.11.1 with corrected live pitch direction across Head Mouse, Head Dial, and directional nods. Space now freezes pointer, enables nod click, and release resumes steering. Automated tests pass. Tracker zip unchanged. Full dotnet publish unavailable because SDK is missing; tracker source/package were unchanged and tracker self-test passed.
- 2026-12-27T03:59:00.997Z [decision] (deepseek-v4-pro) Preston asked for a DeepSeek-only follow-up after live testing 0.11.1: (1) calibrate Head Mouse by looking around the screen so AirBridge learns the head range, with higher sensitivity near the edges of that range; (2) the nod click still did not fire live, so replace it with a right head tilt while Space is held. Plan: wave 1 = tilt detector + motion calibration (parallel), wave 2 = controller swap + tray/app wiring (parallel), wave 3 = 0.11.2 release.
- 2026-12-27T04:13:44.345Z [decision] (deepseek-v4-pro) The drone app has no DeepSeek worker available right now (both "deepseek" and "deepseek-v4-pro" were rejected on send). Preston chose: build the fixes in this session instead, since this session runs on DeepSeek. Work proceeds here, not as separate Team-screen workers.

