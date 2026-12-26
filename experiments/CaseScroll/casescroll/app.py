"""Webcam preview. This process does not inject pointer or scroll events."""

import argparse
import time

from .config import MODEL_PATH, Config
from .geometry import case_center_px
from .session import Session


def run_live(camera_index: int) -> int:
    import cv2

    from .detect import FingerTracker, TagDetector, choose_tip
    from .preview import WINDOW, render

    if not MODEL_PATH.exists():
        print(f"Missing model file: {MODEL_PATH}")
        print("Run setup.ps1 first.")
        return 1

    cfg = Config()
    session = Session(cfg)
    tags = TagDetector(cfg.marker_id)
    tracker = FingerTracker(MODEL_PATH)
    cap = cv2.VideoCapture(camera_index, cv2.CAP_DSHOW)
    if not cap.isOpened():
        cap.release()
        cap = cv2.VideoCapture(camera_index)
    if not cap.isOpened():
        tracker.close()
        print(f"Could not open camera {camera_index}.")
        return 1

    cap.set(cv2.CAP_PROP_FRAME_WIDTH, 1280)
    cap.set(cv2.CAP_PROP_FRAME_HEIGHT, 720)
    print("CaseScroll preview only. This window does not move the mouse or send scroll input.")
    print("Q or Esc quits. Closing the window quits. R re-arms after the tag moves.")
    started = time.perf_counter()
    try:
        while True:
            ok, frame = cap.read()
            if not ok:
                print("Camera stopped returning frames.")
                return 1
            now = time.perf_counter() - started
            corners = tags.detect(frame)
            tip = choose_tip(tracker.tips(frame, now), case_center_px(corners, cfg))
            point = None if tip is None else (tip.x, tip.y)
            result = session.step(now, corners, point)
            cv2.imshow(WINDOW, render(frame, result))
            key = cv2.waitKey(1) & 0xFF
            if key in (ord("q"), ord("Q"), 27):
                return 0
            if key in (ord("r"), ord("R")):
                session.reset(corners)
            try:
                visible = cv2.getWindowProperty(WINDOW, cv2.WND_PROP_VISIBLE)
            except cv2.error:
                return 0
            if visible < 1:
                return 0
    finally:
        cap.release()
        tracker.close()
        cv2.destroyAllWindows()


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(
        description="CaseScroll local preview. No OS pointer or scroll input."
    )
    parser.add_argument("--camera", type=int, default=0, help="Camera index. Default 0.")
    parser.add_argument(
        "--synthetic",
        action="store_true",
        help="Play a scripted swipe in a window. Does not open a camera.",
    )
    args = parser.parse_args(argv)
    if args.synthetic:
        from .synthetic import play_scripted

        return play_scripted()
    return run_live(args.camera)
