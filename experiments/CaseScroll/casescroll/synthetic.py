"""Scripted swipes on a still tag. No camera and no hand model."""

from dataclasses import dataclass

from .config import Config
from .geometry import case_rect_mm
from .session import Session

ORIGIN = (150.0, 220.0)
PX_PER_MM = 10.0


@dataclass
class Event:
    label: str
    t: float
    corners: list
    plane: tuple | None
    origin: tuple
    reset: bool = False


def corners_at(origin) -> list[tuple[float, float]]:
    x, y = origin
    side = Config.marker_mm * PX_PER_MM
    return [(x, y), (x + side, y), (x + side, y + side), (x, y + side)]


def iter_events(cfg: Config | None = None):
    cfg = cfg or Config()
    rect = case_rect_mm(cfg)
    case_x = (rect[0] + rect[2]) / 2.0
    origin = ORIGIN
    corners = corners_at(origin)
    shifted_origin = (origin[0] + 40.0, origin[1])
    shifted = corners_at(shifted_origin)
    t = 0.0

    def emit(label, dt, plane, use_corners, use_origin, reset=False):
        nonlocal t
        t += dt
        return Event(label, t, use_corners, plane, use_origin, reset)

    yield emit("arm", 0.05, (case_x, 20.0), corners, origin)
    y = 20.0
    for _ in range(5):
        y -= 4.0
        yield emit("swipe_up", 0.05, (case_x, y), corners, origin)
    for _ in range(21):
        yield emit("rest", 0.05, (case_x, y), corners, origin)
    for _ in range(5):
        y += 4.0
        yield emit("swipe_down", 0.05, (case_x, y), corners, origin)
    for _ in range(3):
        yield emit("loss", 0.05, None, corners, origin)
    for _ in range(2):
        yield emit("tag_lost", 0.05, None, None, origin)
    # First sample is 20 mm away from the last on-case point. It must not tick.
    y = 0.0
    yield emit("resume", 0.05, (case_x, y), corners, origin)
    for _ in range(2):
        y -= 4.0
        yield emit("resume", 0.05, (case_x, y), corners, origin)
    y = 10.0
    for _ in range(3):
        y -= 4.0
        yield emit("move", 0.05, (case_x, y), shifted, shifted_origin)
    y = 10.0
    yield emit("rearm", 0.05, (case_x, y), shifted, shifted_origin, reset=True)
    for _ in range(2):
        y -= 4.0
        yield emit("rearm", 0.05, (case_x, y), shifted, shifted_origin)


def _tip(event: Event):
    if event.plane is None:
        return None
    return (
        event.origin[0] + event.plane[0] * PX_PER_MM,
        event.origin[1] + event.plane[1] * PX_PER_MM,
    )


def run_scripted(cfg: Config | None = None):
    cfg = cfg or Config()
    session = Session(cfg)
    rows = []
    for event in iter_events(cfg):
        if event.reset:
            session.reset(event.corners)
        rows.append((event.label, session.step(event.t, event.corners, _tip(event))))
    return rows


def play_scripted() -> int:
    import cv2
    import numpy as np

    from .preview import WINDOW, render
    from .taggen import marker_image

    cfg = Config()
    session = Session(cfg)
    marker = marker_image(200)
    last = None
    print("Synthetic preview. No camera. Q or Esc quits. R is not needed here.")

    def scene(corners, tip):
        canvas = np.full((700, 1200, 3), 232, np.uint8)
        if corners is not None:
            src = np.float32([[0, 0], [199, 0], [199, 199], [0, 199]])
            dst = np.float32(corners)
            warped = cv2.warpPerspective(marker, cv2.getPerspectiveTransform(src, dst), (1200, 700))
            mask = np.zeros((700, 1200), np.uint8)
            quad = np.array([(int(round(p[0])), int(round(p[1]))) for p in corners], np.int32)
            cv2.fillConvexPoly(mask, quad, 255)
            painted = cv2.cvtColor(warped, cv2.COLOR_GRAY2BGR)
            canvas[mask == 255] = painted[mask == 255]
        return canvas

    def show(view) -> bool:
        try:
            cv2.imshow(WINDOW, view)
        except cv2.error as exc:
            print(f"Could not open a preview window: {exc}")
            return False
        return True

    def quit_requested(wait_ms: int) -> bool:
        key = cv2.waitKey(wait_ms) & 0xFF
        if key in (ord("q"), ord("Q"), 27):
            return True
        try:
            visible = cv2.getWindowProperty(WINDOW, cv2.WND_PROP_VISIBLE)
        except cv2.error:
            return True
        return visible < 1

    for event in iter_events(cfg):
        if event.reset:
            session.reset(event.corners)
        tip = _tip(event)
        result = session.step(event.t, event.corners, tip)
        last = (event, result)
        if not show(render(scene(event.corners, tip), result)):
            return 1
        if quit_requested(30):
            cv2.destroyAllWindows()
            return 0

    if last is not None:
        event, result = last
        view = render(scene(event.corners, _tip(event)), result)
        while True:
            if not show(view):
                return 1
            if quit_requested(20):
                break
    cv2.destroyAllWindows()
    return 0
