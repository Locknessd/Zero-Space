"""Private push gates must run before Git mutations; these tests never access GitHub."""
import importlib.util
from pathlib import Path
import sys
import unittest
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
spec = importlib.util.spec_from_file_location("private_push", ROOT / "push-private-source.py")
private = importlib.util.module_from_spec(spec)
spec.loader.exec_module(private)


class PrivatePushTests(unittest.TestCase):
    def test_source_migration_is_disabled_before_reading_any_source(self):
        with self.assertRaisesRegex(ValueError, "SOURCE_MIGRATION_DISABLED"):
            private.push({}, Path("not-used"), "v2026.11.23.1", False)

    def test_old_source_authorization_cannot_resume_migration(self):
        with self.assertRaisesRegex(ValueError, "SOURCE_MIGRATION_DISABLED"):
            private.push({"sourcePushAuthorization":"old authorization", "approvedSourcePaths":["Assets"]},
                         Path("not-used"), "v2026.11.23.1", True)
