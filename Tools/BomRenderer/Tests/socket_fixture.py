import base64
import hashlib
import json
import socketserver
import struct
import sys
import threading
import time
from pathlib import Path

output_dir = Path(__file__).resolve().parents[3] / "Temp/BomContractV2"
output_dir.mkdir(parents=True, exist_ok=True)
report = output_dir / "socket-observations.json"
attempts = []
subscriptions = []
lock = threading.Lock()
report.write_text(json.dumps({"attempts": [], "subscriptions": []}))


class Handler(socketserver.StreamRequestHandler):
    def frame(self, text):
        data = text.encode()
        length = len(data)
        header = bytes([0x81, length]) if length < 126 else bytes([0x81, 126]) + struct.pack("!H", length)
        self.wfile.write(header + data)
        self.wfile.flush()

    def packet(self):
        header = self.rfile.read(2)
        if len(header) < 2:
            return ""
        length = header[1] & 127
        if length == 126:
            length = struct.unpack("!H", self.rfile.read(2))[0]
        elif length == 127:
            length = struct.unpack("!Q", self.rfile.read(8))[0]
        mask = self.rfile.read(4) if header[1] & 128 else b""
        data = self.rfile.read(length)
        if mask:
            data = bytes(value ^ mask[index % 4] for index, value in enumerate(data))
        return data.decode(errors="replace")

    def handle(self):
        self.request.settimeout(20)
        request = self.rfile.readline()
        headers = {}
        while True:
            line = self.rfile.readline()
            if line in [b"\r\n", b""]:
                break
            key, value = line.decode().split(":", 1)
            headers[key.lower()] = value.strip()
        with lock:
            attempts.append(time.monotonic())
            count = len(attempts)
        if count == 1 and "--auth-reject" not in sys.argv:
            self.wfile.write(b"HTTP/1.1 502 Bad Gateway\r\nContent-Length: 0\r\nConnection: close\r\n\r\n")
            return
        accept = base64.b64encode(hashlib.sha1((headers["sec-websocket-key"] +
            "258EAFA5-E914-47DA-95CA-C5AB0DC85B11").encode()).digest()).decode()
        self.wfile.write(("HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\n"
                          "Connection: Upgrade\r\nSec-WebSocket-Accept: " + accept + "\r\n\r\n").encode())
        self.wfile.flush()
        self.frame('0{"sid":"fixture","upgrades":[],"pingInterval":5000,"pingTimeout":20000}')
        if not self.packet().startswith("40"):
            return
        if "--auth-reject" in sys.argv:
            report.write_text(json.dumps({"attempts": attempts, "subscriptions": subscriptions}))
            self.frame('44{"message":"Valid Socket.IO credentials are required"}')
            time.sleep(0.2)
            return
        self.frame('40{"sid":"fixture"}')
        while True:
            packet = self.packet()
            if not packet:
                return
            if packet.startswith("42"):
                args = json.loads(packet[2:])
                if args[0] != "meme_battle_subscribe":
                    continue
                payload = json.loads(args[1]) if isinstance(args[1], str) else args[1]
                with lock:
                    subscriptions.append(payload)
                    report.write_text(json.dumps({"attempts": attempts, "subscriptions": subscriptions}))
                self.frame("42" + json.dumps(["meme_battle_snapshot", {"snapshot": {
                    "matchId": "fixture-match", "renderer": "YOU", "latestSequence": 42,
                    "status": "RUNNING", "action": None}, "events": []}]))
                if count == 2:
                    time.sleep(0.8)
                    return
                while True:
                    time.sleep(2)
                    self.frame("2")


class Server(socketserver.ThreadingTCPServer):
    allow_reuse_address = True
    daemon_threads = True


with Server(("127.0.0.1", 0), Handler) as server:
    (output_dir / "socket-port.txt").write_text(str(server.server_address[1]))
    server.serve_forever()
