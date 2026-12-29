using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace SessionRestore
{
    internal enum RowKind
    {
        /// <summary>A heading whose box switches everything under it.</summary>
        Section,
        /// <summary>A program, or one browser window.</summary>
        Item,
        /// <summary>A tab inside a browser window.</summary>
        Tab
    }

    internal class CheckRow
    {
        public RowKind Kind;
        public string Text;
        public string Note;
        public string Tip;
        public Image Icon;
        public bool Enabled = true;
        public bool Expanded;
        public CheckState State = CheckState.Checked;
        public object Tag;
        public CheckRow Parent;
        public readonly List<CheckRow> Children = new List<CheckRow>();

        public CheckRow(RowKind kind, string text, string note)
        {
            Kind = kind;
            Text = text ?? "";
            Note = note ?? "";
            Expanded = kind == RowKind.Section;
        }

        public CheckRow Add(CheckRow child)
        {
            child.Parent = this;
            Children.Add(child);
            return child;
        }

        public bool CanExpand { get { return Kind == RowKind.Item && Children.Count > 0; } }
    }

    /// <summary>
    /// One scrolling list with check boxes, icons and two-line rows. Clicking anywhere
    /// on a row switches it; the arrow at the right edge opens a browser window's tabs.
    /// </summary>
    internal class CheckList : ScrollableControl
    {
        private readonly List<CheckRow> _roots = new List<CheckRow>();
        private readonly List<CheckRow> _visible = new List<CheckRow>();
        private readonly List<int> _tops = new List<int>();
        private readonly ToolTip _tip = new ToolTip();
        private int _hot = -1, _current;
        private bool _hotArrow;
        private string _emptyTitle, _emptyText;

        public event EventHandler SelectionChanged;

        public CheckList()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                     | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw
                     | ControlStyles.Selectable, true);
            BackColor = Theme.Back;
            TabStop = true;
            AutoScroll = true;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // The thin scroll bar Explorer uses instead of the classic one.
            try { Native.SetWindowTheme(Handle, "Explorer", null); } catch { }
        }

        // ----------------------------------------------------------------- content
        public void SetRows(IEnumerable<CheckRow> roots, string emptyTitle, string emptyText)
        {
            _roots.Clear();
            _roots.AddRange(roots);
            _emptyTitle = emptyTitle;
            _emptyText = emptyText;
            foreach (CheckRow root in _roots) Refresh(root);
            _hot = -1;
            _current = 0;
            Reflow();
            AutoScrollPosition = Point.Empty;
            Invalidate();
        }

        /// <summary>Every lowest-level row that is switched on.</summary>
        public IEnumerable<CheckRow> CheckedLeaves()
        {
            foreach (CheckRow root in _roots)
                foreach (CheckRow leaf in Leaves(root))
                    if (leaf.Enabled && leaf.State == CheckState.Checked) yield return leaf;
        }

        private static IEnumerable<CheckRow> Leaves(CheckRow row)
        {
            if (row.Children.Count == 0) { if (row.Kind != RowKind.Section) yield return row; yield break; }
            foreach (CheckRow child in row.Children)
                foreach (CheckRow leaf in Leaves(child)) yield return leaf;
        }

        private static int RowHeight(CheckRow row)
        {
            switch (row.Kind)
            {
                case RowKind.Section: return Ui.S(44);
                case RowKind.Tab: return Ui.S(32);
                default: return Ui.S(50);
            }
        }

        private void Reflow()
        {
            _visible.Clear();
            _tops.Clear();
            int y = 0;
            foreach (CheckRow root in _roots)
            {
                if (_visible.Count > 0) y += Ui.S(12);
                y = Place(root, y);
            }
            AutoScrollMinSize = new Size(0, y == 0 ? 0 : y + Ui.S(8));
            if (_current >= _visible.Count) _current = Math.Max(0, _visible.Count - 1);
        }

        private int Place(CheckRow row, int y)
        {
            _visible.Add(row);
            _tops.Add(y);
            y += RowHeight(row);
            if (row.Expanded)
                foreach (CheckRow child in row.Children) y = Place(child, y);
            return y;
        }

        // --------------------------------------------------------------- switching
        private void Toggle(CheckRow row)
        {
            if (!row.Enabled) return;
            Set(row, row.State == CheckState.Checked ? CheckState.Unchecked : CheckState.Checked);
            for (CheckRow up = row.Parent; up != null; up = up.Parent) up.State = Combined(up);
            Invalidate();
            int index = _visible.IndexOf(row);
            if (index >= 0) AccessibilityNotifyClients(AccessibleEvents.StateChange, index);
            EventHandler handler = SelectionChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private static void Set(CheckRow row, CheckState state)
        {
            if (!row.Enabled) return;
            row.State = state;
            foreach (CheckRow child in row.Children) Set(child, state);
        }

        private static CheckState Combined(CheckRow row)
        {
            bool on = false, off = false;
            foreach (CheckRow child in row.Children)
            {
                if (!child.Enabled) continue;
                if (child.State != CheckState.Unchecked) on = true;
                if (child.State != CheckState.Checked) off = true;
            }
            return on && off ? CheckState.Indeterminate : on ? CheckState.Checked : CheckState.Unchecked;
        }

        /// <summary>Makes headings agree with what is under them.</summary>
        private static void Refresh(CheckRow row)
        {
            if (row.Children.Count == 0) return;
            bool any = false;
            foreach (CheckRow child in row.Children) { Refresh(child); any |= child.Enabled; }
            row.Enabled = any;
            row.State = Combined(row);
        }

        private void Expand(CheckRow row, bool open)
        {
            if (!row.CanExpand || row.Expanded == open) return;
            row.Expanded = open;
            Reflow();
            Invalidate();
        }

        // ------------------------------------------------------------------- mouse
        private int IndexAt(int y)
        {
            y -= AutoScrollPosition.Y;
            for (int i = 0; i < _visible.Count; i++)
                if (y >= _tops[i] && y < _tops[i] + RowHeight(_visible[i])) return i;
            return -1;
        }

        private bool OnArrow(int index, int x)
        {
            return index >= 0 && _visible[index].CanExpand && x >= ClientSize.Width - Ui.S(28 + 36);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int index = IndexAt(e.Y);
            bool arrow = OnArrow(index, e.X);
            if (index == _hot && arrow == _hotArrow) return;
            _hot = index;
            _hotArrow = arrow;
            CheckRow row = index >= 0 ? _visible[index] : null;
            Cursor = row != null && (row.Enabled || arrow) ? Cursors.Hand : Cursors.Default;
            _tip.SetToolTip(this, row == null ? null : arrow ? L.T("row.expand") : row.Tip);
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            _hot = -1;
            _hotArrow = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button != MouseButtons.Left) return;
            int index = IndexAt(e.Y);
            if (index < 0) return;
            _current = index;
            CheckRow row = _visible[index];
            if (OnArrow(index, e.X)) Expand(row, !row.Expanded);
            else Toggle(row);
        }

        protected override void OnScroll(ScrollEventArgs e)
        {
            base.OnScroll(e);
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            _hot = IndexAt(e.Y);
            Invalidate();
        }

        // ---------------------------------------------------------------- keyboard
        protected override bool IsInputKey(Keys key)
        {
            switch (key)
            {
                case Keys.Up:
                case Keys.Down:
                case Keys.Left:
                case Keys.Right:
                    return true;
            }
            return base.IsInputKey(key);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_visible.Count == 0) return;
            CheckRow row = _visible[_current];
            switch (e.KeyCode)
            {
                case Keys.Up: MoveTo(_current - 1); break;
                case Keys.Down: MoveTo(_current + 1); break;
                case Keys.Home: MoveTo(0); break;
                case Keys.End: MoveTo(_visible.Count - 1); break;
                case Keys.PageUp: MoveTo(_current - 8); break;
                case Keys.PageDown: MoveTo(_current + 8); break;
                case Keys.Space: Toggle(row); break;
                case Keys.Right: Expand(row, true); break;
                case Keys.Left:
                    if (row.CanExpand && row.Expanded) Expand(row, false);
                    else if (row.Parent != null) MoveTo(_visible.IndexOf(row.Parent));
                    break;
                default: return;
            }
            e.Handled = true;
        }

        private void MoveTo(int index)
        {
            _current = Math.Max(0, Math.Min(_visible.Count - 1, index));
            int top = _tops[_current], bottom = top + RowHeight(_visible[_current]);
            int offset = -AutoScrollPosition.Y;
            if (top < offset) AutoScrollPosition = new Point(0, top);
            else if (bottom > offset + ClientSize.Height) AutoScrollPosition = new Point(0, bottom - ClientSize.Height);
            AccessibilityNotifyClients(AccessibleEvents.Focus, _current);
            Invalidate();
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        // ---------------------------------------------------------------- painting
        private Rectangle BoundsOf(int index)
        {
            return new Rectangle(0, _tops[index] + AutoScrollPosition.Y, ClientSize.Width, RowHeight(_visible[index]));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            if (_visible.Count == 0) { PaintEmpty(g); return; }

            for (int i = 0; i < _visible.Count; i++)
            {
                Rectangle r = BoundsOf(i);
                if (r.Bottom < 0 || r.Top > ClientSize.Height) continue;
                PaintRow(g, i, r);
            }
        }

        private void PaintEmpty(Graphics g)
        {
            if (_emptyTitle == null) return;
            Rectangle area = ClientRectangle;
            area.Inflate(-Ui.S(28), 0);
            int middle = area.Height / 2;
            TextRenderer.DrawText(g, _emptyTitle, Ui.BoldFont,
                new Rectangle(area.X, middle - Ui.S(34), area.Width, Ui.S(28)), Theme.Text,
                Theme.OneLine | TextFormatFlags.HorizontalCenter);
            if (_emptyText != null)
                TextRenderer.DrawText(g, _emptyText, Ui.SmallFont,
                    new Rectangle(area.X, middle, area.Width, Ui.S(60)), Theme.Muted,
                    TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
        }

        private void PaintRow(Graphics g, int index, Rectangle r)
        {
            CheckRow row = _visible[index];
            bool hot = index == _hot && Enabled;
            Rectangle card = new Rectangle(Ui.S(16), r.Y, r.Width - Ui.S(32), r.Height);

            if (hot && row.Enabled) Theme.FillRounded(g, card, Ui.S(6), Theme.Hover);
            if (index == _current && Focused && ShowFocusCues)
                Theme.DrawRounded(g, card, Ui.S(6), Theme.Accent, Math.Max(1, Ui.S(2)));

            int box = Ui.S(18);
            // Tabs line up with the text of the window they belong to.
            int left = Ui.S(row.Kind == RowKind.Tab ? 28 + 18 + 14 : 28);
            Theme.DrawCheck(g, new Rectangle(left, r.Y + (r.Height - box) / 2, box, box),
                row.State, row.Enabled && Enabled, hot && !_hotArrow);
            left += box + Ui.S(14);

            int right = r.Width - Ui.S(28);
            if (row.CanExpand)
            {
                Theme.DrawChevron(g, new PointF(right - Ui.S(8), r.Y + r.Height / 2f), Ui.S(9), row.Expanded,
                    hot && _hotArrow ? Theme.Text : Theme.Muted);
                right -= Ui.S(36);
            }

            Color text = row.Enabled ? Theme.Text : Theme.Muted;
            switch (row.Kind)
            {
                case RowKind.Section:
                    int width = Theme.Measure(row.Text, Ui.BoldFont).Width;
                    TextRenderer.DrawText(g, row.Text, Ui.BoldFont,
                        new Rectangle(left, r.Y, right - left, r.Height), text, Theme.OneLine);
                    left += width + Ui.S(10);
                    if (left < right)
                        TextRenderer.DrawText(g, row.Note, Ui.BaseFont,
                            new Rectangle(left, r.Y, right - left, r.Height), Theme.Muted, Theme.OneLine);
                    break;

                case RowKind.Tab:
                    if (row.Note.Length > 0)
                    {
                        int note = Theme.Measure(row.Note, Ui.SmallFont).Width;
                        TextRenderer.DrawText(g, row.Note, Ui.SmallFont,
                            new Rectangle(right - note, r.Y, note, r.Height), Theme.Muted, Theme.OneLine);
                        right -= note + Ui.S(12);
                    }
                    TextRenderer.DrawText(g, row.Text, Ui.SmallFont,
                        new Rectangle(left, r.Y, right - left, r.Height), text, Theme.OneLine);
                    break;

                default:
                    int icon = Ui.S(24);
                    if (row.Icon != null)
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(row.Icon, new Rectangle(left, r.Y + (r.Height - icon) / 2, icon, icon));
                    }
                    else
                    {
                        Theme.FillRounded(g, new RectangleF(left, r.Y + (r.Height - icon) / 2, icon, icon),
                            Ui.S(5), Theme.Line);
                    }
                    left += icon + Ui.S(14);

                    if (row.Note.Length == 0)
                    {
                        TextRenderer.DrawText(g, row.Text, Ui.BaseFont,
                            new Rectangle(left, r.Y, right - left, r.Height), text, Theme.OneLine);
                        break;
                    }
                    int half = Ui.S(20);
                    int top = r.Y + (r.Height - half * 2) / 2;
                    TextRenderer.DrawText(g, row.Text, Ui.BaseFont,
                        new Rectangle(left, top, right - left, half), text, Theme.OneLine);
                    TextRenderer.DrawText(g, row.Note, Ui.SmallFont,
                        new Rectangle(left, top + half, right - left, half), Theme.Muted, Theme.OneLine);
                    break;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _tip.Dispose();
            base.Dispose(disposing);
        }

        // ----------------------------------------------------------- accessibility
        // The rows are painted, not separate controls, so a screen reader has to be
        // told about them explicitly.
        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new ListAccessible(this);
        }

        private class ListAccessible : ControlAccessibleObject
        {
            private readonly CheckList _list;
            public ListAccessible(CheckList list) : base(list) { _list = list; }
            public override AccessibleRole Role { get { return AccessibleRole.Outline; } }
            public override int GetChildCount() { return _list._visible.Count; }

            public override AccessibleObject GetChild(int index)
            {
                return index >= 0 && index < _list._visible.Count ? new RowAccessible(_list, index, this) : null;
            }

            public override AccessibleObject GetFocused()
            {
                return _list.Focused ? GetChild(_list._current) : null;
            }

            public override AccessibleObject HitTest(int x, int y)
            {
                Point p = _list.PointToClient(new Point(x, y));
                if (!_list.ClientRectangle.Contains(p)) return null;
                int index = _list.IndexAt(p.Y);
                return index >= 0 ? GetChild(index) : this;
            }
        }

        private class RowAccessible : AccessibleObject
        {
            private readonly CheckList _list;
            private readonly int _index;
            private readonly CheckRow _row;
            private readonly AccessibleObject _parent;

            public RowAccessible(CheckList list, int index, AccessibleObject parent)
            {
                _list = list;
                _index = index;
                _row = list._visible[index];
                _parent = parent;
            }

            public override AccessibleObject Parent { get { return _parent; } }
            public override AccessibleRole Role { get { return AccessibleRole.CheckButton; } }
            public override string Description { get { return _row.Note; } }

            public override string Name
            {
                get { return _row.Note.Length == 0 ? _row.Text : _row.Text + ", " + _row.Note; }
                set { }
            }

            public override Rectangle Bounds
            {
                get
                {
                    return _index < _list._visible.Count
                        ? _list.RectangleToScreen(_list.BoundsOf(_index)) : Rectangle.Empty;
                }
            }

            public override AccessibleStates State
            {
                get
                {
                    AccessibleStates state = AccessibleStates.Focusable;
                    if (_row.State == CheckState.Checked) state |= AccessibleStates.Checked;
                    if (_row.State == CheckState.Indeterminate) state |= AccessibleStates.Mixed;
                    if (!_row.Enabled) state |= AccessibleStates.Unavailable;
                    if (_row.CanExpand) state |= _row.Expanded ? AccessibleStates.Expanded : AccessibleStates.Collapsed;
                    if (_list.Focused && _list._current == _index) state |= AccessibleStates.Focused;
                    return state;
                }
            }

            public override string DefaultAction { get { return _row.Text; } }
            public override void DoDefaultAction() { _list.Toggle(_row); }
        }
    }
}
