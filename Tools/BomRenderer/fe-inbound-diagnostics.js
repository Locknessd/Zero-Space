/* Optional browser diagnostic helper. Pass a REAL RTCPeerConnection; no LiveKit internals assumed. */
window.bomMeasureInbound = async function (peerConnection, video, seconds = 60) {
  if (!peerConnection || typeof peerConnection.getStats !== "function") {
    throw new Error("Pass the actual RTCPeerConnection, or use chrome://webrtc-internals instead.");
  }
  const rows = [];
  const previous = new Map();
  const deadline = performance.now() + Math.min(120, Math.max(10, seconds)) * 1000;
  let callbackCount = 0;
  let callbackId;
  let running = true;
  const onVideoFrame = () => {
    callbackCount++;
    if (running) callbackId = video.requestVideoFrameCallback(onVideoFrame);
  };
  if (video && typeof video.requestVideoFrameCallback === "function") {
    callbackId = video.requestVideoFrameCallback(onVideoFrame);
  }
  let callbacksBefore = 0;
  let observedAt = performance.now();
  const delta = (now, before) => Number.isFinite(now) && Number.isFinite(before) && now >= before
    ? now - before : null;
  try {
    while (performance.now() < deadline) {
      await new Promise(resolve => setTimeout(resolve, 1000));
      const reports = await peerConnection.getStats();
      const at = performance.now();
      const interval = (at - observedAt) / 1000;
      for (const stats of reports.values()) {
        if (stats.type !== "inbound-rtp" || (stats.kind || stats.mediaType) !== "video") continue;
        const before = previous.get(stats.id);
        const elapsed = before ? (stats.timestamp - before.timestamp) / 1000 : null;
        const decoded = before ? delta(stats.framesDecoded, before.framesDecoded) : null;
        const received = before ? delta(stats.framesReceived, before.framesReceived) : null;
        const emitted = before ? delta(stats.jitterBufferEmittedCount, before.jitterBufferEmittedCount) : null;
        const delay = before ? delta(stats.jitterBufferDelay, before.jitterBufferDelay) : null;
        const quality = video?.getVideoPlaybackQuality?.();
        const bounds = video?.getBoundingClientRect?.();
        const style = video ? getComputedStyle(video) : null;
        rows.push({
          utc: new Date().toISOString(), id: stats.id, width: stats.frameWidth, height: stats.frameHeight,
          framesPerSecondReported: stats.framesPerSecond ?? null,
          receivedFps: elapsed > 0 && received !== null ? received / elapsed : null,
          decodedFps: elapsed > 0 && decoded !== null ? decoded / elapsed : null,
          framesDroppedWindow: before ? delta(stats.framesDropped, before.framesDropped) : null,
          freezesWindow: before ? delta(stats.freezeCount, before.freezeCount) : null,
          jitterBufferMs: emitted > 0 && delay !== null ? delay * 1000 / emitted : null,
          videoFrameCallbackFps: callbackId !== undefined ? (callbackCount - callbacksBefore) / interval : null,
          videoTotalFrames: quality?.totalVideoFrames ?? null,
          videoDroppedFrames: quality?.droppedVideoFrames ?? null,
          videoWidth: video?.videoWidth ?? null,
          videoHeight: video?.videoHeight ?? null,
          cssWidth: bounds?.width ?? null,
          cssHeight: bounds?.height ?? null,
          devicePixelRatio: window.devicePixelRatio,
          objectFit: style?.objectFit ?? null,
          transform: style?.transform ?? null,
          filter: style?.filter ?? null,
          displayScaleX: bounds && video?.videoWidth ? bounds.width * devicePixelRatio / video.videoWidth : null,
          displayScaleY: bounds && video?.videoHeight ? bounds.height * devicePixelRatio / video.videoHeight : null,
          documentHidden: document.hidden
        });
        previous.set(stats.id, stats);
      }
      callbacksBefore = callbackCount;
      observedAt = at;
    }
  } finally {
    running = false;
    if (callbackId !== undefined) video.cancelVideoFrameCallback(callbackId);
  }
  console.table(rows);
  return rows; // No tokens, SDP, ICE addresses, network requests, or automatic upload.
};
