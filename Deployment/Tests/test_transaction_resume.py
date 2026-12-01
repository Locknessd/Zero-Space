from pathlib import Path
import sys
import tempfile
import unittest
from unittest import mock

ROOT=Path(__file__).resolve().parents[2]
sys.path.insert(0,str(ROOT/"Tools/BomRenderer/Deployment"))
import deploy_download_state as state
from deploy_common import DeployError, write_json


class ResumeTests(unittest.TestCase):
    def test_same_live_transaction_resumes_without_starting_another(self):
        with tempfile.TemporaryDirectory() as temporary:
            root=Path(temporary)
            record={"version":"v2026.11.23.1", "process":{"pid":123}, "state":str(root/"result")}
            write_json(root/"active-transaction.json",record)
            with mock.patch.object(state,"matching",return_value=True):
                self.assertEqual(state.resume_record(root,root/"stable","v2026.11.23.1"),record)
                with self.assertRaisesRegex(DeployError,"IN_PROGRESS"):
                    state.resume_record(root,root/"stable","v2026.11.23.2")

    def test_finished_failed_transaction_allows_safe_retry(self):
        with tempfile.TemporaryDirectory() as temporary:
            root=Path(temporary)
            write_json(root/"active-transaction.json",{"version":"v2026.11.23.1","state":str(root/"result")})
            write_json(root/"result",{"status":"FAILED"})
            with mock.patch.object(state,"matching",return_value=False):
                self.assertIsNone(state.resume_record(root,root/"stable","v2026.11.23.1"))
