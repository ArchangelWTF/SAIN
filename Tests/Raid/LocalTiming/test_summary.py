import contextlib
import io
import tempfile
import unittest
from pathlib import Path

from summarize import loop_samples, report_hitches


class FrameReport(unittest.TestCase):
    def test_rendered_alignment_and_sparse_coverage(self):
        with tempfile.TemporaryDirectory() as temp:
            folder = Path(temp)
            path = folder / "frames.csv"
            path.write_text("frame,dt_ms,main_thread_ms,stage_fixed_ms,stage_update_ms,gc_gen0_delta\n"
                            "7,380,15,0.2,12,0\n8,40,380,351,7,1\n")
            (folder / "sain-hitches.csv").write_text("frame,method,calls,selfMs\n"
                                                     "7,not_in_gameplay,1,55\n8,A,12,0.25\n8,B,1,1.5\n")
            output = io.StringIO()
            with contextlib.redirect_stdout(output):
                report_hitches(folder, {8: (0, 3.2), 9: (1, 25.1)}, {7: 15, 8: 380},
                               {8: (0, 0.1)}, path)
            lines = output.getvalue().splitlines()
            self.assertEqual(len(lines), 3)
            self.assertIn("F8 frame 380.00 | SAIN 3.20 | B self 1.50 | ORBIT Update 0.10 | fixed 351.00 | GC count 1", lines[1])
            self.assertEqual(lines[2], "F9 frame unknown | SAIN 25.10")
            with self.assertRaises(ValueError):
                loop_samples(path, {8: 19})
            with self.assertRaises(ValueError):
                loop_samples(path, {9: 15})

    def test_legacy_capture_without_breakdown(self):
        with tempfile.TemporaryDirectory() as temp:
            self.assertEqual(loop_samples(None, {}), {})
            report_hitches(Path(temp), {}, {}, {}, None)
