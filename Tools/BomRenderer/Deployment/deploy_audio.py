"""Reuse working Pulse/PipeWire or provision a private null sink; no physical microphone needed."""
import os
from pathlib import Path
import pwd
import shutil
from deploy_common import DeployError, emit
from deploy_dependencies import apt_install
from deploy_display import as_user


def ensure_audio(shared, env, username):
    if env.get("LIVEKIT_AUDIO_ENABLED", "1") == "0":
        return {"enabled": False}
    if not shutil.which("pactl"):
        apt_install(["pulseaudio-utils"], {**env, "DEBIAN_FRONTEND": "noninteractive"})
    code, output = as_user(["pactl", "info"], env, username, check=False)
    if code == 0:
        emit("Audio", "done", "Existing Pulse/PipeWire server is usable; settings preserved.")
        return {"enabled": True, "source": "existing", "serverVerified": True}
    if not shutil.which("pulseaudio"):
        apt_install(["pulseaudio"], {**env, "DEBIAN_FRONTEND": "noninteractive"})
    runtime = Path(shared) / "audio"
    runtime.mkdir(parents=True, exist_ok=True, mode=0o700)
    account = pwd.getpwnam(username)
    if os.geteuid() == 0:
        os.chown(runtime, account.pw_uid, account.pw_gid)
    private = dict(env, PULSE_RUNTIME_PATH=str(runtime), PULSE_SERVER="unix:" + str(runtime / "native"),
                   PULSE_SINK="bom_stream")
    code, _ = as_user(["pactl", "info"], private, username, check=False)
    if code:
        as_user(["pulseaudio", "--daemonize=yes", "--exit-idle-time=-1", "--disallow-exit=yes"], private, username)
    code, sinks = as_user(["pactl", "list", "short", "sinks"], private, username, check=False)
    if code:
        raise DeployError("Private Pulse server failed; inspect user audio configuration.")
    if "bom_stream" not in sinks:
        as_user(["pactl", "load-module", "module-null-sink", "sink_name=bom_stream",
                 "rate=48000", "channels=2"], private, username)
    as_user(["pactl", "set-default-sink", "bom_stream"], private, username)
    env.update(PULSE_RUNTIME_PATH=private["PULSE_RUNTIME_PATH"], PULSE_SERVER=private["PULSE_SERVER"],
               PULSE_SINK="bom_stream")
    emit("Audio", "done", "Private 48 kHz stereo null sink verified; no microphone dependency.")
    return {"enabled": True, "source": "managed-null-sink", "serverVerified": True}
