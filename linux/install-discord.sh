#!/usr/bin/env bash
set -eu
cd "$(dirname "$0")"
target="$HOME/.local/share/rabbitplus"
units="$HOME/.config/systemd/user"
status="${RABBITPLUS_STATUS:-$HOME/.local/share/Steam/steamapps/compatdata/2132850/pfx/drive_c/users/steamuser/AppData/Roaming/RabbitPlus/discord.json}"
mkdir -p "$target" "$units"
install -m 644 discord_bridge.py "$target/discord_bridge.py"
cat >"$units/rabbitplus-discord.service" <<EOF
[Unit]
Description=Rabbit+ Discord Rich Presence
[Service]
Environment="RABBITPLUS_STATUS=$status"
ExecStart=/usr/bin/python3 "%h/.local/share/rabbitplus/discord_bridge.py"
NoNewPrivileges=true
EOF
cat >"$units/rabbitplus-discord.path" <<EOF
[Unit]
Description=Watch for Rabbit+ presence updates
[Path]
PathChanged=$status
[Install]
WantedBy=default.target
EOF
systemctl --user daemon-reload
systemctl --user enable --now rabbitplus-discord.path
systemctl --user restart rabbitplus-discord.path
