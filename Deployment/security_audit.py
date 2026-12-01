"""Source/history and artifact audit. Reports locations and categories, never secret values."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import subprocess
import sys
sys.path.insert(0, str(Path(__file__).resolve().parent))
from release_common import GIT, ROOT, sha, write

JWT = re.compile(rb"eyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}")
KEY = re.compile(rb"-----BEGIN (?:OPENSSH |RSA |EC |ENCRYPTED )?PRIVATE KEY-----")
ASSIGN = re.compile(rb"(?im)(?:(?:rendererToken|_serviceToken|apiSecret)[\"']?[ \t]*[:=][ \t]*"
                    rb"[\"']([A-Za-z0-9_./+-]{24,})[\"']|"
                    rb"(?:BOM_RENDERER_TOKEN|LIVEKIT_API_SECRET)[ \t]*=[ \t]*[\"']?([A-Za-z0-9_./+-]{24,}))")
TEXT = {".cs", ".unity", ".prefab", ".asset", ".json", ".yaml", ".yml", ".xml", ".sh", ".ps1", ".env",
        ".md", ".txt", ".py", ".rs", ".inc", ".toml", ".config"}
SYNTHETIC_TEST_VALUES = {b"synthetic-secret-fixture", b"synthetic-private-fixture", b"fixture-secret-never-production"}


def findings(data, name):
    result = []
    for kind, pattern in [("JWT", JWT), ("PRIVATE_KEY", KEY), ("CREDENTIAL_ASSIGNMENT", ASSIGN)]:
        for match in pattern.finditer(data):
            fixture = (kind == "CREDENTIAL_ASSIGNMENT" and
                       name.startswith(("Deployment/Tests/", "Tools/BomRenderer/Tests/")) and
                       any(value in SYNTHETIC_TEST_VALUES for value in match.groups() if value))
            result.append({"path":name, "line":data[:match.start()].count(b"\n")+1, "kind":kind,
                           "value":"OMITTED", "reviewRequired":not fixture,
                           "classification":"REVIEWED_SYNTHETIC_TEST_FIXTURE" if fixture else "REVIEW_REQUIRED"})
    return result


def git_bytes(args, timeout=60):
    r = subprocess.run([GIT]+args, cwd=ROOT, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, timeout=timeout)
    if r.returncode:
        raise ValueError("Git audit command failed; secret values omitted.")
    return r.stdout


def source_state():
    paths = git_bytes(["ls-files", "--cached", "--others", "--exclude-standard", "-z"])
    entries = []
    for name in sorted(set(paths.decode("utf-8", "replace").split("\0"))):
        path = ROOT/name
        if name and path.is_file():
            state = path.stat()
            entries.append([name,state.st_size,state.st_mtime_ns])
    return hashlib.sha256(json.dumps(entries,separators=(",",":")).encode()).hexdigest()


def audit(out, history_limit=30, history_report=None):
    before = source_state()
    paths = git_bytes(["ls-files", "--cached", "--others", "--exclude-standard", "-z"]).decode("utf-8", "replace").split("\0")
    current = []
    checked = 0
    for name in sorted(set(paths)):
        p = ROOT/name
        if p.is_file() and p.suffix.lower() in TEXT and p.stat().st_size < 16*1024*1024:
            checked += 1
            current += findings(p.read_bytes(), name)
    history = []
    head = git_bytes(["rev-parse", "HEAD"]).decode().strip()
    cached = json.loads(Path(history_report).read_text(encoding="utf-8-sig")) if history_report else None
    if cached and cached.get("sourceHead") != head:
        raise ValueError("Cached history audit HEAD differs; run a fresh history scan.")
    records = [] if cached else git_bytes(["log", "-n", str(history_limit), "--format=%H"]).decode().splitlines()
    for revision in records:
        # Bounded review of changed credential-bearing text. Not a claim that all history is clean.
        data = git_bytes(["show", "--format=", "--no-ext-diff", "--unified=0", revision, "--",
                          "Assets/Scenes", "Assets/Scripts", "*.env", "*.json"])
        history += [dict(item, commit=revision) for item in findings(data, "historical diff; inspect privately")]
    remote = git_bytes(["remote", "-v"]).decode("utf-8", "replace")
    remote = re.sub(r"(https?://)[^/@\s]+@", r"\1[REDACTED]@", remote)
    if cached:
        history = cached["historyFindings"]
    fixtures = [item for item in current if not item["reviewRequired"]]
    current = [item for item in current if item["reviewRequired"]]
    if source_state() != before:
        raise ValueError("Source changed while being audited; rerun without concurrent edits.")
    result = {"status":"REVIEW_REQUIRED" if current or history else "NO_MATCH_IN_SCANNED_SCOPE",
              "trackedTextFilesScanned":checked, "workingScope":"tracked plus nonignored untracked source",
              "trackedFindings":current, "historyFindings":history,
              "syntheticFixtureFindings":fixtures,
              "workingTreeStatSha256":before,
              "historyCommitsScanned":cached["historyCommitsScanned"] if cached else len(records),
              "historyAuditReusedSha256":sha(history_report) if cached else None, "fullHistoryCleanClaim":False,
              "originChanged":False, "historyRewritten":False, "remoteSummary":remote,
              "sourceHead":git_bytes(["rev-parse", "HEAD"]).decode().strip(),
              "branch":git_bytes(["branch", "--show-current"]).decode().strip()}
    write(out, result)
    print(json.dumps({k:v for k,v in result.items() if k not in {"trackedFindings", "historyFindings", "remoteSummary"}}))
    return result


def scan_file(path, known=()):
    carry = b""
    with Path(path).open("rb") as source:
        for block in iter(lambda:source.read(4*1024*1024), b""):
            data = carry+block
            if any(JWT.search(candidate) or KEY.search(candidate) for candidate in [data, data[::2], data[1::2]]) or \
                    any(secret in data for secret in known):
                raise ValueError("Secret scan rejected a release artifact; value omitted: " + Path(path).name)
            carry = data[-4096:]


if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("--out", type=Path, required=True)
    p.add_argument("--history-limit", type=int, default=30)
    p.add_argument("--history-report", type=Path)
    a = p.parse_args()
    audit(a.out, a.history_limit, a.history_report)
