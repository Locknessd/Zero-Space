"""Derive per-layer evidence from one recent stats batch, not mixed historical observations."""
import math

EXPECTED = [("1080p", 1920, 1080), ("720p", 1280, 720), ("480p", 854, 480)]


def number(value):
    try:
        result = float(value)
        return result if math.isfinite(result) else None
    except (ValueError, TypeError):
        return None


def layers(rows, software=False):
    if rows:
        last = rows[-1]
        # sid/sourceEpoch disambiguate reconnects; statsBatch disambiguates windows.
        batch = [row for row in rows if all(row.get(key) == last.get(key) for key in
                 ["sid", "sourceEpoch", "statsBatch"])] if last.get("statsBatch") else []
    else:
        batch = []
    result = {}
    for name, width, height in EXPECTED:
        matches = [row for row in batch if number(row.get("width")) == width and number(row.get("height")) == height]
        row = matches[-1] if matches else {}
        rid = row.get("rid", "")
        valid_rid = bool(rid and rid not in {"unknown", "n/a"})
        encoded = number(row.get("encodedInWindow")) or 0
        sent = number(row.get("sentInWindow")) or 0
        hardware = (row.get("hardwareEncoding") == "true" and "nvidia" in row.get("encoderName", "").lower()
                    and row.get("selectedBackend") == "EncoderBackendNvenc" and row.get("codec", "").lower() == "video/h264")
        cpu_encoder = (row.get("hardwareEncoding") == "false" and "openh264" in row.get("encoderName", "").lower()
                       and row.get("selectedBackend") == "EncoderBackendSoftware"
                       and row.get("codec", "").lower() == "video/h264")
        deltas = row.get("encodedDeltaValid") == "true" and row.get("sentDeltaValid") == "true"
        if not row:
            state = "unobserved"
        elif len(matches) != 1:
            state = "ambiguous"
        elif not software and row.get("hardwareEncoding") == "false":
            state = "wrong-encoder"
        elif str(row.get("active", "")).lower() == "false":
            state = "inactive"
        elif not valid_rid or not deltas:
            state = "unverified"
        elif encoded <= 0 or sent <= 0:
            state = "stalled-or-paused"
        elif not (cpu_encoder if software else hardware):
            state = "unverified-encoder"
        else:
            state = "active-openh264" if software else "active-nvenc"
        result[name] = {"status": state, "rid": rid or None, "width": width, "height": height,
                        "encodeFps": number(row.get("encodeFps")), "outboundFps": number(row.get("streamFps")),
                        "encodeMs": number(row.get("encodeMs")), "encodedInWindow": encoded,
                        "sentInWindow": sent, "framesEncoded": number(row.get("framesEncoded")),
                        "framesSent": number(row.get("framesSent")), "encoderName": row.get("encoderName"),
                        "hardwareEncodingVerified": hardware and encoded > 0 and deltas,
                        "qualityLimitation": row.get("qualityLimitation"), "sentKbps": number(row.get("sentKbps")),
                        "rttMs": number(row.get("rttMs")), "fractionLost": number(row.get("fractionLost")),
                        "utc": row.get("utc"), "statsBatch": row.get("statsBatch"), "sid": row.get("sid")}
    rids = [item["rid"] for item in result.values() if item["rid"]]
    distinct = len(rids) == 3 and len(set(rids)) == 3
    verified = distinct and all(item["status"] == ("active-openh264" if software else "active-nvenc")
                               for item in result.values())
    return {"layers": result, "threeDistinctNegotiatedRids": distinct,
            "threeLayersVerified": verified, "threeLayersNvencVerified": verified and not software,
            "observedDimensions": sorted({str(row.get("width")) + "x" + str(row.get("height")) for row in batch}),
            "frontendVerified": False, "stable60FpsVerified": False}
