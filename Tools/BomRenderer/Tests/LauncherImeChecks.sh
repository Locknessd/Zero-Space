#!/usr/bin/env bash
set -euo pipefail

workspace="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../../.." && pwd)"
fixture="$workspace/Temp/BomLinuxCrashReview/LauncherImeFixture"
mkdir -p "$fixture/bin"
cp "$workspace/Tools/BomRenderer/run-renderer.sh" "$fixture/run-renderer.sh"
printf '{}\n' > "$fixture/BomRenderer.local.json"
cat > "$fixture/renderer.env" <<'EOF'
DISPLAY=:fixture
SDL_IM_MODULE=fcitx
XMODIFIERS=@im=fcitx
EOF
cat > "$fixture/bin/flock" <<'EOF'
#!/usr/bin/env bash
exit 0
EOF
cat > "$fixture/BomRenderer.x86_64" <<'EOF'
#!/usr/bin/env bash
printf '%s|%s\n' "${SDL_IM_MODULE-}" "${XMODIFIERS-}"
EOF
chmod +x "$fixture/bin/flock" "$fixture/BomRenderer.x86_64"
export PATH="$fixture/bin:$PATH"
unset BOM_RENDERER_ENV BOM_RENDERER_TOKEN RENDERER_TOKEN
unset BOM_RENDERER_DISABLE_IME
actual="$(bash "$fixture/run-renderer.sh")"
[[ "$actual" == 'none|@im=none' ]] || { echo "Default renderer still selects Fcitx: $actual" >&2; exit 1; }
actual="$(BOM_RENDERER_DISABLE_IME=0 bash "$fixture/run-renderer.sh")"
[[ "$actual" == 'fcitx|@im=fcitx' ]] || { echo "IME opt-in was ignored: $actual" >&2; exit 1; }
actual="$(BOM_RENDERER_DISABLE_IME=1 bash "$fixture/run-renderer.sh")"
[[ "$actual" == 'none|@im=none' ]] || { echo "Explicit IME disable failed: $actual" >&2; exit 1; }
echo 'PASS: default IME disable, explicit disable, and opt-in preservation (offline mock executable).'
