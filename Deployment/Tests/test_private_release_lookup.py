import sys
from pathlib import Path
import unittest
from unittest.mock import patch
sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
import publish_release as publisher


class DraftLookupTests(unittest.TestCase):
    def test_unpublished_draft_is_found_from_authenticated_release_list(self):
        draft={"tag_name":"v2026.11.23.4","draft":True,"id":1}
        with patch.object(publisher,"api",return_value=[draft]):
            self.assertEqual(publisher.find_release("gh","fixture/private","v2026.11.23.4"),draft)
    def test_duplicate_drafts_are_not_overwritten(self):
        draft={"tag_name":"v2026.11.23.4","draft":True,"id":1}
        with patch.object(publisher,"api",return_value=[draft,dict(draft,id=2)]):
            with self.assertRaisesRegex(ValueError,"Ambiguous"):
                publisher.find_release("gh","fixture/private","v2026.11.23.4")
