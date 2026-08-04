using System;
using System.Drawing;
using System.Windows.Forms;

namespace SessionRestore
{
    /// <summary>
    /// The process is DPI aware, so every hard-coded size is scaled by hand: fonts
    /// already grow with the display scale and would otherwise overflow their boxes.
    /// </summary>
    internal static class Ui
    {
        private static double _scale = 1.0;
        public static Font BaseFont { get; private set; }
        public static Font BoldFont { get; private set; }
        public static Font TitleFont { get; private set; }

        public static void Init()
        {
            try { Native.SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) _scale = g.DpiX / 96.0;
            BaseFont = new Font("Segoe UI", 9f);
            BoldFont = new Font("Segoe UI", 9f, FontStyle.Bold);
            TitleFont = new Font("Segoe UI", 13f, FontStyle.Bold);
        }

        public static int S(int pixels)
        {
            return (int)Math.Round(pixels * _scale);
        }

        public static Padding Pad(int left, int top, int right, int bottom)
        {
            return new Padding(S(left), S(top), S(right), S(bottom));
        }

        public static Padding Pad(int all)
        {
            return new Padding(S(all));
        }

        public static Size Sz(int width, int height)
        {
            return new Size(S(width), S(height));
        }

        public static Button Button(string text, bool wide)
        {
            Button b = new Button();
            b.Text = text;
            b.AutoSize = true;
            b.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            b.Padding = wide ? Pad(16, 6, 16, 6) : Pad(10, 4, 10, 4);
            b.Margin = Pad(0, 0, 8, 0);
            b.UseVisualStyleBackColor = true;
            return b;
        }

        public static Icon AppIcon()
        {
            try { return Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { return SystemIcons.Application; }
        }

        /// <summary>
        /// A process started hidden (autostart, scheduled task) passes that hint on to
        /// the first window it creates. Force the window visible and in front.
        /// </summary>
        public static void ForceToFront(Form form)
        {
            try
            {
                form.WindowState = FormWindowState.Normal;
                Native.ShowWindow(form.Handle, Native.SW_RESTORE);
                form.Activate();
                form.BringToFront();
            }
            catch { }
        }

        public static string Age(DateTime when)
        {
            TimeSpan span = DateTime.Now - when;
            if (span.TotalMinutes < 1) return "только что";
            if (span.TotalMinutes < 60) return ((int)span.TotalMinutes) + " мин назад";
            if (span.TotalHours < 24) return ((int)span.TotalHours) + " ч назад";
            return ((int)span.TotalDays) + " дн назад";
        }

        public static string Plural(int count, string one, string few, string many)
        {
            int mod100 = count % 100;
            if (mod100 >= 11 && mod100 <= 14) return many;
            switch (count % 10)
            {
                case 1: return one;
                case 2:
                case 3:
                case 4: return few;
                default: return many;
            }
        }
    }
}
