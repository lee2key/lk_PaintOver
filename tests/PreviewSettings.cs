using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace PaintOver
{
    internal static class PreviewSettings
    {
        [STAThread]
        private static void Main()
        {
            Native.SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            foreach (bool held in new bool[] { false, true })
            using (SettingsWindow form = new SettingsWindow(new Preferences()))
            {
                form.StartPosition = FormStartPosition.Manual;
                form.Location = new Point(-10000, -10000);
                form.Show();
                Application.DoEvents();
                foreach (int dpi in new int[] { 96, 120, 144, 192, 144, 96 })
                {
                    form.ApplyDpiLayout(dpi);
                    using (Bitmap image = new Bitmap(form.Width, form.Height))
                    {
                        form.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
                        image.Save("tests/settings-" + (held ? "enabled" : "disabled") + "-" + dpi + ".png", ImageFormat.Png);
                    }
                }
            }
            using (DrawingNotice notice = new DrawingNotice())
            {
                notice.ShowMessage();
                using (Bitmap image = new Bitmap(notice.Width, notice.Height))
                {
                    notice.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
                    image.Save("tests/drawing-notice.png", ImageFormat.Png);
                }
                notice.Dismiss();
            }
        }
    }
}
