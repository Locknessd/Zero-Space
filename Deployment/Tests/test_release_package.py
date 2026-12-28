"""Exercise actual curated packaging using synthetic Player bytes, never a production hardware claim."""
from pathlib import Path
import sys
import tempfile
import unittest
from unittest import mock
import zipfile

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT/"Deployment"))
sys.path.insert(0, str(ROOT/"Tools/BomRenderer/Deployment"))
from release_common import config, sha, write, read
from deploy_manifest import REQUIRED
import prepare_release as package


class PackageTests(unittest.TestCase):
    def test_auto_repackage_reuses_player_and_requires_dual_mode_native(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            build = root/"build"
            names = REQUIRED + ["renderer-flavor"]
            for name in names:
                path = build/name
                path.parent.mkdir(parents=True,exist_ok=True)
                path.write_text("synthetic compiled player or runtime tool")
            profile = read(ROOT/"Tools/BomRenderer/stream-profile.json")
            write(build/"Tools/BomRenderer/stream-profile.json",dict(profile,runtimeVariant="GPU"))
            (build/"renderer-flavor").write_text("GPU\n")
            write(build/"build-manifest.json",{"schema":1,"buildId":"existing-gpu-player","buildUtc":"fixture",
                "unityVersion":"6000.4.0f1","target":"Linux x86_64",
                "files":[{"path":n,"sha256":sha(build/n)} for n in names]})
            settings = dict(config(),runtimeVariantOverride="AUTO",distributionVisibility="private",
                            privatePublicationApproved=True)
            with mock.patch.object(package,"inspect",return_value={"status":"NATIVE_ARTIFACT_ATTESTED"}) as inspect, \
                 mock.patch.object(package,"credentials",return_value=[]):
                result = package.prepare(build,root/"release",settings,"v2026.12.04.3")
                public = package.prepare(build, root/"source-repo-build", dict(settings,
                    distributionVisibility="public", publicPublicationApproved=True,
                    runtimeReadme="Docs/BOM_BUILD_LINUX_DEPLOY.md"), "v2026.12.28.1")
                self.assertTrue(public["publishable"])
                with zipfile.ZipFile(public["archive"]) as archive:
                    self.assertEqual(archive.read("README-DEPLOY.md"),
                                     (ROOT/"Docs/BOM_BUILD_LINUX_DEPLOY.md").read_bytes())
            self.assertEqual(result["runtimeVariant"],"AUTO")
            self.assertTrue(inspect.call_args.kwargs["automatic"])
            with zipfile.ZipFile(result["archive"]) as archive:
                self.assertEqual(archive.read("renderer-flavor").strip(),b"AUTO")
                self.assertEqual(archive.read("BomRenderer.x86_64"),(build/"BomRenderer.x86_64").read_bytes())
                self.assertIn("Tools/BomRenderer/Deployment/deploy_auto.py",archive.namelist())
            self.assertEqual(read(root/"release/runtime/build-manifest.json")["unityPlayerReusedFromBuild"],
                             "existing-gpu-player")

    def test_cpu_package_preserves_built_flavor_and_requires_software_native_attestation(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            build = root/"build"
            names = REQUIRED + ["renderer-flavor"]
            for name in names:
                path = build/name
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_text("fixture")
            profile = read(ROOT/"Tools/BomRenderer/stream-profile.json")
            profile.update(runtimeVariant="CPU", encoderPolicy="SOFTWARE", renderingPolicy="MESA_LLVMPIPE")
            write(build/"Tools/BomRenderer/stream-profile.json", profile)
            (build/"renderer-flavor").write_text("CPU\n")
            (build/"renderer.env.example").write_text("LIVEKIT_VIDEO_ENCODER=SOFTWARE\nLIVEKIT_REQUIRE_HARDWARE=0\n")
            write(build/"build-manifest.json", {"schema":1, "buildUtc":"fixture", "unityVersion":"6000.4.0f1",
                "target":"Linux x86_64", "files":[{"path":n,"sha256":sha(build/n)} for n in names]})
            settings = dict(config(), distributionVisibility="private", privatePublicationApproved=True)
            with mock.patch.object(package, "inspect", return_value={"status":"NATIVE_ARTIFACT_ATTESTED"}) as inspect, \
                 mock.patch.object(package, "credentials", return_value=[]):
                result = package.prepare(build, root/"release", settings, "v2026.12.04.2")
            self.assertTrue(result["publishable"])
            self.assertEqual(result["runtimeVariant"], "CPU")
            self.assertTrue(inspect.call_args.kwargs["software"])
            with zipfile.ZipFile(result["archive"]) as archive:
                self.assertEqual(archive.read("renderer-flavor"), b"CPU\n")
                self.assertIn(b"LIVEKIT_VIDEO_ENCODER=SOFTWARE", archive.read("renderer.env.example"))
                self.assertIn("Tools/BomRenderer/Native/verify-software-plugin.py", archive.namelist())
            data = read(root/"release/runtime/build-manifest.json")
            self.assertEqual(data["productionVideoProfile"], profile)

    def test_public_archive_excludes_private_source_and_native_bundle_and_cannot_publish_bootstrap(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            build = root/"build"
            files = []
            names = REQUIRED + ["renderer-flavor", "Assets/Scripts/private.cs", "BomRenderer_Data/Managed/Assembly-CSharp.dll",
                                "Tools/BomRenderer/Native/private.rs"]
            for name in names:
                path = build/name
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_text("synthetic "+name)
                files.append({"path":name, "sha256":sha(path)})
            write(build/"Tools/BomRenderer/stream-profile.json", read(ROOT/"Tools/BomRenderer/stream-profile.json"))
            (build/"renderer-flavor").write_text("GPU\n")
            for item in files:
                item["sha256"] = sha(build/item["path"])
            write(build/"build-manifest.json", {"schema":1, "files":files, "buildUtc":"fixture",
                                               "unityVersion":"6000.4.0f1", "target":"Linux x86_64"})
            native = {"status":"BLOCKED_NATIVE_DISTRIBUTION", "runtimeLayersVerified":False}
            with mock.patch.object(package, "inspect", return_value=native), mock.patch.object(package, "credentials", return_value=[]):
                result = package.prepare(build, root/"release", config(), "v2026.11.23.1")
            self.assertFalse(result["publishable"])
            with zipfile.ZipFile(result["archive"]) as archive:
                names = archive.namelist()
                self.assertFalse(any(x.endswith((".cs", ".rs", ".cpp", ".gz", ".ppk", ".env")) for x in names))
                self.assertEqual(archive.getinfo("BomRenderer.x86_64").external_attr >> 16 & 0o111, 0o111)
                self.assertIsNone(archive.testzip())
                data = read(root/"release/runtime/build-manifest.json")
                self.assertEqual(data["distribution"]["nativeStatus"], "BLOCKED_NATIVE_DISTRIBUTION")
            self.assertEqual({p.name for p in (root/"release/public-repository").iterdir()},
                             {"bootstrap.sh", "README.md", "release-channel.json", "DEPLOY-GPU.md", "DEPLOY-CPU.md", "DEPLOY-AUTO.md"})
