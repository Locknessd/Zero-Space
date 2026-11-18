#!/usr/bin/env python3
"""Send the Unity publisher-token request once; never print credentials or response bodies."""
import datetime
import base64
import json
import os
from pathlib import Path
import re
import sys
import urllib.error
import urllib.parse
import urllib.request


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        # Never forward the renderer credential to a redirect target.
        return None


def safe_code(value, secret):
    valid = isinstance(value, str) and re.fullmatch(r"[A-Za-z0-9_:-]{1,100}", value)
    return value if valid and secret not in value else "unavailable"


def main():
    result = {"utc": datetime.datetime.now(datetime.timezone.utc).isoformat()}
    default_config = Path(__file__).resolve().parent / "BomRenderer.local.json"
    config_path = Path(os.environ.get("BOM_RENDERER_CONFIG", default_config))
    config = {}
    try:
        if config_path.is_file():
            config = json.loads(config_path.read_text(encoding="utf-8-sig"))
        if not isinstance(config, dict):
            raise ValueError("Config must be an object")
    except (OSError, ValueError):
        result["error"] = "Cannot read local renderer configuration"
        print(json.dumps(result))
        return 2
    token = os.environ.get("BOM_RENDERER_TOKEN", os.environ.get("RENDERER_TOKEN", config.get("rendererToken", "")))
    endpoint = os.environ.get("LIVEKIT_TOKEN_ENDPOINT", config.get(
        "tokenEndpoint", "https://bom.0space.ai/api/livekit/publisher-token"))
    if not isinstance(token, str) or not token.strip():
        result["error"] = "Missing renderer credential; source renderer.env or provide the local JSON config"
        print(json.dumps(result))
        return 2
    if not isinstance(endpoint, str) or urllib.parse.urlsplit(endpoint).scheme not in ("https", "http"):
        result["error"] = "Invalid token endpoint"
        print(json.dumps(result))
        return 2
    payload = {"room_name": "bom-arena-live", "participant_identity": "unity-bom-arena-live"}
    request = urllib.request.Request(endpoint.strip(), data=json.dumps(payload).encode("utf-8"), method="POST")
    request.add_header("Content-Type", "application/json")
    request.add_header("Authorization", "Bearer " + token)
    result.update(method="POST", **payload)
    try:
        opener = urllib.request.build_opener(NoRedirect())
        try:
            response = opener.open(request, timeout=30)
        except urllib.error.HTTPError as response_error:
            response = response_error
        with response:
            result["http"] = response.code
            # Bounded body is parsed only; raw text, JWT, headers and exception messages are never printed.
            body = response.read(1024 * 1024)
            try:
                data = json.loads(body)
            except (ValueError, UnicodeError):
                data = {}
            if not isinstance(data, dict):
                data = {}
            error = data.get("error")
            result["errorCode"] = safe_code(
                error.get("code") if isinstance(error, dict) else data.get("code"), token)
            for name in ("x-request-id", "x-correlation-id"):
                if response.headers.get(name):
                    result[name] = safe_code(response.headers[name], token)
            if response.code == 200:
                result["hasServerUrl"] = bool(data.get("server_url"))
                result["hasParticipantToken"] = bool(data.get("participant_token") or data.get("token"))
                try:
                    jwt = data.get("participant_token") or data.get("token")
                    payload = jwt.split(".")[1]
                    claims = json.loads(base64.urlsafe_b64decode(payload + "=" * (-len(payload) % 4)))
                    grant = claims.get("video", {})
                    sources = grant.get("canPublishSources")
                    result["decodedClaimsOnly"] = True
                    result["roomMatches"] = grant.get("room") == "bom-arena-live"
                    result["cameraSourceAllowed"] = sources is None or "camera" in sources
                    result["gameAudioSourceAllowed"] = sources is None or "microphone" in sources
                except (ValueError, IndexError, AttributeError, TypeError):
                    result["decodedClaimsOnly"] = False
            result["note"] = "No LiveKit room connection or publication attempted"
    except Exception as error:
        result["error"] = type(error).__name__
    print(json.dumps(result))
    return 0 if result.get("http") == 200 else 1


if __name__ == "__main__":
    sys.exit(main())
