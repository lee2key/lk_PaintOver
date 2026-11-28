using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Xml;

namespace PaintOver
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            using (Mutex instance = new Mutex(true, @"Local\PaintOver.Desktop", out first))
            {
                if (!first) { MessageBox.Show("lk_PaintOver is already running. Look for its tray icon.", "lk_PaintOver"); return; }
                try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); }
                catch (EntryPointNotFoundException) { Native.SetProcessDPIAware(); }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new Controller(Array.IndexOf(args, "--startup") >= 0));
            }
        }
        private static bool first;
    }

    internal static class WindowsStartup
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "lk_PaintOver";
        private const string LegacyValueName = "PaintOver";
        internal static string Command { get { return "\"" + Application.ExecutablePath + "\" --startup"; } }
        public static bool Enabled
        {
            get
            {
                try
                {
                    using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey))
                        return key != null && (MatchesCommand(key, ValueName) || MatchesCommand(key, LegacyValueName));
                }
                catch (System.Security.SecurityException) { return false; }
                catch (UnauthorizedAccessException) { return false; }
                catch (IOException) { return false; }
            }
        }
        private static bool MatchesCommand(Microsoft.Win32.RegistryKey key, string name)
        {
            return string.Equals(key.GetValue(name) as string, Command, StringComparison.OrdinalIgnoreCase);
        }
        public static string SetEnabled(bool enabled)
        {
            try
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (enabled) key.SetValue(ValueName, Command, Microsoft.Win32.RegistryValueKind.String);
                    else if (MatchesCommand(key, ValueName)) key.DeleteValue(ValueName, false);
                    if (MatchesCommand(key, LegacyValueName)) key.DeleteValue(LegacyValueName, false);
                }
                return null;
            }
            catch (System.Security.SecurityException) { return "Could not change Windows startup settings."; }
            catch (UnauthorizedAccessException) { return "Could not change Windows startup settings."; }
            catch (IOException) { return "Could not change Windows startup settings."; }
        }
    }

    internal sealed class Preferences
    {
        internal const Keys DefaultStartKey = Keys.Control | Keys.F9;
        public Keys StartKey = DefaultStartKey;
        public bool SoundEnabled = true;
        private static string PathName { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.xml"); } }
        public static Preferences Load() { return Load(PathName); }
        internal static Preferences Load(string path)
        {
            Preferences p = new Preferences();
            try
            {
                XmlDocument xml = new XmlDocument(); xml.Load(path);
                if (xml.DocumentElement == null || xml.DocumentElement.Name != "paintOver") return p;
                p.SoundEnabled = xml.DocumentElement.GetAttribute("soundEnabled") != "false";
                Keys key;
                if (Enum.TryParse(xml.DocumentElement.GetAttribute("startKey"), out key) && Shortcut.IsValid(key)) p.StartKey = key;
            }
            catch (IOException) { }
            catch (XmlException) { }
            catch (UnauthorizedAccessException) { }
            return p;
        }
        public bool Save() { return Save(PathName); }
        internal bool Save(string path)
        {
            try
            {
                XmlDocument xml = new XmlDocument();
                XmlElement root = xml.CreateElement("paintOver"); xml.AppendChild(root);
                root.SetAttribute("startKey", StartKey.ToString());
                root.SetAttribute("soundEnabled", SoundEnabled ? "true" : "false");
                string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    using (FileStream stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    { xml.Save(stream); stream.Flush(true); }
                    if (File.Exists(path)) File.Replace(temporary, path, null);
                    else File.Move(temporary, path);
                    return true;
                }
                finally { if (File.Exists(temporary)) File.Delete(temporary); }
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }
    }

    internal sealed class Controller : ApplicationContext
    {
        private readonly Preferences preferences = Preferences.Load();
        private readonly HotkeyWindow hotkeys;
        private readonly NotifyIcon tray;
        private readonly Icon appIcon;
        private readonly System.Windows.Forms.Timer timer;
        private readonly EscapeStopper escape;
        private readonly DrawingFeedback feedback;
        private Overlay overlay;
        private SettingsWindow settings;
        private bool active;
        private bool settingsOpen;
        private bool trayMenuOpen;
        private bool disposed;

        public Controller(bool startInTray = false)
        {
            hotkeys = new HotkeyWindow();
            bool shortcutUnavailable = !hotkeys.Register(preferences.StartKey);
            hotkeys.Activate += ToggleDrawing;
            hotkeys.Rebuild += RebuildOverlay;
            escape = new EscapeStopper();
            escape.StopRequested += StopDrawing;
            escape.StartShortcut = preferences.StartKey;
            escape.ColorRequested += delegate(int number, bool marker) { if (overlay != null) overlay.SelectColor(number, marker); };
            feedback = new DrawingFeedback();
            appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            string initialTooltip = "lk_PaintOver | " + Shortcut.Display(preferences.StartKey) + ": Start / Stop drawing";
            tray = new NotifyIcon { Icon = appIcon, Text = initialTooltip.Length > 63 ? initialTooltip.Substring(0, 63) : initialTooltip, Visible = true };
            tray.DoubleClick += delegate { ShowSettings(); };
            tray.MouseUp += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Right) ShowTrayMenu(); };
            timer = new System.Windows.Forms.Timer { Interval = 10 };
            timer.Tick += delegate { UpdateInput(); }; timer.Start();
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged += DisplayChanged;
            if (!startInTray || shortcutUnavailable) ShowSettings();
            if (shortcutUnavailable) settings.ShowError("Shortcut unavailable. Choose another key combination.");
        }
        private void ShowTrayMenu()
        {
            if (trayMenuOpen) return;
            IntPtr menu = Native.CreatePopupMenu();
            if (menu == IntPtr.Zero) return;
            int selected = 0;
            trayMenuOpen = true; UpdateInput();
            try
            {
                Native.AppendMenu(menu, 0, new UIntPtr(1), "Settings");
                Native.AppendMenu(menu, 0, new UIntPtr(2), "Start / Stop\t" + Shortcut.Display(preferences.StartKey));
                Native.AppendMenu(menu, 0x800, UIntPtr.Zero, null);
                Native.AppendMenu(menu, 0, new UIntPtr(3), "Exit");
                Point position = System.Windows.Forms.Cursor.Position;
                Native.SetForegroundWindow(hotkeys.Handle);
                selected = Native.TrackPopupMenu(menu, 0x100 | 0x2, position.X, position.Y, 0, hotkeys.Handle, IntPtr.Zero);
            }
            finally
            {
                Native.DestroyMenu(menu);
                Native.PostMessage(hotkeys.Handle, 0, IntPtr.Zero, IntPtr.Zero);
                trayMenuOpen = false; UpdateInput();
            }
            if (selected == 1) ShowSettings();
            else if (selected == 2) ToggleDrawing();
            else if (selected == 3) ExitThread();
        }
        private void ToggleDrawing()
        {
            if (settings != null && !settings.IsDisposed && settings.CapturingShortcut)
            { settings.AcceptShortcut(preferences.StartKey); return; }
            if (!active) { Activate(); return; }
            StopDrawing();
        }
        private void StopDrawing()
        {
            if (!active) return;
            active = false;
            if (escape != null) escape.Enabled = false;
            if (overlay != null) { overlay.ClearDrawing(); overlay.SetDrawingEnabled(false); overlay.Hide(); }
            feedback.Stop(preferences.SoundEnabled);
        }
        private void Activate()
        {
            bool starting = !active;
            if (settings != null && !settings.IsDisposed) settings.Hide();
            settingsOpen = false;
            active = true;
            if (overlay == null || overlay.IsDisposed)
            {
                overlay = new Overlay();
            }
            overlay.Show();
            overlay.ClearDrawing(); UpdateInput();
            if (starting) feedback.Start(preferences.SoundEnabled);
        }
        private void UpdateInput()
        {
            if (escape != null) escape.Enabled = active && !settingsOpen && !trayMenuOpen;
            if (overlay == null || overlay.IsDisposed) return;
            overlay.SetDrawingEnabled(active && !settingsOpen && !trayMenuOpen);
        }
        private void ShowSettings()
        {
            settingsOpen = true; UpdateInput();
            if (settings == null || settings.IsDisposed)
            {
                settings = new SettingsWindow(preferences);
                settings.Icon = appIcon;
                settings.SaveRequested = SaveSettings;
                settings.FormClosed += delegate { settingsOpen = false; UpdateInput(); };
            }
            settings.Show(); settings.Activate();
        }
        private string SaveSettings(Preferences proposed, bool startWithWindows)
        {
            string error;
            string startupError = null;
            if (!hotkeys.TryApply(proposed.StartKey, delegate
            {
                bool previousStartup = WindowsStartup.Enabled;
                if (previousStartup != startWithWindows)
                {
                    startupError = WindowsStartup.SetEnabled(startWithWindows);
                    if (startupError != null) return false;
                }
                if (proposed.Save()) return true;
                if (previousStartup != startWithWindows)
                    startupError = WindowsStartup.SetEnabled(previousStartup);
                return false;
            }, out error)) return startupError ?? error;
            preferences.StartKey = proposed.StartKey;
            preferences.SoundEnabled = proposed.SoundEnabled;
            escape.StartShortcut = preferences.StartKey;
            string shortcut = Shortcut.Display(preferences.StartKey);
            string tooltip = "lk_PaintOver | " + shortcut + ": Start / Stop drawing";
            tray.Text = tooltip.Length > 63 ? tooltip.Substring(0, 63) : tooltip;
            UpdateInput();
            return null;
        }
        private void DisplayChanged(object sender, EventArgs e)
        {
            // Display events arrive on a system thread. Rebuild on the UI thread.
            if (!disposed && hotkeys.Handle != IntPtr.Zero) Native.PostMessage(hotkeys.Handle, Native.WM_REBUILD, IntPtr.Zero, IntPtr.Zero);
        }
        private void RebuildOverlay()
        {
            if (overlay != null) { overlay.Dispose(); overlay = null; }
            if (active) { bool open = settingsOpen; Activate(); if (open) ShowSettings(); }
        }
        protected override void ExitThreadCore()
        {
            if (!disposed)
            {
                disposed = true;
                Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= DisplayChanged;
                if (timer != null) timer.Dispose();
                if (escape != null) escape.Dispose();
                if (feedback != null) feedback.Dispose();
                if (tray != null) { tray.Visible = false; tray.Dispose(); }
                if (appIcon != null) appIcon.Dispose();
                if (overlay != null) overlay.Dispose();
                if (settings != null) settings.Dispose();
                hotkeys.Dispose();
            }
            base.ExitThreadCore();
        }
        internal sealed class HotkeyWindow : NativeWindow, IDisposable
        {
            private int registeredId;
            private Keys registeredKey;
            public event Action Activate;
            public event Action Rebuild;
            public HotkeyWindow() { CreateHandle(new CreateParams()); }
            public bool Register(Keys key)
            {
                string error;
                return TryApply(key, delegate { return true; }, out error);
            }
            public bool TryApply(Keys key, Func<bool> persist, out string error)
            {
                error = null;
                if (!Shortcut.IsValid(key)) { error = "Choose a key with optional Ctrl, Alt or Shift."; return false; }
                bool same = registeredId != 0 && key == registeredKey;
                int candidate = registeredId == 1 ? 2 : 1;
                if (!same && !Native.RegisterHotKey(Handle, candidate, Shortcut.Modifiers(key), (int)(key & Keys.KeyCode)))
                { error = "Shortcut unavailable. Choose another key combination."; return false; }
                if (!persist())
                {
                    if (!same) Native.UnregisterHotKey(Handle, candidate);
                    error = "Could not save settings. Move the app to a writable folder.";
                    return false;
                }
                if (!same)
                {
                    if (registeredId != 0) Native.UnregisterHotKey(Handle, registeredId);
                    registeredId = candidate; registeredKey = key;
                }
                return true;
            }
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x0312)
                {
                    if (m.WParam.ToInt32() == registeredId && Activate != null) Activate();
                }
                if (m.Msg == Native.WM_REBUILD)
                {
                    if (Rebuild != null) Rebuild();
                }
                base.WndProc(ref m);
            }
            public void Dispose() { if (registeredId != 0) Native.UnregisterHotKey(Handle, registeredId); DestroyHandle(); }
        }
    }

    internal sealed class DrawingFeedback : IDisposable
    {
        private readonly MemoryStream startStream = new MemoryStream(CreateTone(520, 780));
        private readonly MemoryStream stopStream = new MemoryStream(CreateTone(640, 420));
        private readonly SoundPlayer startSound, stopSound;
        private readonly DrawingNotice notice = new DrawingNotice();
        public DrawingFeedback()
        {
            startSound = new SoundPlayer(startStream); stopSound = new SoundPlayer(stopStream);
            startSound.Load(); stopSound.Load();
        }
        public void Start(bool sound) { if (sound) Play(startSound); notice.ShowMessage(); }
        public void Stop(bool sound) { notice.Dismiss(); if (sound) Play(stopSound); }
        private static void Play(SoundPlayer player)
        {
            // No blocking beeps or sleeps on the input/rendering thread.
            try { player.Play(); } catch (InvalidOperationException) { }
        }
        internal static byte[] CreateTone(double from, double to)
        {
            const int rate = 22050, noteLength = 4410, pauseLength = 441;
            const int count = noteLength * 2 + pauseLength; // Two 200 ms notes, with a 20 ms pause.
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); writer.Write(36 + count * 2);
                writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt ")); writer.Write(16);
                writer.Write((short)1); writer.Write((short)1); writer.Write(rate); writer.Write(rate * 2);
                writer.Write((short)2); writer.Write((short)16);
                writer.Write(System.Text.Encoding.ASCII.GetBytes("data")); writer.Write(count * 2);
                for (int i = 0; i < count; i++)
                {
                    bool secondNote = i >= noteLength + pauseLength;
                    int sample = secondNote ? i - noteLength - pauseLength : i;
                    if (sample >= noteLength)
                    {
                        writer.Write((short)0);
                        continue;
                    }
                    double seconds = (double)sample / rate;
                    double phase = 2 * Math.PI * (secondNote ? to : from) * seconds;
                    double attack = Math.Min(1, seconds / .015);
                    double release = Math.Min(1, (noteLength - 1 - sample) / (rate * .07));
                    double wave = Math.Sin(phase) * .85 + Math.Sin(phase * 2) * .15;
                    writer.Write((short)(wave * attack * release * short.MaxValue * .32));
                }
                return stream.ToArray();
            }
        }
        public void Dispose()
        {
            notice.Dispose(); startSound.Stop(); stopSound.Stop();
            startSound.Dispose(); stopSound.Dispose(); startStream.Dispose(); stopStream.Dispose();
        }
    }

    internal sealed class DrawingNotice : Form
    {
        internal const string MessageText = "lk_PaintOver: press Esc to cancel";
        private readonly System.Windows.Forms.Timer timeout = new System.Windows.Forms.Timer { Interval = 3000 };
        private Font noticeFont;
        private int padding;
        public DrawingNotice()
        {
            AutoScaleMode = AutoScaleMode.None; FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; TopMost = true;
            BackColor = Theme.Surface; ForeColor = Theme.Text; Opacity = .96;
            DoubleBuffered = true;
            timeout.Tick += delegate { Dismiss(); };
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { CreateParams p = base.CreateParams; p.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x08000000; return p; }
        }
        public void ShowMessage()
        {
            timeout.Stop();
            Rectangle area = Screen.FromPoint(System.Windows.Forms.Cursor.Position).WorkingArea;
            Location = new Point(area.Left + 12, area.Top + 12);
            int dpi;
            try { dpi = (int)Native.GetDpiForWindow(Handle); } catch (EntryPointNotFoundException) { dpi = DeviceDpi; }
            float scale = Math.Max(96, dpi) / 96f;
            Font old = noticeFont;
            noticeFont = new Font("Segoe UI", 11 * 96f / 72f * scale, FontStyle.Regular, GraphicsUnit.Pixel);
            if (old != null) old.Dispose();
            padding = (int)Math.Round(12 * scale);
            int available = Math.Max(1, area.Width - padding * 4);
            Size textSize = TextRenderer.MeasureText(MessageText, noticeFont, new Size(available, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
            ClientSize = new Size(Math.Min(available, textSize.Width) + padding * 2, textSize.Height + padding * 2);
            Location = new Point(area.Left + padding, area.Top + padding);
            Show(); Invalidate(); timeout.Start();
        }
        public void Dismiss() { timeout.Stop(); Hide(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen pen = new Pen(Theme.Border)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            if (noticeFont != null)
                TextRenderer.DrawText(e.Graphics, MessageText, noticeFont, new Rectangle(padding, padding, Width - 2 * padding, Height - 2 * padding), Theme.Text, TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { timeout.Dispose(); if (noticeFont != null) { noticeFont.Dispose(); noticeFont = null; } }
            base.Dispose(disposing);
        }
    }

    // Keep the entire Escape press (including repeat and release) out of the
    // foreground app, even after the first keydown has stopped our overlay.
    internal sealed class EscapeStopper : IDisposable
    {
        private readonly Native.MouseHook callback;
        private IntPtr hook;
        private bool swallowing;
        private readonly HashSet<int> swallowedColors = new HashSet<int>();
        public bool Enabled;
        public Keys StartShortcut = Preferences.DefaultStartKey;
        public event Action StopRequested;
        public event Action<int, bool> ColorRequested;
        public EscapeStopper()
        {
            callback = HandleKey;
            hook = Native.SetWindowsHookEx(13, callback, Native.GetModuleHandle(null), 0);
            if (hook == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
        internal bool ProcessKey(int key, bool released, Keys? modifiers = null)
        {
            Keys held = modifiers ?? Control.ModifierKeys;
            int number = key >= (int)Keys.D1 && key <= (int)Keys.D9 ? key - (int)Keys.D0 :
                key >= (int)Keys.NumPad1 && key <= (int)Keys.NumPad9 ? key - (int)Keys.NumPad0 :
                key == (int)Keys.D0 || key == (int)Keys.NumPad0 ? 10 : 0;
            if (number != 0)
            {
                if (released) return swallowedColors.Remove(key);
                if (swallowedColors.Contains(key)) return true;
                if (!Enabled || ((Keys)key == (StartShortcut & Keys.KeyCode) &&
                    (held & Keys.Modifiers) == (StartShortcut & Keys.Modifiers))) return false;
                swallowedColors.Add(key);
                if (ColorRequested != null) ColorRequested(number, (held & Keys.Shift) != 0);
                return true;
            }
            if (key != (int)Keys.Escape) return false;
            if (released)
            {
                if (!swallowing) return false;
                swallowing = false; return true;
            }
            if (swallowing) return true;
            if (!Enabled) return false;
            swallowing = true;
            if (StopRequested != null) StopRequested();
            return true;
        }
        private IntPtr HandleKey(int code, IntPtr message, IntPtr data)
        {
            int kind = message.ToInt32();
            if (code >= 0 && (kind == 0x100 || kind == 0x101 || kind == 0x104 || kind == 0x105) &&
                ProcessKey(Marshal.ReadInt32(data), kind == 0x101 || kind == 0x105)) return new IntPtr(1);
            return Native.CallNextHookEx(hook, code, message, data);
        }
        public void Dispose() { if (hook != IntPtr.Zero) { Native.UnhookWindowsHookEx(hook); hook = IntPtr.Zero; } }
    }

    internal sealed class SettingsWindow : Form
    {
        private readonly Dictionary<Control, Rectangle> logicalBounds = new Dictionary<Control, Rectangle>();
        private ThemeCard mouseGroup, drawingGroup;
        private Panel mouseHint;
        private Label status;
        private ShortcutButton shortcutInput;
        private readonly ToolTip shortcutTip = new ToolTip();
        private Font layoutFont;
        private bool ready, arranging;
        public int LayoutDpi { get; private set; }
        public Func<Preferences, bool, string> SaveRequested;
        private ThemeButton saveButton;
        public bool CapturingShortcut { get { return shortcutInput != null && shortcutInput.Capturing; } }
        public void AcceptShortcut(Keys key) { shortcutInput.Accept(key); }
        public SettingsWindow(Preferences preferences)
        {
            SuspendLayout();
            AutoScaleMode = AutoScaleMode.None;
            LayoutDpi = 96;
            Text = "lk_PaintOver"; Font = new Font("Segoe UI", 11);
            ShowInTaskbar = false;
            ClientSize = new Size(390, 390);
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen; TopMost = true;
            BackColor = Theme.Background; ForeColor = Theme.Text;
            ThemeCard shortcuts = new ThemeCard { Bounds = new Rectangle(12, 12, 366, 152), Text = "Drawing Settings" };
            ThemeCard controls = new ThemeCard { Bounds = new Rectangle(12, 176, 366, 106), Text = "Shortcuts" };
            Label instructions = new Label { Text = "Start Painting", Bounds = new Rectangle(12, 44, 104, 28), TextAlign = ContentAlignment.MiddleRight, ForeColor = Theme.Text };
            shortcutInput = new ShortcutButton { SelectedKey = preferences.StartKey, Bounds = new Rectangle(128, 44, 226, 28) };
            shortcutTip.SetToolTip(shortcutInput, "Click, Then Press A Key Or Combination Such As Ctrl + F9.");
            CheckBox sound = new ThemeCheckBox { Text = "Sound Feedback", Checked = preferences.SoundEnabled, Bounds = new Rectangle(128, 84, 226, 26) };
            CheckBox startup = new ThemeCheckBox { Text = "Start With Windows", Checked = WindowsStartup.Enabled, Bounds = new Rectangle(128, 122, 226, 26) };
            Panel hint = new Panel { Bounds = new Rectangle(12, 44, 342, 162) };
            foreach (string line in new[] { "LMB: Draw", "RMB: Erase", "MMB: Clear", "", "Scroll Wheel: Brush Size", "RMB + Scroll Wheel: Eraser Size", "", "1, 2, 3...: Change Color", "Shift + 1, 2, 3...: Half-Opacity Marker", "", "Esc: Stop Drawing" })
                hint.Controls.Add(new Label { Text = line, ForeColor = Theme.Text, Margin = Padding.Empty, UseCompatibleTextRendering = false });
            Label saveStatus = new Label { Bounds = new Rectangle(12, 390, 366, 44), ForeColor = Theme.Error, Visible = false };
            saveButton = new ThemeButton { Text = "Save", Primary = true, ShowSaveIcon = true, Bounds = new Rectangle(282, 0, 96, 28) };
            saveButton.Click += delegate
            {
                Preferences proposed = new Preferences { StartKey = shortcutInput.SelectedKey, SoundEnabled = sound.Checked };
                string error = SaveRequested(proposed, startup.Checked);
                if (error != null) ShowError(error);
                else Close();
            };
            shortcuts.Controls.AddRange(new Control[] { instructions, shortcutInput, sound, startup });
            controls.Controls.Add(hint);
            Controls.AddRange(new Control[] { shortcuts, controls, saveStatus, saveButton });
            drawingGroup = shortcuts; mouseGroup = controls; mouseHint = hint; status = saveStatus;
            RememberBounds(this);
            ready = true;
            ResumeLayout(false);
            ApplyDpiLayout(IsHandleCreated ? WindowDpi() : 96);
        }
        public void ShowError(string error) { status.Text = error; status.Visible = true; ApplyDpiLayout(LayoutDpi); }
        private void RememberBounds(Control parent)
        {
            foreach (Control child in parent.Controls) { logicalBounds.Add(child, child.Bounds); RememberBounds(child); }
        }
        private int WindowDpi()
        {
            try { int dpi = (int)Native.GetDpiForWindow(Handle); return dpi > 0 ? dpi : 96; }
            catch (EntryPointNotFoundException) { return DeviceDpi; }
        }
        internal void ApplyDpiLayout(int dpi)
        {
            if (!ready || arranging) return;
            arranging = true; SuspendLayout();
            try
            {
                LayoutDpi = dpi;
                float scale = dpi / 96f;
                Func<int, int> px = delegate(int value) { return (int)Math.Round(value * scale); };
                AutoScrollPosition = Point.Empty;
                AutoScroll = false;
                AutoScrollMinSize = Size.Empty;
                // Pixel units avoid mixing the primary monitor's GDI font DPI
                // with the destination monitor's per-window DPI.
                float fontSize = 11 * 96f / 72f * scale;
                if (layoutFont == null || Math.Abs(layoutFont.Size - fontSize) > .01f)
                {
                    Font previous = layoutFont;
                    layoutFont = new Font("Segoe UI", fontSize, FontStyle.Regular, GraphicsUnit.Pixel);
                    Font = layoutFont;
                    foreach (Control control in logicalBounds.Keys) control.Font = layoutFont;
                    if (previous != null) previous.Dispose();
                }
                foreach (var entry in logicalBounds)
                {
                    Rectangle r = entry.Value;
                    entry.Key.Bounds = new Rectangle(px(r.X), px(r.Y), px(r.Width), px(r.Height));
                }
                int rowTop = drawingGroup.ContentTop;
                // Header, rows, cards and their content share a 12-DIP spacing.
                drawingGroup.Controls[0].Top = shortcutInput.Top = rowTop;
                rowTop = shortcutInput.Bottom + px(12);
                drawingGroup.Controls[2].Top = rowTop;
                drawingGroup.Controls[3].Top = drawingGroup.Controls[2].Bottom + px(12);
                drawingGroup.Height = drawingGroup.Controls[3].Bottom + px(12);
                mouseGroup.Top = drawingGroup.Bottom + px(12);
                mouseHint.Top = mouseGroup.ContentTop;
                int hintTop = 0;
                foreach (Control line in mouseHint.Controls)
                {
                    if (line.Text.Length == 0) { line.Visible = false; continue; }
                    line.SetBounds(0, hintTop, mouseHint.Width, 1);
                    line.Height = line.GetPreferredSize(new Size(line.Width, 0)).Height;
                    hintTop = line.Bottom + px(12);
                }
                mouseHint.Height = hintTop - px(12);
                mouseGroup.Height = mouseHint.Bottom + px(12);
                status.Top = mouseGroup.Bottom + px(12);
                status.Height = status.GetPreferredSize(new Size(status.Width, 0)).Height;
                saveButton.Top = status.Top + (status.Visible ? status.Height + px(12) : 0);
                int height = saveButton.Bottom + px(12);
                ClientSize = new Size(px(390), height);
                AutoScrollMinSize = ClientSize;
                Invalidate(true);
            }
            finally { ResumeLayout(true); arranging = false; }
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x02E0 && ready)
            {
                int dpi = m.WParam.ToInt32() & 0xffff;
                Native.RECT suggested = (Native.RECT)Marshal.PtrToStructure(m.LParam, typeof(Native.RECT));
                base.WndProc(ref m);
                ApplyDpiLayout(dpi);
                Rectangle area = Screen.FromRectangle(Rectangle.FromLTRB(suggested.Left, suggested.Top, suggested.Right, suggested.Bottom)).WorkingArea;
                // Keep the entire frame reachable on smaller monitors. Content
                // scrolls if that monitor cannot fit the natural settings size.
                AutoScroll = true;
                Size = new Size(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
                Location = new Point(Math.Max(area.Left, Math.Min(suggested.Left, area.Right - Width)), Math.Max(area.Top, Math.Min(suggested.Top, area.Bottom - Height)));
                return;
            }
            base.WndProc(ref m);
        }
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (ready) ApplyDpiLayout(WindowDpi());
            int dark = 1;
            try { Native.DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int)); }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) shortcutTip.Dispose();
            if (disposing && layoutFont != null) { layoutFont.Dispose(); layoutFont = null; }
        }
    }

    internal sealed class Overlay : Form
    {
        private readonly LayeredSurface surface;
        private readonly SmoothStroke stroke;
        private readonly StrokeEraser eraser;
        private Cursor eraseCursor;
        private IntPtr eraseCursorHandle;
        private Cursor brushCursor;
        private IntPtr brushCursorHandle;
        private readonly Native.MouseHook mouseHook;
        private IntPtr hookHandle;
        private int wheelRemainder;
        private int nextBrushWidth = 4;
        private Color paintColor = Color.Red;
        internal static readonly Color[] Palette = { Color.Red, Color.LimeGreen, Color.DodgerBlue, Color.Yellow, Color.White,
            Color.Orange, Color.Magenta, Color.Cyan, Color.MediumPurple, Color.Black };
        private bool erasing;
        private Point erasePoint;
        private readonly System.Windows.Forms.Timer frameTimer;
        private Rectangle dirty;
        private bool drawing;
        private bool inputEnabled;

        public Overlay()
        {
            Text = "lk_PaintOver - Drawing";
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; TopMost = true;
            StartPosition = FormStartPosition.Manual; Bounds = SystemInformation.VirtualScreen;
            Cursor = Cursors.Cross;
            surface = new LayeredSurface(Width, Height);
            stroke = new SmoothStroke(surface.Graphics, MarkDirty, surface.Bitmap);
            eraser = new StrokeEraser(surface.Graphics, MarkDirty);
            eraseCursorHandle = CreateEraseCursor(eraser.Size);
            eraseCursor = new Cursor(eraseCursorHandle);
            brushCursorHandle = CreateEraseCursor(nextBrushWidth, paintColor);
            brushCursor = new Cursor(brushCursorHandle);
            // Wheel messages normally go to the focused app. The overlay never
            // takes focus, so intercept only resizing gestures while drawing.
            mouseHook = HandleMouseHook;
            hookHandle = Native.SetWindowsHookEx(14, mouseHook, Native.GetModuleHandle(null), 0);
            if (hookHandle == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            // Mouse handlers only collect/draw samples. Composite at most once
            // per timer tick so a fast mouse cannot flood the desktop compositor.
            frameTimer = new System.Windows.Forms.Timer { Interval = 8 };
            frameTimer.Tick += delegate { Present(); };
            frameTimer.Start();
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { CreateParams p = base.CreateParams; p.ExStyle |= 0x80000 | 0x08000000 | 0x20; return p; }
        }
        protected override void OnShown(EventArgs e) { base.OnShown(e); ClearDrawing(); }
        public void ClearDrawing()
        {
            stroke.Cancel(); drawing = erasing = false; Cursor = inputEnabled ? brushCursor : Cursors.Cross; if (Capture) Capture = false;
            // A near-invisible alpha of 1 keeps the background hittable when drawing.
            // Alpha 0 would send every click through, even in drawing mode.
            surface.Graphics.Clear(Color.FromArgb(1, 0, 0, 0));
            dirty = new Rectangle(Point.Empty, surface.Size); Present();
        }
        public void SetDrawingEnabled(bool enabled)
        {
            if (inputEnabled == enabled) return;
            EndStroke(); inputEnabled = enabled;
            Cursor = enabled ? brushCursor : Cursors.Cross;
            int style = Native.GetWindowLong(Handle, -20);
            Native.SetWindowLong(Handle, -20, enabled ? style & ~0x20 : style | 0x20);
        }
        private void EndStroke() { stroke.Finish(); drawing = erasing = false; wheelRemainder = 0; Cursor = inputEnabled ? brushCursor : Cursors.Cross; if (Capture) Capture = false; Present(); }
        private void MarkDirty(Rectangle area) { dirty = dirty.IsEmpty ? area : Rectangle.Union(dirty, area); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!inputEnabled) return;
            if (e.Button == MouseButtons.Middle) { ClearDrawing(); return; }
            if (e.Button == MouseButtons.Right)
            {
                EndStroke(); erasing = true; Capture = true; Cursor = eraseCursor;
                erasePoint = e.Location; eraser.Erase(erasePoint, erasePoint); return;
            }
            if (e.Button != MouseButtons.Left) return;
            EndStroke();
            stroke.Width = nextBrushWidth;
            drawing = true; Capture = true; stroke.Begin(e.Location);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!inputEnabled) return;
            if (erasing) { eraser.Erase(erasePoint, e.Location); erasePoint = e.Location; }
            else if (drawing) stroke.Add(e.Location);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if ((e.Button == MouseButtons.Left && drawing) || (e.Button == MouseButtons.Right && erasing))
            {
                if (drawing && inputEnabled) stroke.Add(e.Location);
                if (erasing && inputEnabled) eraser.Erase(erasePoint, e.Location);
                EndStroke();
            }
        }
        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture && (drawing || erasing)) { stroke.Finish(); drawing = erasing = false; Cursor = inputEnabled ? brushCursor : Cursors.Cross; Present(); }
            base.OnMouseCaptureChanged(e);
        }
        private void Present()
        {
            if (!IsHandleCreated || dirty.IsEmpty) return;
            surface.Present(Handle, Location, dirty);
            dirty = Rectangle.Empty;
        }
        private IntPtr HandleMouseHook(int code, IntPtr message, IntPtr data)
        {
            if (code >= 0 && message.ToInt32() == 0x020A && inputEnabled)
            {
                Native.MOUSEHOOKDATA mouse = (Native.MOUSEHOOKDATA)Marshal.PtrToStructure(data, typeof(Native.MOUSEHOOKDATA));
                ResizeTool(unchecked((short)(mouse.MouseData >> 16)));
                return new IntPtr(1);
            }
            return Native.CallNextHookEx(hookHandle, code, message, data);
        }
        private void ResizeTool(int delta)
        {
            if (!inputEnabled) return;
            wheelRemainder += delta;
            int steps = wheelRemainder / 120; wheelRemainder %= 120;
            if (steps == 0) return;
            if (erasing)
            {
                int size = Math.Max(4, Math.Min(256, eraser.Size + steps * 4));
                if (size == eraser.Size) return;
                eraser.Size = size;
                IntPtr handle = CreateEraseCursor(size);
                Cursor replacement = new Cursor(handle);
                Cursor = replacement;
                eraseCursor.Dispose(); Native.DestroyCursor(eraseCursorHandle);
                eraseCursor = replacement; eraseCursorHandle = handle;
            }
            else
            {
                int width = Math.Max(1, Math.Min(128, nextBrushWidth + steps));
                if (width == nextBrushWidth) return;
                nextBrushWidth = width;
                RefreshBrushCursor();
            }
        }
        internal void SelectColor(int number, bool marker = false)
        {
            if (number < 1 || number > Palette.Length) return;
            paintColor = Color.FromArgb(marker ? 128 : 255, Palette[number - 1]);
            if (drawing) stroke.Finish();
            stroke.Color = paintColor;
            if (drawing) stroke.Begin(PointToClient(System.Windows.Forms.Cursor.Position));
            RefreshBrushCursor();
        }
        private void RefreshBrushCursor()
        {
            IntPtr handle = CreateEraseCursor(nextBrushWidth, paintColor);
            Cursor replacement = new Cursor(handle);
            if (inputEnabled && !erasing) Cursor = replacement;
            brushCursor.Dispose(); Native.DestroyCursor(brushCursorHandle);
            brushCursor = replacement; brushCursorHandle = handle;
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (hookHandle != IntPtr.Zero) { Native.UnhookWindowsHookEx(hookHandle); hookHandle = IntPtr.Zero; }
                frameTimer.Dispose(); Cursor = Cursors.Cross;
                eraseCursor.Dispose(); Native.DestroyCursor(eraseCursorHandle);
                brushCursor.Dispose(); Native.DestroyCursor(brushCursorHandle);
                stroke.Dispose(); eraser.Dispose(); surface.Dispose();
            }
            base.Dispose(disposing);
        }
        private static IntPtr CreateEraseCursor(int diameter, Color? fill = null)
        {
            using (Bitmap image = new Bitmap(diameter + 8, diameter + 8))
            {
                using (Graphics g = Graphics.FromImage(image))
                using (Pen border = new Pen(Color.Black, 3))
                using (Pen inner = new Pen(Color.White, 1))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    if (fill.HasValue)
                    {
                        // Keep the contrast outline outside the paint footprint,
                        // so small brushes retain their actual selected color.
                        border.Width = 2;
                        g.DrawEllipse(border, 2, 2, diameter + 4, diameter + 4);
                        g.DrawEllipse(inner, 3, 3, diameter + 2, diameter + 2);
                        using (Brush brush = new SolidBrush(fill.Value)) g.FillEllipse(brush, 4, 4, diameter, diameter);
                    }
                    else
                    {
                        g.DrawEllipse(border, 4, 4, diameter, diameter);
                        g.DrawEllipse(inner, 4, 4, diameter, diameter);
                    }
                }
                IntPtr icon = image.GetHicon();
                Native.ICONINFO info;
                if (!Native.GetIconInfo(icon, out info)) { Native.DestroyIcon(icon); throw new System.ComponentModel.Win32Exception(); }
                try
                {
                    info.IsIcon = false; info.HotspotX = info.HotspotY = (uint)(diameter / 2 + 4);
                    IntPtr cursor = Native.CreateIconIndirect(ref info);
                    if (cursor == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
                    return cursor;
                }
                finally { Native.DeleteObject(info.Mask); Native.DeleteObject(info.Color); Native.DestroyIcon(icon); }
            }
        }
    }

    internal static class Native
    {
        [DllImport("user32.dll")] public static extern IntPtr CreatePopupMenu();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool AppendMenu(IntPtr menu, uint flags, UIntPtr id, string text);
        [DllImport("user32.dll")] public static extern int TrackPopupMenu(IntPtr menu, uint flags, int x, int y, int reserved, IntPtr owner, IntPtr rect);
        [DllImport("user32.dll")] public static extern bool DestroyMenu(IntPtr menu);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr window);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
        public const int WM_REBUILD = 0x8001;
        public delegate IntPtr MouseHook(int code, IntPtr message, IntPtr data);
        [StructLayout(LayoutKind.Sequential)] public struct MOUSEHOOKDATA { public POINT Point; public uint MouseData, Flags, Time; public UIntPtr ExtraInfo; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetWindowsHookEx(int kind, MouseHook callback, IntPtr module, uint thread);
        [DllImport("user32.dll")] public static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] public static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
        [StructLayout(LayoutKind.Sequential)] public struct ICONINFO { [MarshalAs(UnmanagedType.Bool)] public bool IsIcon; public uint HotspotX, HotspotY; public IntPtr Mask, Color; }
        [DllImport("user32.dll")] public static extern bool GetIconInfo(IntPtr icon, out ICONINFO info);
        [DllImport("user32.dll")] public static extern IntPtr CreateIconIndirect(ref ICONINFO info);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr icon);
        [DllImport("user32.dll")] public static extern bool DestroyCursor(IntPtr cursor);
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int Width, Height; public SIZE(int w, int h) { Width = w; Height = h; } }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] public struct BITMAPINFOHEADER
        {
            public uint Size; public int Width, Height; public ushort Planes, BitCount;
            public uint Compression, SizeImage; public int XPelsPerMeter, YPelsPerMeter; public uint ClrUsed, ClrImportant;
        }
        [StructLayout(LayoutKind.Sequential)] public struct BITMAPINFO { public BITMAPINFOHEADER Header; public uint Colors; }
        [StructLayout(LayoutKind.Sequential)] public struct UPDATELAYEREDWINDOWINFO
        {
            public uint Size; public IntPtr DestinationDC, Destination, WindowSize, SourceDC, Source;
            public uint ColorKey; public IntPtr Blend; public uint Flags; public IntPtr Dirty;
        }
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, int key);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr window, int id);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr window, int index, int value);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll", SetLastError = true)] public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO info, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool UpdateLayeredWindowIndirect(IntPtr window, ref UPDATELAYEREDWINDOWINFO info);
        [DllImport("user32.dll", SetLastError = true)] public static extern bool UpdateLayeredWindow(IntPtr window, IntPtr dc, ref POINT destination, ref SIZE size, IntPtr sourceDC, ref POINT source, uint colorKey, ref BLENDFUNCTION blend, uint flags);
    }
}

