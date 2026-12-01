"""Self-contained bootstrap embeds exactly the tested private transport implementation."""
import ast
import os
from pathlib import Path
import shutil
import subprocess
import unittest
ROOT=Path(__file__).resolve().parents[1]


class BootstrapTests(unittest.TestCase):
    def test_embedded_private_code_matches_tested_modules(self):
        content=(ROOT/"bootstrap.sh").read_text()
        for name in ["private_transport.py","private_bootstrap_main.py"]:
            self.assertIn((ROOT/name).read_text().rstrip(),content)
        code=content.split("<<'BOM_PRIVATE_PYTHON'\n",1)[1].rsplit("\nBOM_PRIVATE_PYTHON",1)[0]
        ast.parse(code)
        self.assertNotIn("browser_download_url",code)
        self.assertNotIn("raw.githubusercontent.com",content)
    def test_bash_syntax(self):
        bash=os.environ.get("BOM_TEST_BASH") or shutil.which("bash")
        if not bash:
            self.skipTest("Bash unavailable")
        subprocess.run([bash,"-n",ROOT/"bootstrap.sh"],check=True)
