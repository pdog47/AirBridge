# CaseScroll

Local webcam preview for vertical finger swipes on a stationary AirPods case next to a printed ArUco tag. The window shows simulated wheel ticks, direction, and activation. It does not send mouse, scroll, or keyboard input to Windows.

This folder is separate from the AirBridge app. Nothing here changes that app.

## Setup (Windows)

From this folder. Packages go into `.venv` only.

```
py -3 -m venv .venv
.\.venv\Scripts\python.exe -m pip install -r requirements.txt
.\.venv\Scripts\python.exe -m casescroll.setup_local
```

Or run `.\setup.ps1`, which does those three steps. If Windows blocks the script:

```
powershell -ExecutionPolicy Bypass -File .\setup.ps1
```

Checked on this PC on 2026-12-26:

| Piece | Version |
| --- | --- |
| Python | 3.13.15, 64-bit Windows |
| mediapipe | 1.5.0 (`py3-none-win_amd64`) |
| opencv-contrib-python | 5.1.0.95 (`cv2` reports 5.1.0) |
| numpy | 2.5.5 |

MediaPipe 1.5.0 depends on `opencv-contrib-python`. These three imported together in the local venv. Do not install them into the system Python.

The hand model is Google's float16 Hand Landmarker, bundle version 1:

`https://storage.googleapis.com/mediapipe-models/hand_landmarker/hand_landmarker/float16/1/hand_landmarker.task`

That is the URL used by `google-ai-edge/mediapipe-samples` in `examples/hand_landmarker/python`. Setup checks the local file and downloads it only when `models\hand_landmarker.task` is missing.

- sha256: `fbc2a30080c3c557093b5ddfc334698132eb341044ccee322ccf8bcf3607cde1`
- size: 7,819,105 bytes

Index fingertip tracking uses MediaPipe hand landmark 8 (the index tip in the 21-point hand).

## Print the tag

Open [assets/aruco_4x4_id0_20mm.svg](C:\Users\Prest\AirBridge\experiments\CaseScroll\assets\aruco_4x4_id0_20mm.svg) in Edge or Chrome. Print at 100 percent. Do not use fit to page.

Measure with a ruler:

- the black square is 20 mm
- the scale bar is 20 mm

Keep the white border. It is the quiet zone, one module (20/6 mm, about 3.33 mm) on every side. The printed white square is 20 + 2*(20/6) = 26.67 mm. Crop marks sit outside that white square. The arrow points to where the case goes.

## Desk

Camera looks down. Do not mirror the image.

```
[ tag 20 mm ]  10 mm gap  [ case ]
                           60.6 mm left to right
                           45.2 mm up and down in the image
```

Lay the case so the large face is up. The 45.2 mm axis (Apple's case height) runs up and down in the picture, parallel to the tag's vertical edge. The tag's top edge stays parallel to the case. The case sits to the tag's right.

Those sizes are the MagSafe Charging Case (USB-C) for AirPods Pro 2 from Apple Support, article 111834: height 45.2 mm, width 60.6 mm, depth 21.7 mm. Depth is not the swipe axis. Apple says size can vary. If your case is different, including a Pro 3 case, change `case_width_mm` and `case_height_mm` in [casescroll/config.py](C:\Users\Prest\AirBridge\experiments\CaseScroll\casescroll\config.py). Pro 3 dimensions were not used.

## Run

```
.\run.ps1
.\run.ps1 --camera 1
.\run.ps1 --synthetic
```

`--synthetic` plays a scripted swipe in a window and does not open a camera.

- Q or Esc quits
- closing the window quits
- R re-arms after the tag moves

The preview shows:

- activation on or off
- direction UP, DOWN, or NONE
- ticks this frame and the running total
- a wheel graphic that steps with the total
- the tag outline and the case rectangle
- STOPPED when idle, when tracking is lost, or when the tag moved

## Check the math

Plane +Y points from the tag's first corner toward its fourth. With the tag upright, that is down the image. A finger moving up decreases Y.

```
tick_float += -(plane_y_now - plane_y_previous) / 4 mm
ticks this frame = whole number toward zero
leftover stays for the next frame
```

A 20 mm upward swipe is 20/4 = 5 ticks. The tests check that. The full 45.2 mm case height is 11.3 ticks, so 11 whole ticks plus a remainder.

Slower than 12 mm/s is treated as rest and makes no ticks. Rest, or the finger off the case, for 0.8 s turns activation off.

The tag is the motion sensor. Ticks stop until you press R if the tag shifts more than 8 px, rotates more than 4 degrees, or changes scale by more than 8 percent versus the pose when it was armed.

## Tests

No camera. From this folder:

```
.\.venv\Scripts\python.exe -m unittest discover -s tests -t . -v
```

On 2026-12-26 the local venv ran 22 tests. All passed. No camera was opened.

The tests cover:

- a 20 mm swipe up is +5 ticks, and the same swipe down is -5
- a resting finger and small jitter make no ticks, then idle turns activation off
- a lost fingertip or a lost tag stops ticks and does not invent ticks for the gap
- shifting the tag latches a stop until reset, including a marker drawn into a synthetic image
- the printed black square and the 20 mm scale bar, and crop marks outside the quiet zone
- a generated marker is detected at the size it was drawn
- the model file hash, a blank 640x480 frame returning no hands, and the pinned package versions
- the package source has no OS input APIs

## Limitations

- This checkout did not open a camera and did not use a real hand photo. The blank-frame model load works. A real fingertip on a real case is unverified.
- Movement is judged from the printed tag, not from the edges of the case. If the case slides and the tag stays put, the stop does not fire.
- The case rectangle is the published Pro 2 USB-C case width and height, not a measurement of the case on your desk.
- Ticks exist only in the preview. Nothing is sent to Windows.
- One dropped hand frame ends the stroke. The next motion does not catch up the missing distance.
- After the tag moves, ticks stay off until you press R, even if the tag is still again.
- A very slow swipe, under 12 mm/s, produces no ticks.
- Print scale depends on the printer honoring 100 percent. Measure the bar.
- Google's MediaPipe 1.5.0 notice (PyPI, last modified June 5, 2026) says task images are processed on device and that the Tasks API can send performance metrics. This prototype does not add an upload of its own.
- A second tag with id 0 in view will confuse detection.
- The preview is not mirrored. A mirrored camera would put the case on the wrong side of the tag.
