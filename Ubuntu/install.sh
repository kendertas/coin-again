#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
source_dir=${1:-"$PWD/app"}
command -v dotnet >/dev/null && dotnet --list-runtimes | grep -E '^Microsoft\.NETCore\.App 10\.' >/dev/null || { echo "Install the .NET Runtime 10. See README-Ubuntu.md." >&2; exit 1; }
command -v secret-tool >/dev/null || { echo "Missing libsecret-tools." >&2; exit 1; }
/usr/bin/python3 - <<'PY'
import gi
gi.require_version("Gtk", "3.0")
gi.require_version("WebKit2", "4.1")
from gi.repository import Gtk, WebKit2
PY
app="$HOME/.local/share/coin-again/app"
test -f "$source_dir/CoinAgain.Ubuntu.dll"
mkdir -p "$app"
cp -R "$source_dir/." "$app/"
mkdir -p "$HOME/.local/bin" "$HOME/.local/share/applications" "$HOME/.config/systemd/user"
launcher="$HOME/.local/bin/coin-again"
cat > "$launcher" <<'SH'
#!/bin/sh
exec /usr/bin/python3 "$HOME/.local/share/coin-again/app/gui/main.py" "$@"
SH
chmod 755 "$launcher"
python3 - "$launcher" "$HOME/.local/share/applications/coin-again.desktop" <<'PY'
from pathlib import Path
import sys
exe = sys.argv[1]
# Quoting for Exec follows the desktop-entry spec (including literal field codes).
for raw, escaped in [('\\','\\\\'),('"','\\"'),('`','\\`'),('$','\\$'),('%','%%')]:
    exe = exe.replace(raw, escaped)
Path(sys.argv[2]).write_text('[Desktop Entry]\nType=Application\nName=Coin Again\nExec="'+exe.replace('\\','\\\\')+'"\nTerminal=false\nCategories=Office;Finance;\n')
PY
cat > "$HOME/.config/systemd/user/coin-again.service" <<'UNIT'
[Unit]
Description=Coin Again daily forecasts
[Service]
Type=oneshot
ExecStart="%h/.local/bin/coin-again" --daily
UNIT
cat > "$HOME/.config/systemd/user/coin-again.timer" <<'UNIT'
[Unit]
Description=Check the Coin Again forecast schedule
[Timer]
OnCalendar=*-*-* *:00/15:00
Persistent=true
[Install]
WantedBy=timers.target
UNIT
if command -v systemctl >/dev/null; then systemctl --user daemon-reload || echo "User systemd session unavailable."; fi
echo "Coin Again: $launcher"
