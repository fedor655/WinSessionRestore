using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace SessionRestore
{
    /// <summary>
    /// "today, 01:31 v" - a piece of text that opens the list of saved moments.
    /// </summary>
    internal class TimePicker : Button
    {
        private readonly List<SnapshotSummary> _items = new List<SnapshotSummary>();
        private int _selected = -1;
        private bool _hot;
        private DateTime _closedAt = DateTime.MinValue;

        public event EventHandler SelectionChanged;

        public TimePicker()
        {
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            UseMnemonic = false;
            Margin = new Padding(0);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                     | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        public SnapshotSummary Selected
        {
            get { return _selected >= 0 && _selected < _items.Count ? _items[_selected] : null; }
        }

        public void SetItems(List<SnapshotSummary> items, int selected)
        {
            _items.Clear();
            _items.AddRange(items);
            Select(selected);
        }

        private void Select(int index)
        {
            _selected = index;
            Text = Selected == null ? "" : L.When(Selected.CreatedLocal);
            EventHandler handler = SelectionChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        public override Size GetPreferredSize(Size proposed)
        {
            Size text = Theme.Measure(Text, Ui.BoldFont);
            return new Size(text.Width + Ui.S(8 + 8 + 10 + 10), text.Height + Ui.S(8));
        }

        protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hot = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Back);
            if (_hot && Enabled) Theme.FillRounded(g, ClientRectangle, Ui.S(6), Theme.Hover);
            if (Focused && ShowFocusCues)
                Theme.DrawRounded(g, ClientRectangle, Ui.S(6), Theme.Accent, Math.Max(1, Ui.S(2)));

            Color color = Enabled ? Theme.Accent : Theme.Muted;
            Rectangle text = new Rectangle(Ui.S(8), 0, Width - Ui.S(8 + 8 + 10 + 4), Height);
            TextRenderer.DrawText(g, Text, Ui.BoldFont, text, color, Theme.OneLine);
            Theme.DrawChevron(g, new PointF(Width - Ui.S(13), Height / 2f + 1), Ui.S(8), true, color);
        }

        // ------------------------------------------------------------------- popup
        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            // The click that closes the popup also lands here; do not reopen it.
            if ((DateTime.UtcNow - _closedAt).TotalMilliseconds < 200) return;
            if (_items.Count == 0) return;
            OpenPopup();
        }

        private void OpenPopup()
        {
            ListBox list = new ListBox();
            list.BorderStyle = BorderStyle.None;
            list.DrawMode = DrawMode.OwnerDrawFixed;
            list.ItemHeight = Ui.S(48);
            list.IntegralHeight = false;
            list.BackColor = Theme.Back;
            list.Font = Ui.BaseFont;
            foreach (SnapshotSummary item in _items) list.Items.Add(Describe(item));
            list.Size = new Size(Ui.S(330), list.ItemHeight * Math.Min(7, _items.Count));
            list.DrawItem += DrawItem;
            list.HandleCreated += delegate
            {
                try { Native.SetWindowTheme(list.Handle, "Explorer", null); } catch { }
            };

            ToolStripControlHost host = new ToolStripControlHost(list);
            host.Margin = Padding.Empty;
            host.Padding = Padding.Empty;
            host.AutoSize = false;
            host.Size = list.Size;

            ToolStripDropDown popup = new ToolStripDropDown();
            popup.Padding = Ui.Pad(1, 1, 1, 1);
            popup.BackColor = Theme.Back;
            popup.Items.Add(host);

            // Follow the mouse the way a menu does.
            list.MouseMove += delegate(object s, MouseEventArgs m)
            {
                int index = list.IndexFromPoint(m.Location);
                if (index >= 0 && index != list.SelectedIndex) list.SelectedIndex = index;
            };
            list.MouseClick += delegate(object s, MouseEventArgs m)
            {
                int index = list.IndexFromPoint(m.Location);
                if (index < 0) return;
                popup.Close();
                Select(index);
            };
            list.KeyDown += delegate(object s, KeyEventArgs k)
            {
                if (k.KeyCode != Keys.Enter && k.KeyCode != Keys.Space) return;
                int index = list.SelectedIndex;
                popup.Close();
                if (index >= 0) Select(index);
            };
            popup.Closed += delegate
            {
                _closedAt = DateTime.UtcNow;
                BeginInvoke((MethodInvoker)delegate { popup.Dispose(); });
            };

            list.SelectedIndex = _selected;
            popup.Show(this, new Point(0, Height + Ui.S(4)));
            list.TopIndex = Math.Max(0, _selected - 2);
            list.Focus();
        }

        /// <summary>Plain text, so a screen reader reads the item the way it looks.</summary>
        private static string Describe(SnapshotSummary item)
        {
            string when = L.When(item.CreatedLocal);
            string reason = item.ReasonText;
            return char.ToUpper(when[0], L.Culture) + when.Substring(1) + "\n"
                + item.CountsText
                + (reason.Length == 0 ? "" : "  ·  " + reason);
        }

        private static void DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            ListBox list = (ListBox)sender;
            string[] lines = list.Items[e.Index].ToString().Split('\n');
            bool hot = (e.State & DrawItemState.Selected) != 0;
            using (SolidBrush back = new SolidBrush(hot ? Theme.Hover : Theme.Back))
                e.Graphics.FillRectangle(back, e.Bounds);

            int left = e.Bounds.X + Ui.S(14), width = e.Bounds.Width - Ui.S(28), half = Ui.S(19);
            int top = e.Bounds.Y + (e.Bounds.Height - half * 2) / 2;
            TextRenderer.DrawText(e.Graphics, lines[0], Ui.BaseFont,
                new Rectangle(left, top, width, half), Theme.Text, Theme.OneLine);
            TextRenderer.DrawText(e.Graphics, lines[1], Ui.SmallFont,
                new Rectangle(left, top + half, width, half), Theme.Muted, Theme.OneLine);
        }
    }
}
