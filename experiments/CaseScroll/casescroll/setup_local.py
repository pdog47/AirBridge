"""Check the local model file and write the printable tag. No camera."""

import hashlib
import urllib.request

from .config import MODEL_BYTES, MODEL_PATH, MODEL_SHA256, MODEL_URL
from .taggen import write_svg


def _digest(path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def _check(path) -> None:
    size = path.stat().st_size
    digest = _digest(path)
    if size != MODEL_BYTES or digest != MODEL_SHA256:
        raise SystemExit(
            "Model file does not match the pinned Hand Landmarker.\n"
            f"Path: {path}\n"
            f"Expected bytes {MODEL_BYTES}, sha256 {MODEL_SHA256}\n"
            f"Found bytes {size}, sha256 {digest}\n"
            "Delete that file and run setup again to download it."
        )


def ensure_model(download: bool = True):
    if MODEL_PATH.exists():
        _check(MODEL_PATH)
        return MODEL_PATH
    if not download:
        raise SystemExit(f"Missing model file: {MODEL_PATH}")
    MODEL_PATH.parent.mkdir(parents=True, exist_ok=True)
    print(f"Downloading {MODEL_URL}")
    with urllib.request.urlopen(MODEL_URL, timeout=60) as response:
        data = response.read()
    MODEL_PATH.write_bytes(data)
    _check(MODEL_PATH)
    return MODEL_PATH


def main() -> None:
    path = ensure_model(download=True)
    svg = write_svg()
    print(f"Model ok: {path}")
    print(f"Tag written: {svg}")


if __name__ == "__main__":
    main()
