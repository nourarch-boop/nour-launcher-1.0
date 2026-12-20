# Nour Launcher for Windows

A portable Windows version of [Nour Launcher 1.0 for KDE Plasma](https://github.com/nourarch-boop/nour-launcher-1.0). The three-column layout and launcher icon come from the KDE design. The Windows implementation uses C#, WPF, and Windows Shell APIs.

## Open the menu

Double-click **Nour Launcher.exe**. It opens full screen on the monitor containing the pointer, with **Nour apps** selected on each open. Select **All applications** to browse the full catalog or type to search it. While it runs, tap the Windows key to toggle the menu. Click empty space or press **Esc** to dismiss it. Launching the executable again opens the running instance.

The menu grows from that monitor's Start button over 350 ms, with a soft fade on the app icons and search bar. Closing takes 250 ms and returns to the same button. Toggling mid-animation reverses the motion in place. On a monitor without an available Start button, the animation starts at the bottom center.

With **Use Nour for Windows Start** enabled in the tray menu, left-click the Windows logo on the taskbar to open Nour Launcher. Right-click opens the usual Windows quick-link menu. The launcher also handles a tap of the Windows key. Windows-key combinations such as **Win+E** pass through to Windows.

Right-click the Nour Launcher tray icon to turn integration off, refresh applications, start the launcher at sign-in, or exit. Choosing **Exit Nour Launcher** releases the integration immediately. Sign-in startup is optional and initially off. Keep the executable in the same location after enabling it.

Starting with 1.0.3, replacing the executable in place with a higher-version build automatically restarts the launcher. It waits until a drag or system action finishes and preserves whether the menu was open. The tray tooltip shows the running version.

## Using the columns

- **Favorites and system actions.** Drag an app from the grid, list, search results, or recent dock into Favorites. Drop on empty space to append, or on either half of a favorite to insert before or after it. Drag pinned apps the same way to reorder them. Right-click an app to pin or unpin it. Sleep, restart, shut down, and sign out ask for confirmation.
- **Applications and recents.** Switch between grid and list views. Click an app to run it. Use the mouse wheel, touchpad, or keyboard to browse the lists with their scrollbars hidden. The recent dock tracks the last 16 distinct apps launched here. Drag the divider above the dock or between columns to resize.
- **New application alerts.** A glowing green dot appears beside a category when new apps are detected. Open that category to acknowledge its new apps. The unread state survives restarts; the first scan also flags Start Menu shortcuts created within the past day. Shortcut changes trigger an automatic catalog refresh, and freshly created executable shortcuts are included even before Windows indexes them.
- **Search and categories.** Type a name to search all apps, even when a category is selected. **Enter** opens the first result. **Down** moves focus to the results. **Ctrl+F** returns to search. Categories are assigned locally from application names.
- **Settings** sits at the bottom right. Pick a background color with the color field and hue slider, choose a preset, or enter six hex digits. **Reset color** restores the original dark blue without changing the sliders. Changes preview immediately and save automatically. Press **Esc** or click outside the popup to return to the launcher.
- **Transparency, blur and icon size** are in Settings. Transparency controls how much of the desktop snapshot shows through the color. At 100% the tint is invisible. The original transparency and blur defaults are 30% and 25%. The icon size slider scales icons in the grid, list, favorites and recent dock from 60% to 160%.

Favorites, recent apps, view, column widths and appearance are saved for the current user in `%LocalAppData%\Nour Launcher\settings.xml`. The optional sign-in setting is a current-user Windows Run entry.

## Build from source

On Windows 11 with its built-in .NET Framework 4.x compiler, run the included **build.ps1** from PowerShell. The script creates **bin\Nour Launcher.exe**. The app embeds its layout and icon and runs as a standard user.
