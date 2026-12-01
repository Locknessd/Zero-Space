"""Pending kernel/driver package guards; no real package manager or GPU operation."""
from pathlib import Path
import sys
import unittest
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "Deployment"))
import deploy_dependencies as dependencies
from deploy_common import DeployError


class DpkgSafetyTests(unittest.TestCase):
    def test_unconfigured_packages_stop_before_any_apt(self):
        with mock.patch.object(dependencies.os, "geteuid", return_value=0, create=True), \
             mock.patch.object(dependencies, "run", return_value=(0, "linux-headers-5.15.0-1113-kvm is half configured")) as run, \
             mock.patch.object(dependencies, "apt_get") as apt:
            with self.assertRaisesRegex(DeployError, "No APT installation was started"):
                dependencies.apt_install(["libpulse0"], {})
        self.assertEqual(run.call_args.args[0], ["dpkg", "--audit"])
        apt.assert_not_called()

    def test_audit_failure_is_not_treated_as_clean(self):
        with mock.patch.object(dependencies, "run", return_value=(2, "audit unavailable")):
            with self.assertRaises(DeployError):
                dependencies.require_clean_dpkg({})

    def test_pending_configuration_actions_are_not_allowed(self):
        for action in ["Inst", "Remv", "Conf"]:
            for package in ["nvidia-dkms-580-open", "linux-image-5.15.0-1113-kvm", "linux-headers-kvm", "linux-kvm"]:
                with self.assertRaises(DeployError):
                    dependencies.reject_driver_plan(action + " " + package + " (1)")
        dependencies.reject_driver_plan("Inst linux-libc-dev (1)\nConf libpulse0 (1)")

    def test_state_change_after_plan_prevents_install(self):
        replies = [(0, ""), (0, "updated"), (0, ""), (0, "Inst libpulse0 (1)"), (0, "kernel pending")]
        with mock.patch.object(dependencies.os, "geteuid", return_value=0, create=True), \
             mock.patch.object(dependencies, "run", side_effect=replies) as run:
            with self.assertRaisesRegex(DeployError, "incomplete"):
                dependencies.apt_install(["libpulse0"], {})
        self.assertFalse(any("install" in call.args[0] and "-s" not in call.args[0] for call in run.call_args_list))

    def test_state_is_reaudited_after_a_lock_retry(self):
        from test_apt_contention import LOCK
        replies = [(0, ""), (0, "updated"), (0, ""), (0, "Inst libpulse0 (1)"), (0, ""),
                   (100, LOCK), (0, "pending NVIDIA DKMS")]
        with mock.patch.object(dependencies.os, "geteuid", return_value=0, create=True), \
             mock.patch.object(dependencies, "run", side_effect=replies) as run, \
             mock.patch.object(dependencies.time, "sleep"), mock.patch.object(dependencies, "emit"):
            with self.assertRaisesRegex(DeployError, "incomplete"):
                dependencies.apt_install(["libpulse0"], {})
        installs = [call for call in run.call_args_list if "install" in call.args[0] and "-s" not in call.args[0]]
        self.assertEqual(len(installs), 1)
