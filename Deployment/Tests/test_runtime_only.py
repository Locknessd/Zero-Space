"""Runtime publication cannot commit/push the Unity project or require private source access."""
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch
sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
import publish_release as publisher
import release_common as common
import github_policy as policy


class RuntimeOnlyTests(unittest.TestCase):
    def test_publishing_enters_only_the_isolated_public_checkout(self):
        with tempfile.TemporaryDirectory() as temporary:
            root=Path(temporary)
            common.write(root/"release-summary.json",{"version":"v2026.11.23.2"})
            cfg={"deploymentRepository":"fixture/public","releaseWorkspace":str(root/"workspace")}
            with patch.object(publisher,"publication_gate"), patch.object(publisher,"access"), \
                 patch.object(publisher,"gh_path",return_value="gh"), \
                 patch.object(publisher,"push_source",side_effect=AssertionError("No Unity source upload")) as source, \
                 patch.object(publisher,"command",side_effect=ValueError("STOP_AT_PUBLIC_CLONE")) as command:
                with self.assertRaisesRegex(ValueError,"STOP_AT_PUBLIC_CLONE"):
                    publisher.publish(cfg,root,approved=True)
                source.assert_not_called()
                self.assertIn("clone",command.call_args.args[0])
                self.assertIn("https://github.com/fixture/public.git",command.call_args.args[0])
    def test_access_checks_both_repositories_are_private(self):
        def metadata(gh,path):
            return {"full_name":path.removeprefix("repos/"),"private":True,"permissions":{"push":True}}
        with patch.object(publisher,"command"), patch.object(publisher,"api",side_effect=metadata) as api:
            publisher.access("gh",{"sourceRepository":"fixture/native","deploymentRepository":"fixture/deploy"})
            self.assertEqual(api.call_count,2)
    def test_optional_native_repository_is_not_required_to_publish_runtime(self):
        with tempfile.TemporaryDirectory() as temporary:
            path=Path(temporary)/"config.json"
            common.write(path,{"deploymentRepository":"fixture/public"})
            self.assertIsNone(common.config(path,require_repositories=True)["sourceRepository"])
    def test_old_configuration_cannot_reenable_source_migration(self):
        with self.assertRaisesRegex(ValueError,"SOURCE_MIGRATION_DISABLED"):
            policy.publication_gate({"sourcePublishingEnabled":True},Path("not-used"),True)
        with self.assertRaisesRegex(ValueError,"SOURCE_MIGRATION_DISABLED"):
            publisher.push_source("gh",{"approvedSourcePaths":["Assets"]},"v2026.11.23.2",Path("not-used"))
    def test_release_workspaces_must_stay_outside_the_unity_project(self):
        with self.assertRaisesRegex(ValueError,"outside"):
            common.outside_project(common.ROOT/"Builds/public-runtime")
    def test_approval_resolves_only_the_authorization_hold_without_repacking(self):
        with tempfile.TemporaryDirectory() as temporary:
            root=Path(temporary)
            (root/"assets").mkdir()
            (root/"public-repository").mkdir()
            archive=root/"assets/BomRenderer-Linux-x86_64.zip"
            archive.write_bytes(b"synthetic-reviewed-runtime")
            bootstrap=root/"public-repository/bootstrap.sh"
            bootstrap.write_bytes(b"synthetic-bootstrap")
            common.write(root/"release-summary.json",{
                "sha256":common.sha(archive),"publishable":False,"nativeStatus":"NATIVE_ARTIFACT_ATTESTED",
                "blockers":["WAITING_FOR_PUBLIC_RUNTIME_REDISTRIBUTION_APPROVAL"]})
            settings={"distributionVisibility":"private","privatePublicationApproved":True,
                "nativeDistribution":"prebuilt","approvedArchiveSha256":common.sha(archive),
                "approvedBootstrapSha256":common.sha(bootstrap),
                "approvedPublicAllowlistSha256":common.sha(common.ROOT/"Deployment/public-artifact-allowlist.json")}
            policy.publication_gate(settings,root,True)
            self.assertEqual(archive.read_bytes(),b"synthetic-reviewed-runtime")
            settings["distributionVisibility"]="public"
            with self.assertRaisesRegex(ValueError,"PRIVATE_RUNTIME"):
                policy.publication_gate(settings,root,True)
    def test_public_visibility_is_rejected_before_any_upload(self):
        info={"full_name":"fixture/native","private":False,"permissions":{"push":True}}
        with patch.object(publisher,"command"),patch.object(publisher,"api",return_value=info):
            with self.assertRaisesRegex(ValueError,"visibility"):
                publisher.access("gh",{"sourceRepository":"fixture/native","deploymentRepository":"fixture/deploy"})
