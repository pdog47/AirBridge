"""Printable ArUco tag. The black square is marker_mm, in real millimetres."""

import cv2

from .config import ASSET_SVG, Config

PAGE_W = 215.9
PAGE_H = 279.4
ORIGIN_X = 20.0
ORIGIN_Y = 48.0


def dictionary():
    return cv2.aruco.getPredefinedDictionary(cv2.aruco.DICT_4X4_50)


def marker_image(side_px: int = 180, marker_id: int = 0):
    return cv2.aruco.generateImageMarker(dictionary(), marker_id, side_px)


def marker_bits(side_px: int = 180, modules: int = 6, marker_id: int = 0):
    """Sample the generated marker. 1 is a black module."""
    image = marker_image(side_px, marker_id)
    height, width = image.shape[:2]
    cell = width / modules
    bits = []
    for row in range(modules):
        bits_row = []
        for col in range(modules):
            y = min(height - 1, int((row + 0.5) * cell))
            x = min(width - 1, int((col + 0.5) * cell))
            bits_row.append(1 if int(image[y, x]) < 128 else 0)
        bits.append(bits_row)
    return bits


def _crop_lines(x0, y0, x1, y1, gap=1.5, length=6.0):
    g = gap
    span = length
    return [
        (x0 - g - span, y0, x0 - g, y0),
        (x0, y0 - g - span, x0, y0 - g),
        (x1 + g, y0, x1 + g + span, y0),
        (x1, y0 - g - span, x1, y0 - g),
        (x0 - g - span, y1, x0 - g, y1),
        (x0, y1 + g, x0, y1 + g + span),
        (x1 + g, y1, x1 + g + span, y1),
        (x1, y1 + g, x1, y1 + g + span),
    ]


def svg_page(bits, marker_mm: float = 20.0) -> str:
    modules = len(bits)
    module_mm = marker_mm / modules
    quiet_mm = module_mm
    tag_mm = marker_mm + 2.0 * quiet_mm
    x0 = ORIGIN_X
    y0 = ORIGIN_Y
    x1 = x0 + tag_mm
    y1 = y0 + tag_mm
    lines = [
        '<?xml version="1.0" encoding="UTF-8"?>',
        (
            f'<svg xmlns="http://www.w3.org/2000/svg" width="{PAGE_W}mm" height="{PAGE_H}mm" '
            f'viewBox="0 0 {PAGE_W} {PAGE_H}">'
        ),
        f'<rect width="{PAGE_W}" height="{PAGE_H}" fill="#ffffff"/>',
        '<text x="20" y="14" font-family="Arial, sans-serif" font-size="4.2" fill="#000000">CaseScroll ArUco tag, 4x4 dictionary, id 0</text>',
        '<text x="20" y="22" font-family="Arial, sans-serif" font-size="3.6" fill="#000000">Print at 100 percent. Do not fit to page.</text>',
        '<text x="20" y="30" font-family="Arial, sans-serif" font-size="3.6" fill="#000000">Black square and the scale bar must both measure 20 mm. Keep the white border.</text>',
        (
            f'<rect id="quiet" x="{x0:.6f}" y="{y0:.6f}" width="{tag_mm:.6f}" '
            f'height="{tag_mm:.6f}" fill="#ffffff"/>'
        ),
    ]
    for row, bits_row in enumerate(bits):
        for col, bit in enumerate(bits_row):
            if not bit:
                continue
            x = x0 + quiet_mm + col * module_mm
            y = y0 + quiet_mm + row * module_mm
            lines.append(
                f'<rect data-black="1" x="{x:.6f}" y="{y:.6f}" '
                f'width="{module_mm:.6f}" height="{module_mm:.6f}" fill="#000000"/>'
            )
    for crop in _crop_lines(x0, y0, x1, y1):
        lines.append(
            f'<line data-crop="1" x1="{crop[0]:.6f}" y1="{crop[1]:.6f}" '
            f'x2="{crop[2]:.6f}" y2="{crop[3]:.6f}" stroke="#000000" stroke-width="0.3"/>'
        )
    bar_y = y1 + 12.0
    bar_x2 = x0 + marker_mm
    lines.append(
        f'<line id="scale-bar" x1="{x0:.6f}" y1="{bar_y:.6f}" x2="{bar_x2:.6f}" '
        f'y2="{bar_y:.6f}" stroke="#000000" stroke-width="0.8"/>'
    )
    lines.append(
        f'<line x1="{x0:.6f}" y1="{bar_y - 1.5:.6f}" x2="{x0:.6f}" y2="{bar_y + 1.5:.6f}" '
        'stroke="#000000" stroke-width="0.4"/>'
    )
    lines.append(
        f'<line x1="{bar_x2:.6f}" y1="{bar_y - 1.5:.6f}" x2="{bar_x2:.6f}" y2="{bar_y + 1.5:.6f}" '
        'stroke="#000000" stroke-width="0.4"/>'
    )
    lines.append(
        f'<text x="{x0:.6f}" y="{bar_y + 6:.6f}" font-family="Arial, sans-serif" '
        'font-size="3.6" fill="#000000">20 mm</text>'
    )
    mid_y = (y0 + y1) / 2.0
    arrow_x = x1 + 6.0
    lines.append(
        f'<line x1="{arrow_x:.6f}" y1="{mid_y:.6f}" x2="{arrow_x + 22:.6f}" y2="{mid_y:.6f}" '
        'stroke="#000000" stroke-width="0.5"/>'
    )
    lines.append(
        f'<text x="{arrow_x:.6f}" y="{mid_y - 3:.6f}" font-family="Arial, sans-serif" '
        'font-size="3.4" fill="#000000">case goes here</text>'
    )
    lines.append(
        f'<text x="{arrow_x:.6f}" y="{mid_y + 5:.6f}" font-family="Arial, sans-serif" '
        'font-size="3.4" fill="#000000">10 mm gap</text>'
    )
    lines.append(
        f'<text x="20" y="{bar_y + 16:.6f}" font-family="Arial, sans-serif" '
        'font-size="3.4" fill="#000000">Put the 45.2 mm case axis up and down in the camera. The tag top stays parallel to the case.</text>'
    )
    lines.append("</svg>")
    lines.append("")
    return "\n".join(lines)


def build_svg(cfg: Config | None = None) -> str:
    cfg = cfg or Config()
    return svg_page(marker_bits(marker_id=cfg.marker_id), cfg.marker_mm)


def write_svg(path=ASSET_SVG, cfg: Config | None = None):
    path.parent.mkdir(parents=True, exist_ok=True)
    text = build_svg(cfg)
    path.write_text(text, encoding="utf-8", newline="\n")
    return path
