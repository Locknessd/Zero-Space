"""Synthetic parser/aggregation cases; these are NOT runtime performance measurements."""
import importlib.util
import json
from pathlib import Path
import unittest

PATH = Path(__file__).resolve().parents[1] / "summarize-vfx-performance.py"
spec = importlib.util.spec_from_file_location("vfx_summary_test", PATH)
summary = importlib.util.module_from_spec(spec)
spec.loader.exec_module(summary)


class VfxMetricsChecks(unittest.TestCase):
    def test_encoder_spaces_and_empty_rid(self):
        row = summary.parse_line("[StreamingWebRTC] utc=2026-11-21T00:00:00Z rid= encodeFps=60 "
                                 "encoderName=NVIDIA H264 Encoder hardwareEncoding=true width=1920 height=1080")
        self.assertEqual(row["encoderName"], "NVIDIA H264 Encoder")
        self.assertEqual(row["rid"], "")
        self.assertEqual(row["width"], "1920")

    def test_only_explicit_window_counters_are_summed(self):
        rows = [summary.parse_line("[StreamingPerf] renderFps=59 busyDrops=100 busyDropsWindow=2"),
                summary.parse_line("[StreamingPerf] renderFps=58 busyDrops=103 busyDropsWindow=3")]
        result = summary.summarize(rows)
        self.assertEqual(result["windowCountersSum"]["busyDropsWindow"], 5)
        self.assertIn("UNAVAILABLE", result["frontendDecodedRenderedFps"])

    def test_missing_metrics_are_unavailable(self):
        result = summary.summarize([summary.parse_line("[StreamingPerf] readbackP95Ms=n/a")])
        self.assertEqual(result["render"]["readbackP95Ms"]["status"], "unavailable")
        self.assertEqual(result["threeNvenc1080_720_480EvidenceWindows"], 0)

    def test_require_simultaneous_encoding_evidence(self):
        rows = [summary.parse_line("[StreamingLayers] statsBatch=1 distinctEncodingRids=3 high1080Nvenc=True "
                                  "medium720Nvenc=False low480Nvenc=True"),
                summary.parse_line("[StreamingLayers] statsBatch=2 distinctEncodingRids=3 high1080Nvenc=True "
                                  "medium720Nvenc=True low480Nvenc=True")]
        self.assertEqual(summary.summarize(rows)["threeNvenc1080_720_480EvidenceWindows"], 1)
        rows[1].pop("distinctEncodingRids")
        self.assertEqual(summary.summarize(rows)["threeNvenc1080_720_480EvidenceWindows"], 0)

    def test_no_credentials_and_roundtrip_jsonl(self):
        jwt = ".".join(["eyJ" + "a" * 20, "b" * 20, "c" * 20])
        row = summary.parse_line("[StreamingPerf] renderFps=60 token=" + jwt + " note=" + jwt)
        self.assertNotIn("token", row)
        self.assertNotIn(jwt, json.dumps(row))
        self.assertEqual(summary.parse_line(json.dumps(row)), row)
        self.assertIsNone(summary.parse_line("[LiveKitPublisher] Token=" + jwt))

    def test_no_global_percentile_claim(self):
        result = summary.summarize([])
        self.assertIn("NOT global", summary.readable(result))


if __name__ == "__main__":
    unittest.main()
