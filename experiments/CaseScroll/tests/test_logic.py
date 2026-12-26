import unittest

from casescroll.gestures import GestureEngine, Observation
from casescroll.geometry import case_rect_mm, homographies, apply_h, measure_movement, point_in_rect
from casescroll.config import Config
from casescroll.session import Session
from casescroll.synthetic import ORIGIN, PX_PER_MM, corners_at, run_scripted


def obs(t, y=None, tag_ok=True, moved=False, finger=True, on_case=True):
    return Observation(t, tag_ok, moved, finger, on_case, y)


def pixels(plane, origin=ORIGIN):
    return (
        origin[0] + plane[0] * PX_PER_MM,
        origin[1] + plane[1] * PX_PER_MM,
    )


class GestureTests(unittest.TestCase):
    def test_up_and_down_ticks(self):
        engine = GestureEngine()
        self.assertEqual(engine.update(obs(0.0, 30)).ticks, 0)
        up = engine.update(obs(0.1, 10))
        self.assertEqual(up.ticks, 5)
        self.assertEqual(up.direction, "up")
        self.assertTrue(up.active)
        self.assertEqual(up.total, 5)
        down = engine.update(obs(0.2, 30))
        self.assertEqual(down.ticks, -5)
        self.assertEqual(down.direction, "down")
        self.assertEqual(down.total, 0)

    def test_partial_tick_carries_remainder(self):
        engine = GestureEngine()
        engine.update(obs(0.0, 10))
        first = engine.update(obs(0.1, 7))
        self.assertEqual(first.ticks, 0)
        self.assertEqual(first.direction, "up")
        second = engine.update(obs(0.2, 4))
        self.assertEqual(second.ticks, 1)
        self.assertEqual(second.total, 1)

    def test_rest_does_not_finish_a_partial_tick(self):
        engine = GestureEngine()
        engine.update(obs(0.0, 10))
        self.assertEqual(engine.update(obs(0.1, 7)).ticks, 0)
        self.assertEqual(engine.update(obs(0.2, 7.1)).ticks, 0)
        nxt = engine.update(obs(0.3, 5.1))
        self.assertEqual(nxt.ticks, 0)
        self.assertEqual(nxt.total, 0)

    def test_rest_then_idle_makes_no_ticks(self):
        engine = GestureEngine()
        y = 10.0
        t = 0.0
        engine.update(obs(t, y))
        last = None
        for _ in range(20):
            t += 0.05
            last = engine.update(obs(t, y))
            self.assertEqual(last.ticks, 0)
        self.assertEqual(last.state, "IDLE")
        self.assertFalse(last.active)
        self.assertEqual(last.total, 0)

    def test_jitter_under_rest_speed_makes_no_ticks(self):
        engine = GestureEngine()
        y = 10.0
        t = 0.0
        engine.update(obs(t, y))
        for index in range(10):
            t += 0.05
            y += 0.2 if index % 2 == 0 else -0.2
            result = engine.update(obs(t, y))
            self.assertEqual(result.ticks, 0)
            self.assertTrue(result.active)

    def test_tracking_loss_does_not_invent_the_gap(self):
        engine = GestureEngine()
        engine.update(obs(0.0, 30))
        self.assertEqual(engine.update(obs(0.05, 26)).ticks, 1)
        lost = engine.update(obs(0.10, None, finger=False, on_case=False))
        self.assertEqual(lost.state, "LOST")
        self.assertEqual(lost.reason, "fingertip lost")
        self.assertEqual(lost.ticks, 0)
        back = engine.update(obs(0.15, 0))
        self.assertEqual(back.ticks, 0)
        self.assertEqual(back.total, 1)
        nxt = engine.update(obs(0.20, -4))
        self.assertEqual(nxt.ticks, 1)
        self.assertEqual(nxt.total, 2)

    def test_tag_loss_and_movement_stop_ticks(self):
        engine = GestureEngine()
        engine.update(obs(0.0, 10))
        self.assertEqual(engine.update(obs(0.05, 6)).total, 1)
        moved = engine.update(obs(0.10, 2, moved=True))
        self.assertEqual(moved.state, "MOVED")
        self.assertEqual(moved.ticks, 0)
        self.assertEqual(moved.total, 1)
        missing = engine.update(obs(0.15, 2, tag_ok=False))
        self.assertEqual(missing.state, "LOST")
        self.assertEqual(missing.reason, "tag not visible")
        self.assertEqual(missing.ticks, 0)


class GeometryTests(unittest.TestCase):
    def test_case_rect_matches_published_case(self):
        rect = case_rect_mm(Config())
        self.assertAlmostEqual(rect[0], 30.0)
        self.assertAlmostEqual(rect[2], 90.6)
        self.assertAlmostEqual(rect[1], (20.0 - 45.2) / 2.0)
        self.assertAlmostEqual(rect[3], rect[1] + 45.2)
        left = case_rect_mm(Config(case_side="left"))
        self.assertAlmostEqual(left[2], -10.0)
        self.assertAlmostEqual(left[0], -70.6)

    def test_homography_roundtrip(self):
        corners = [(100.0, 100.0), (300.0, 100.0), (300.0, 300.0), (100.0, 300.0)]
        to_plane, to_image = homographies(corners, 20.0)
        self.assertAlmostEqual(apply_h(to_plane, 200, 200)[0], 10.0, places=3)
        self.assertAlmostEqual(apply_h(to_plane, 200, 200)[1], 10.0, places=3)
        back = apply_h(to_image, 10.0, 10.0)
        self.assertAlmostEqual(back[0], 200.0, places=2)
        self.assertAlmostEqual(back[1], 200.0, places=2)
        rect = case_rect_mm(Config())
        self.assertTrue(point_in_rect(50, 10, rect, 2))
        self.assertFalse(point_in_rect(31, 10, rect, 2))

    def test_movement_thresholds(self):
        base = [(100.0, 100.0), (300.0, 100.0), (300.0, 300.0), (100.0, 300.0)]
        cfg = Config()
        self.assertFalse(measure_movement(base, base, cfg).moved)
        jitter = [(p[0] + 1.0, p[1] - 1.0) for p in base]
        self.assertFalse(measure_movement(jitter, base, cfg).moved)
        shifted = [(p[0] + 30.0, p[1]) for p in base]
        self.assertTrue(measure_movement(shifted, base, cfg).moved)
        grown = []
        for x, y in base:
            grown.append((200 + (x - 200) * 1.2, 200 + (y - 200) * 1.2))
        self.assertTrue(measure_movement(grown, base, cfg).moved)


class SessionTests(unittest.TestCase):
    def test_horizontal_motion_is_not_a_tick(self):
        session = Session()
        corners = corners_at(ORIGIN)
        rect = case_rect_mm(Config())
        y = 10.0
        x = rect[0] + 8
        t = 0.0
        session.step(t, corners, pixels((x, y)))
        total = 0
        for _ in range(6):
            t += 0.05
            x += 4
            result = session.step(t, corners, pixels((x, y)))
            total += result.ticks
        self.assertEqual(total, 0)

    def test_finger_off_case_goes_idle(self):
        session = Session()
        corners = corners_at(ORIGIN)
        result = None
        for index in range(20):
            result = session.step(0.05 * (index + 1), corners, pixels((10.0, 10.0)))
            self.assertEqual(result.ticks, 0)
        self.assertEqual(result.state, "IDLE")
        self.assertFalse(result.active)

    def test_scripted_swipes_rest_loss_and_movement(self):
        rows = run_scripted()

        def phase(name):
            return [result for label, result in rows if label == name]

        arm = phase("arm")
        up = phase("swipe_up")
        rest = phase("rest")
        down = phase("swipe_down")
        loss = phase("loss")
        tag_lost = phase("tag_lost")
        resume = phase("resume")
        move = phase("move")
        rearm = phase("rearm")

        self.assertEqual(arm[0].ticks, 0)
        self.assertTrue(arm[0].active)
        self.assertEqual(sum(item.ticks for item in up), 5)
        self.assertEqual(up[-1].direction, "up")
        self.assertEqual(up[-1].total, 5)
        self.assertTrue(rest[0].active)
        self.assertTrue(all(item.ticks == 0 for item in rest))
        self.assertEqual(rest[-1].state, "IDLE")
        self.assertFalse(rest[-1].active)
        self.assertEqual(rest[-1].total, 5)
        self.assertEqual(sum(item.ticks for item in down), -5)
        self.assertEqual(down[-1].direction, "down")
        self.assertEqual(down[-1].total, 0)
        self.assertTrue(all(item.state == "LOST" and item.ticks == 0 for item in loss))
        self.assertEqual(loss[-1].reason, "fingertip lost")
        self.assertTrue(all(item.state == "LOST" and item.ticks == 0 for item in tag_lost))
        self.assertEqual(tag_lost[-1].reason, "tag not visible")
        self.assertEqual(resume[0].ticks, 0)
        self.assertTrue(all(item.ticks <= 1 for item in resume))
        self.assertEqual(sum(item.ticks for item in resume), 2)
        self.assertEqual(resume[-1].total, 2)
        self.assertTrue(all(item.state == "MOVED" and item.ticks == 0 for item in move))
        self.assertEqual(move[-1].total, 2)
        self.assertFalse(move[-1].active)
        self.assertEqual(rearm[0].ticks, 0)
        self.assertEqual(sum(item.ticks for item in rearm), 2)
        self.assertEqual(rearm[-1].total, 4)
        self.assertEqual(rearm[-1].state, "ACTIVE")
        self.assertEqual(rearm[-1].direction, "up")


if __name__ == "__main__":
    unittest.main()
