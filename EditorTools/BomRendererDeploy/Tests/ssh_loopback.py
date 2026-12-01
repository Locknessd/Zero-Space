"""Real localhost SSH/SFTP protocol tests with synthetic remote commands, never a VPS/GPU test."""
import hashlib
import hmac
import base64
import io
import json
import os
from pathlib import Path
import shlex
import socket
import subprocess
import sys
import tempfile
import threading
import time
import zipfile
from cryptography.hazmat.primitives import serialization

import paramiko


class Files(paramiko.SFTPServerInterface):
    def __init__(self, server, *args, **kwargs):
        super().__init__(server, *args, **kwargs)
        self.server = server

    def path(self, name):
        result = (self.server.root / name.lstrip("/")).resolve()
        if self.server.root not in result.parents and result != self.server.root:
            raise OSError("Traversal")
        return result

    def stat(self, path):
        try:
            return paramiko.SFTPAttributes.from_stat(self.path(path).stat())
        except OSError:
            return paramiko.SFTP_NO_SUCH_FILE

    lstat = stat

    def open(self, path, flags, attr):
        try:
            target = self.path(path)
            target.parent.mkdir(parents=True, exist_ok=True)
            descriptor = os.open(target, flags | getattr(os, "O_BINARY", 0), 0o600)
            stream = os.fdopen(descriptor, "r+b" if flags & os.O_RDWR else "wb" if flags & os.O_WRONLY else "rb")
            handle = paramiko.SFTPHandle(flags)
            handle.readfile = handle.writefile = stream
            handle.chattr = lambda value: self.chattr(path, value)
            handle.stat = lambda: paramiko.SFTPAttributes.from_stat(os.fstat(stream.fileno()))
            return handle
        except OSError as error:
            return paramiko.SFTPServer.convert_errno(error.errno)

    def chattr(self, path, attr):
        if attr.st_size is not None:
            with self.path(path).open("r+b") as target:
                target.truncate(attr.st_size)
        return paramiko.SFTP_OK

    def rename(self, old, new):
        self.path(old).rename(self.path(new))
        return paramiko.SFTP_OK


class Server(paramiko.ServerInterface):
    def __init__(self, root, authorized):
        self.root = root
        self.authorized = authorized

    def check_auth_publickey(self, user, key):
        valid = user == "fixture" and key.asbytes() == self.authorized.asbytes()
        return paramiko.AUTH_SUCCESSFUL if valid else paramiko.AUTH_FAILED

    def get_allowed_auths(self, user):
        return "publickey"

    def check_channel_request(self, kind, channel):
        return paramiko.OPEN_SUCCEEDED if kind == "session" else paramiko.OPEN_FAILED_ADMINISTRATIVELY_PROHIBITED

    def check_channel_exec_request(self, channel, command):
        threading.Thread(target=self.execute, args=(channel, command.decode()), daemon=True).start()
        return True

    def execute(self, channel, command):
        try:
            if command == "id -u":
                output = "0\n"
            elif command == "id -un":
                output = "fixture\n"
            elif command.startswith("cat /etc/os-release"):
                output = "SYNTHETIC Ubuntu 22.04; NVIDIA fixture (no hardware check)\n"
            elif command.startswith("sha256sum -- "):
                path = self.root / shlex.split(command)[2].lstrip("/")
                output = hashlib.sha256(path.read_bytes()).hexdigest() + " file\n"
            elif command.startswith("install -d"):
                (self.root / shlex.split(command)[-1].lstrip("/")).mkdir(parents=True, exist_ok=True)
                output = ""
            elif command.startswith("python3 -c "):
                # File transfer exercised; extraction/setup are explicitly synthetic in this server.
                output = "SYNTHETIC extraction command accepted\n"
            elif command.startswith("nohup bash"):
                job = shlex.split(command)[3]
                args = shlex.split(job.split("; result=$?")[0])
                stage = self.root / args[args.index("--stage") + 1].lstrip("/")
                stage.mkdir(parents=True, exist_ok=True)
                (stage / "deployment.log").write_text('SYNTHETIC transaction; no VM setup executed\n')
                (stage / "deployment.exit").write_text("0\n")
                output = ""
            else:
                output = "SYNTHETIC command accepted\n"
            channel.sendall(output.encode())
            channel.send_exit_status(0)
        except Exception as error:
            channel.send_stderr(str(error).encode())
            channel.send_exit_status(1)
        finally:
            channel.close()


def server(listener, root, host, key, stopping):
    def connection(sock):
        transport = paramiko.Transport(sock)
        transport.add_server_key(host)
        transport.set_subsystem_handler("sftp", paramiko.SFTPServer, Files)
        try:
            transport.start_server(server=Server(root, key))
            while transport.is_active() and not stopping.is_set():
                time.sleep(.05)
        except (EOFError, OSError, paramiko.SSHException):
            pass
        finally:
            transport.close()
    listener.settimeout(.2)
    while not stopping.is_set():
        try:
            sock, _ = listener.accept()
            threading.Thread(target=connection, args=(sock,), daemon=True).start()
        except socket.timeout:
            pass


def run_worker(exe, request, accept=True):
    process = subprocess.Popen([str(exe)], stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                               stderr=subprocess.PIPE, text=True, encoding="utf-8")
    process.stdin.write(json.dumps(request) + "\n")
    process.stdin.flush()
    rows = []
    for line in process.stdout:
        row = json.loads(line)
        rows.append(row)
        if row.get("type") == "hostKey":
            process.stdin.write(json.dumps({"accept": accept}) + "\n")
            process.stdin.flush()
    code = process.wait(timeout=60)
    assert "fixture-passphrase" not in json.dumps(rows)
    return code, rows


def putty_v2(key, path):
    numbers = key.key.private_numbers()
    private = paramiko.Message()
    for value in [numbers.d, numbers.p, numbers.q, numbers.iqmp]:
        private.add_mpint(value)
    blob = bytes(private)
    mac = paramiko.Message()
    for value in [b"ssh-rsa", b"none", b"synthetic fixture", key.asbytes(), blob]:
        mac.add_string(value)
    checksum = hmac.new(hashlib.sha1(b"putty-private-key-file-mac-key").digest(), bytes(mac), "sha1").hexdigest()
    def lines(data):
        text = base64.b64encode(data).decode()
        return [text[index:index + 64] for index in range(0, len(text), 64)]
    public = lines(key.asbytes())
    secret = lines(blob)
    path.write_text("\n".join(["PuTTY-User-Key-File-2: ssh-rsa", "Encryption: none", "Comment: synthetic fixture",
                               "Public-Lines: " + str(len(public)), *public,
                               "Private-Lines: " + str(len(secret)), *secret, "Private-MAC: " + checksum]) + "\n")


def main():
    exe = Path(sys.argv[1]).resolve()
    with tempfile.TemporaryDirectory(prefix="bom-ssh-protocol-") as folder:
        root = Path(folder)
        client_key = paramiko.RSAKey.generate(2048)
        key_path = root / "encrypted.pem"
        client_key.write_private_key_file(str(key_path), password="fixture-passphrase")
        host = paramiko.RSAKey.generate(2048)
        listener = socket.socket()
        listener.bind(("127.0.0.1", 0))
        listener.listen()
        port = listener.getsockname()[1]
        stopping = threading.Event()
        thread = threading.Thread(target=server, args=(listener, root, host, client_key, stopping), daemon=True)
        thread.start()
        request = {"host": "127.0.0.1", "port": port, "user": "fixture", "keyPath": str(key_path),
                   "passphrase": "fixture-passphrase", "action": "logs", "remotePath": "/workspace/bom-fixture"}
        code, rows = run_worker(exe, request, accept=False)
        assert code != 0 and any(row.get("type") == "hostKey" for row in rows), rows
        code, rows = run_worker(exe, request)
        assert code == 0 and any(row.get("type") == "hostKey" for row in rows), rows
        code, rows = run_worker(exe, request)
        assert code == 0 and not any(row.get("type") == "hostKey" for row in rows), rows
        openssh = root / "encrypted-openssh"
        openssh.write_bytes(client_key.key.private_bytes(serialization.Encoding.PEM,
            serialization.PrivateFormat.OpenSSH, serialization.BestAvailableEncryption(b"fixture-passphrase")))
        request["keyPath"] = str(openssh)
        code, rows = run_worker(exe, request)
        assert code == 0, rows
        putty = root / "fixture.ppk"
        putty_v2(client_key, putty)
        request.update(keyPath=str(putty), passphrase="")
        code, rows = run_worker(exe, request)
        assert code == 0, rows
        build = root / "build"
        build.mkdir()
        (build / "payload.bin").write_bytes(os.urandom(2 * 1024 * 1024))
        for name in ["BomRenderer.x86_64", "UnityPlayer.so", "BomRenderer_Data/Plugins/liblivekit_ffi.so",
                     "setup-vps.sh", "run-game.sh", "stop-game.sh", "restart-game.sh", "check-status.sh",
                     "Tools/BomRenderer/Deployment/deploy_release.py", "Tools/BomRenderer/Native/patch-encoder.py",
                     "Tools/BomRenderer/Native/bom_nvenc_probe.inc"]:
            file = build / name
            file.parent.mkdir(parents=True, exist_ok=True)
            file.write_bytes(b"SYNTHETIC fixture; never execute")
        manifest = {"schema": 1, "files": [{"path": file.relative_to(build).as_posix(), "sha256":
                    hashlib.sha256(file.read_bytes()).hexdigest()} for file in build.rglob("*") if file.is_file()]}
        (build / "build-manifest.json").write_text(json.dumps(manifest))
        with zipfile.ZipFile(str(build) + ".zip", "w", zipfile.ZIP_DEFLATED) as archive:
            for file in build.rglob("*"):
                if file.is_file():
                    archive.write(file, file.relative_to(build).as_posix())
        request.update(action="deploy", buildPath=str(build))
        code, rows = run_worker(exe, request)
        assert code == 0, rows
        uploaded = next((root / "workspace/bom-fixture.releases").glob("upload-*.zip"))
        assert uploaded.read_bytes() == Path(str(build) + ".zip").read_bytes()
        host.key = paramiko.RSAKey.generate(2048).key
        request["action"] = "logs"
        code, rows = run_worker(exe, request, accept=False)
        assert code != 0 and any(row.get("changed") for row in rows), rows
        stopping.set()
        thread.join(timeout=2)
        listener.close()
    print("PASS: encrypted PEM/OpenSSH and PuTTY v2 auth, first-host rejection/acceptance, "
          "known key reuse, changed-host rejection, "
          "real SFTP upload/SHA256; remote GPU/setup/activation were synthetic and NOT verified.")


if __name__ == "__main__":
    main()
