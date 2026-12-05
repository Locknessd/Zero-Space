"""Offline contracts; test repositories/hashes are synthetic and never published."""
import importlib.util
import json
from pathlib import Path
import sys
import tempfile
import unittest
from unittest import mock

DEPLOY = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(DEPLOY))
import public_policy as policy
import github_policy as gates
import publish_release as publisher
import release_common as common
from security_audit import scan_file
from native_release import inspect
import native_release
from prepare_release import credentials


class PublicReleaseTests(unittest.TestCase):
    def test_auto_native_requires_both_encoders_and_clean_cpu_load_evidence(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            plugin = root/"liblivekit_ffi.so"
            plugin.write_bytes(b"synthetic-elf-body")
            report = root/"validation.json"
            data = {"sha256":common.sha(plugin), "abi":{"eagerLoadVerified":True,"hostGlibc":"2.35"},
                    "policyAbi":1,"simulcastAbi":2,"exact480Contract":1,"nvencCompiled":True,
                    "softwareSimulcastAbi":1,"encoderPolicy":"NVENC_REQUIRED"}
            symbols = set(native_release.REQUIRED) | {"livekit_bom_software_simulcast_v1"}
            with mock.patch.object(native_release, "exports", return_value=symbols):
                common.write(report,data)
                self.assertEqual(inspect(plugin,report,automatic=True)["status"],"BLOCKED_NATIVE_DISTRIBUTION")
                data["cpuOnlyHostEagerLoadVerified"] = True
                common.write(report,data)
                self.assertEqual(inspect(plugin,report,automatic=True)["status"],"NATIVE_ARTIFACT_ATTESTED")
                data["nvencCompiled"] = False
                common.write(report,data)
                self.assertEqual(inspect(plugin,report,automatic=True)["status"],"BLOCKED_NATIVE_DISTRIBUTION")
                with self.assertRaises(ValueError):
                    inspect(plugin,report,software=True,automatic=True)

    def test_cpu_native_cannot_reuse_gpu_only_attestation(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            plugin = root/"liblivekit_ffi.so"
            plugin.write_bytes(b"synthetic-elf-body")
            report = root/"validation.json"
            data = {"sha256":common.sha(plugin), "abi":{"eagerLoadVerified":True,"hostGlibc":"2.35"},
                    "policyAbi":1,"simulcastAbi":2,"exact480Contract":1,"nvencCompiled":True}
            common.write(report, data)
            symbols = set(native_release.REQUIRED)
            with mock.patch.object(native_release, "exports", return_value=symbols):
                self.assertEqual(inspect(plugin, report)["status"], "NATIVE_ARTIFACT_ATTESTED")
                self.assertEqual(inspect(plugin, report, software=True)["status"], "BLOCKED_NATIVE_DISTRIBUTION")
                symbols.add("livekit_bom_software_simulcast_v1")
                data.update(softwareSimulcastAbi=1, encoderPolicy="SOFTWARE", nvencCompiled=False)
                common.write(report, data)
                cpu = inspect(plugin, report, software=True)
                self.assertEqual(cpu["status"], "NATIVE_ARTIFACT_ATTESTED")
                self.assertFalse(cpu["runtimeLayersVerified"])

    def test_public_json_token_endpoint_is_not_treated_as_private_credential(self):
        with tempfile.TemporaryDirectory() as temporary:
            path = Path(temporary)/"config.json"
            common.write(path, {"tokenEndpoint":"https://example.invalid/api/token",
                                "rendererToken":"synthetic-private-fixture"})
            values = credentials(path)
            self.assertNotIn(b"https://example.invalid/api/token", values)
            self.assertIn(b"synthetic-private-fixture", values)
    def test_private_source_never_matches_public_allowlist(self):
        for name in ["Assets/Scripts/Core/GameManager.cs", ".git/config", "renderer.env", "id.ppk",
                     "Tools/BomRenderer/Native/Source/livekit-pinned.tar.gz", "Tools/BomRenderer/Native/bom_simulcast.rs",
                     "BomRenderer_Data/Plugins/extra.so", "../UnityPlayer.so", "C:\\secret", "UnityPlayer_s.debug"]:
            self.assertFalse(policy.allowed(name), name)
        for name in ["BomRenderer.x86_64", "UnityPlayer.so", "renderer.env.example",
                     "BomRenderer_Data/Managed/Assembly-CSharp.dll", "Tools/BomRenderer/Deployment/deploy_download.py"]:
            self.assertTrue(policy.allowed(name), name)

    def test_allowlist_tools_exist_and_no_build_source_is_selected(self):
        root = DEPLOY.parent
        for name in policy.ROOT_FILES + policy.tool_paths():
            source = root/name if name.startswith("Tools/") else root/"Tools/BomRenderer"/name
            self.assertTrue(source.is_file(), name)
        self.assertFalse(policy.description()["nativeSourceIncluded"])

    def test_visibility_identity_and_permissions_fail_closed(self):
        repo = {"full_name":"fixture/bom-renderer-source", "private":True, "permissions":{"push":True}}
        self.assertEqual(gates.verify_repository(repo, repo["full_name"], True), repo)
        for changed in [dict(repo, private=False), dict(repo, full_name="other/repo"), dict(repo, permissions={})]:
            with self.assertRaises(ValueError):
                gates.verify_repository(changed, repo["full_name"], True)

    def test_no_publication_without_approval_native_and_distribution_approval(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            common.write(root/"release-summary.json", {"version":"v2026.11.23.1", "publishable":False,
                         "blockers":["BLOCKED_NATIVE_DISTRIBUTION"]})
            with self.assertRaisesRegex(ValueError, "APPROVAL"):
                gates.publication_gate({}, root, False)
            settings = {"distributionVisibility":"private", "privatePublicationApproved":True}
            with self.assertRaisesRegex(ValueError, "BLOCKED_NATIVE"):
                gates.publication_gate(settings, root, True)

    def test_local_bootstrap_ffi_is_not_claimed_production_ready(self):
        library = DEPLOY.parent/"Assets/client-sdk-unity-main/Runtime/Plugins/ffi-linux-x86_64/liblivekit_ffi.so"
        result = inspect(library)
        self.assertEqual(result["status"], "BLOCKED_NATIVE_DISTRIBUTION")
        self.assertIn("livekit_bom_simulcast_v2", result["missingExports"])
        self.assertFalse(result["runtimeLayersVerified"])

    def test_utf8_utf16_private_value_and_private_key_are_rejected(self):
        with tempfile.TemporaryDirectory() as temporary:
            file = Path(temporary)/"data"
            for encoding in ["utf-8", "utf-16le"]:
                file.write_bytes(("eyJ"+"a"*12+"."+"b"*12+"."+"c"*12).encode(encoding))
                with self.assertRaises(ValueError):
                    scan_file(file)
            file.write_bytes(b"-----BEGIN " + b"OPENSSH PRIVATE " + b"KEY-----")
            with self.assertRaises(ValueError):
                scan_file(file)

    def test_dry_run_cannot_push_or_publish(self):
        with tempfile.TemporaryDirectory() as temporary:
            release = Path(temporary)
            common.write(release/"release-summary.json", {"version":"v2026.11.23.1", "blockers":["native"]})
            with mock.patch.object(publisher, "command", side_effect=AssertionError("No process allowed")):
                result = publisher.publish({"sourceRepository":"fixture/source", "deploymentRepository":"fixture/deploy"},
                                           release, dry=True)
            self.assertFalse(result["mutations"])
            self.assertFalse(result["repositoryVisibilityVerified"])

    def test_one_command_pins_bootstrap_and_archive_independently(self):
        line = publisher.trusted_command("s0nkate/bom-renderer-deploy", "a"*40, "b"*64, "v2026.11.23.1", "c"*64,
                                         "/workspace/bom-renderer")
        self.assertIn("sha256sum -c -", line)
        self.assertIn("--archive-sha256", line)
        self.assertIn("a"*40, line)
        self.assertNotIn("| bash", line)
        with self.assertRaises(ValueError):
            publisher.trusted_command("OWNER/deploy", "a"*40, "b"*64, "v2026.11.23.1", "c"*64, "/")

    def test_stable_cannot_be_promoted_without_real_evidence(self):
        with tempfile.TemporaryDirectory() as temporary:
            path = Path(temporary)/"evidence.json"
            common.write(path, {"outboundRows":[], "frontendRows":[], "operatorReviewedCombatAudioReconnect":True})
            with self.assertRaises(ValueError):
                gates.runtime_evidence(path)
