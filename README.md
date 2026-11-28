# lk_PaintOver

A small, portable Windows screen-drawing tool. Run `dist\lk_PaintOver.exe`.
The app opens its settings window and runs in the system tray. Press Ctrl+F9 to begin, or double-click its icon
to reopen settings. Settings and the drawing overlay do not occupy the taskbar.

- **Ctrl+F9** starts drawing. Press it again to clear every line and exit drawing mode.
- **Esc** stops and clears drawing without quitting. During drawing, its keydown,
  repeats, and keyup are consumed so the foreground app does not receive them.
  Outside drawing mode, Escape works normally in other apps.
- Starting and stopping drawing play subtle ascending/descending sounds. Toggle
  **Sound Feedback** in settings to enable or disable them (enabled by default).
- Starting drawing shows “lk_PaintOver: press Esc to cancel” for
  three seconds at the top-left of the monitor containing the pointer. The notice
  does not take focus or block mouse input, and stopping dismisses it immediately.
- **Left mouse button** draws red freehand lines (initially 4 pixels).
- While drawing mode is active, **1–0** select red, green, blue, yellow, white,
  orange, magenta, cyan, purple, and black
  (numpad keys also work). The brush cursor is filled with the selected color.
- **Shift + 1–0** select the same colors at 50% opacity, like a marker. Each
  marker stroke has uniform opacity, while separate strokes blend where they
  cross. Press plain **1–0** to return to fully opaque painting.
- **Right mouse button** erases with a circular cursor (initially 40 pixels).
- **Middle mouse button** clears all lines and keeps drawing mode active.
- **Mouse wheel** changes the next brush stroke's width (1–128 pixels), with a circle showing its size. No buttons or modifier keys are needed.
- **RMB + wheel** resizes the eraser circle immediately (4–256 pixels).
  Scroll up to enlarge, down to shrink. Sizes last for the current session.
- Enable **Start With Windows** in settings to launch in the tray when you sign in.
  This applies to your Windows account and uses the current executable location;
  if you move the app, enable it again from the new location.
- Use **Exit** in the tray menu to close the app.
- Double-click the tray icon to open settings when interacting with other apps.

The overlay receives mouse input while drawing mode is active. The settings
window temporarily allows app interaction. Click **Save** to apply changes and close settings.
Open settings from the tray icon. Click the **Start Painting** shortcut field and
press a key or a combination with Ctrl, Alt, or Shift to replace Ctrl+F9. The shortcut changes when you click **Save**. Conflicts leave the previous shortcut and settings intact.
Escape is reserved for stopping drawing and cannot be assigned as the start key.

Settings are saved beside the executable in `settings.xml`. Move the executable
to a writable folder if you want settings to persist. No installation or extra
packages are required on Windows 10/11 with .NET Framework 4.8.

The overlay spans all monitors. Changing the display layout clears existing
drawings and rebuilds the overlay. Windows secure desktops and exclusive
fullscreen applications may cover the overlay. Your chosen start/stop shortcut is reserved globally
while lk_PaintOver runs. Only one instance runs at a time.

## Build

Run `powershell -ExecutionPolicy Bypass -File .\build.ps1`.
Uses the C# compiler bundled with Windows .NET Framework; no SDK download needed.

## Rendering

Strokes use antialiased midpoint Bezier curves. A persistent premultiplied bitmap
is shared with Windows, and only changed regions are composited on a frame timer.
Mouse movement does not allocate or copy a full-screen bitmap. Marker strokes use
small tiles allocated as needed across the painted area.

Run `powershell -ExecutionPolicy Bypass -File .\tests\run.ps1` for rendering
regressions, GDI resource cleanup checks, and a 4K small-region benchmark against
the original full-bitmap rendering path. Benchmark timings measure rendering
work on a hidden window, not end-to-end input latency or visible frame rate.

To build the per-user Windows installer with Inno Setup, run
`powershell -ExecutionPolicy Bypass -File .\build-installer.ps1`.
The installer is written to `dist\lk_PaintOver-Setup.exe`. Pass `-Version`
to set the installer version or `-InnoCompiler` to specify the path to ISCC.exe.
