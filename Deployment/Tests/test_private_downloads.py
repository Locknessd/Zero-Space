"""Synthetic transport only: no real credential is used or persisted by these tests."""
import io
import json
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import patch
from urllib.error import HTTPError
sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
import private_transport as private
from private_entry import trusted_command


class Response(io.BytesIO):
    def __init__(self,data,status=200,headers=None):
        super().__init__(data)
        self.status=status
        self.headers=headers or {}


class Opener:
    def __init__(self,*responses):
        self.responses=list(responses)
        self.requests=[]
    def open(self,request,timeout):
        self.requests.append(request)
        response=self.responses.pop(0)
        if isinstance(response,Exception):
            raise response
        return response


def client(*responses):
    opener=Opener(*responses)
    return private.PrivateDownloads("github_pat_"+"synthetic"*5,opener),opener


class PrivateDownloadTests(unittest.TestCase):
    def test_authorization_stays_on_fixed_api_and_is_removed_from_redirects(self):
        redirect=HTTPError(private.API+"/releases/assets/1",302,"Found",
                           {"Location":"https://release-assets.githubusercontent.com/blob?signed=fixture"},None)
        transport,opener=client(redirect,Response(b"data"))
        with transport.binary(1) as response:
            self.assertEqual(response.read(),b"data")
        self.assertIsNotNone(opener.requests[0].get_header("Authorization"))
        self.assertIsNone(opener.requests[1].get_header("Authorization"))
        self.assertIsNone(opener.requests[1].get_header("Cookie"))
        self.assertTrue(all(r.get_method()=="GET" for r in opener.requests))
    def test_source_repo_untrusted_redirect_and_non_fgt_are_rejected(self):
        transport,opener=client()
        for url in ["https://api.github.com/repos/s0nkate/bom-renderer-source",
                    private.API+"/../bom-renderer-source"]:
            with self.assertRaises(private.DownloadError):
                transport.request(url,authenticated=True)
        self.assertFalse(opener.requests)
        redirect=HTTPError(private.API,302,"Found",{"Location":"https://unrelated.invalid/file"},None)
        transport,_=client(redirect)
        with self.assertRaises(private.DownloadError):
            transport.binary(1)
        with self.assertRaises(private.DownloadError):
            private.PrivateDownloads("not-a-fine-grained-token")
    def test_public_repo_or_cleared_credentials_cannot_be_used(self):
        transport,_=client(Response(json.dumps({"full_name":private.REPOSITORY,"private":False}).encode()))
        with self.assertRaises(private.DownloadError):
            transport.verify_repository()
        transport.close()
        with self.assertRaises(private.DownloadError):
            transport.request(private.API,authenticated=True)
    def test_download_resume_range_ignored_cache_and_bad_checksum(self):
        payload=b"firstsecond"
        expected=__import__('hashlib').sha256(payload).hexdigest()
        with tempfile.TemporaryDirectory() as temporary:
            cache=Path(temporary)/"release.zip"
            partial=cache.with_name(cache.name+".partial")
            partial.write_bytes(b"first")
            transport,opener=client(Response(b"second",206,{"Content-Range":"bytes 5-10/11"}))
            transport.download({"id":1,"size":11},cache,expected)
            self.assertEqual(cache.read_bytes(),payload)
            self.assertEqual(opener.requests[0].get_header("Range"),"bytes=5-")
            transport.download({"id":1,"size":11},cache,expected)
            self.assertEqual(len(opener.requests),1)
            cache.unlink()
            partial.write_bytes(b"first")
            transport,_=client(Response(payload))
            transport.download({"id":1,"size":11},cache,expected)
            self.assertEqual(cache.read_bytes(),payload)
            cache.unlink()
            transport,_=client(Response(b"wrong"))
            with self.assertRaises(private.DownloadError):
                transport.download({"id":1,"size":5},cache,expected)
            self.assertFalse(cache.exists())
    def test_entry_is_short_static_hidden_prompt_no_secret_args_no_redirect_follow(self):
        command=trusted_command(private.REPOSITORY,"a"*40,"b"*64,"v2026.11.23.4","c"*64,"/workspace/bom-renderer")
        self.assertLess(len(command),4096)
        self.assertIn('read -r -s',command)
        self.assertIn('--header @/dev/fd/4',command)
        self.assertIn('--token-fd 3',command)
        self.assertIn('unset tok',command)
        self.assertIn('curl -q ',command)
        self.assertNotIn('--location',command)
        self.assertNotIn('raw.githubusercontent.com',command)
        with self.assertRaises(ValueError):
            trusted_command("s0nkate/bom-renderer-source","a"*40,"b"*64,"v2026.11.23.4","c"*64,"/workspace/bom-renderer")
    def test_setup_receives_terminal_only_after_credentials_are_discarded(self):
        source=(Path(__file__).resolve().parents[1]/"private_bootstrap_main.py").read_text()
        self.assertLess(source.index('client.close()'),source.index('os.execv('))
        self.assertLess(source.index('os.dup2(terminal,0)'),source.index('os.execv('))
        self.assertIn('os.environ.pop(key,None)',source)
