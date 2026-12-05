"""Install signed userspace dependencies; never install/upgrade GPU drivers or disable APT checks."""
import os
from pathlib import Path
import re
import shutil
import tempfile
import time
import urllib.request
from deploy_common import DeployError, emit, redact, run
from deploy_apt import timeout_seconds, wait_idle

LLVM_FINGERPRINT = "6084F3CF814B57C1CF12EFD515CF4D18AF4F7421"
NVIDIA_FINGERPRINT = "EB693B3035CD5710E231E123A4B469963BF863CC"
DRIVER_PACKAGE = re.compile(r"^(cuda-drivers|cuda-compat|nvidia-|linux-modules-nvidia|libnvidia-|libcuda|xserver-xorg-video-nvidia)")
KERNEL_PACKAGE = re.compile(r"^linux-(?:image|headers|modules|generic|virtual|kvm|lowlatency|oem)(?:-|$)")
BASE = ["ca-certificates", "curl", "gnupg", "git", "build-essential", "cmake", "pkg-config",
        "protobuf-compiler", "libglib2.0-dev", "libjpeg-dev", "libasound2-dev", "libpulse0",
        "libx11-6", "libxrandr2", "libxinerama1", "libxcursor1", "libxi6", "libxss1", "libgl1",
        "libopengl0", "xauth", "x11-utils", "x11-xserver-utils", "mesa-utils", "util-linux", "ffmpeg"]
RUNTIME = ["ca-certificates", "libpulse0", "libx11-6", "libxrandr2", "libxinerama1", "libxcursor1",
           "libxi6", "libxss1", "libgl1", "libopengl0", "xauth", "x11-utils", "x11-xserver-utils",
           "mesa-utils", "util-linux", "binutils", "ffmpeg"]
APT_LOCK_WAIT_SECONDS = 900


def apt_get(arguments, env, *, stream=False, before_attempt=None):
    started = time.monotonic()
    limit = timeout_seconds(env)
    deadline = started + limit
    while True:
        if before_attempt:
            before_attempt()
        wait_idle(env, deadline)
        # Own bounded retry handles list/cache locks too; native dpkg waiting handles acquisition races.
        code, output = run(["apt-get", "-o", "DPkg::Lock::Timeout=1"] + arguments,
                           env={**env, "LC_ALL": "C"}, stream=stream, check=False)
        if code == 0:
            return output
        lock_error = (code == 100 and re.search(
            r"(?im)^E:.*(?:Could not get lock|Unable to (?:acquire|lock))", output) and re.search(
            r"held by process|Resource temporarily unavailable|another process using it", output))
        if not lock_error:
            raise DeployError("apt-get failed (" + str(code) + "): " + redact(output[-6000:]))
        remaining = deadline - time.monotonic()
        if remaining <= 0:
            raise DeployError("Ubuntu package manager remained locked for " + str(limit) + " seconds. "
                              "Let its update finish, inspect unattended-upgrades, then retry Deploy. "
                              "No update process was killed and no lock file was removed.")
        emit("Dependency Installation", "waiting", "Ubuntu package manager is busy; retrying in " +
             str(int(min(10, remaining))) + "s elapsed=" + str(int(limit-remaining)) +
             "s (bounded wait, up to " + str(limit) + "s). Existing update is preserved.")
        time.sleep(min(10, remaining))


def runtime_dependencies(env):
    apt_install([p for p in RUNTIME if not package_installed(p)], {**env, "DEBIAN_FRONTEND": "noninteractive"})


def package_installed(name):
    code, output = run(["dpkg-query", "-W", "-f=${db:Status-Status}", name], check=False)
    return code == 0 and output.strip() == "installed"


def reject_driver_plan(output):
    for line in output.splitlines():
        match = re.match(r"(?:Inst|Remv|Conf)\s+(\S+)", line)
        if match and DRIVER_PACKAGE.match(match[1]):
            raise DeployError("Dependency plan would change GPU driver package " + match[1] + "; refused.")
        if match and KERNEL_PACKAGE.match(match[1]):
            raise DeployError("Dependency plan would configure/change kernel package " + match[1] +
                              "; refused to avoid invoking NVIDIA DKMS hooks.")


def require_clean_dpkg(env):
    wait_idle(env)
    code, output = run(["dpkg", "--audit"], env={**env, "LC_ALL": "C"}, check=False)
    if code or output.strip():
        raise DeployError("Host dpkg state is incomplete or cannot be audited. No APT installation was started. "
                          "If Ubuntu is updating, let it finish; otherwise have the host maintainer resolve pending "
                          "packages and NVIDIA DKMS first. This tool will not run dpkg --configure -a or repair drivers.\n" +
                          redact(output[-6000:]))


def apt_install(packages, env):
    if not packages:
        return
    if os.geteuid() != 0:
        raise DeployError("Missing dependencies need root or passwordless sudo; no packages were installed.")
    require_clean_dpkg(env)
    apt_get(["update"], env, stream=True)
    def check_plan():
        require_clean_dpkg(env)
        plan = apt_get(["-s", "install", "--no-install-recommends"] + packages, env)
        reject_driver_plan(plan)
        require_clean_dpkg(env)
    apt_get(["install", "-y", "--no-install-recommends"] + packages, env, stream=True, before_attempt=check_plan)


def signed_repository(url, fingerprint, name, repository):
    keyring = Path("/usr/share/keyrings") / (name + ".gpg")
    source = Path("/etc/apt/sources.list.d") / (name + ".list")
    if source.is_file() and keyring.is_file():
        return
    if os.geteuid() != 0:
        raise DeployError("Adding a signed toolchain repository needs root/passwordless sudo.")
    with tempfile.TemporaryDirectory(prefix="bom-repository-key-") as temporary:
        public = Path(temporary) / "public.key"
        with urllib.request.urlopen(url, timeout=60) as response:
            public.write_bytes(response.read())
        _, output = run(["gpg", "--batch", "--show-keys", "--with-colons", "--fingerprint", public])
        fingerprints = {line.split(":")[9] for line in output.splitlines() if line.startswith("fpr:")}
        if fingerprint not in fingerprints:
            raise DeployError("Unexpected official repository signing key; review the rotated key explicitly.")
        run(["gpg", "--batch", "--yes", "--dearmor", "--output", keyring, public])
    os.chmod(keyring, 0o644)
    source.write_text(repository.format(keyring=keyring) + "\n", encoding="utf-8")


def native_dependencies(root, ubuntu, env, require_cuda=True):
    required = [package for package in BASE if not package_installed(package)]
    apt_env = {**env, "DEBIAN_FRONTEND": "noninteractive"}
    apt_install(required, apt_env)
    if not shutil.which(env.get("CC", "clang-21")) or not shutil.which(env.get("CXX", "clang++-21")):
        codename = "jammy" if ubuntu == "22.04" else "noble"
        signed_repository("https://apt.llvm.org/llvm-snapshot.gpg.key", LLVM_FINGERPRINT, "bom-llvm-21",
                          "deb [signed-by={keyring}] https://apt.llvm.org/" + codename +
                          "/ llvm-toolchain-" + codename + "-21 main")
        apt_install(["clang-21", "lld-21"], apt_env)
    cuda = Path(env.get("CUDA_HOME", "/usr/local/cuda-12.8"))
    if require_cuda and not (cuda / "include/cuda.h").is_file():
        distribution = "ubuntu2204" if ubuntu == "22.04" else "ubuntu2404"
        repository = "https://developer.download.nvidia.com/compute/cuda/repos/" + distribution + "/x86_64"
        signed_repository(repository + "/3bf863cc.pub", NVIDIA_FINGERPRINT, "bom-cuda-12-8",
                          "deb [signed-by={keyring}] " + repository + "/ /")
        apt_install(["cuda-toolkit-12-8"], apt_env)
    if not shutil.which("cargo", path=env.get("PATH")):
        with tempfile.TemporaryDirectory(prefix="bom-rustup-") as temporary:
            executable = Path(temporary) / "rustup-init"
            url = "https://static.rust-lang.org/rustup/dist/x86_64-unknown-linux-gnu/rustup-init"
            import hashlib
            expected = urllib.request.urlopen(url + ".sha256", timeout=60).read().decode().split()[0]
            executable.write_bytes(urllib.request.urlopen(url, timeout=60).read())
            if hashlib.sha256(executable.read_bytes()).hexdigest() != expected:
                raise DeployError("Rust bootstrap checksum mismatch.")
            executable.chmod(0o700)
            run([executable, "-y", "--no-modify-path", "--default-toolchain", "1.97.1"], env=env, stream=True)
    elif shutil.which("rustup", path=env.get("PATH")):
        code, _ = run(["rustup", "toolchain", "list"], env=env, check=False)
        if code == 0:
            run(["rustup", "toolchain", "install", "1.97.1", "--profile", "minimal"], env=env, stream=True)
    else:
        raise DeployError("Existing Cargo is not managed by rustup. Install the pinned Rust 1.97.1 toolchain explicitly.")
    emit("Dependency Installation", "done", "Userspace dependencies checked; NVIDIA driver was not changed.")
