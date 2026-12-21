# Nour Launcher for Windows

Version 2.0 brings together everything listed below: the clean layout and desktop dock, open windows in the dock with full-rate window animations, the app stack and time bar, the Nour settings window, and Mac-style icons on one shared grid with hidden apps.

A portable Windows version of [Nour Launcher 1.0 for KDE Plasma](https://github.com/nourarch-boop/nour-launcher-1.0). The three-column layout and launcher icon come from the KDE design. The Windows implementation uses C#, WPF, and Windows Shell APIs.

## Open the menu

Double-click **Nour Launcher.exe**. It opens full screen on the monitor containing the pointer, with **Nour apps** selected on each open. Select **All applications** to browse the full catalog or type to search it. While it runs, tap the Windows key to toggle the menu. Click empty space or press **Esc** to dismiss it. Launching the executable again opens the running instance.

The menu grows from that monitor's Start button over 350 ms, with a soft fade on the app icons and search bar. Closing takes 250 ms and returns to the same button. Toggling mid-animation reverses the motion in place. On a monitor without an available Start button, the animation starts at the bottom center.

With **Use Nour for Windows Start** enabled in the tray menu, left-click the Windows logo on the taskbar to open Nour Launcher. Right-click opens the usual Windows quick-link menu. The launcher also handles a tap of the Windows key. Windows-key combinations such as **Win+E** pass through to Windows.

Right-click the Nour Launcher tray icon to turn integration off, refresh applications, start the launcher at sign-in, or exit. Choosing **Exit Nour Launcher** releases the integration immediately. Sign-in startup is optional and initially off. Keep the executable in the same location after enabling it.

Starting with 1.0.3, replacing the executable in place with a higher-version build automatically restarts the launcher. It waits until a drag or system action finishes and preserves whether the menu was open. The tray tooltip shows the running version.

## Using the columns

- **Favorites and system actions.** Drag an app from the grid, list, search results, or recent dock into Favorites. Drop on empty space to append, or on either half of a favorite to insert before or after it. Drag pinned apps the same way to reorder them. Right-click an app to pin, unpin or hide it. Sleep, restart, shut down, and sign out ask for confirmation.
- **Applications and recents.** Switch between grid and list views. Click an app to run it. Use the mouse wheel, touchpad, or keyboard to browse the lists with their scrollbars hidden. The recent dock tracks the last 16 distinct apps launched here. Drag the divider above the dock or between columns to resize.
- **New application alerts.** A glowing green dot appears beside a category when new apps are detected. Open that category to acknowledge its new apps. The unread state survives restarts; the first scan also flags Start Menu shortcuts created within the past day. Shortcut changes trigger an automatic catalog refresh, and freshly created executable shortcuts are included even before Windows indexes them.
- **Search and categories.** Type a name to search all apps, even when a category is selected. **Enter** opens the first result. **Down** moves focus to the results. **Ctrl+F** returns to search. Categories are assigned locally from application names.
- **Settings** sits at the bottom right. Pick a background colour with the colour field and hue slider, choose a preset, or enter six hex digits. **Reset colour** restores the original dark blue without changing the sliders. Changes preview immediately and save automatically. Choose **Done**, press **Esc** or click outside the window to return to the launcher.
- **Transparency, blur and icon size** are in Settings. Transparency controls how much of the desktop snapshot shows through the color. At 100% the tint is invisible. The original transparency and blur defaults are 30% and 25%. The icon size slider scales icons in the grid, list, favorites and recent dock from 60% to 160%.

Favorites, recent apps, view, column widths and appearance are saved for the current user in `%LocalAppData%\Nour Launcher\settings.xml`. The optional sign-in setting is a current-user Windows Run entry.

## Build from source

On Windows 11 with its built-in .NET Framework 4.x compiler, run the included **build.ps1** from PowerShell. The script creates **bin\Nour Launcher.exe**. The app embeds its layout and icon and runs as a standard user.

## New in 1.1.0 — optional clean layout and desktop dock

Open **Settings** and choose **Layout**. Classic is the existing
three-column layout. Clean Grid hides the categories, favorites/system column,
and middle overview (title/date, view controls and recent-app shelf), leaving
the full application grid with centered search and accessible Settings/Close.
Choose Custom by changing individual visibility, name or spacing options.
Applications remain available when overview is off. Category folders (optional)
group installed apps by their existing category; click a folder to open it,
and use its back button or Esc to return. These are automatic categories, not
manually created folders. Existing favorites, appearance and recent history are
retained when their panels are hidden. In clean mode grid view is used. Reset dock appearance or restore default appearance and integration from Settings; these resets retain your pinned items, favorites and startup selection.

On the **Dock** page, enable the separate glass dock. Right-click an icon in
the launcher and select **Pin to desktop dock**, drop files, .lnk shortcuts or
folders from Explorer onto it, or right-click the dock and choose **Add shortcut…** Drag dock icons
to reorder; right-click an icon to unpin or move it. Click an icon to open it or
switch to its window. The dock is hidden while
the launcher or a detected fullscreen application is visible. The dock's
position, monitor, transparency and other preferences are independent of the
launcher. With auto-hide, move the pointer to the corresponding display edge.

The dock surface is a translucent gradient. Screen edge and fullscreen
behavior can vary with display scaling and Windows Explorer settings.

On the **Windows** page, Hide the Windows taskbar is off by default. With it
enabled, double-tap either Windows key within the configured interval (350 ms
by default) to temporarily recall/hide taskbars. If Nour replaces Start, its
single-tap action waits for the double-tap interval; Win combinations still
go to Windows. If native Start is enabled, Win presses pass through to Windows
and the double tap additionally toggles taskbar visibility. The taskbar may
continue reserving work-area space, depending on Explorer. Use **Show the
taskbar again** in settings, **Restore Windows taskbar** in the tray or **Ctrl+Alt+Shift+T** for emergency restore.
A separate recovery process journals the Explorer taskbar windows hidden by
Nour and restores them if the launcher exits unexpectedly; it does not modify
the Windows registry for taskbar hiding or kill Explorer. If both processes
are forcibly terminated, restart Explorer or sign out/in to recover. Don't
enable this feature until the recovery shortcut and normal exit behavior have
been verified on your Windows installation.

The new settings default to Classic, dock disabled and native taskbar visible
when upgrading an older settings file. Run `./test.ps1` in Windows PowerShell
to compile and run all tests. On a real Windows desktop, manually verify drag
and drop, acrylic, display scaling and fullscreen, Win-key shortcuts,
double-tap, taskbar recovery after terminating the launcher **only**, and
Explorer restart before relying on the new integration.

## New in 1.1.0.7 — open windows in the dock and the genie effect

**Open windows.** The dock shows a separate icon for every open window, including
minimized ones. Click the active window's icon to minimize it and click again to
restore it; clicking a background window switches to it. Right-click for the
window controls or to pin the app. Unpinning keeps open windows visible.

**Genie effect.** Minimizing a window pours it into its own dock icon, and
restoring it from the dock pours it back out to exactly where it was. This works
for a minimize from the dock, the window's title bar, the keyboard, or the app
itself, with the dock on any edge. The graphics card draws one frame for every
refresh of the display, so the effect runs at the monitor's full rate. Turn it on
or off with **Pour windows into their dock icon** in the dock settings, where
**Window motion** sets its duration, initially 440 ms.

Windows announces a minimize that starts outside the dock shortly before its own
animation toward the taskbar begins to move. The dock then covers the window with
a still picture of itself, stops the native animation behind it and starts the
genie. Nothing is loaded into other apps, and no Windows setting is changed.

Windows' own animation remains for maximizing, for restoring from the taskbar or
with Alt+Tab, and for minimizing full-screen apps without a title bar, windows
running as administrator, windows without a dock icon on screen, and all but the
active window when many are minimized together. It also remains if Windows
animations are turned off for apps, if a window blocks screen capture, or if the
graphics card cannot draw a transparent window. A window with transparent edges
can blink for one frame before the genie starts.

A window's picture is copied when its motion starts. A minimized window's picture
stays in graphics memory until it is restored, for at most eight windows, and
nothing is written to disk. Windows itself keeps only a placeholder for a
window minimized this way, so its own previews show no window content until then.

**Dock surface.** Fully rounded ends and **Dock transparency** control the look of
the dock. The native acrylic layer was removed because it tinted pixels outside
the rounded ends. The launcher's own blur setting is unchanged.

**Launcher.** The opening animation starts at the Nour Launcher icon in the dock
and falls back to Windows Start or the bottom center. The upper half of the
application area stays clear, and the icons scroll in the lower half above the
recent apps. Settings opens in the center, with buttons that jump to Appearance,
Layout, Dock and Windows.

**Tests.** `./test.ps1` runs every test. Two more checks need a real desktop with
a graphics card and are started by hand after compiling: `WindowDockTests.exe
motion` measures the effect frame by frame, and `tests/RealApps.cs` minimizes and
restores its own windows of Explorer, Edge, Calculator and a console.

## New in 1.1.0.8 — app stack, time bar and new settings window

**App stack.** The last icon of the dock is a stack of your recent apps, filled up
with favourites. Click it to fan them out along a gentle curve; click an app to open
it, or anywhere else, the stack again or Esc to close the fan. Apps that are already
in the dock, pinned or open, are left out. Opening an app outside the launcher counts
as recent too, as soon as the dock shows its window. Right-click the stack to switch
between recent apps and favourites or to add a shortcut to the dock; it takes the
place of the + button, which returns when the stack is turned off or empty.

**Time and connections.** A second bar on the same glass shows the time, the date,
Wi-Fi and Bluetooth in the bottom right corner, or the top right corner for a dock at
the top. Click the time for a calendar; Wi-Fi and Bluetooth open Windows' own pages.
Right-click the bar for the matching Windows settings or to hide it. The bar appears
and hides together with the dock, and a long dock keeps clear of it. The state of the
connections is read from Windows about every two seconds while the bar is on screen.
Nothing is scanned or changed for it.

**Settings.** The settings window follows Nour's design language and has four pages:
Appearance, Layout, Dock and Windows. Both parts above can be turned off on the Dock
page, where the stack's contents and number of apps are set as well.

The interface font of the settings is Inter, under the SIL Open Font License
(`fonts/Inter-OFL.txt`). It is packed into the program, so nothing is installed. The
line icons are from Lucide, under the ISC License.

## New in 1.1.0.9 — Mac-style icons, one grid and hidden apps

**Icons.** Every app now stands on the same rounded tile, the way a Mac shows
them. Artwork that is already square fills its tile, a round logo is continued
to the corners, and a loose shape such as a gear gets a light or dark tile that
lets it stand out. Icons are read at 256 pixels, so they stay sharp on a 4K
screen. The dock, its app stack and category folders use the same tiles. Turn
off **Same rounded tile behind every icon** under **Settings › Appearance** to
see each app's own icon instead. **Refresh applications** in the tray menu draws
all icons again.

**Alignment.** All cards share one grid. Icons have one size everywhere, start
where their heading starts, and a full row ends at the other edge of its card.
Recent apps stand under the columns of the applications above them. The cards
for system, recent apps and settings share their top and height, also while you
drag the divider. Names start on one line, whether they take one row or two.

**Hidden apps.** Right-click an app and choose **Hide from launcher**. It leaves
the grid, folders, search, categories, favourites and recent apps. The app stays
installed, and stays in the dock if you pinned it there. **Undo** is offered for
a few seconds. Later, **Settings › Layout › Hidden apps** lists every hidden app
with a **Show** button, and brings it back to its old place.
