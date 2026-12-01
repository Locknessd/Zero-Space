"""Synthetic package-manager contention checks; never installs packages or stops a service."""
import contextlib
import io
from pathlib import Path
import sys
import unittest
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "Deployment"))
import deploy_dependencies as dependencies
from deploy_common import DeployError

LOCK = ("E: Could not get lock /var/lib/dpkg/lock-frontend. "
        "It is held by process 6680 (unattended-upgr)\n"
        "E: Unable to acquire the dpkg frontend lock, is another process using it?")


class AptContentionTests(unittest.TestCase):
    def test_retries_lock_without_touching_update_process_or_lock_files(self):
        with mock.patch.object(dependencies, "run", side_effect=[(100, LOCK), (0, "installed")]) as run, \
             mock.patch.object(dependencies, "wait_idle"), \
             mock.patch.object(dependencies.time, "monotonic", side_effect=[0, 1]), \
             mock.patch.object(dependencies.time, "sleep") as sleep, contextlib.redirect_stdout(io.StringIO()):
            self.assertEqual(dependencies.apt_get(["install", "-y", "libpulse0"], {}, stream=True), "installed")
        self.assertEqual(run.call_count, 2)
        self.assertTrue(all(call.args[0] == ["apt-get", "-o", "DPkg::Lock::Timeout=1", "install", "-y", "libpulse0"]
                            for call in run.call_args_list))
        self.assertEqual(run.call_args.kwargs["env"]["LC_ALL"], "C")
        sleep.assert_called_once_with(10)

    def test_wait_is_bounded(self):
        with mock.patch.object(dependencies, "run", return_value=(100, LOCK)) as run, \
             mock.patch.object(dependencies, "wait_idle"), \
             mock.patch.object(dependencies.time, "monotonic", side_effect=[0, 901]), \
             mock.patch.object(dependencies.time, "sleep") as sleep:
            with self.assertRaisesRegex(DeployError, "remained locked"):
                dependencies.apt_get(["update"], {})
        run.assert_called_once()
        sleep.assert_not_called()

    def test_signature_permission_and_other_failures_are_not_retried(self):
        for message in ["E: Repository is not signed", "E: Could not open lock file (13: Permission denied)",
                        "E: Unable to locate package", "E: dpkg was interrupted"]:
            with mock.patch.object(dependencies, "run", return_value=(100, message)) as run, \
                 mock.patch.object(dependencies.time, "sleep") as sleep:
                with self.assertRaises(DeployError):
                    dependencies.apt_get(["update"], {})
                run.assert_called_once()
                sleep.assert_not_called()

    def test_driver_plan_is_rejected_before_actual_install(self):
        with mock.patch.object(dependencies.os, "geteuid", return_value=0, create=True), \
             mock.patch.object(dependencies, "require_clean_dpkg"), \
             mock.patch.object(dependencies, "run", side_effect=[(0, "updated"), (0, "Inst nvidia-driver-580 (580)")]) as apt:
            with self.assertRaisesRegex(DeployError, "driver"):
                dependencies.apt_install(["libpulse0"], {})
        self.assertEqual(apt.call_count, 2)

    def test_install_retry_revalidates_driver_plan(self):
        replies = [(0, "updated"), (0, "Inst libpulse0 (1)"), (100, LOCK), (0, "Inst nvidia-driver-580 (580)")]
        with mock.patch.object(dependencies.os, "geteuid", return_value=0, create=True), \
             mock.patch.object(dependencies, "require_clean_dpkg"), \
             mock.patch.object(dependencies, "run", side_effect=replies) as run, \
             mock.patch.object(dependencies.time, "sleep"), contextlib.redirect_stdout(io.StringIO()):
            with self.assertRaisesRegex(DeployError, "driver"):
                dependencies.apt_install(["libpulse0"], {})
        self.assertEqual(run.call_count, 4)
