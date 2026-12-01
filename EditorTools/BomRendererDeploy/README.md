# BOM Renderer Editor SSH worker

This is an Editor-only, self-contained Windows x64 .NET 10 application, launched by
`Assets/Editor/BomVpsDeployWindow*.cs`. It never ships with the Linux Player.

Build: `./build-worker.ps1` with .NET SDK 10. The current dependency is SSH.NET 2026.0.0.
Copy the published `artifacts/win-x64` folder together with the Editor source files when distributing the UI.
The Unity project still supplies its existing build/graphics/scene-processing classes and Newtonsoft.Json package.
No .NET SDK or SSH client installation is required to RUN the published worker.

Protocol: one initial JSON request on stdin; JSON stage/hostKey events on stdout. HostKey challenges require
an explicit `{"accept":true|false}` response. Passphrase/config secrets must never be supplied in process arguments.
Key parsing and authentication support OpenSSH/PEM/PPK through the real library; RSA SHA-1 and SHA-1 KEX
are excluded. Host keys use explicit TOFU and changed-key review. No SSH trust bypass exists.
Public host-key trust is saved in `%LOCALAPPDATA%/BomRenderer/known-hosts.json`.

Operations: deploy/start/stop/restart/status/logs. Production-changing operations are confirmed in the Editor.
Non-root connections require passwordless sudo. The worker never sends sudo passwords.
SFTP partial archives can resume; final archive and per-file hashes must match before activation.
The remote activation transaction runs detached with rollback so SSH disconnects cannot simply interrupt it.

Run protocol tests with Python + Paramiko (test dependencies are not runtime requirements):

```powershell
python Tests/ssh_loopback.py artifacts/win-x64/BomRendererDeploy.exe
```

These tests use localhost only, disposable keys and a synthetic Linux command handler. They test actual SSH
authentication, host-key enforcement and SFTP transfer, NOT NVIDIA/Ubuntu/LiveKit or production deployment.
See `Docs/BOM_ONE_CLICK_DEPLOY.md` for VM acceptance, health definitions and rollback commands.

Dependencies and licenses: [SSH.NET (MIT)](https://github.com/sshnet/SSH.NET),
[Bouncy Castle (MIT)](https://github.com/bcgit/bc-csharp),
[.NET runtime (MIT)](https://github.com/dotnet/runtime),
[Microsoft logging abstractions (MIT)](https://github.com/dotnet/runtime).
NuGet package versions are recorded in `packages.lock.json`; do not replace DLLs individually.
