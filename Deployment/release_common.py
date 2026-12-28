"""Local release utilities. No token retrieval, automatic remote changes or implicit publication."""
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess

ROOT = Path(__file__).resolve().parent.parent
_installed_git = Path(os.environ.get("ProgramFiles", "C:/Program Files")) / "Git/cmd/git.exe"
GIT = shutil.which("git") or (str(_installed_git) if _installed_git.is_file() else str(
    Path(os.environ.get("ProgramFiles", "C:/Program Files")) /
    "Microsoft Visual Studio/2022/Community/Common7/IDE/CommonExtensions/Microsoft/TeamFoundation/Team Explorer/Git/cmd/git.exe"))


def sha(path):
    h = hashlib.sha256()
    with Path(path).open("rb") as source:
        for block in iter(lambda: source.read(1024 * 1024), b""):
            h.update(block)
    return h.hexdigest()


def read(path):
    return json.loads(Path(path).read_text(encoding="utf-8-sig"))


def write(path, value):
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, indent=2) + "\n", encoding="utf-8")


def command(args, cwd=ROOT, timeout=120):
    result = subprocess.run([str(x) for x in args], cwd=cwd, text=True, encoding="utf-8", stdout=subprocess.PIPE,
                            stderr=subprocess.PIPE, timeout=timeout)
    if result.returncode:
        # Do not echo remote arguments, tokens, private paths or GitHub response bodies on failure.
        raise ValueError(Path(str(args[0])).name + " failed with exit " + str(result.returncode))
    return result.stdout.strip()


def repository(value):
    value = (value or "").removeprefix("https://github.com/").removesuffix(".git").rstrip("/")
    if not re.fullmatch(r"[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+", value) or value.startswith("OWNER/"):
        raise ValueError("WAITING_FOR_REPOSITORY_CONFIGURATION")
    return value


def version(value):
    if not re.fullmatch(r"v\d{4}\.\d{2}\.\d{2}\.\d+", value):
        raise ValueError("Use a unique version such as v2026.11.23.1")
    return value


def config(path=None, require_repositories=False):
    result = read(path or ROOT / "Deployment/release-config.example.json")
    if require_repositories:
        source = repository(result["sourceRepository"]) if result.get("sourceRepository") else None
        public = repository(result.get("deploymentRepository"))
        if source == public:
            raise ValueError("Private source and public deployment repositories must differ.")
        result.update(sourceRepository=source, deploymentRepository=public)
    return result


def gh_path():
    path = shutil.which("gh")
    if not path:
        fallback = Path(os.environ.get("ProgramFiles", "C:/Program Files")) / "GitHub CLI/gh.exe"
        path = str(fallback) if fallback.is_file() else None
    if not path:
        raise ValueError("GitHub CLI missing. Install: winget install --id GitHub.cli -e; then gh auth login")
    return path


def outside_project(path):
    path = Path(path).resolve()
    if path == ROOT or ROOT in path.parents:
        raise ValueError("Deployment/release workspace must be outside the Unity project.")
    return path


def public_git_workspace(settings):
    base = settings.get("releaseWorkspace") or ROOT.parent / "BomRendererReleases"
    directory = outside_project(Path(base) / "public-git")
    directory.mkdir(parents=True, exist_ok=True)
    return directory
