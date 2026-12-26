import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
PACKAGE = ROOT / "casescroll"
BANNED = (
    "SendInput",
    "mouse_event",
    "pynput",
    "pyautogui",
    "ctypes",
    "win32api",
    "keybd_event",
)


class SafetyTests(unittest.TestCase):
    def test_package_has_no_os_input_apis(self):
        files = list(PACKAGE.rglob("*.py"))
        self.assertGreater(len(files), 5)
        for path in files:
            text = path.read_text(encoding="utf-8")
            for word in BANNED:
                self.assertNotIn(word, text, f"{path.name} contains {word}")

    def test_camera_open_is_only_in_the_live_app(self):
        for path in PACKAGE.rglob("*.py"):
            text = path.read_text(encoding="utf-8")
            if "VideoCapture" in text:
                self.assertEqual(path.name, "app.py")


if __name__ == "__main__":
    unittest.main()
