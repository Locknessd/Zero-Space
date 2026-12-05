import sys
from pathlib import Path
import unittest
from unittest.mock import patch
sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
import publish_release as publisher


class DraftLookupTests(unittest.TestCase):
    def test_new_draft_waits_for_index_without_creating_or_overwriting_again(self):
        draft={"tag_name":"v2026.12.04.3","draft":True,"id":3}
        with patch.object(publisher,"find_release",side_effect=[None,None,draft]) as lookup, \
             patch.object(publisher.time,"sleep") as sleep, \
             patch.object(publisher,"command",side_effect=AssertionError("No mutation while waiting")):
            self.assertEqual(publisher.await_created_release("gh","fixture/private",draft["tag_name"]),draft)
            self.assertEqual(lookup.call_count,3)
            self.assertEqual(sleep.call_count,2)

    def test_draft_index_wait_is_bounded_and_keeps_candidate_retryable(self):
        with patch.object(publisher,"find_release",return_value=None) as lookup, \
             patch.object(publisher.time,"sleep"):
            with self.assertRaisesRegex(ValueError,"indexing is pending"):
                publisher.await_created_release("gh","fixture/private","v2026.12.04.3")
            self.assertEqual(lookup.call_count,8)

    def test_unpublished_draft_is_found_from_authenticated_release_list(self):
        draft={"tag_name":"v2026.11.23.4","draft":True,"id":1}
        with patch.object(publisher,"api",return_value=[draft]):
            self.assertEqual(publisher.find_release("gh","fixture/private","v2026.11.23.4"),draft)
    def test_duplicate_drafts_are_not_overwritten(self):
        draft={"tag_name":"v2026.11.23.4","draft":True,"id":1}
        with patch.object(publisher,"api",return_value=[draft,dict(draft,id=2)]):
            with self.assertRaisesRegex(ValueError,"Ambiguous"):
                publisher.find_release("gh","fixture/private","v2026.11.23.4")
