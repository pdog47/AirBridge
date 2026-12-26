"""Vertical swipe ticks. This module does not see the camera or the OS."""

import math
from dataclasses import dataclass


@dataclass
class Observation:
    t: float
    tag_ok: bool
    tag_moved: bool
    finger_valid: bool
    on_case: bool
    plane_y_mm: float | None


@dataclass
class GestureResult:
    state: str
    active: bool
    direction: str
    ticks: int
    total: int
    reason: str


class GestureEngine:
    def __init__(self, mm_per_tick: float = 4.0, rest_speed_mm_s: float = 12.0, idle_s: float = 0.8):
        self.mm_per_tick = mm_per_tick
        self.rest_speed_mm_s = rest_speed_mm_s
        self.idle_s = idle_s
        self.total = 0
        self._last_y = None
        self._last_t = None
        self._frac = 0.0
        self._idle_for = 0.0
        self._off_for = 0.0

    def reset(self, keep_total: bool = True) -> None:
        total = self.total
        self._last_y = None
        self._last_t = None
        self._frac = 0.0
        self._idle_for = 0.0
        self._off_for = 0.0
        self.total = total if keep_total else 0

    def _clear_stroke(self) -> None:
        self._last_y = None
        self._frac = 0.0

    def _out(self, state: str, active: bool, direction: str, ticks: int, reason: str) -> GestureResult:
        return GestureResult(state, active, direction, ticks, self.total, reason)

    def update(self, obs: Observation) -> GestureResult:
        dt = 0.0 if self._last_t is None else max(0.0, obs.t - self._last_t)
        self._last_t = obs.t

        if obs.tag_moved:
            self._clear_stroke()
            self._idle_for = 0.0
            self._off_for = 0.0
            return self._out("MOVED", False, "none", 0, "case moved")

        if not obs.tag_ok:
            self._clear_stroke()
            self._idle_for = 0.0
            self._off_for = 0.0
            return self._out("LOST", False, "none", 0, "tag not visible")

        if not obs.finger_valid:
            self._clear_stroke()
            self._idle_for = 0.0
            self._off_for = 0.0
            return self._out("LOST", False, "none", 0, "fingertip lost")

        if not obs.on_case or obs.plane_y_mm is None:
            self._clear_stroke()
            self._idle_for = 0.0
            self._off_for += dt
            if self._off_for >= self.idle_s:
                return self._out("IDLE", False, "none", 0, "idle")
            return self._out("WAIT", False, "none", 0, "")

        y = obs.plane_y_mm
        self._off_for = 0.0
        if self._last_y is None or dt <= 1e-6:
            self._last_y = y
            return self._out("ACTIVE", True, "none", 0, "")

        dy = y - self._last_y
        speed = abs(dy) / dt
        self._last_y = y
        if speed < self.rest_speed_mm_s:
            # Drop a partial tick so resting jitter cannot finish one.
            self._frac = 0.0
            self._idle_for += dt
            if self._idle_for >= self.idle_s:
                return self._out("IDLE", False, "none", 0, "idle")
            return self._out("ACTIVE", True, "none", 0, "")

        self._idle_for = 0.0
        # Up the case decreases plane Y and is a positive wheel tick.
        self._frac += -dy / self.mm_per_tick
        # Float32 homography can land a few ten-thousandths of a tick short.
        nudge = 1e-3 if self._frac >= 0 else -1e-3
        whole = math.trunc(self._frac + nudge)
        self._frac -= whole
        self.total += whole
        direction = "up" if dy < 0 else "down" if dy > 0 else "none"
        return self._out("ACTIVE", True, direction, whole, "")
