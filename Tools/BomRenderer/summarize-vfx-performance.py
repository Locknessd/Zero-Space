#!/usr/bin/env python3
"""Summarize measured log windows; never invent global percentiles from window percentiles."""
import argparse
import collections
import json
import math
from pathlib import Path
import re

TAGS = ("StreamingPerf", "StreamingWebRTC", "StreamingLayers", "CombatVfx", "VfxWindow")
STARTUP = ("Profile", "Simulcast", "Encoder.Selected", "Graphics")
KEY = re.compile(r"(?:^|\s)([A-Za-z][A-Za-z0-9_]*)=")
JWT = re.compile(r"eyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+")
PRIVATE = re.compile(r"token|secret|password|authorization|credential", re.I)


def parse_line(line):
    if line.lstrip().startswith("{"):
        try:
            row = json.loads(line)
        except json.JSONDecodeError:
            return None
        if not isinstance(row, dict) or row.get("tag") not in TAGS + STARTUP:
            return None
        return {key: JWT.sub("[REDACTED]", str(value))[:180] for key, value in row.items()
                if not PRIVATE.search(key)}
    tag = next((name for name in TAGS if "[" + name + "]" in line), None)
    if tag is None:
        tag = next((name for name in STARTUP if "step=" + name + "]" in line), None)
    if tag is None:
        return None
    matches = list(KEY.finditer(line))
    row = {"tag": tag}
    for index, match in enumerate(matches):
        key = match[1]
        if PRIVATE.search(key):
            continue
        stop = matches[index + 1].start() if index + 1 < len(matches) else len(line)
        value = JWT.sub("[REDACTED]", line[match.end():stop].strip())[:180]
        row[key] = value
    return row


def number(value):
    try:
        result = float(value)
        return result if math.isfinite(result) else None
    except (TypeError, ValueError):
        return None


def measured(rows, field):
    return [value for row in rows if (value := number(row.get(field))) is not None]


def metric(rows, field):
    values = measured(rows, field)
    return {"samples": len(values), "min": min(values), "mean": sum(values) / len(values),
            "max": max(values)} if values else {"samples": 0, "status": "unavailable"}


def summarize(rows):
    render = [row for row in rows if row["tag"] == "StreamingPerf"]
    outbound = [row for row in rows if row["tag"] == "StreamingWebRTC"]
    streams = collections.defaultdict(list)
    phases = collections.defaultdict(list)
    for row in outbound:
        key = "{}/{}/{}x{}".format(row.get("sid", "unknown"), row.get("rid") or "single",
                                   row.get("width", "?"), row.get("height", "?"))
        streams[key].append(row)
    for row in rows:
        if row["tag"] == "VfxWindow":
            phases[row.get("phase", "unknown")].append(row)
    layer_windows = [row for row in rows if row["tag"] == "StreamingLayers"]
    triple = [row for row in layer_windows if (number(row.get("distinctEncodingRids")) or 0) >= 3 and
              all(row.get(key, "").lower() == "true"
              for key in ["high1080Nvenc", "medium720Nvenc", "low480Nvenc"])]
    counters = {key: sum(measured(render, key)) if measured(render, key) else None
                for key in ["busyDropsWindow", "scheduleDropsWindow",
                "staleDropsWindow", "supersededDropsWindow", "readbackStallsWindow",
                "readbackErrorsWindow", "audioOverflowFramesWindow", "audioStaleFramesWindow"]}
    return {
        "scope": "measured sender log windows; NOT frontend FPS or a full-session percentile",
        "render": {field: metric(render, field) for field in ["renderFps", "captureFps", "ffiSubmittedFps",
                   "renderFrameP50Ms", "renderFrameP95Ms", "renderFrameP99Ms", "cpuMainP95Ms",
                   "cpuRenderP95Ms", "gpuP95Ms", "readbackP50Ms", "readbackP95Ms", "readbackP99Ms",
                   "captureToSubmitP95Ms", "ffiSubmitP95Ms", "gcAllocBytesPerFrame", "audioPumpP95Ms",
                   "nativeConversionFps", "cpuColorConvertMs", "nativeDispatchFps", "nativeDispatchMs"]},
        "windowCountersSum": counters,
        "streams": {key: {
            "windows": len(values),
            "zeroEncodeWindows": sum(1 for row in values if number(row.get("encodeFps")) == 0),
            "zeroOutboundWindows": sum(1 for row in values if number(row.get("streamFps")) == 0),
            "inactiveWindows": sum(1 for row in values if row.get("active", "").lower() == "false"),
            "encoderNamesObserved": sorted({r.get("encoderName", "unknown") for r in values}),
            "hardwareEvidenceObserved": sorted({r.get("hardwareEncoding", "unknown") for r in values}),
            "backendsObserved": sorted({r.get("selectedBackend", "unknown") for r in values}),
            "metrics": {field: metric(values, field) for field in ["encodeFps", "streamFps", "encodeMs",
                        "sentKbps", "rttMs", "fractionLost", "packetSendDelayMs"]},
            "qualityLimitationsObserved": sorted({r.get("qualityLimitation", "unknown") for r in values})
        } for key, values in streams.items()},
        "vfxPhases": {phase: {field: metric(values, field) for field in ["fpsAvg", "fpsMin",
                      "frameP50Ms", "frameP95Ms", "frameP99Ms", "frameMaxMs"]}
                      for phase, values in phases.items()},
        "threeNvenc1080_720_480EvidenceWindows": len(triple),
        "observedSenderLayerWindows": len(layer_windows),
        "frontendDecodedRenderedFps": "UNAVAILABLE: collect browser inbound-rtp and video playback separately",
        "zeroFpsWindows": {field: sum(1 for row in render if number(row.get(field)) == 0)
                           for field in ["renderFps", "captureFps", "ffiSubmittedFps"]},
        "diagnosis": "Zero encode alone can mean inactive/dynacast or BWE pause; correlate per-RID active/limitation and upstream counters."
    }


def readable(summary):
    lines = [summary["scope"], "", "Render/capture (min / mean / max of observed windows):"]
    for name, value in summary["render"].items():
        if value["samples"]:
            lines.append(f"  {name}: {value['min']:.2f} / {value['mean']:.2f} / {value['max']:.2f}")
    lines += ["", "Drops: sums of explicit per-window counters only:",
              json.dumps(summary["windowCountersSum"], indent=2), "", "Outbound encoder layers:"]
    for stream, values in summary["streams"].items():
        lines.append("  " + stream + " encoder=" + ", ".join(values["encoderNamesObserved"]))
        lines.append("    zero encode/outbound/inactive windows: " +
                     str(values["zeroEncodeWindows"]) + "/" + str(values["zeroOutboundWindows"]) + "/" +
                     str(values["inactiveWindows"]))
        for key, value in values["metrics"].items():
            if value["samples"]:
                lines.append(f"    {key}: {value['min']:.2f} / {value['mean']:.2f} / {value['max']:.2f}")
    for phase, metrics in summary["vfxPhases"].items():
        lines.append("\nVFX " + phase + " (per-action window statistics): " + json.dumps(metrics))
    lines += ["", "1080p/720p/480p NVENC encoding observed in same sender batch: " +
              str(summary["threeNvenc1080_720_480EvidenceWindows"]), summary["frontendDecodedRenderedFps"],
              "Readback completion latency includes driver and callback/main-thread delay; it is not CPU blocking.",
              "Window p95/p99 min/mean/max above are NOT global p95/p99 over the whole recording."]
    return "\n".join(lines) + "\n"


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("input", type=Path)
    parser.add_argument("--out", required=True, type=Path)
    args = parser.parse_args()
    rows = [row for line in args.input.read_text(encoding="utf-8", errors="replace").splitlines()
            if (row := parse_line(line)) is not None]
    result = summarize(rows)
    args.out.mkdir(parents=True, exist_ok=True)
    (args.out / "summary.json").write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    (args.out / "summary.txt").write_text(readable(result), encoding="utf-8")
    print(readable(result))


if __name__ == "__main__":
    main()
