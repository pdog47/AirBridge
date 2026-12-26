"""Draw the preview. The wheel is a picture of ticks, not an OS event."""

import cv2
import numpy as np

WINDOW = "CaseScroll"

_BAND = {
    "ACTIVE": (210, 245, 210),
    "WAIT": (232, 232, 232),
    "IDLE": (210, 235, 255),
    "LOST": (220, 220, 250),
    "MOVED": (220, 220, 250),
}


def _text(image, text, x, y, scale=0.55, color=(20, 20, 20), thick=1):
    cv2.putText(
        image,
        text,
        (int(x), int(y)),
        cv2.FONT_HERSHEY_SIMPLEX,
        scale,
        color,
        thick,
        cv2.LINE_AA,
    )


def _poly(points, y_offset: int):
    data = [(int(round(point[0])), int(round(point[1] + y_offset))) for point in points]
    return np.array(data, np.int32).reshape(-1, 1, 2)


def _banner(result) -> str:
    if result.state == "MOVED":
        return "STOPPED  case or tag moved. Press R to re-arm."
    if result.state == "LOST":
        detail = result.reason or "tracking lost"
        return f"STOPPED  tracking lost ({detail})"
    if result.state == "IDLE":
        return "STOPPED  idle"
    if result.state == "ACTIVE":
        return "ACTIVATION ON"
    return "ACTIVATION OFF  waiting for a finger on the case"


def _draw_wheel(image, x, y, total, active):
    width, height, pitch = 46, 110, 14
    cv2.rectangle(image, (x, y), (x + width, y + height), (40, 40, 40), 1)
    shift = int(total * 5) % pitch
    color = (40, 140, 40) if active else (120, 120, 120)
    for index in range(-1, 10):
        yy = y + 12 + index * pitch - shift
        if y + 4 <= yy <= y + height - 4:
            cv2.line(image, (x + 8, yy), (x + width - 8, yy), color, 2)
    _text(image, "wheel", x + 4, y - 8, 0.45)


def render(frame, result):
    header = 150
    pad = 78
    height, width = frame.shape[:2]
    canvas = np.zeros((height + header, width + pad, 3), np.uint8)
    band = _BAND.get(result.state, (232, 232, 232))
    canvas[:header, :] = band
    canvas[header:, :width] = frame
    canvas[header:, width:] = (245, 245, 245)

    _text(canvas, "CaseScroll", 16, 28, 0.8, (10, 10, 10), 2)
    _text(canvas, _banner(result), 180, 28, 0.6)
    activation = "ON" if result.active else "OFF"
    _text(canvas, f"activation {activation}", 16, 62, 0.6)
    direction = {"up": "UP", "down": "DOWN"}.get(result.direction, "NONE")
    _text(
        canvas,
        f"direction {direction}    ticks {result.ticks:+d}    total {result.total:+d}",
        16,
        92,
        0.65,
        (10, 10, 10),
        2,
    )
    _text(canvas, "4 mm vertical = 1 tick. This window does not send scroll input.", 16, 120, 0.5)
    _text(canvas, "Q or Esc quits.  R re-arms after movement.", 16, 140, 0.5)

    if result.tag_corners:
        cv2.polylines(canvas, [_poly(result.tag_corners, header)], True, (0, 180, 255), 2)
    if result.case_poly:
        color = (40, 160, 40) if result.active else (0, 140, 220) if result.state == "WAIT" else (40, 40, 200)
        cv2.polylines(canvas, [_poly(result.case_poly, header)], True, color, 2)
    if result.fingertip is not None:
        center = (
            int(round(result.fingertip[0])),
            int(round(result.fingertip[1] + header)),
        )
        cv2.circle(canvas, center, 9, (40, 40, 210), -1)
    _draw_wheel(canvas, width + 16, header + 28, result.total, result.active)
    return canvas
