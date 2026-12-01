import pathlib
import sys
import unittest
from unittest.mock import patch
sys.path.insert(0,str(pathlib.Path(__file__).resolve().parents[1]))
import source_transport as transport
from security_audit import findings


class SourceTransportTests(unittest.TestCase):
    def test_historical_upload_is_disabled(self):
        with self.assertRaisesRegex(ValueError,"SOURCE_MIGRATION_DISABLED"):
            transport.push_history("gh","https://github.com/fixture/private.git","feature")
    def test_fixture_classification_is_scoped_and_does_not_hide_other_values(self):
        literal=b'BOM_RENDERER_TOKEN=synthetic-private-fixture'
        self.assertFalse(findings(literal,"Deployment/Tests/test_fixture.py")[0]["reviewRequired"])
        self.assertTrue(findings(literal,"Assets/config.json")[0]["reviewRequired"])
        self.assertTrue(findings(b'BOM_RENDERER_TOKEN='+b'x'*48,"Deployment/Tests/test_fixture.py")[0]["reviewRequired"])
