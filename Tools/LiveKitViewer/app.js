/* global LivekitClient */
'use strict';

const element = (id) => document.getElementById(id);
const video = element('video');
let activeRoom = null;
let attachedTrack = null;
let monitor = null;
let connectGeneration = 0;
let lastFrameCount = 0;
let lastFrameTime = 0;
let frameBaseline = 0;
let playbackMark = 0;
let playbackCount = 0;

function setError(message = '') {
  element('error').textContent = message;
  element('error').hidden = !message;
}

function resetVideo() {
  if (attachedTrack) attachedTrack.detach(video);
  attachedTrack = null;
  video.srcObject = null;
  lastFrameCount = 0;
  lastFrameTime = 0;
  frameBaseline = 0;
  playbackMark = performance.now();
  playbackCount = 0;
  element('playback-fps').textContent = '—';
  element('frames').textContent = '0';
  element('resolution').textContent = '—';
  element('publisher').textContent = '—';
  element('video-status').textContent = 'Chưa nhận khung hình video.';
}

function updateFrames() {
  if (!attachedTrack) return;
  const count = video.getVideoPlaybackQuality?.().totalVideoFrames ?? video.webkitDecodedFrameCount ?? 0;
  if (count < frameBaseline) frameBaseline = 0;
  if (count > lastFrameCount) {
    lastFrameCount = count;
    lastFrameTime = performance.now();
  }
  const received = Math.max(0, count - frameBaseline);
  const quality = video.getVideoPlaybackQuality?.();
  const rendered = quality ? quality.totalVideoFrames - quality.droppedVideoFrames : count;
  const now = performance.now();
  if (now > playbackMark && rendered >= playbackCount) {
    element('playback-fps').textContent = ((rendered - playbackCount) * 1000 / (now - playbackMark)).toFixed(1);
  }
  playbackCount = rendered;
  playbackMark = now;
  element('frames').textContent = String(received);
  element('resolution').textContent = video.videoWidth ? `${video.videoWidth} × ${video.videoHeight}` : '—';
  if (received > 0 && video.videoWidth > 0 && performance.now() - lastFrameTime < 3000) {
    element('video-status').textContent = 'Đang nhận khung hình video từ publisher.';
  } else {
    element('video-status').textContent = received > 0
      ? 'Video đang tạm dừng hoặc chưa có khung hình mới.'
      : 'Đã subscribe track; đang chờ khung hình video đầu tiên.';
  }
}

function idleControls() {
  element('connect').disabled = false;
  element('disconnect').disabled = true;
}

async function disconnect() {
  connectGeneration++;
  const room = activeRoom;
  activeRoom = null;
  clearInterval(monitor);
  monitor = null;
  resetVideo();
  window.LiveKitTestAudio?.reset();
  element('room').textContent = '—';
  element('status').textContent = 'Chưa kết nối.';
  idleControls();
  if (room) await room.disconnect();
}

element('connect-form').addEventListener('submit', async (event) => {
  event.preventDefault();
  if (activeRoom) return;
  setError();
  if (!window.LivekitClient) {
    setError('Chưa tải được LiveKit SDK. Khởi động lại script Start-Viewer.ps1.');
    return;
  }
  let url;
  try {
    url = new URL(element('server-url').value.trim());
    if (!['ws:', 'wss:'].includes(url.protocol)) throw new Error();
  } catch {
    setError('Server URL cần bắt đầu bằng ws:// hoặc wss://.');
    return;
  }
  const token = element('viewer-token').value.trim();
  const trackName = element('track-name').value.trim();
  if (!token || !trackName) return;
  const generation = ++connectGeneration;
  const { Room, RoomEvent, Track } = LivekitClient;
  const room = new Room({ adaptiveStream: false });
  activeRoom = room;
  element('connect').disabled = true;
  element('disconnect').disabled = false;
  element('status').textContent = 'Đang kết nối LiveKit…';
  const attachTrack = (track, publication, participant) => {
    if (activeRoom === room) window.LiveKitTestAudio?.attach(track, publication);
    if (activeRoom !== room || track.kind !== Track.Kind.Video || publication.trackName !== trackName) return;
    resetVideo();
    attachedTrack = track;
    element('publisher').textContent = `${participant.identity} / ${publication.trackName}`;
    element('video-status').textContent = 'Đã subscribe track; đang chờ khung hình video đầu tiên.';
    track.attach(video);
    frameBaseline = video.getVideoPlaybackQuality?.().totalVideoFrames ?? video.webkitDecodedFrameCount ?? 0;
    lastFrameCount = frameBaseline;
    video.play().catch(() => setError('Nhấn nút Play trên video để bắt đầu xem.'));
  };
  room.on(RoomEvent.TrackSubscribed, attachTrack);
  room.on(RoomEvent.TrackUnsubscribed, (track) => {
    if (activeRoom === room) window.LiveKitTestAudio?.detach(track);
    if (activeRoom === room && track === attachedTrack) resetVideo();
  });
  room.on(RoomEvent.Reconnecting, () => {
    if (activeRoom === room) element('status').textContent = 'LiveKit đang kết nối lại…';
  });
  room.on(RoomEvent.Reconnected, () => {
    if (activeRoom === room) element('status').textContent = 'Đã kết nối lại LiveKit.';
  });
  room.on(RoomEvent.TrackSubscriptionFailed, () => {
    if (activeRoom === room) setError('Không subscribe được video. Kiểm tra token người xem và room.');
  });
  room.on(RoomEvent.Disconnected, () => {
    if (activeRoom !== room) return;
    activeRoom = null;
    clearInterval(monitor);
    monitor = null;
    resetVideo();
    window.LiveKitTestAudio?.reset();
    element('status').textContent = 'Đã ngắt kết nối LiveKit.';
    idleControls();
  });
  try {
    await room.connect(url.href, token, { autoSubscribe: true });
    if (generation !== connectGeneration || activeRoom !== room) {
      await room.disconnect();
      return;
    }
    element('room').textContent = room.name;
    element('status').textContent = 'Đã vào phòng LiveKit. Đang chờ video battle-camera từ Unity.';
    monitor = setInterval(updateFrames, 500);
    // Also accept a track already available at the end of connect.
    room.remoteParticipants.forEach((participant) => {
      participant.trackPublications.forEach((publication) => {
        if (publication.track && (publication.trackName === trackName || publication.trackName === 'battle-audio')) {
          attachTrack(publication.track, publication, participant);
        }
      });
    });
  } catch {
    if (generation !== connectGeneration) return;
    await disconnect();
    setError('Không kết nối được. Kiểm tra server đang chạy, URL, token đúng phòng và thời hạn token.');
  }
});

element('disconnect').addEventListener('click', () => disconnect().catch(() => {}));
window.addEventListener('pagehide', () => {
  clearInterval(monitor);
  activeRoom?.disconnect();
});

element('copy-publisher').addEventListener('click', async () => {
  try {
    await navigator.clipboard.writeText(element('unity-token').value);
    element('copy-status').textContent = 'Đã copy token cho Unity.';
  } catch {
    element('unity-token').type = 'text';
    element('unity-token').select();
    element('copy-status').textContent = 'Chọn nội dung token và nhấn Ctrl+C.';
  }
});

async function loadLocalSession() {
  try {
    const response = await fetch('/session', { cache: 'no-store' });
    if (!response.ok) return;
    const session = await response.json();
    element('server-url').value = session.server_url;
    element('viewer-token').value = session.viewer_token;
    element('unity-url').value = session.server_url;
    element('unity-room').value = session.room_name;
    element('unity-token').value = session.publisher_token;
    element('local-setup').hidden = false;
  } catch {
    setError('Không đọc được phiên test local. Bạn vẫn có thể nhập URL/token thủ công.');
  }
}

loadLocalSession();
