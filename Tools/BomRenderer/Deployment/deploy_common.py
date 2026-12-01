"""Shared deployment utilities. Never evaluate env text or put secrets in command arguments."""
import datetime
import hashlib
import json
import os
from pathlib import Path
import re
import shlex
import subprocess
import tempfile

REDACTIONS = []
PRIVATE = re.compile(r"token|secret|password|passphrase|authorization", re.I)
KEY = re.compile(r"(?:export\s+)?([A-Za-z_][A-Za-z_0-9]*)=(.*)")


class DeployError(RuntimeError):
    pass


def renderer_id(config):
    value = config.get("BOM_RENDERER_ID", "")
    if value and not re.fullmatch(r"[A-Za-z0-9_-]{1,32}", value):
        raise DeployError("BOM_RENDERER_ID must contain 1-32 ASCII letters, digits, _ or -.")
    return value


def utc():
    return datetime.datetime.now(datetime.timezone.utc).isoformat()


def redact(text):
    text = str(text)
    for value in REDACTIONS:
        if len(value) >= 8:
            text = text.replace(value, "[REDACTED]")
    text = re.sub(r"eyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+", "[JWT REDACTED]", text)
    text = re.sub(r"(?i)((?:token|secret|password|passphrase|authorization)\s*[=:]\s*)[^\s,;]+",
                  r"\1[REDACTED]", text)
    return re.sub(r"(https?://)[^/@\s]+:[^/@\s]+@", r"\1[REDACTED]@", text)


def emit(stage, status, message, **data):
    print(json.dumps({"type": "stage", "utc": utc(), "stage": stage,
                      "status": status, "message": redact(message), **data}), flush=True)


def run(arguments, *, env=None, timeout=None, check=True, stream=False, cwd=None):
    if stream:
        process = subprocess.Popen([str(a) for a in arguments], cwd=cwd, env=env,
                                   stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
        tail = []
        for line in process.stdout:
            safe = redact(line.rstrip())
            print(safe, flush=True)
            tail = (tail + [safe])[-40:]
        code = process.wait()
        output = "\n".join(tail)
    else:
        result = subprocess.run([str(a) for a in arguments], cwd=cwd, env=env, timeout=timeout,
                                stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True)
        code, output = result.returncode, result.stdout
    if check and code:
        raise DeployError(str(arguments[0]) + " failed (" + str(code) + "): " + redact(output[-6000:]))
    return code, output


def digest(path):
    value = hashlib.sha256()
    with Path(path).open("rb") as source:
        for block in iter(lambda: source.read(1024 * 1024), b""):
            value.update(block)
    return value.hexdigest()


def read_json(path, default=None):
    return json.loads(Path(path).read_text(encoding="utf-8-sig")) if Path(path).is_file() else default


def write_json(path, value, mode=0o600):
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    handle, temporary = tempfile.mkstemp(prefix=path.name + ".", dir=path.parent)
    try:
        os.fchmod(handle, mode) if hasattr(os, "fchmod") else None
        with os.fdopen(handle, "w", encoding="utf-8") as target:
            json.dump(value, target, indent=2)
            target.write("\n")
        os.replace(temporary, path)
    finally:
        if Path(temporary).exists():
            Path(temporary).unlink()


def read_env(path):
    values = {}
    if not Path(path).is_file():
        return values
    for number, line in enumerate(Path(path).read_text(encoding="utf-8-sig").splitlines(), 1):
        line = line.strip()
        if not line or line.startswith("#"):
            continue
        match = KEY.fullmatch(line)
        if not match:
            raise DeployError("Invalid renderer.env assignment at line " + str(number) + "; value omitted.")
        key, text = match.groups()
        if key in {"BASH_ENV", "ENV", "LD_PRELOAD", "PYTHONPATH", "PYTHONHOME", "SHELLOPTS"}:
            raise DeployError("Unsafe process-control variable in renderer.env: " + key)
        try:
            parts = shlex.split(text, comments=True, posix=True)
        except ValueError:
            raise DeployError("Invalid renderer.env quoting at line " + str(number)) from None
        if len(parts) > 1:
            raise DeployError("Quote renderer.env values containing spaces at line " + str(number))
        values[key] = parts[0] if parts else ""
        if PRIVATE.search(key) and values[key]:
            REDACTIONS.append(values[key])
    return values


def patch_env(path, updates, *, replace=False):
    path = Path(path)
    existing = read_env(path)
    lines = path.read_text(encoding="utf-8-sig").splitlines() if path.exists() else []
    for key, value in updates.items():
        if not replace and key in existing:
            continue
        if "\n" in str(value) or "\r" in str(value) or "'" in str(value):
            raise DeployError("Unsupported configuration character in " + key)
        assignment = key + "='" + str(value) + "'"
        replaced = False
        for index, line in enumerate(lines):
            match = KEY.fullmatch(line.strip())
            if match and match[1] == key:
                lines[index] = assignment
                replaced = True
        if not replaced:
            lines.append(assignment)
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text("\n".join(lines) + "\n", encoding="utf-8")
    os.chmod(path, 0o600)


def safe_root(path):
    raw = str(path)
    if not Path(raw).is_absolute() or any(c in raw for c in "\r\n\0") or ".." in raw.replace("\\", "/").split("/"):
        raise DeployError("Renderer root must be an absolute dedicated directory without traversal.")
    path = Path(path).absolute()
    if len(path.parts) < 3 or any(part in {"..", "."} for part in path.parts) or "\n" in str(path):
        raise DeployError("Choose a dedicated absolute renderer directory, not a system/root directory.")
    if str(path) in {"/usr/local", "/var/lib", "/var/log", "/etc/systemd", "/opt", "/workspace"}:
        raise DeployError("Refusing a shared system directory as renderer root.")
    return path


def renderer_env(root):
    return Path(os.environ.get("BOM_RENDERER_ENV", str(Path(root) / "renderer.env")))


def setup_state(root):
    return read_json(Path(root) / "setup-state.json", {})


def shared_dir(root):
    state = setup_state(root)
    return Path(state.get("sharedDir", str(Path(root).absolute()) + ".shared"))
