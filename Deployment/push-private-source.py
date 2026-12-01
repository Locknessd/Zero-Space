"""Disabled legacy source uploader. Runtime deployment never migrates the Unity project."""
import argparse
import json
from pathlib import Path
import sys
sys.path.insert(0, str(Path(__file__).resolve().parent))
from release_common import config


def push(settings, review, tag, approved):
    raise ValueError("SOURCE_MIGRATION_DISABLED_BY_OWNER: authorization for full Unity source upload was revoked.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--config", type=Path, required=True)
    parser.add_argument("--review-directory", type=Path, required=True)
    parser.add_argument("--version", required=True)
    parser.add_argument("--approve-source-push", action="store_true")
    args = parser.parse_args()
    try:
        push(config(args.config, require_repositories=True), args.review_directory,
             args.version, args.approve_source_push)
    except (ValueError, OSError) as error:
        print(str(error), file=sys.stderr)
        raise SystemExit(1)
