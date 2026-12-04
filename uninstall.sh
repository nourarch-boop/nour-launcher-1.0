#!/usr/bin/env bash
set -euo pipefail

TARGET_DIR="${HOME}/.local/share/plasma/plasmoids/com.nour.launcher"

if [ -d "${TARGET_DIR}" ]; then
    rm -rf "${TARGET_DIR}"
    echo "==> Removed ${TARGET_DIR}"
else
    echo "==> Nour Launcher 1.0 is not installed at ${TARGET_DIR}"
fi

if systemctl --user is-active --quiet plasma-plasmashell.service 2>/dev/null; then
    systemctl --user restart plasma-plasmashell.service
fi

echo "Done! Nour Launcher 1.0 has been uninstalled."
