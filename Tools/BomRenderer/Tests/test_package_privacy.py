import importlib.util
from pathlib import Path
import sys
import tempfile
import unittest

TOOLS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(TOOLS / "Deployment"))
spec = importlib.util.spec_from_file_location("package_privacy", TOOLS / "package-linux-full.py")
package = importlib.util.module_from_spec(spec)
spec.loader.exec_module(package)


class PrivacyTests(unittest.TestCase):
    def test_public_endpoint_is_not_a_secret_but_token_is_checked_in_both_encodings(self):
        credential = "synthetic-private-fixture"
        values = {"LIVEKIT_TOKEN_ENDPOINT": "https://example.invalid/api/token", "BOM_RENDERER_TOKEN": credential}
        secrets = package.private_values(values)
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "public.txt"
            path.write_text(values["LIVEKIT_TOKEN_ENDPOINT"])
            package.scan(path, secrets)
            for encoding in ["utf-8", "utf-16le"]:
                path.write_bytes(credential.encode(encoding))
                with self.assertRaisesRegex(ValueError, "credential detected"):
                    package.scan(path, secrets)


if __name__ == "__main__":
    unittest.main()
