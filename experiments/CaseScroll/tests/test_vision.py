import hashlib
import importlib.metadata
import math
import re
import sys
import unittest

import cv2
import numpy as np

from casescroll.config import ASSET_SVG, MODEL_BYTES, MODEL_PATH, MODEL_SHA256, PINNED
from casescroll.detect import FingerTracker, TagDetector, Tip, choose_tip, index_extended
from casescroll.preview import render
from casescroll.session import Session
from casescroll.taggen import build_svg, marker_bits, marker_image, write_svg


class _Point:
    def __init__(self, x, y):
        self.x = x
        self.y = y


def _hand(tip, pip, wrist=(0.0, 0.0)):
    points = [_Point(0.0, 0.0) for _ in range(21)]
    points[0] = _Point(*wrist)
    points[6] = _Point(*pip)
    points[8] = _Point(*tip)
    return points


class TagTests(unittest.TestCase):
    def test_marker_modules_and_print_scale(self):
        bits = marker_bits()
        self.assertEqual(len(bits), 6)
        self.assertTrue(all(bits[0]))
        self.assertTrue(all(bits[-1]))
        self.assertTrue(all(row[0] and row[-1] for row in bits))

        svg = build_svg()
        path = write_svg()
        self.assertEqual(path, ASSET_SVG)
        self.assertEqual(path.read_text(encoding="utf-8"), svg)
        self.assertIn("Print at 100 percent", svg)
        self.assertIn("20 mm", svg)

        blacks = [
            tuple(float(value) for value in match)
            for match in re.findall(
                r'data-black="1" x="([0-9.]+)" y="([0-9.]+)" width="([0-9.]+)" height="([0-9.]+)"',
                svg,
            )
        ]
        self.assertGreater(len(blacks), 10)
        min_x = min(item[0] for item in blacks)
        max_x = max(item[0] + item[2] for item in blacks)
        min_y = min(item[1] for item in blacks)
        max_y = max(item[1] + item[3] for item in blacks)
        self.assertAlmostEqual(max_x - min_x, 20.0, delta=0.02)
        self.assertAlmostEqual(max_y - min_y, 20.0, delta=0.02)

        quiet = re.search(
            r'id="quiet" x="([0-9.]+)" y="([0-9.]+)" width="([0-9.]+)" height="([0-9.]+)"',
            svg,
        )
        self.assertIsNotNone(quiet)
        qx, qy, qw, qh = [float(part) for part in quiet.groups()]
        self.assertAlmostEqual(qw, 20.0 + 2.0 * (20.0 / 6.0), delta=0.02)
        self.assertAlmostEqual(min_x - qx, 20.0 / 6.0, delta=0.02)
        self.assertAlmostEqual(min_y - qy, 20.0 / 6.0, delta=0.02)

        bar = re.search(
            r'id="scale-bar" x1="([0-9.]+)" y1="([0-9.]+)" x2="([0-9.]+)" y2="([0-9.]+)"',
            svg,
        )
        x1, y1, x2, y2 = [float(part) for part in bar.groups()]
        self.assertAlmostEqual(x2 - x1, 20.0, delta=0.01)
        self.assertAlmostEqual(y2, y1, delta=0.01)

        def outside_gap(x, y):
            dx = 0.0 if qx <= x <= qx + qw else (qx - x if x < qx else x - (qx + qw))
            dy = 0.0 if qy <= y <= qy + qh else (qy - y if y < qy else y - (qy + qh))
            if dx == 0.0 and dy == 0.0:
                return 0.0
            return math.hypot(dx, dy)

        crops = re.findall(
            r'data-crop="1" x1="([0-9.-]+)" y1="([0-9.-]+)" x2="([0-9.-]+)" y2="([0-9.-]+)"',
            svg,
        )
        self.assertEqual(len(crops), 8)
        for raw in crops:
            x1, y1, x2, y2 = [float(part) for part in raw]
            self.assertGreaterEqual(outside_gap(x1, y1), 1.0)
            self.assertGreaterEqual(outside_gap(x2, y2), 1.0)

    def test_generated_marker_is_detected_at_its_size(self):
        side = 160
        marker = marker_image(side)
        canvas = np.full((side + 80, side + 80), 255, np.uint8)
        canvas[40 : 40 + side, 40 : 40 + side] = marker
        found = TagDetector().detect(cv2.cvtColor(canvas, cv2.COLOR_GRAY2BGR))
        self.assertIsNotNone(found)
        span = math.hypot(found[1][0] - found[0][0], found[1][1] - found[0][1])
        self.assertAlmostEqual(span, side, delta=2.0)

    def test_detected_tag_shift_latches_movement(self):
        side = 120

        def scene(x):
            marker = marker_image(side)
            image = np.full((360, 420), 255, np.uint8)
            image[40 : 40 + side, x : x + side] = marker
            return cv2.cvtColor(image, cv2.COLOR_GRAY2BGR)

        detector = TagDetector()
        first = detector.detect(scene(40))
        same = detector.detect(scene(40))
        moved = detector.detect(scene(120))
        self.assertIsNotNone(first)
        self.assertIsNotNone(same)
        self.assertIsNotNone(moved)
        session = Session()
        still = session.step(0.1, first, None)
        self.assertEqual(still.state, "LOST")
        self.assertNotEqual(still.state, "MOVED")
        again = session.step(0.2, same, None)
        self.assertEqual(again.state, "LOST")
        shifted = session.step(0.3, moved, None)
        self.assertEqual(shifted.state, "MOVED")
        self.assertEqual(shifted.ticks, 0)
        session.reset(moved)
        cleared = session.step(0.4, moved, None)
        self.assertEqual(cleared.state, "LOST")
        self.assertNotEqual(cleared.state, "MOVED")


class HandTests(unittest.TestCase):
    def test_index_extended_and_tip_choice(self):
        self.assertTrue(index_extended(_hand((0.0, 0.8), (0.0, 0.4))))
        self.assertFalse(index_extended(_hand((0.0, 0.42), (0.0, 0.4))))
        tips = [
            Tip(0, 0, 0.9, True),
            Tip(10, 0, 0.4, True),
            Tip(5, 0, 0.8, False),
            Tip(3, 0, 0.7, True),
        ]
        self.assertEqual(choose_tip(tips, (4, 0)).x, 3)
        self.assertEqual(choose_tip(tips, None).x, 0)
        self.assertIsNone(choose_tip([Tip(1, 1, 0.99, False)], (0, 0)))

    def test_blank_frame_has_no_fingertip(self):
        if not MODEL_PATH.exists():
            self.skipTest("model file is not downloaded")
        tracker = FingerTracker(MODEL_PATH)
        try:
            blank = np.zeros((480, 640, 3), np.uint8)
            self.assertEqual(tracker.tips(blank, 1.0), [])
        finally:
            tracker.close()
        corners = [(100.0, 80.0), (300.0, 80.0), (300.0, 280.0), (100.0, 280.0)]
        result = Session().step(1.0, corners, None)
        self.assertEqual(result.state, "LOST")
        self.assertEqual(result.ticks, 0)
        self.assertFalse(result.active)

    def test_model_hash_and_pinned_versions(self):
        self.assertTrue(sys.version.startswith("3.13"))
        self.assertEqual(importlib.metadata.version("mediapipe"), PINNED["mediapipe"])
        self.assertEqual(
            importlib.metadata.version("opencv-contrib-python"),
            PINNED["opencv-contrib-python"],
        )
        self.assertEqual(importlib.metadata.version("numpy"), PINNED["numpy"])
        self.assertTrue(MODEL_PATH.exists())
        data = MODEL_PATH.read_bytes()
        self.assertEqual(len(data), MODEL_BYTES)
        self.assertEqual(hashlib.sha256(data).hexdigest(), MODEL_SHA256)


class PreviewTests(unittest.TestCase):
    def test_preview_adds_status_and_wheel_margin(self):
        frame = np.zeros((240, 320, 3), np.uint8)

        class Result:
            state = "ACTIVE"
            active = True
            direction = "up"
            ticks = 2
            total = 5
            reason = ""
            case_poly = [(20, 20), (120, 20), (120, 90), (20, 90)]
            fingertip = (60, 50)
            tag_corners = [(10, 30), (70, 30), (70, 90), (10, 90)]
            plane_mm = (40.0, 10.0)

        view = render(frame, Result())
        self.assertGreater(view.shape[0], frame.shape[0])
        self.assertGreater(view.shape[1], frame.shape[1])
        self.assertGreater(int(view[:40, :, 1].mean()), 100)


if __name__ == "__main__":
    unittest.main()
