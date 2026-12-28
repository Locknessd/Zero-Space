"""GitHub and Git emit UTF-8 even when the Windows host locale is cp1252."""
from pathlib import Path
import sys
import unittest

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from release_common import command


class ReleaseEncoding(unittest.TestCase):
    def test_multilingual_deployment_document_output(self):
        message = 'Hướng dẫn triển khai Linux và Windows — PRIVATE'
        code = 'import sys;sys.stdout.buffer.write(' + repr(message.encode('utf-8')) + ')'
        self.assertEqual(command([sys.executable, '-c', code]), message)
