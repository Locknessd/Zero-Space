"""Synthetic evidence validation; no NVIDIA/LiveKit runtime claim."""
import copy
import json
from pathlib import Path
import sys
import tempfile
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "Deployment"))
from deploy_layers import layers
from deploy_profile import configure, validate, ID
from deploy_common import read_env, DeployError


def evidence():
    rows = []
    for rid, width, height in [("negotiated-A", 1920, 1080), ("negotiated-B", 1280, 720), ("negotiated-C", 854, 480)]:
        rows.append({"sid": "TR_fixture", "statsBatch": "3", "sourceEpoch": "1", "rid": rid,
                     "width": str(width), "height": str(height), "encodedInWindow": "295", "sentInWindow": "295",
                     "encodedDeltaValid": "true", "sentDeltaValid": "true", "encodeFps": "59", "streamFps": "59",
                     "hardwareEncoding": "true", "encoderName": "NVIDIA H264 Encoder", "codec": "video/H264",
                     "selectedBackend": "EncoderBackendNvenc", "active": "True"})
    return rows


class Simulcast480Tests(unittest.TestCase):
    def test_all_three_same_batch_unique_negotiated_rids(self):
        result = layers(evidence())
        self.assertTrue(result["threeLayersNvencVerified"])
        self.assertFalse(result["stable60FpsVerified"])
        self.assertFalse(result["frontendVerified"])

    def test_no_rid_assumptions_no_single_layer_success(self):
        self.assertFalse(layers(evidence()[:1])["threeLayersNvencVerified"])
        rows = evidence()
        rows[2]["rid"] = rows[0]["rid"]
        self.assertFalse(layers(rows)["threeLayersNvencVerified"])
        rows[2]["rid"] = ""
        self.assertFalse(layers(rows)["threeLayersNvencVerified"])

    def test_360_or_fractional853_is_not_854x480(self):
        for size in [(640, 360), (853, 480)]:
            rows = evidence()
            rows[-1].update(width=str(size[0]), height=str(size[1]))
            self.assertFalse(layers(rows)["threeLayersNvencVerified"])

    def test_old_mixed_batches_or_reconnects_cannot_assemble_success(self):
        for key in ["statsBatch", "sid", "sourceEpoch"]:
            rows = evidence()
            rows[0][key] = "old"
            self.assertFalse(layers(rows)["threeLayersNvencVerified"])

    def test_inactive_stalled_cpu_and_invalid_delta_are_distinct(self):
        for updates, expected in [({"active": "False"}, "inactive"),
                                  ({"encodedInWindow": "0"}, "stalled-or-paused"),
                                  ({"hardwareEncoding": "false", "encoderName": "OpenH264"}, "wrong-encoder"),
                                  ({"encodedDeltaValid": "false"}, "unverified")]:
            rows = evidence()
            rows[1].update(updates)
            result = layers(rows)
            self.assertEqual(result["layers"]["720p"]["status"], expected)
            self.assertFalse(result["threeLayersNvencVerified"])

    def test_profile_migration_only_changes_public_video_settings(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "renderer.env"
            path.write_text("BOM_RENDERER_TOKEN=synthetic-private\nDISPLAY=:77\nPULSE_SINK=working\n"
                            "LIVEKIT_VIDEO_LOW_HEIGHT=360\nLIVEKIT_VIDEO_SIMULCAST=0\n")
            configure(path)
            config = read_env(path)
            self.assertEqual(config["BOM_RENDERER_TOKEN"], "synthetic-private")
            self.assertEqual(config["DISPLAY"], ":77")
            self.assertEqual(config["PULSE_SINK"], "working")
            self.assertEqual(config["BOM_STREAM_PROFILE_ID"], ID)
            self.assertEqual(validate(config), (6500, 2500, 1000))
            config["LIVEKIT_VIDEO_BITRATE_KBPS"] = "8000"
            self.assertEqual(validate(config), (8000, 2500, 1000))
            config["LIVEKIT_VIDEO_LOW_HEIGHT"] = "360"
            with self.assertRaises(DeployError):
                validate(config)


if __name__ == "__main__":
    unittest.main(verbosity=2)
