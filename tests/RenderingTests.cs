using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PaintOver
{
    internal static class RenderingTests
    {
        [DllImport("user32.dll")] private static extern int GetGuiResources(IntPtr process, int flags);
        [DllImport("gdi32.dll")] private static extern uint GetPixel(IntPtr dc, int x, int y);
        [STAThread]
        private static void Main()
        {
            using (LayeredSurface surface = new LayeredSurface(160, 80))
            using (SmoothStroke stroke = new SmoothStroke(surface.Graphics, delegate(Rectangle r) { }, surface.Bitmap))
            {
                IntPtr dc = (IntPtr)typeof(LayeredSurface).GetField("dc", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(surface);
                surface.Graphics.Clear(Color.FromArgb(1, 0, 0, 0));
                stroke.Color = Color.FromArgb(128, Color.Red); stroke.Width = 12;
                stroke.Begin(new Point(20, 30)); stroke.Add(new Point(100, 30)); stroke.Finish();
                surface.Graphics.Flush(System.Drawing.Drawing2D.FlushIntention.Sync);
                Check((GetPixel(dc, 50, 30) & 255) > 100, "Marker did not reach the actual screen bitmap");
                CheckHitArea(surface.Bitmap, "marker");
                stroke.Cancel(); surface.Graphics.Clear(Color.FromArgb(1, 0, 0, 0));
                surface.Graphics.Flush(System.Drawing.Drawing2D.FlushIntention.Sync);
                Check(GetPixel(dc, 50, 30) == 0, "Clear did not reach actual screen bitmap after marker");
                using (StrokeEraser eraser = new StrokeEraser(surface.Graphics, delegate(Rectangle r) { }))
                {
                    eraser.Erase(new Point(17, 15), new Point(139, 62));
                    eraser.Erase(new Point(75, 35), new Point(75, 35));
                }
                surface.Graphics.Flush(FlushIntention.Sync);
                CheckHitArea(surface.Bitmap, "erase");
                Check(surface.Graphics.SmoothingMode == SmoothingMode.AntiAlias, "Eraser disabled brush smoothing");
            }
            string settingsPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "paintover-test-" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                System.IO.File.WriteAllText(settingsPath, "<!-- no root -->");
                Check(Preferences.Load(settingsPath).StartKey == (Keys.Control | Keys.F9), "Rootless settings did not fall back");
                Preferences testPreferences = new Preferences { StartKey = Keys.F9, SoundEnabled = false };
                Check(testPreferences.Save(settingsPath), "Atomic settings save failed");
                Check(Preferences.Load(settingsPath).StartKey == Keys.F9 && !Preferences.Load(settingsPath).SoundEnabled, "Settings did not round trip");
                testPreferences.StartKey = Keys.F10;
                Check(testPreferences.Save(settingsPath) && Preferences.Load(settingsPath).StartKey == Keys.F10, "Settings replacement failed");
            }
            finally { if (System.IO.File.Exists(settingsPath)) System.IO.File.Delete(settingsPath); }
            using (Bitmap image = new Bitmap(800, 400, PixelFormat.Format32bppPArgb))
            using (Graphics g = Graphics.FromImage(image))
            using (SmoothStroke marker = new SmoothStroke(g, delegate(Rectangle r) { }, image))
            {
                marker.Color = Color.FromArgb(128, Color.Red); marker.Width = 20;
                marker.Begin(new Point(240, 100)); marker.Add(new Point(280, 100)); marker.Finish();
                Check(image.GetPixel(255, 100).A > 110 && image.GetPixel(256, 100).A > 110, "Marker tile boundary has a gap");
                Check(Math.Abs(image.GetPixel(255, 100).A - image.GetPixel(256, 100).A) <= 2, "Marker tile boundary has a seam");
            }
            Check(new Preferences().SoundEnabled, "Sound feedback should default on");
            byte[] tone = DrawingFeedback.CreateTone(520, 780);
            Check(System.Text.Encoding.ASCII.GetString(tone, 0, 4) == "RIFF" && BitConverter.ToInt32(tone, 4) == tone.Length - 8, "Invalid sound header");
            Check(BitConverter.ToInt32(tone, 24) == 22050 && BitConverter.ToInt16(tone, 34) == 16, "Invalid sound format");
            using (var stream = new System.IO.MemoryStream(tone))
            using (var player = new System.Media.SoundPlayer(stream)) player.Load();
            Check((tone.Length - 44) / 2 == 9261, "Feedback should last 420 ms");
            int peak = 0;
            for (int i = 44; i < tone.Length; i += 2) peak = Math.Max(peak, Math.Abs((int)BitConverter.ToInt16(tone, i)));
            Check(peak >= 8192 && peak <= 10486, "Sound feedback is silent or too loud");
            using (DrawingNotice notice = new DrawingNotice())
            {
                IntPtr focused = Native.GetForegroundWindow();
                notice.ShowMessage();
                Check(notice.Visible && Native.GetForegroundWindow() == focused, "Drawing notice stole focus");
                Stopwatch timer = Stopwatch.StartNew();
                while (notice.Visible && timer.ElapsedMilliseconds < 3600) { Application.DoEvents(); System.Threading.Thread.Sleep(10); }
                Check(!notice.Visible && timer.ElapsedMilliseconds >= 2900, "Drawing notice did not expire after three seconds");
                notice.ShowMessage(); notice.Dismiss();
                Check(!notice.Visible, "Stopping drawing did not dismiss notice");
            }
            using (SettingsWindow settings = new SettingsWindow(new Preferences()))
            {
                bool soundSaved = false;
                settings.SaveRequested = delegate(Preferences p, bool startup) { soundSaved = !p.SoundEnabled; return null; };
                foreach (Control group in settings.Controls)
                    foreach (Control control in group.Controls)
                        if (control.Text == "Sound Feedback") ((CheckBox)control).Checked = false;
                Check(!soundSaved, "Sound setting saved before clicking Save");
                ClickSave(settings);
                Check(soundSaved, "Save did not apply the sound setting");
            }
            Console.WriteLine("PASS: valid feedback tones, sound setting, three-second notice, focus preservation, early dismissal");
            Check(new Preferences().StartKey == (Keys.Control | Keys.F9), "Default start shortcut changed");
            Check(Shortcut.IsValid(Keys.Control | Keys.F9) && !Shortcut.IsValid(Keys.ControlKey), "Shortcut validation failed");
            Keys first = Keys.Control | Keys.Alt | Keys.Shift | Keys.F23;
            Keys second = Keys.Control | Keys.Alt | Keys.Shift | Keys.F24;
            using (Controller.HotkeyWindow hotkey = new Controller.HotkeyWindow())
            using (Controller.HotkeyWindow competitor = new Controller.HotkeyWindow())
            {
                Check(hotkey.Register(first), "Cannot register test shortcut");
                Check(!competitor.Register(first), "Conflicting shortcut was accepted");
                string error;
                Check(!hotkey.TryApply(second, delegate { return false; }, out error), "Failed save should not apply shortcut");
                Check(!competitor.Register(first), "Original shortcut was lost after save failed");
                Check(competitor.Register(second), "Failed save leaked candidate shortcut");
                bool saved = false;
                Check(!hotkey.TryApply(second, delegate { saved = true; return true; }, out error) && !saved, "Shortcut conflict persisted settings");
            }
            using (Controller.HotkeyWindow hotkey = new Controller.HotkeyWindow())
            using (Controller.HotkeyWindow competitor = new Controller.HotkeyWindow())
            {
                Check(hotkey.Register(first) && hotkey.Register(second), "Cannot switch test shortcuts");
                Check(competitor.Register(first), "Switching shortcuts did not release old key");
            }
            using (SettingsWindow settings = new SettingsWindow(new Preferences()))
            {
                settings.SaveRequested = delegate(Preferences p, bool startup) { return "Test: cannot save"; };
                settings.AcceptShortcut(Keys.F9);
                ClickSave(settings);
                Check(!settings.IsDisposed, "Save failure closed settings");
                bool saved = false;
                settings.SaveRequested = delegate(Preferences p, bool startup) { saved = p.StartKey == Keys.F10; return null; };
                settings.AcceptShortcut(Keys.F10);
                Check(!saved, "Shortcut saved before clicking Save");
                ClickSave(settings);
                Check(saved && settings.IsDisposed, "Saving did not apply the settings and close the window");
            }
            using (EscapeStopper escape = new EscapeStopper())
            {
                int selected = 0, selections = 0;
                bool marker = false;
                escape.ColorRequested += delegate(int number, bool semiTransparent) { selected = number; marker = semiTransparent; selections++; };
                Check(!escape.ProcessKey((int)Keys.D1, false), "Inactive color key was intercepted");
                escape.Enabled = true;
                for (int color = 1; color <= 10; color++)
                {
                    foreach (int key in new int[] { (int)Keys.D0 + color % 10, (int)Keys.NumPad0 + color % 10 })
                    {
                        Check(escape.ProcessKey(key, false, Keys.None) && selected == color && !marker, "Color number mapping failed");
                        Check(escape.ProcessKey(key, true), "Color key release leaked");
                        Check(escape.ProcessKey(key, false, Keys.Shift) && selected == color && marker, "Marker number mapping failed");
                        Check(escape.ProcessKey(key, true), "Marker key release leaked");
                    }
                }
                Check(escape.ProcessKey((int)Keys.NumPad5, false) && selected == 5, "Numpad color mapping failed");
                int beforeRepeat = selections;
                Check(escape.ProcessKey((int)Keys.NumPad5, false) && selections == beforeRepeat, "Color repeat was applied twice");
                escape.Enabled = false;
                Check(escape.ProcessKey((int)Keys.NumPad5, true), "Color release leaked after stopping");
                escape.Enabled = true;
                Check(escape.ProcessKey((int)Keys.D2, false, Keys.Shift) && marker && selected == 2, "Shift color did not select marker");
                escape.ProcessKey((int)Keys.D2, true);
                Check(escape.ProcessKey((int)Keys.D2, false, Keys.None) && !marker, "Plain color did not reset opacity");
                escape.ProcessKey((int)Keys.D2, true); escape.Enabled = false;
                int stops = 0;
                escape.StopRequested += delegate { stops++; escape.Enabled = false; };
                Check(!escape.ProcessKey((int)Keys.Escape, false), "Inactive Escape was intercepted");
                Check(!escape.ProcessKey((int)Keys.Escape, true), "Inactive Escape release was intercepted");
                escape.Enabled = true;
                Check(escape.ProcessKey((int)Keys.Escape, false) && stops == 1, "Escape did not stop drawing");
                Check(escape.ProcessKey((int)Keys.Escape, false) && stops == 1, "Escape repeat leaked or stopped twice");
                Check(escape.ProcessKey((int)Keys.Escape, true), "Escape release leaked into background app");
                Check(!escape.ProcessKey((int)Keys.Escape, false), "Next inactive Escape was intercepted");
                Check(!escape.ProcessKey((int)Keys.A, false), "Unrelated key was intercepted");
            }
            Check(!Shortcut.IsValid(Keys.Escape), "Escape must be reserved for stop only");
            Console.WriteLine("PASS: explicit save, shortcut conflicts/rollback, Escape isolation/repeats/release");
            using (SettingsWindow settings = new SettingsWindow(new Preferences()))
            {
                Size baseline = Size.Empty;
                foreach (int dpi in new int[] { 96, 120, 144, 192, 144, 96, 192, 96 })
                {
                    settings.ApplyDpiLayout(dpi);
                    Check(settings.ClientSize.Width == (int)Math.Round(390 * dpi / 96.0), "DPI client width drifted");
                    CheckSettingsBounds(settings);
                    if (dpi == 96)
                    {
                        if (baseline.IsEmpty) baseline = settings.ClientSize;
                        else Check(settings.ClientSize == baseline, "DPI roundtrip changed settings size");
                    }
                }
            }
            Console.WriteLine("PASS: settings DPI transitions 100/125/150/200%, control containment, repeated roundtrips");
            using (Bitmap bitmap = new Bitmap(256, 256, PixelFormat.Format32bppPArgb))
            using (Graphics graphics = Graphics.FromImage(bitmap))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle dirty = Rectangle.Empty;
                using (SmoothStroke stroke = new SmoothStroke(graphics, delegate(Rectangle r) { dirty = dirty.IsEmpty ? r : Rectangle.Union(dirty, r); }, bitmap))
                {
                    stroke.Begin(new Point(20, 20));
                    stroke.Add(new Point(80, 20)); stroke.Add(new Point(80, 80)); stroke.Finish();
                    Check(bitmap.GetPixel(20, 20).A > 240, "Stroke start missing");
                    Check(bitmap.GetPixel(80, 80).A > 240, "Stroke endpoint missing");
                    Check(bitmap.GetPixel(80, 20).A == 0, "Corner was not rounded");
                    Check(bitmap.GetPixel(73, 28).A > 0, "Smoothed curve missing");
                    stroke.Begin(new Point(180, 180)); stroke.Add(new Point(180, 180)); stroke.Finish();
                    Check(bitmap.GetPixel(180, 180).A > 240, "Single click missing");
                    Check(bitmap.GetPixel(130, 130).A == 0, "Separate strokes are connected");
                    for (int y = 0; y < bitmap.Height; y++)
                        for (int x = 0; x < bitmap.Width; x++)
                            if (bitmap.GetPixel(x, y).A != 0) Check(dirty.Contains(x, y), "Dirty region clips a stroke");
                    bitmap.Save("tests/stroke-preview.png", ImageFormat.Png);
                    stroke.Begin(new Point(10, 200)); stroke.Add(new Point(200, 200)); stroke.Cancel();
                    graphics.Clear(Color.Transparent); stroke.Finish();
                    Check(bitmap.GetPixel(180, 200).A == 0, "Cleared stroke reappeared");
                }
            }
            Console.WriteLine("PASS: smooth corners, endpoints, click dots, separate strokes, dirty bounds, clear cancellation");
            using (Bitmap bitmap = new Bitmap(256, 256, PixelFormat.Format32bppPArgb))
            using (Graphics graphics = Graphics.FromImage(bitmap))
            using (Pen red = new Pen(Color.Red, 4))
            using (StrokeEraser eraser = new StrokeEraser(graphics, delegate(Rectangle r) { }))
            {
                graphics.Clear(Color.FromArgb(1, 0, 0, 0));
                graphics.DrawLine(red, 10, 100, 240, 100);
                eraser.Erase(new Point(100, 90), new Point(160, 110));
                Check(bitmap.GetPixel(130, 100).A == 1, "Eraser did not replace ink with hittable transparency");
                Check(bitmap.GetPixel(30, 100).R == 255, "Eraser damaged distant ink");
                Check(graphics.CompositingMode == CompositingMode.SourceOver, "Eraser did not restore drawing mode");
                eraser.Erase(new Point(30, 100), new Point(30, 100));
                Check(bitmap.GetPixel(30, 100).A == 1, "Eraser click did not erase");
                graphics.DrawLine(red, 10, 100, 240, 100);
                Check(bitmap.GetPixel(130, 100).R == 255, "Cannot draw over erased area");
            }
            using (Overlay overlay = new Overlay())
            {
                overlay.SetDrawingEnabled(true);
                typeof(Control).GetMethod("RecreateHandle", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(overlay, null);
                Check((Native.GetWindowLong(overlay.Handle, -20) & 0x20) == 0, "Recreated drawing window passes clicks through");
                var mouseDown = typeof(Overlay).GetMethod("OnMouseDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var resize = typeof(Overlay).GetMethod("ResizeTool", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                resize.Invoke(overlay, new object[] { 120 });
                Check((int)typeof(Overlay).GetField("nextBrushWidth", flags).GetValue(overlay) == 5, "Idle wheel did not resize brush");
                Check(overlay.Cursor != Cursors.Cross, "Brush size circle missing");
                resize.Invoke(overlay, new object[] { -120 });
                mouseDown.Invoke(overlay, new object[] { new MouseEventArgs(MouseButtons.Left, 1, 50, 50, 0) });
                resize.Invoke(overlay, new object[] { 120 });
                SmoothStroke currentStroke = (SmoothStroke)typeof(Overlay).GetField("stroke", flags).GetValue(overlay);
                for (int color = 1; color <= Overlay.Palette.Length; color++)
                {
                    overlay.SelectColor(color);
                    Check(currentStroke.Color.ToArgb() == Overlay.Palette[color - 1].ToArgb(), "Paint color did not change");
                    IntPtr handle = (IntPtr)typeof(Overlay).GetField("brushCursorHandle", flags).GetValue(overlay);
                    Native.ICONINFO icon;
                    Check(Native.GetIconInfo(handle, out icon), "Cannot inspect brush cursor");
                    try
                    {
                        using (Bitmap image = Bitmap.FromHbitmap(icon.Color))
                            Check((image.GetPixel((int)icon.HotspotX, (int)icon.HotspotY).ToArgb() & 0xffffff) == (Overlay.Palette[color - 1].ToArgb() & 0xffffff), "Brush cursor color is not filled: " + color + " " + image.Size + " " + image.GetPixel((int)icon.HotspotX, (int)icon.HotspotY));
                    }
                    finally { Native.DeleteObject(icon.Color); Native.DeleteObject(icon.Mask); }
                }
                Check(currentStroke.Width == 4, "Brush wheel changed current stroke");
                overlay.SetDrawingEnabled(false); overlay.SetDrawingEnabled(true);
                mouseDown.Invoke(overlay, new object[] { new MouseEventArgs(MouseButtons.Left, 1, 50, 50, 0) });
                Check(currentStroke.Width == 5, "Brush wheel did not resize next stroke");
                mouseDown.Invoke(overlay, new object[] { new MouseEventArgs(MouseButtons.Right, 1, 50, 50, 0) });
                Check(overlay.Cursor != Cursors.Cross, "Eraser cursor missing");
                resize.Invoke(overlay, new object[] { 120 });
                StrokeEraser currentEraser = (StrokeEraser)typeof(Overlay).GetField("eraser", flags).GetValue(overlay);
                Check(currentEraser.Size == 44, "Eraser wheel did not resize");
                resize.Invoke(overlay, new object[] { -12000 });
                Check(currentEraser.Size == 4, "Eraser lower limit failed");
                resize.Invoke(overlay, new object[] { 12000 });
                Check(currentEraser.Size == 256, "Eraser upper limit failed");
                overlay.SetDrawingEnabled(false);
                Check(overlay.Cursor == Cursors.Cross && !overlay.Capture, "Key release did not finish erasing");
                overlay.SetDrawingEnabled(true);
                mouseDown.Invoke(overlay, new object[] { new MouseEventArgs(MouseButtons.Middle, 1, 50, 50, 0) });
                Check(!overlay.Capture, "Middle clear retained mouse capture");
            }
            Console.WriteLine("PASS: erase sweep/click, redraw after erase, eraser cursor, input disable, middle clear");
            using (Bitmap bitmap = new Bitmap(80, 40))
            using (Graphics graphics = Graphics.FromImage(bitmap))
            using (SmoothStroke stroke = new SmoothStroke(graphics, delegate(Rectangle r) { }, bitmap))
            {
                stroke.Begin(new Point(10, 10)); stroke.Finish();
                stroke.Color = Overlay.Palette[2];
                stroke.Begin(new Point(30, 10)); stroke.Finish();
                Check(bitmap.GetPixel(10, 10).ToArgb() == Color.Red.ToArgb(), "Color change recolored old ink");
                Check(bitmap.GetPixel(30, 10).ToArgb() == Overlay.Palette[2].ToArgb(), "New ink has wrong color");
            }
            Console.WriteLine("PASS: ten color/marker shortcuts, numpad, key isolation, filled cursor palette, independent ink colors");
            using (Bitmap bitmap = new Bitmap(200, 80, PixelFormat.Format32bppPArgb))
            using (Graphics graphics = Graphics.FromImage(bitmap))
            using (SmoothStroke stroke = new SmoothStroke(graphics, delegate(Rectangle r) { }, bitmap))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                stroke.Width = 12; stroke.Color = Color.FromArgb(128, Color.Red);
                stroke.Begin(new Point(10, 20));
                for (int x = 11; x <= 100; x++) stroke.Add(new Point(x, 20));
                for (int x = 99; x >= 30; x--) stroke.Add(new Point(x, 20));
                stroke.Finish();
                Check(Math.Abs(bitmap.GetPixel(50, 20).A - 128) <= 1, "Marker darkened at segment joins/self-overlap");
                stroke.Begin(new Point(50, 5)); stroke.Add(new Point(50, 40)); stroke.Finish();
                Check(Math.Abs(bitmap.GetPixel(50, 20).A - 192) <= 1, "Separate marker strokes did not blend");
                graphics.FillRectangle(Brushes.White, 130, 0, 60, 60);
                stroke.Color = Color.FromArgb(128, Color.Blue);
                stroke.Begin(new Point(140, 20)); stroke.Add(new Point(180, 20)); stroke.Finish();
                Color mixed = bitmap.GetPixel(160, 20);
                Check(mixed.A == 255 && mixed.B == 255 && Math.Abs(mixed.R - 127) <= 1, "Marker did not blend with existing ink");
                Check(bitmap.GetPixel(199, 79).A == 0, "Marker changed untouched canvas");
                stroke.Color = Color.Red;
                stroke.Begin(new Point(160, 20)); stroke.Finish();
                Check(bitmap.GetPixel(160, 20).A == 255 && bitmap.GetPixel(160, 20).R == 255, "Opaque paint did not reset marker opacity");
            }
            Console.WriteLine("PASS: 50% marker opacity, smooth joins/self-overlap, layered blending, opaque reset");
            int handles = GetGuiResources(Process.GetCurrentProcess().Handle, 0);
            for (int i = 0; i < 20; i++) using (LayeredSurface surface = new LayeredSurface(128, 128)) surface.Graphics.Clear(Color.Transparent);
            Check(GetGuiResources(Process.GetCurrentProcess().Handle, 0) <= handles + 2, "GDI handle leak");
            Console.WriteLine("PASS: repeated surface disposal releases GDI resources");
            Benchmark();
        }
        private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        private static void ClickSave(SettingsWindow settings)
        {
            if (!settings.Visible)
            {
                settings.StartPosition = FormStartPosition.Manual;
                settings.Location = new Point(-10000, -10000);
                settings.Show();
            }
            foreach (Control control in settings.Controls)
                if (control is Button && control.Text == "Save")
                {
                    ((Button)control).PerformClick();
                    return;
                }
            throw new Exception("Save button missing");
        }
        private static void CheckSettingsBounds(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                // Save status is intentionally hidden unless saving fails.
                if (child.ForeColor == Theme.Error) continue;
                Check(parent.ClientRectangle.Contains(child.Bounds), "DPI control outside parent: " + child.Text);
                if (child is Button || child is CheckBox || child is ComboBox)
                    Check(child.Height >= child.Font.Height, "DPI control clips text: " + child.Text);
                CheckSettingsBounds(child);
            }
        }
        private static void CheckHitArea(Bitmap bitmap, string operation)
        {
            for (int y = 0; y < bitmap.Height; y++)
                for (int x = 0; x < bitmap.Width; x++)
                    if (bitmap.GetPixel(x, y).A == 0)
                        throw new Exception("Click-through pixel after " + operation + " at " + x + "," + y);
        }
        private static void Benchmark()
        {
            const int width = 3840, height = 2160, frames = 120;
            NativeWindow window = new NativeWindow();
            window.CreateHandle(new CreateParams { Caption = "Paint Over rendering test", Width = width, Height = height, ExStyle = 0x80000 });
            try
            {
                using (LayeredSurface surface = new LayeredSurface(width, height))
                using (Pen pen = new Pen(Color.Red, 4))
                {
                    surface.Graphics.Clear(Color.FromArgb(1, 0, 0, 0));
                    surface.Present(window.Handle, Point.Empty, new Rectangle(0, 0, width, height));
                    Stopwatch watch = Stopwatch.StartNew();
                    for (int i = 0; i < frames; i++)
                    {
                        surface.Graphics.DrawLine(pen, 100 + i, 100, 101 + i, 104);
                        surface.Present(window.Handle, Point.Empty, new Rectangle(96 + i, 96, 10, 12));
                    }
                    watch.Stop(); double optimized = watch.Elapsed.TotalMilliseconds / frames;
                    using (Bitmap legacy = new Bitmap(width, height, PixelFormat.Format32bppArgb))
                    using (Graphics graphics = Graphics.FromImage(legacy))
                    {
                        graphics.Clear(Color.FromArgb(1, 0, 0, 0));
                        watch.Restart();
                        for (int i = 0; i < frames; i++)
                        {
                            graphics.DrawLine(pen, 100 + i, 100, 101 + i, 104);
                            IntPtr screen = Native.GetDC(IntPtr.Zero), dc = Native.CreateCompatibleDC(screen);
                            IntPtr bitmap = legacy.GetHbitmap(Color.FromArgb(0));
                            IntPtr old = Native.SelectObject(dc, bitmap);
                            try
                            {
                                Native.POINT dest = new Native.POINT(0, 0), source = new Native.POINT(0, 0);
                                Native.SIZE size = new Native.SIZE(width, height);
                                Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION { SourceConstantAlpha = 255, AlphaFormat = 1 };
                                Check(Native.UpdateLayeredWindow(window.Handle, screen, ref dest, ref size, dc, ref source, 0, ref blend, 2), "Legacy benchmark failed");
                            }
                            finally { Native.SelectObject(dc, old); Native.DeleteObject(bitmap); Native.DeleteDC(dc); Native.ReleaseDC(IntPtr.Zero, screen); }
                        }
                        watch.Stop();
                        Console.WriteLine("4K / {0} updates: old {1:F3} ms/update; new {2:F3} ms/update", frames, watch.Elapsed.TotalMilliseconds / frames, optimized);
                    }
                }
            }
            finally { window.DestroyHandle(); }
        }
    }
}
