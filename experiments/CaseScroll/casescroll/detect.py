"""ArUco tag and local MediaPipe index fingertip. Nothing leaves this process except MediaPipe's own metrics, if the library sends them."""

import math
from dataclasses import dataclass

import cv2
import mediapipe as mp
import numpy as np
from mediapipe.tasks import python as mp_python
from mediapipe.tasks.python import vision

from .taggen import dictionary

INDEX_TIP = 8
INDEX_PIP = 6
WRIST = 0


@dataclass
class Tip:
    x: float
    y: float
    score: float
    extended: bool


def index_extended(landmarks, ratio: float = 1.08) -> bool:
    """True when the index tip is farther from the wrist than the PIP joint."""
    if len(landmarks) <= INDEX_TIP:
        return False

    def dist(a, b):
        return math.hypot(a.x - b.x, a.y - b.y)

    return dist(landmarks[INDEX_TIP], landmarks[WRIST]) > dist(landmarks[INDEX_PIP], landmarks[WRIST]) * ratio


def choose_tip(tips: list[Tip], case_center):
    extended = [tip for tip in tips if tip.extended and tip.score >= 0.5]
    if not extended:
        return None
    if case_center is None:
        return max(extended, key=lambda tip: tip.score)

    def distance(tip: Tip) -> float:
        return math.hypot(tip.x - case_center[0], tip.y - case_center[1])

    return min(extended, key=distance)


def _score(result, index: int) -> float:
    try:
        return float(result.handedness[index][0].score)
    except (AttributeError, IndexError, TypeError):
        return 1.0


class TagDetector:
    def __init__(self, marker_id: int = 0):
        self.marker_id = marker_id
        self._detector = cv2.aruco.ArucoDetector(dictionary(), cv2.aruco.DetectorParameters())

    def detect(self, image):
        gray = image if image.ndim == 2 else cv2.cvtColor(image, cv2.COLOR_BGR2GRAY)
        corners, ids, _rejected = self._detector.detectMarkers(gray)
        if ids is None:
            return None
        for corner, marker_id in zip(corners, ids.flatten()):
            if int(marker_id) == self.marker_id:
                return corner.reshape(4, 2).astype(float)
        return None


class FingerTracker:
    """Index fingertip is MediaPipe hand landmark 8. The model file stays on disk."""

    def __init__(self, model_path):
        base = mp_python.BaseOptions(
            model_asset_path=str(model_path),
            delegate=mp_python.BaseOptions.Delegate.CPU,
        )
        options = vision.HandLandmarkerOptions(
            base_options=base,
            running_mode=vision.RunningMode.VIDEO,
            num_hands=2,
            min_hand_detection_confidence=0.5,
            min_hand_presence_confidence=0.5,
            min_tracking_confidence=0.5,
        )
        self._detector = vision.HandLandmarker.create_from_options(options)
        self._last_ts = 0

    def tips(self, bgr, t_s: float) -> list[Tip]:
        rgb = cv2.cvtColor(bgr, cv2.COLOR_BGR2RGB)
        if not rgb.flags["C_CONTIGUOUS"]:
            rgb = np.ascontiguousarray(rgb)
        image = mp.Image(image_format=mp.ImageFormat.SRGB, data=rgb)
        timestamp = int(t_s * 1000)
        if timestamp <= self._last_ts:
            timestamp = self._last_ts + 1
        self._last_ts = timestamp
        result = self._detector.detect_for_video(image, timestamp)
        height, width = bgr.shape[:2]
        found = []
        for index, hand in enumerate(result.hand_landmarks):
            tip = hand[INDEX_TIP]
            found.append(
                Tip(
                    tip.x * width,
                    tip.y * height,
                    _score(result, index),
                    index_extended(hand),
                )
            )
        return found

    def close(self) -> None:
        self._detector.close()
