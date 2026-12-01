#!/usr/bin/env python3
"""Read-only 30-60s VM capture. Never starts/stops Unity or reads credentials/process arguments."""
import argparse
import datetime
import importlib.util
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import time

spec = importlib.util.spec_from_file_location("vfx_summary", Path(__file__).with_name("summarize-vfx-performance.py"))
summary = importlib.util.module_from_spec(spec)
spec.loader.exec_module(summary)


def utc():
    return datetime.datetime.now(datetime.timezone.utc).isoformat()


def renderer_pid(directory):
    for entry in Path("/proc").iterdir():
        if entry.name.isdigit():
            try:
                if (entry / "exe").resolve(strict=True) == directory / "BomRenderer.x86_64":
                    return int(entry.name)
            except (OSError, RuntimeError):
                pass
    return None


def cpu_snapshot(pid):
    result = {}
    if pid:
        for name in ["status", "cgroup", "schedstat"]:
            try:
                text = Path(f"/proc/{pid}/{name}").read_text()
                if name == "status":
                    text = "\n".join(line for line in text.splitlines() if line.startswith(
                        ("Threads:", "Cpus_allowed_list:", "VmRSS:", "voluntary_ctxt", "nonvoluntary_ctxt")))
                result[name] = text
            except OSError:
                pass
    # Include the actual process cgroup and all ancestors, not just the container root.
    root = Path("/sys/fs/cgroup")
    current = root
    for line in result.get("cgroup", "").splitlines():
        if line.startswith("0::"):
            candidate = (root / line[3:].lstrip("/")).resolve()
            if candidate == root or root in candidate.parents:
                current = candidate
    groups = {}
    while current == root or root in current.parents:
        values = {}
        for name in ["cpu.max", "cpu.stat", "cpuset.cpus.effective"]:
            try:
                values[name] = (current / name).read_text()
            except OSError:
                pass
        groups[str(current)] = values
        if current == root:
            break
        current = current.parent
    result["cpuCgroupAncestors"] = groups
    result["cgroupV1"] = "not decoded; use process cgroup file if host uses v1"
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--renderer-dir", required=True, type=Path)
    parser.add_argument("--seconds", type=int, choices=range(30, 61), default=60)
    parser.add_argument("--out", type=Path)
    args = parser.parse_args()
    if sys.platform != "linux":
        parser.error("Run capture on the Linux VM; use summarize-vfx-performance.py for offline logs.")
    directory = args.renderer_dir.resolve(strict=True)
    log = directory / "logs/Player.log"
    if not log.is_file():
        parser.error("Player.log is unavailable; start the renderer separately when authorized.")
    output = args.out or directory / "logs" / ("vfx-capture-" + time.strftime("%Y%m%dT%H%M%SZ", time.gmtime()))
    output.mkdir(parents=True, exist_ok=False, mode=0o700)
    os.chmod(output, 0o700)
    pid = renderer_pid(directory)
    metadata = {"utcStart": utc(), "durationSeconds": args.seconds, "pid": pid,
                "readOnly": True, "before": cpu_snapshot(pid), "gpuNameRequired": "any compatible NVIDIA"}
    processes = []
    handles = []
    rows = []
    # Startup context is separate from the measured interval.
    with log.open("rb") as existing:
        existing.seek(max(0, log.stat().st_size - 2 * 1024 * 1024))
        context = [row for line in existing.read().decode("utf-8", "replace").splitlines()
                   if (row := summary.parse_line(line)) and row["tag"] in summary.STARTUP]
    (output / "startup-context.json").write_text(json.dumps(context[-20:], indent=2), encoding="utf-8")
    for binary, arguments, name in [
        ("nvidia-smi", ["dmon", "-s", "u", "-d", "1", "-c", str(args.seconds)], "gpu-encoder.txt"),
        ("pidstat", ["-t", "-u", "-r", "-p", str(pid), "1", str(args.seconds)], "cpu-threads.txt")
    ]:
        if shutil.which(binary) and (binary != "pidstat" or pid):
            handle = (output / name).open("w", encoding="utf-8")
            handles.append(handle)
            processes.append(subprocess.Popen([binary] + arguments, stdout=handle, stderr=subprocess.STDOUT))
    try:
        with log.open("r", encoding="utf-8", errors="replace") as stream:
            stream.seek(0, 2)
            deadline = time.monotonic() + args.seconds
            with (output / "publisher.jsonl").open("w", encoding="utf-8") as captured:
                while time.monotonic() < deadline:
                    line = stream.readline()
                    if line:
                        row = summary.parse_line(line)
                        if row and len(rows) < 20000:
                            rows.append(row)
                            captured.write(json.dumps(row) + "\n")
                    else:
                        time.sleep(.1)
                metadata["logRotationOrTruncation"] = (log.stat().st_size < stream.tell() or
                    log.stat().st_ino != os.fstat(stream.fileno()).st_ino)
    finally:
        for process in processes:
            try:
                process.wait(timeout=3)
            except subprocess.TimeoutExpired:
                process.terminate()  # Only our optional measurement child, never Unity.
                process.wait(timeout=3)
        for handle in handles:
            handle.close()
        metadata["utcEnd"] = utc()
        metadata["after"] = cpu_snapshot(pid)
        (output / "host.json").write_text(json.dumps(metadata, indent=2), encoding="utf-8")
    result = summary.summarize(rows)
    (output / "summary.json").write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    (output / "summary.txt").write_text(summary.readable(result), encoding="utf-8")
    print(summary.readable(result))
    print("Measurement folder: " + str(output))


if __name__ == "__main__":
    main()
