# BOM hot standby candidate

Base: v2026.11.23.4. BE protocol: e87de35. Runtime: PENDING_VM_VALIDATION.

- Set BOM_RENDERER_ID=gpu1 / gpu2 on different VPS instances. Empty preserves legacy compatibility.
- Regex: ^[A-Za-z0-9_-]{1,32}$. Read once at startup; unchanged on Socket.IO/LiveKit reconnect.
- Socket auth adds rendererId while retaining clientType and serviceToken.
- Publisher identities: unity-bom-arena-live-gpu1 / unity-bom-arena-live-gpu2.
- Same room bom-arena-live, video battle-camera, audio battle-audio.
- Both YOU and OTHER keep rendering, consuming events and publishing.
- Only animation signal emission is gated by the authoritative BE renderer field.
- Heartbeat: meme_battle_renderer_heartbeat, {fps, publishing}, one-second measured submission window.
- Promotion with the same match/action updates state without resetting animation/milestone counters.
- Native ABI2/NVENC_REQUIRED/H264 and 1080p/720p/480p targets are unchanged; verified binary reused.

Private deployment uses the existing pinned-bootstrap command, with --renderer-id gpu1 or gpu2.
The GitHub PAT stays hidden, read-only and transient. Renderer credentials remain local to each VPS.
Redeployment preserves the stored ID; changing a nonempty existing ID requires a separate installation.
Process locks are per renderer ID and per installation. Legacy mode retains the global singleton guard.
No source/history/assets migration and no native compilation are required for this release.

After an authorized deployment, check each VPS independently:

```bash
cd /workspace/bom-renderer
bash ./check-status.sh
tail -n 100 -f logs/Player.log
```

Acceptance still requires separate authorization for an actual two-VPS failover test:
verify distinct token identities, both publishers continuously emitting video/audio, heartbeat cadence
and measured FPS, roles YOU/OTHER, future-only signals after promotion, no restart/fast-forward on the
same-action snapshot, and demotion without media/animation interruption. Inspect all three outbound RIDs.

Existing health checks, supervision and rollback remain unchanged apart from identity scoping/status.
No real VM, LiveKit connection, frontend playback or failover measurements were performed locally.
