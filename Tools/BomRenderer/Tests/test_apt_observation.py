"""Synthetic lock observation; no real package manager is run."""
from pathlib import Path
import sys
import unittest
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parents[1]/"Deployment"))
import deploy_apt as apt
from deploy_common import DeployError


class AptObservationTests(unittest.TestCase):
    def test_default_timeout_900_and_configured_timeout(self):
        self.assertEqual(apt.timeout_seconds({}), 900)
        self.assertEqual(apt.timeout_seconds({"BOM_APT_LOCK_TIMEOUT_SECONDS":"120"}), 120)
        for value in ["0", "forever", "-1", "999999"]:
            with self.assertRaises(DeployError):
                apt.timeout_seconds({"BOM_APT_LOCK_TIMEOUT_SECONDS":value})

    def test_waits_for_active_operation_and_continues_after_release(self):
        with mock.patch.object(apt, "holders", side_effect=[[{"pid":1, "process":"unattended-upgrade"}], []]), \
             mock.patch.object(apt.time, "monotonic", side_effect=[0, 0]), \
             mock.patch.object(apt.time, "sleep") as sleep, mock.patch.object(apt, "emit"):
            apt.wait_idle({}, deadline=20)
        sleep.assert_called_once_with(10)

    def test_timeout_does_not_kill_or_delete_anything(self):
        with mock.patch.object(apt, "holders", return_value=[{"pid":1, "process":"apt.systemd.daily"}]), \
             mock.patch.object(apt.time, "monotonic", side_effect=[0, 21]), \
             mock.patch.object(apt.time, "sleep") as sleep:
            with self.assertRaisesRegex(DeployError, "APT_LOCK_TIMEOUT"):
                apt.wait_idle({}, deadline=20)
        sleep.assert_not_called()
