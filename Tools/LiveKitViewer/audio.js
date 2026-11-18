/* global LivekitClient, activeRoom */
'use strict';

window.LiveKitTestAudio = (() => {
  const player = document.getElementById('game-audio');
  const status = document.getElementById('audio-status');
  let attached = null;

  function reset() {
    if (attached) attached.detach(player);
    attached = null;
    player.srcObject = null;
    status.textContent = 'Waiting for battle-audio.';
  }

  function attach(track, publication) {
    if (track.kind !== LivekitClient.Track.Kind.Audio || publication.trackName !== 'battle-audio') return;
    if (attached === track) return;
    reset();
    attached = track;
    track.attach(player);
    player.play().catch(() => {
      status.textContent = 'Audio track attached. Click Enable game audio to allow browser playback.';
    });
  }

  player.addEventListener('playing', () => {
    status.textContent = 'Browser is playing battle-audio. Verify music and impacts by listening.';
  });
  document.getElementById('enable-audio').addEventListener('click', () => {
    activeRoom?.startAudio().catch(() => {});
    player.play().catch(() => {
      status.textContent = 'Audio playback is blocked or the audio track is not available yet.';
    });
  });

  return { attach, reset, detach: (track) => { if (track === attached) reset(); } };
})();
