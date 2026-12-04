#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PLASMOID_ID="com.nour.launcher"
TARGET_DIR="${HOME}/.local/share/plasma/plasmoids/${PLASMOID_ID}"
PEARDOCK_LAUNCHER="${HOME}/.local/share/plasma/plasmoids/PearDock/contents/ui/integrations/PearLauncher.qml"

echo "==> Installing Nour Launcher 1.0 (KDE Plasma 6)..."

# Check runtime dependencies (spectacle for background capture + Qt5Compat for GPU FastBlur)
MISSING_PKGS=()
if ! command -v spectacle >/dev/null 2>&1; then
    MISSING_PKGS+=("spectacle")
fi

if command -v dnf >/dev/null 2>&1; then
    # Nobara / Fedora
    if ! rpm -q qt6-qt5compat >/dev/null 2>&1; then
        MISSING_PKGS+=("qt6-qt5compat")
    fi
    if ! rpm -q plasma5support >/dev/null 2>&1; then
        MISSING_PKGS+=("plasma5support")
    fi
    if [ "${#MISSING_PKGS[@]}" -gt 0 ]; then
        echo "==> Installing required Nobara/Fedora packages: ${MISSING_PKGS[*]}"
        sudo dnf install -y "${MISSING_PKGS[@]}"
    fi
elif command -v pacman >/dev/null 2>&1; then
    # Arch / pearOS
    if ! pacman -Qi qt6-5compat >/dev/null 2>&1; then
        MISSING_PKGS+=("qt6-5compat")
    fi
    if ! pacman -Qi plasma5support >/dev/null 2>&1; then
        MISSING_PKGS+=("plasma5support")
    fi
    if [ "${#MISSING_PKGS[@]}" -gt 0 ]; then
        echo "==> Installing required Arch packages: ${MISSING_PKGS[*]}"
        sudo pacman -S --needed --noconfirm "${MISSING_PKGS[@]}"
    fi
fi

# Install launcher icon into user icon theme (for Add Widgets & Show Alternatives)
ICON_DIR="${HOME}/.local/share/icons/hicolor/256x256/apps"
mkdir -p "${ICON_DIR}"
cp "${SCRIPT_DIR}/plasmoid/contents/ui/icons/appicons/launchpad_light.png" "${ICON_DIR}/nour-launcher.png"
if command -v gtk-update-icon-cache >/dev/null 2>&1; then
    gtk-update-icon-cache -f -t "${HOME}/.local/share/icons/hicolor" 2>/dev/null || true
fi

# Install standalone Plasma 6 widget
mkdir -p "${HOME}/.local/share/plasma/plasmoids"
rm -rf "${TARGET_DIR}"
cp -r "${SCRIPT_DIR}/plasmoid" "${TARGET_DIR}"
echo "==> Installed standalone widget to ${TARGET_DIR}"

# Optional: also update PearDock integration if --peardock is passed
if [[ "${1:-}" == "--peardock" ]]; then
    if [ -f "${PEARDOCK_LAUNCHER}" ]; then
        cp "${SCRIPT_DIR}/peardock-integration/PearLauncher.qml" "${PEARDOCK_LAUNCHER}"
        echo "==> Updated PearDock integration at ${PEARDOCK_LAUNCHER}"
    else
        echo "==> PearDock not found at ${PEARDOCK_LAUNCHER}; skipped PearDock update."
    fi
fi

# Reload Plasma Shell
echo "==> Reloading Plasma Shell..."
if systemctl --user is-active --quiet plasma-plasmashell.service 2>/dev/null; then
    systemctl --user restart plasma-plasmashell.service
elif command -v plasmashell >/dev/null 2>&1; then
    plasmashell --replace >/dev/null 2>&1 &
fi

echo ""
echo "Done! Nour Launcher 1.0 is installed."
echo "Next steps on your Nobara / KDE Plasma 6 PC:"
echo "  1. Right-click your panel or dock -> 'Add Widgets...'"
echo "  2. Search for 'Nour Launcher 1.0' and drag it onto your panel."
echo "  3. (Optional) Right-click the widget -> 'Configure Nour Launcher 1.0...' -> Keyboard Shortcuts -> set to Alt+F1 so pressing the Meta/Super key opens it."
