"""Layout constants and the dependency versions this folder was checked with."""

from dataclasses import dataclass
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent

# Float16 Hand Landmarker bundle, version 1.
# Same URL as google-ai-edge/mediapipe-samples examples/hand_landmarker/python.
MODEL_URL = (
    "https://storage.googleapis.com/mediapipe-models/"
    "hand_landmarker/hand_landmarker/float16/1/hand_landmarker.task"
)
MODEL_SHA256 = "fbc2a30080c3c557093b5ddfc334698132eb341044ccee322ccf8bcf3607cde1"
MODEL_BYTES = 7819105
MODEL_PATH = ROOT / "models" / "hand_landmarker.task"
ASSET_SVG = ROOT / "assets" / "aruco_4x4_id0_20mm.svg"

# Imported together on 2026-12-26, Windows x64, CPython 3.13.15, this folder's venv.
PINNED = {
    "python": "3.13.15",
    "mediapipe": "1.5.0",
    "opencv-contrib-python": "5.1.0.95",
    "numpy": "2.5.5",
}


@dataclass
class Config:
    # DICT_4X4_50 marker id 0. This is the black square, including its black border.
    marker_mm: float = 20.0
    marker_id: int = 0
    # Space between the marker's right edge and the case's left edge.
    gap_mm: float = 10.0
    # Apple Support 111834, MagSafe Charging Case (USB-C):
    # width 60.6 mm, height 45.2 mm, depth 21.7 mm.
    # Width is left-right. Height is the swipe axis. Depth is not used.
    case_width_mm: float = 60.6
    case_height_mm: float = 45.2
    case_side: str = "right"
    # The outer rim of the case does not count as a swipe.
    inset_mm: float = 2.0
    # Simulated wheel: this many millimetres of vertical travel make one tick.
    mm_per_tick: float = 4.0
    # Slower than this is a resting finger and makes no ticks.
    rest_speed_mm_s: float = 12.0
    # Rest, or the finger off the case, for this long turns activation off.
    idle_s: float = 0.8
    # The tag is the motion sensor for the case beside it.
    # Crossing any one of these latches a stop until R.
    shift_px: float = 8.0
    rot_deg: float = 4.0
    scale_ratio: float = 0.08
