"""Pure publication gates and runtime evidence validation; no network or write side effects."""
import sys
from release_common import ROOT, read, sha


def verify_repository(info, expected, private):
    if info.get("full_name", "").lower() != expected.lower():
        raise ValueError("Repository identity does not match explicit configuration.")
    if info.get("private") is not private:
        raise ValueError("Repository visibility is wrong; it was not changed.")
    if not info.get("permissions", {}).get("push"):
        raise ValueError("Authenticated account does not have repository write permission.")
    return info


def publication_gate(settings, release, approved):
    if settings.get("sourcePublishingEnabled"):
        raise ValueError("SOURCE_MIGRATION_DISABLED_BY_OWNER")
    summary = read(release / "release-summary.json")
    if not approved:
        raise ValueError("PUBLICATION_APPROVAL_REQUIRED")
    if settings.get("distributionVisibility")!="private" or not settings.get("privatePublicationApproved"):
        raise ValueError("PRIVATE_RUNTIME_PUBLICATION_APPROVAL_REQUIRED; public distribution is forbidden.")
    # Authorization is separate from immutable runtime bytes. Owner consent can resolve the
    # preparation-time approval hold without regenerating the reviewed ZIP or changing its SHA.
    blockers = [item for item in summary.get("blockers", [])
                if item not in {"WAITING_FOR_PUBLIC_RUNTIME_REDISTRIBUTION_APPROVAL","WAITING_FOR_PRIVATE_PUBLICATION_APPROVAL"}]
    if blockers or (not summary.get("publishable") and
                    summary.get("nativeStatus") != "NATIVE_ARTIFACT_ATTESTED"):
        raise ValueError("; ".join(blockers or ["RELEASE_NOT_PUBLISHABLE"]))
    if settings.get("nativeDistribution") != "prebuilt":
        raise ValueError("BLOCKED_NATIVE_DISTRIBUTION: private native source publication is not implemented/approved.")
    if settings.get("approvedPublicAllowlistSha256") != sha(ROOT / "Deployment/public-artifact-allowlist.json"):
        raise ValueError("Explicit approval of the exact public artifact allowlist SHA256 is required.")
    if settings.get("approvedArchiveSha256") != summary.get("sha256"):
        raise ValueError("Explicit owner approval must cover this exact compiled runtime archive SHA256.")
    if sha(release / "assets/BomRenderer-Linux-x86_64.zip") != summary["sha256"]:
        raise ValueError("Prepared runtime archive changed after validation/approval.")
    if settings.get("approvedBootstrapSha256") != sha(release / "public-repository/bootstrap.sh"):
        raise ValueError("Explicit owner approval of this exact public bootstrap SHA256 is required.")
    return summary


def runtime_evidence(path):
    evidence = read(path)
    sys.path.insert(0, str(ROOT / "Tools/BomRenderer/Deployment"))
    from deploy_layers import layers
    sender = layers(evidence.get("outboundRows", []))
    browser = evidence.get("frontendRows", [])
    if not sender["threeLayersNvencVerified"]:
        raise ValueError("Actual same-batch three-RID NVIDIA encoding evidence is required.")
    if any((item.get("encodeFps") or 0) < 58 or (item.get("outboundFps") or 0) < 58
           for item in sender["layers"].values()):
        raise ValueError("All three actual sender layers must measure near60FPS; nonzero encoding alone is insufficient.")
    valid = [r for r in browser if r.get("width") == 1920 and r.get("height") == 1080
             and isinstance(r.get("decodedFps"), (int,float)) and isinstance(r.get("videoFrameCallbackFps"), (int,float))]
    if len(valid) < 30 or any(r["decodedFps"] < 58 or r["videoFrameCallbackFps"] < 58 for r in valid):
        raise ValueError("At least30 measured browser1080p decoded/rendered windows near60FPS are required.")
    if not evidence.get("operatorReviewedCombatAudioReconnect"):
        raise ValueError("Operator combat/audio/sequential-match/reconnect acceptance is required.")
    return {"status":"RUNTIME_EVIDENCE_REVIEWED", "threeLayersVerified":True,
            "frontendVerified":True, "note":"Submitted evidence review; not an independent hardware benchmark."}
