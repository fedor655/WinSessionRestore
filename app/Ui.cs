using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace SessionRestore
{
    /// <summary>The few colours the program uses. One accent, everything else is grey.</summary>
    internal static class Theme
    {
        public static readonly Color Back = Color.White;
        public static readonly Color Text = Color.FromArgb(0x1A, 0x1C, 0x1E);
        public static readonly Color Muted = Color.FromArgb(0x66, 0x6C, 0x74);
        public static readonly Color Faint = Color.FromArgb(0xA6, 0xAC, 0xB3);
        public static readonly Color Line = Color.FromArgb(0xE6, 0xE8, 0xEA);
        public static readonly Color Hover = Color.FromArgb(0xF4, 0xF5, 0xF6);
        public static readonly Color Pressed = Color.FromArgb(0xE9, 0xEB, 0xED);
        public static readonly Color Accent = Color.FromArgb(0x25, 0x63, 0xEB);
        public static readonly Color AccentHover = Color.FromArgb(0x1D, 0x55, 0xD0);
        public static readonly Color AccentPressed = Color.FromArgb(0x19, 0x48, 0xB3);
        public static readonly Color AccentTrack = Color.FromArgb(0xE8, 0xEF, 0xFD);
        public static readonly Color AccentFill = Color.FromArgb(0xBF, 0xD4, 0xFB);

        public const TextFormatFlags OneLine = TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis
            | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;

        /// <summary>
        /// Size of one line. Must not use the OneLine flags: with an ellipsis allowed,
        /// GDI reports how small the text could be cut, not how wide it is.
        /// </summary>
        public static Size Measure(string text, Font font)
        {
            return TextRenderer.MeasureText(text, font, Size.Empty,
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        public static GraphicsPath Rounded(RectangleF r, float radius)
        {
            float d = radius * 2;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRounded(Graphics g, RectangleF r, float radius, Color color)
        {
            SmoothingMode before = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = Rounded(r, radius))
            using (SolidBrush brush = new SolidBrush(color)) g.FillPath(brush, path);
            g.SmoothingMode = before;
        }

        public static void DrawRounded(Graphics g, RectangleF r, float radius, Color color, float width)
        {
            SmoothingMode before = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            r.Inflate(-width / 2, -width / 2);
            using (GraphicsPath path = Rounded(r, radius))
            using (Pen pen = new Pen(color, width)) g.DrawPath(pen, path);
            g.SmoothingMode = before;
        }

        /// <summary>The same check box everywhere: in the list, in settings and in setup.</summary>
        public static void DrawCheck(Graphics g, Rectangle box, CheckState state, bool enabled, bool hot)
        {
            float radius = box.Width * 0.24f;
            float stroke = Math.Max(1f, box.Width / 13f);
            if (state == CheckState.Unchecked)
            {
                FillRounded(g, box, radius, enabled ? Back : Hover);
                DrawRounded(g, box, radius, !enabled ? Line : hot ? Muted : Faint, stroke);
                return;
            }

            FillRounded(g, box, radius, !enabled ? Faint : hot ? AccentHover : Accent);
            SmoothingMode before = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen pen = new Pen(Color.White, box.Width / 9f))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                float u = box.Width / 18f;
                if (state == CheckState.Checked)
                    g.DrawLines(pen, new PointF[]
                    {
                        new PointF(box.X + 4.6f * u, box.Y + 9.3f * u),
                        new PointF(box.X + 7.7f * u, box.Y + 12.4f * u),
                        new PointF(box.X + 13.4f * u, box.Y + 6.1f * u)
                    });
                else
                    g.DrawLine(pen, box.X + 5f * u, box.Y + 9f * u, box.X + 13f * u, box.Y + 9f * u);
            }
            g.SmoothingMode = before;
        }

        /// <summary>A small "v" that points down, or right when closed.</summary>
        public static void DrawChevron(Graphics g, PointF center, float size, bool down, Color color)
        {
            SmoothingMode before = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen pen = new Pen(color, Math.Max(1.2f, size / 5f)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                float a = size / 2, b = size / 4;
                PointF[] points = down
                    ? new PointF[] { new PointF(center.X - a, center.Y - b), new PointF(center.X, center.Y + b), new PointF(center.X + a, center.Y - b) }
                    : new PointF[] { new PointF(center.X - b, center.Y - a), new PointF(center.X + b, center.Y), new PointF(center.X - b, center.Y + a) };
                g.DrawLines(pen, points);
            }
            g.SmoothingMode = before;
        }
    }

    /// <summary>
    /// The process is DPI aware, so every hard-coded size is scaled by hand: fonts
    /// already grow with the display scale and would otherwise overflow their boxes.
    /// </summary>
    internal static class Ui
    {
        private const string IconResource = "SessionRestore.app.ico";

        private static double _scale = 1.0;
        public static Font BaseFont { get; private set; }
        public static Font SmallFont { get; private set; }
        public static Font BoldFont { get; private set; }
        public static Font ButtonFont { get; private set; }
        public static Font TitleFont { get; private set; }

        public static void Init()
        {
            try { Native.SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) _scale = g.DpiX / 96.0;
            LoadFonts();
            L.Changed += delegate { LoadFonts(); };
        }

        /// <summary>Segoe UI has no Chinese glyphs, so Chinese gets its own system font.</summary>
        private static void LoadFonts()
        {
            bool chinese = L.Code == "zh";
            string regular = chinese ? "Microsoft YaHei UI" : "Segoe UI";
            string strong = chinese ? "Microsoft YaHei UI" : "Segoe UI Semibold";
            FontStyle strongStyle = chinese ? FontStyle.Bold : FontStyle.Regular;

            BaseFont = new Font(regular, 10f);
            SmallFont = new Font(regular, 9f);
            BoldFont = new Font(strong, 10f, strongStyle);
            ButtonFont = new Font(strong, 11f, strongStyle);
            TitleFont = new Font(strong, 17f, strongStyle);
        }

        public static int S(int pixels)
        {
            return (int)Math.Round(pixels * _scale);
        }

        public static Padding Pad(int left, int top, int right, int bottom)
        {
            return new Padding(S(left), S(top), S(right), S(bottom));
        }

        public static Size Sz(int width, int height)
        {
            return new Size(S(width), S(height));
        }

        /// <summary>The icon at a given size. ExtractAssociatedIcon only knows 32 px, which blurs.</summary>
        public static Icon AppIcon(Size size)
        {
            try
            {
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(IconResource))
                {
                    if (stream != null) return new Icon(stream, size);
                }
            }
            catch { }
            return SystemIcons.Application;
        }

        /// <summary>The icon as a picture, scaled down from its largest frame.</summary>
        public static Image AppImage(int size)
        {
            Bitmap result = new Bitmap(size, size);
            try
            {
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(IconResource))
                using (BinaryReader reader = new BinaryReader(stream))
                {
                    // Icon.ToBitmap cannot read PNG frames on this framework. The build
                    // writes the largest frame last, so follow the last directory entry.
                    stream.Position = 4;
                    int frames = reader.ReadUInt16();
                    stream.Position = 6 + 16 * (frames - 1) + 8;
                    int length = reader.ReadInt32();
                    stream.Position = reader.ReadInt32();
                    using (MemoryStream png = new MemoryStream(reader.ReadBytes(length)))
                    using (Image frame = Image.FromStream(png))
                    using (Graphics g = Graphics.FromImage(result))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.DrawImage(frame, 0, 0, size, size);
                    }
                }
            }
            catch (Exception ex) { Log.Warn("no app picture: " + ex.Message); }
            return result;
        }

        /// <summary>Settings every window of the program shares.</summary>
        public static void StyleForm(Form form)
        {
            form.Icon = AppIcon(SystemInformation.IconSize);
            form.Font = BaseFont;
            form.BackColor = Theme.Back;
            form.ForeColor = Theme.Text;
            form.AutoScaleMode = AutoScaleMode.None;
        }

        public static Label Label(string text, Font font, Color color)
        {
            Label label = new PlainLabel();
            label.Text = text;
            label.Font = font;
            label.ForeColor = color;
            label.AutoSize = true;
            label.UseMnemonic = false;
            label.Margin = new Padding(0);
            return label;
        }

        /// <summary>
        /// A process started hidden (autostart, scheduled task) passes that hint on to
        /// the first window it creates. Force the window visible and in front.
        /// </summary>
        public static void ForceToFront(Form form)
        {
            try
            {
                if (form.WindowState == FormWindowState.Minimized || !form.Visible)
                    form.WindowState = FormWindowState.Normal;
                if (form.WindowState == FormWindowState.Normal)
                    Native.ShowWindow(form.Handle, Native.SW_RESTORE);
                form.Activate();
                form.BringToFront();
            }
            catch { }
        }

        /// <summary>
        /// A question with buttons that say what they do. Returns the index of the
        /// pressed button, or -1 when the window was closed.
        /// </summary>
        public static int Ask(IWin32Window owner, string title, string text, params string[] buttons)
        {
            using (Form form = new Form())
            {
                StyleForm(form);
                form.Text = Paths.DisplayName;
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.MaximizeBox = false;
                form.MinimizeBox = false;
                form.ShowInTaskbar = owner == null;
                form.StartPosition = owner == null ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent;

                FlowLayoutPanel column = new FlowLayoutPanel();
                column.FlowDirection = FlowDirection.TopDown;
                column.WrapContents = false;
                column.AutoSize = true;
                column.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                column.Padding = Pad(24, 20, 24, 20);

                Label head = Label(title, BoldFont, Theme.Text);
                head.MaximumSize = new Size(S(400), 0);
                column.Controls.Add(head);
                if (!string.IsNullOrEmpty(text))
                {
                    Label body = Label(text, SmallFont, Theme.Muted);
                    body.MaximumSize = new Size(S(400), 0);
                    body.Margin = Pad(0, 6, 0, 0);
                    column.Controls.Add(body);
                }

                FlowLayoutPanel row = new FlowLayoutPanel();
                row.AutoSize = true;
                row.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                row.WrapContents = false;
                row.Margin = Pad(0, 20, 0, 0);
                int answer = -1;
                for (int i = 0; i < buttons.Length; i++)
                {
                    int index = i;
                    FlatButton button = new FlatButton(buttons[i], i == 0 ? ButtonLook.Primary : ButtonLook.Outline);
                    button.Margin = Pad(0, 0, 8, 0);
                    button.Click += delegate { answer = index; form.Close(); };
                    row.Controls.Add(button);
                    if (i == 0) form.AcceptButton = button;
                }
                column.Controls.Add(row);

                form.Controls.Add(column);
                form.ClientSize = column.PreferredSize;
                form.ShowDialog(owner);
                return answer;
            }
        }
    }

    /// <summary>
    /// A label without the invisible margin the standard one adds, which grows with
    /// the font and would leave the left edges of different texts out of line.
    /// </summary>
    internal class PlainLabel : Label
    {
        private const TextFormatFlags Wrapped = TextFormatFlags.WordBreak
            | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

        public PlainLabel()
        {
            SetStyle(ControlStyles.ResizeRedraw, true);
        }

        public override Size GetPreferredSize(Size proposed)
        {
            int limit = MaximumSize.Width > 0 ? MaximumSize.Width : int.MaxValue;
            return TextRenderer.MeasureText(Text, Font, new Size(limit, int.MaxValue), Wrapped);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            TextFormatFlags flags = AutoEllipsis ? Theme.OneLine : Wrapped;
            if (TextAlign == ContentAlignment.MiddleCenter) flags |= TextFormatFlags.HorizontalCenter;
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor, flags);
        }
    }

    internal enum ButtonLook
    {
        /// <summary>The one thing this window is for.</summary>
        Primary,
        Outline,
        /// <summary>Just text until the mouse is over it.</summary>
        Quiet,
        /// <summary>Text only, lined up with the text around it.</summary>
        Link
    }

    /// <summary>A flat button that can also show progress in place of its label.</summary>
    internal class FlatButton : Button
    {
        private readonly ButtonLook _look;
        private bool _hot, _down;
        private double _progress = -1;

        public FlatButton(string text, ButtonLook look)
        {
            _look = look;
            Text = text;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            UseMnemonic = false;
            Margin = new Padding(0);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                     | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        /// <summary>0..1 while something is running, -1 otherwise.</summary>
        public double Progress
        {
            get { return _progress; }
            set { _progress = value; Invalidate(); }
        }

        public override Size GetPreferredSize(Size proposed)
        {
            Size text = Theme.Measure(Text, Font);
            if (_look == ButtonLook.Link) return new Size(text.Width + Ui.S(2), text.Height + Ui.S(4));
            return _look == ButtonLook.Quiet
                ? new Size(text.Width + Ui.S(20), text.Height + Ui.S(12))
                : new Size(text.Width + Ui.S(36), text.Height + Ui.S(16));
        }

        protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hot = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent == null ? Theme.Back : Parent.BackColor);
            Rectangle r = ClientRectangle;
            float radius = Ui.S(6);
            Color text;

            if (_progress >= 0)
            {
                Theme.FillRounded(g, r, radius, Theme.AccentTrack);
                int filled = (int)(r.Width * Math.Min(1.0, _progress));
                if (filled > 0)
                {
                    g.SetClip(new Rectangle(r.X, r.Y, filled, r.Height));
                    Theme.FillRounded(g, r, radius, Theme.AccentFill);
                    g.ResetClip();
                }
                text = Theme.Text;
            }
            else if (_look == ButtonLook.Primary)
            {
                Theme.FillRounded(g, r, radius, !Enabled ? Theme.Hover
                    : _down ? Theme.AccentPressed : _hot ? Theme.AccentHover : Theme.Accent);
                text = Enabled ? Color.White : Theme.Muted;
            }
            else
            {
                if (Enabled && (_hot || _down) && _look != ButtonLook.Link)
                    Theme.FillRounded(g, r, radius, _down ? Theme.Pressed : Theme.Hover);
                if (_look == ButtonLook.Outline)
                    Theme.DrawRounded(g, r, radius, Theme.Line, Math.Max(1, Ui.S(1)));
                text = !Enabled ? Theme.Faint
                    : _look != ButtonLook.Outline && !_hot ? Theme.Muted : Theme.Text;
            }

            if (Focused && ShowFocusCues)
            {
                RectangleF ring = r;
                bool onAccent = _look == ButtonLook.Primary && _progress < 0;
                if (onAccent) ring.Inflate(-Ui.S(3), -Ui.S(3));
                Theme.DrawRounded(g, ring, onAccent ? radius - Ui.S(2) : radius,
                    onAccent ? Color.White : Theme.Accent, Math.Max(1, Ui.S(2)));
            }

            Rectangle inner = r;
            if (_look != ButtonLook.Link) inner.Inflate(-Ui.S(8), 0);
            TextRenderer.DrawText(g, Text, Font, inner, text,
                _look == ButtonLook.Link ? Theme.OneLine : Theme.OneLine | TextFormatFlags.HorizontalCenter);
        }
    }

    /// <summary>A check box drawn like the ones in the main list, with an optional hint under it.</summary>
    internal class FlatCheck : CheckBox
    {
        private readonly string _hint;
        private bool _hot;

        public FlatCheck(string text, string hint)
        {
            Text = text;
            _hint = hint;
            AccessibleDescription = hint;
            AutoSize = true;
            UseMnemonic = false;
            Margin = Ui.Pad(0, 0, 0, 14);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                     | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        private static int BoxSize { get { return Ui.S(18); } }
        private static int TextLeft { get { return Ui.S(18 + 12); } }

        public override Size GetPreferredSize(Size proposed)
        {
            Size text = Theme.Measure(Text, Ui.BaseFont);
            int width = text.Width, height = text.Height;
            if (_hint != null)
            {
                Size hint = Theme.Measure(_hint, Ui.SmallFont);
                width = Math.Max(width, hint.Width);
                height += hint.Height + Ui.S(1);
            }
            return new Size(TextLeft + width + Ui.S(6), Math.Max(height, BoxSize) + Ui.S(4));
        }

        protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hot = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent == null ? Theme.Back : Parent.BackColor);

            int line = Theme.Measure(Text, Ui.BaseFont).Height;
            int top = Ui.S(2);
            Rectangle box = new Rectangle(0, top + Math.Max(0, (line - BoxSize) / 2), BoxSize, BoxSize);
            Theme.DrawCheck(g, box, CheckState, Enabled, _hot);

            Rectangle text = new Rectangle(TextLeft, top, Width - TextLeft, line);
            TextRenderer.DrawText(g, Text, Ui.BaseFont, text, Enabled ? Theme.Text : Theme.Muted, Theme.OneLine);
            if (_hint != null)
            {
                Rectangle hint = new Rectangle(TextLeft, top + line + Ui.S(1), Width - TextLeft, Height - top - line - Ui.S(1));
                TextRenderer.DrawText(g, _hint, Ui.SmallFont, hint, Theme.Muted,
                    Theme.OneLine & ~TextFormatFlags.VerticalCenter);
            }
            if (Focused && ShowFocusCues)
                Theme.DrawRounded(g, ClientRectangle, Ui.S(4), Theme.Accent, Math.Max(1, Ui.S(1)));
        }
    }

    /// <summary>Language picker: "same as Windows" plus every language by its own name.</summary>
    internal class LanguageBox : ComboBox
    {
        public LanguageBox(string current)
        {
            DropDownStyle = ComboBoxStyle.DropDownList;
            FlatStyle = FlatStyle.System;
            Font = Ui.BaseFont;
            Items.Add(L.T("set.languageAuto"));
            foreach (string name in L.Names) Items.Add(name);
            SelectedIndex = L.IndexOf(current) + 1;

            int widest = 0;
            foreach (object item in Items)
                widest = Math.Max(widest, TextRenderer.MeasureText(item.ToString(), Font).Width);
            Width = widest + Ui.S(34);
        }

        /// <summary>Language code, or null for "same as Windows".</summary>
        public string Code
        {
            get { return SelectedIndex <= 0 ? null : L.Codes[SelectedIndex - 1]; }
        }
    }
}
