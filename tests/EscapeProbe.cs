using System;
using System.Drawing;
using System.Windows.Forms;

namespace PaintOver
{
    // Manual integration fixture: this window stands in for the app underneath
    // the overlay. All drawing/stop behavior uses the real Controller.
    internal static class EscapeProbe
    {
        [STAThread]
        private static void Main()
        {
            Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Controller controller = new Controller();
            using (Form sink = new Form { Text = "Paint Over Escape isolation test", ClientSize = new Size(480, 180), KeyPreview = true, StartPosition = FormStartPosition.CenterScreen })
            {
                int downs = 0, ups = 0;
                Label status = new Label { Dock = DockStyle.Top, Height = 110, Font = new Font("Segoe UI", 12) };
                Action refresh = delegate { status.Text = "Background app Escape events\nKey down: " + downs + "\nKey up: " + ups; };
                sink.KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) { downs++; refresh(); } };
                sink.KeyUp += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) { ups++; refresh(); } };
                Button close = new Button { Text = "Close test", Dock = DockStyle.Bottom, Height = 36 };
                close.Click += delegate { sink.Close(); };
                sink.Controls.Add(status); sink.Controls.Add(close); refresh();
                sink.FormClosed += delegate { controller.ExitThread(); };
                sink.Show(); sink.ActiveControl = close;
                Application.Run(controller);
            }
        }
    }
}
