"""Tag plane, case rectangle, and the movement check.

Plane millimetres use the marker corners. Corner 0 is (0, 0). +X runs toward
corner 1. +Y runs toward corner 3. With the printed tag upright in the image,
+Y points down the image, so a finger moving up decreases Y.
"""

import math
from dataclasses import dataclass

import cv2
import numpy as np

from .config import Config


def case_rect_mm(cfg: Config) -> tuple[float, float, float, float]:
    """Case rectangle in the marker plane, as x0, y0, x1, y1."""
    y0 = (cfg.marker_mm - cfg.case_height_mm) / 2.0
    y1 = y0 + cfg.case_height_mm
    if cfg.case_side == "left":
        x1 = -cfg.gap_mm
        x0 = x1 - cfg.case_width_mm
    else:
        x0 = cfg.marker_mm + cfg.gap_mm
        x1 = x0 + cfg.case_width_mm
    return (x0, y0, x1, y1)


def point_in_rect(x: float, y: float, rect, inset: float = 0.0) -> bool:
    x0, y0, x1, y1 = rect
    return (x0 + inset) <= x <= (x1 - inset) and (y0 + inset) <= y <= (y1 - inset)


def homographies(corners, marker_mm: float):
    """Return image-to-plane and plane-to-image 3x3 maps."""
    src = np.float32(corners)
    dst = np.float32(
        [
            [0.0, 0.0],
            [marker_mm, 0.0],
            [marker_mm, marker_mm],
            [0.0, marker_mm],
        ]
    )
    to_plane = cv2.getPerspectiveTransform(src, dst)
    to_image = cv2.getPerspectiveTransform(dst, src)
    return to_plane, to_image


def apply_h(matrix, x: float, y: float) -> tuple[float, float]:
    point = np.float32([[[x, y]]])
    out = cv2.perspectiveTransform(point, matrix)
    return float(out[0, 0, 0]), float(out[0, 0, 1])


def rect_polygon(to_image, rect) -> list[tuple[float, float]]:
    x0, y0, x1, y1 = rect
    return [
        apply_h(to_image, x0, y0),
        apply_h(to_image, x1, y0),
        apply_h(to_image, x1, y1),
        apply_h(to_image, x0, y1),
    ]


def case_center_px(corners, cfg: Config):
    if corners is None or len(corners) != 4:
        return None
    try:
        _, to_image = homographies(corners, cfg.marker_mm)
    except cv2.error:
        return None
    rect = case_rect_mm(cfg)
    return apply_h(to_image, (rect[0] + rect[2]) / 2.0, (rect[1] + rect[3]) / 2.0)


def _mean_side(corners) -> float:
    total = 0.0
    for index, start in enumerate(corners):
        end = corners[(index + 1) % 4]
        total += math.hypot(end[0] - start[0], end[1] - start[1])
    return total / 4.0


def _edge_deg(corners) -> float:
    x0, y0 = corners[0]
    x1, y1 = corners[1]
    return math.degrees(math.atan2(y1 - y0, x1 - x0))


def _angle_delta(a: float, b: float) -> float:
    return abs((a - b + 180.0) % 360.0 - 180.0)


@dataclass
class MoveInfo:
    shift_px: float
    rot_deg: float
    scale: float
    moved: bool


def measure_movement(corners, baseline, cfg: Config) -> MoveInfo:
    shift = (
        sum(
            math.hypot(a[0] - b[0], a[1] - b[1])
            for a, b in zip(corners, baseline)
        )
        / 4.0
    )
    rot = _angle_delta(_edge_deg(corners), _edge_deg(baseline))
    base_side = _mean_side(baseline)
    scale = 1.0 if base_side == 0 else _mean_side(corners) / base_side
    moved = (
        base_side == 0
        or shift > cfg.shift_px
        or rot > cfg.rot_deg
        or abs(scale - 1.0) > cfg.scale_ratio
    )
    return MoveInfo(shift, rot, scale, moved)
