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
    def test_public_archive_excludes_private_source_and_native_bundle_and_cannot_publish_bootstrap(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            build = root/"build"
            files = []
            names = REQUIRED + ["Assets/Scripts/private.cs", "BomRenderer_Data/Managed/Assembly-CSharp.dll",
                                "Tools/BomRenderer/Native/private.rs"]
            for name in names:
                path = build/name
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_text("synthetic "+name)
                files.append({"path":name, "sha256":sha(path)})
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
                             {"bootstrap.sh", "README.md", "release-channel.json"})
