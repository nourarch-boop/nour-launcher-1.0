# Nour Launcher 2.0

A fullscreen frosted-glass application launcher, in two editions:

- **Windows 11 (2.0)**: launcher, desktop dock with window animations, app stack and time bar, Mac-style icons and hidden apps. See [windows/README.md](windows/README.md) for what it does and how to build it.
- **KDE Plasma 6 (1.0)**: the original Linux widget, described below.

## Nour Launcher 1.0 for KDE Plasma 6

A fullscreen frosted-glass **KDE Plasma 6** application launcher with real-time GPU blur, live Transparency & Blur sliders, a resizable 3-column layout, and a Most Recent Apps dock.

Pure QML (no compiled C++ plugins) — works out of the box on **Nobara (Fedora KDE)**, **Fedora**, **Arch**, **pearOS**, and any KDE Plasma 6 distribution.

### Features
- **Real-Time GPU Blur (`FastBlur`)**: Defaults to **25% blur** and scales smoothly from `0%` to `100%` over the live desktop and open windows underneath the launcher.
- **Bottom-Right Control Card**: Live **Transparency** (`0%–100%`, default `30%`) and **Blur** (`0%–100%`, default `25%`) sliders with persistent settings.
- **Resizable 3-Column Layout**:
  - **Left**: Pinned Favorites grid + System Actions (`Sleep`, `Restart`, `Shut Down`, `Lock`, `Log Out`)
  - **Center**: Date header, All Applications Grid/List view, and resizable **Most Recent Apps** dock
  - **Right**: Instant KRunner search bar, application categories, and Transparency/Blur sliders
- **Zero C++ Dependencies**: Pure Plasma 6 QML widget (`com.nour.launcher`), plus an optional `peardock-integration/PearLauncher.qml` drop-in for PearDock users.

### Quick Install on Nobara PC (Fedora KDE Plasma 6)

```bash
git clone https://github.com/nourarch-boop/nour-launcher-1.0.git
cd nour-launcher-1.0
chmod +x install.sh
./install.sh
```

The installer automatically checks for `spectacle` and `qt6-qt5compat` (via `dnf` on Nobara/Fedora or `pacman` on Arch), installs the widget to `~/.local/share/plasma/plasmoids/com.nour.launcher`, and reloads Plasma Shell.

#### Add to Your Panel & Bind to the Super (Meta) Key
1. Right-click your KDE panel or dock → **Add Widgets...**
2. Search for **Nour Launcher 1.0** and drag it onto your panel.
3. *(Optional)* Right-click the Nour Launcher icon → **Configure Nour Launcher 1.0...** → **Keyboard Shortcuts** → set shortcut to `Alt+F1` so pressing the **Meta/Super** key opens Nour Launcher 1.0.

#### Updating PearDock (Arch / pearOS)
If you use PearDock and want to sync `PearLauncher.qml` directly into PearDock as well:
```bash
./install.sh --peardock
```

### Uninstall
```bash
./uninstall.sh
```
