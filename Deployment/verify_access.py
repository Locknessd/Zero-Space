"""Read-only Phase B repository/auth checks; never changes visibility or requests token text."""
import argparse
from pathlib import Path
import sys
sys.path.insert(0, str(Path(__file__).resolve().parent))
from release_common import config, gh_path
from publish_release import access

if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--config", type=Path, required=True)
    a = p.parse_args()
    access(gh_path(), config(a.config, True))
    print("PASS: both repositories PRIVATE, identities/write access verified; no Unity source migration.")
