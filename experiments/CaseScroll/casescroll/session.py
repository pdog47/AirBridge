"""One preview session. Movement latches until reset. Ticks stay in-process."""

from dataclasses import dataclass

import cv2

from .config import Config
from .geometry import (
    apply_h,
    case_rect_mm,
    homographies,
    measure_movement,
    point_in_rect,
    rect_polygon,
)
from .gestures import GestureEngine, Observation


@dataclass
class StepResult:
    state: str
    active: bool
    direction: str
    ticks: int
    total: int
    reason: str
    case_poly: list | None
    fingertip: tuple | None
    tag_corners: list | None
    plane_mm: tuple | None


def _copy(corners):
    return [(float(point[0]), float(point[1])) for point in corners]


class Session:
    def __init__(self, cfg: Config | None = None):
        self.cfg = cfg or Config()
        self.engine = GestureEngine(
            self.cfg.mm_per_tick,
            self.cfg.rest_speed_mm_s,
            self.cfg.idle_s,
        )
        self.baseline = None
        self.moved = False

    def reset(self, corners=None) -> None:
        self.moved = False
        self.baseline = _copy(corners) if corners is not None else None
        self.engine.reset(keep_total=True)

    def step(self, t: float, corners, fingertip) -> StepResult:
        cfg = self.cfg
        copied = _copy(corners) if corners is not None and len(corners) == 4 else None
        tag_ok = copied is not None
        if tag_ok and self.baseline is None and not self.moved:
            self.baseline = copied

        tag_moved = self.moved
        if tag_ok and not self.moved and self.baseline is not None:
            if measure_movement(copied, self.baseline, cfg).moved:
                self.moved = True
                tag_moved = True

        plane = None
        on_case = False
        poly = None
        if tag_ok:
            try:
                to_plane, to_image = homographies(copied, cfg.marker_mm)
                rect = case_rect_mm(cfg)
                poly = rect_polygon(to_image, rect)
                if fingertip is not None:
                    plane = apply_h(to_plane, float(fingertip[0]), float(fingertip[1]))
                    on_case = point_in_rect(plane[0], plane[1], rect, cfg.inset_mm)
            except cv2.error:
                tag_ok = False
                plane = None
                on_case = False
                poly = None

        gesture = self.engine.update(
            Observation(
                t=t,
                tag_ok=tag_ok,
                tag_moved=tag_moved,
                finger_valid=fingertip is not None,
                on_case=on_case and not tag_moved,
                plane_y_mm=None if plane is None else plane[1],
            )
        )
        tip = None if fingertip is None else (float(fingertip[0]), float(fingertip[1]))
        return StepResult(
            gesture.state,
            gesture.active,
            gesture.direction,
            gesture.ticks,
            gesture.total,
            gesture.reason,
            poly,
            tip,
            copied,
            plane,
        )
