using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace SessionRestore
{
    /// <summary>
    /// The window the user opens to bring a session back. It asks one question - what
    /// to open - and has one main button that says exactly what will happen.
    /// </summary>
    internal class MainForm : Form
    {
        private Label _title, _asOf, _status;
        private TimePicker _time;
        private FlatButton _settingsButton, _mainButton, _saveButton;
        private CheckList _list;

        private SnapshotData _snapshot;
        private int _totalTabs;
        private bool _busy;

        public MainForm()
        {
            BuildLayout();
            ApplyLanguage();
            L.Changed += OnLanguageChanged;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) L.Changed -= OnLanguageChanged;
            base.Dispose(disposing);
        }

        // ------------------------------------------------------------------ layout
        private void BuildLayout()
        {
            Ui.StyleForm(this);
            Text = Paths.DisplayName;
            StartPosition = FormStartPosition.CenterScreen;
            int room = Screen.PrimaryScreen.WorkingArea.Height - Ui.S(80);
            ClientSize = new Size(Ui.S(520), Math.Min(Ui.S(700), room));
            MinimumSize = Ui.Sz(430, 420);

            TableLayoutPanel page = new TableLayoutPanel();
            page.Dock = DockStyle.Fill;
            page.ColumnCount = 1;
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            page.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            page.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // Heading: what this is, and which moment is being brought back.
            TableLayoutPanel head = new TableLayoutPanel();
            head.Dock = DockStyle.Fill;
            head.AutoSize = true;
            head.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            head.Margin = Ui.Pad(28, 22, 18, 12);
            head.ColumnCount = 2;
            head.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            head.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            _title = Ui.Label("", Ui.TitleFont, Theme.Text);
            _title.AutoSize = false;
            _title.AutoEllipsis = true;
            _title.Dock = DockStyle.Fill;
            _title.TextAlign = ContentAlignment.MiddleLeft;

            _settingsButton = new FlatButton("", ButtonLook.Quiet);
            _settingsButton.Anchor = AnchorStyles.Right;
            _settingsButton.Click += OnSettings;

            FlowLayoutPanel moment = new FlowLayoutPanel();
            moment.AutoSize = true;
            moment.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            moment.WrapContents = false;
            moment.Margin = Ui.Pad(0, 4, 0, 0);
            _asOf = Ui.Label("", Ui.BaseFont, Theme.Muted);
            _asOf.Anchor = AnchorStyles.Left;
            _time = new TimePicker();
            _time.Anchor = AnchorStyles.Left;
            _time.SelectionChanged += delegate { LoadSelected(); };
            moment.Controls.Add(_asOf);
            moment.Controls.Add(_time);

            head.Controls.Add(_title, 0, 0);
            head.Controls.Add(_settingsButton, 1, 0);
            head.Controls.Add(moment, 0, 1);
            head.SetColumnSpan(moment, 2);

            _list = new CheckList();
            _list.Dock = DockStyle.Fill;
            _list.Margin = new Padding(0);
            _list.SelectionChanged += delegate { SetStatus(null); UpdateButton(); };

            // Footer: the result of the last action, the main button, and the one
            // other thing a person may want here.
            TableLayoutPanel foot = new TableLayoutPanel();
            foot.Dock = DockStyle.Fill;
            foot.AutoSize = true;
            foot.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            foot.Margin = new Padding(0);
            foot.Padding = Ui.Pad(28, 14, 28, 12);
            foot.ColumnCount = 1;
            foot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foot.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen pen = new Pen(Theme.Line, Math.Max(1, Ui.S(1))))
                    e.Graphics.DrawLine(pen, 0, 0, foot.Width, 0);
            };

            _status = Ui.Label("", Ui.BaseFont, Theme.Text);
            _status.Dock = DockStyle.Fill;
            _status.TextAlign = ContentAlignment.MiddleCenter;
            _status.Margin = Ui.Pad(0, 0, 0, 12);
            _status.Visible = false;

            _mainButton = new FlatButton("", ButtonLook.Primary);
            _mainButton.AutoSize = false;
            _mainButton.Dock = DockStyle.Fill;
            _mainButton.Height = Ui.S(48);
            _mainButton.Click += OnMainButton;

            _saveButton = new FlatButton("", ButtonLook.Quiet);
            _saveButton.Anchor = AnchorStyles.None;
            _saveButton.Margin = Ui.Pad(0, 6, 0, 0);
            _saveButton.Click += delegate { SaveNow(); };

            foot.Controls.Add(_status, 0, 0);
            foot.Controls.Add(_mainButton, 0, 1);
            foot.Controls.Add(_saveButton, 0, 2);

            page.Controls.Add(head, 0, 0);
            page.Controls.Add(_list, 0, 1);
            page.Controls.Add(foot, 0, 2);
            Controls.Add(page);

            AcceptButton = _mainButton;
            ActiveControl = _mainButton;
            Shown += delegate { Ui.ForceToFront(this); };
        }

        private void OnLanguageChanged(object sender, EventArgs e)
        {
            ApplyLanguage();
        }

        private void ApplyLanguage()
        {
            Font = Ui.BaseFont;
            _title.Font = Ui.TitleFont;
            _title.Height = Ui.TitleFont.Height;
            _title.Text = L.T("main.title");
            _settingsButton.Text = L.T("main.settings");
            _asOf.Font = Ui.BaseFont;
            _asOf.Text = L.T("main.asOf");
            _time.Font = Ui.BoldFont;
            _time.AccessibleDescription = L.T("main.asOfHint");
            _status.Font = Ui.BaseFont;
            _mainButton.Font = Ui.ButtonFont;
            _saveButton.Text = L.T("main.saveNow");
            SetStatus(null);
            Reload(_time.Selected == null ? null : _time.Selected.Path);
        }

        private void SetStatus(string text)
        {
            _status.Text = text ?? "";
            _status.MaximumSize = new Size(ClientSize.Width - Ui.S(56), 0);
            _status.Visible = !string.IsNullOrEmpty(text);
        }

        // ------------------------------------------------------------------- saves
        private void Reload(string selectPath)
        {
            List<SnapshotSummary> items = SnapshotStore.List();
            if (selectPath == null)
            {
                SnapshotSummary preferred = SnapshotStore.Preferred(items);
                if (preferred != null) selectPath = preferred.Path;
            }

            int index = items.Count > 0 ? 0 : -1;
            for (int i = 0; i < items.Count; i++)
                if (string.Equals(items[i].Path, selectPath, StringComparison.OrdinalIgnoreCase)) { index = i; break; }

            _asOf.Visible = _time.Visible = items.Count > 0;
            _saveButton.Visible = items.Count > 0;
            _time.SetItems(items, index);
        }

        private void LoadSelected()
        {
            SnapshotSummary chosen = _time.Selected;
            _snapshot = chosen == null ? null : SnapshotStore.Load(chosen.Path);
            SetStatus(null);

            List<CheckRow> rows = new List<CheckRow>();
            _totalTabs = 0;
            if (_snapshot != null)
            {
                CheckRow apps = AppRows(_snapshot);
                CheckRow tabs = TabRows(_snapshot);
                if (apps.Children.Count > 0) rows.Add(apps);
                if (tabs.Children.Count > 0) rows.Add(tabs);
            }

            if (chosen == null) _list.SetRows(rows, L.T("main.emptyTitle"), L.T("main.emptyText"));
            else _list.SetRows(rows, L.T("main.emptySnapshot"), null);
            LoadIcons(rows);
            UpdateButton();
        }

        private static CheckRow AppRows(SnapshotData snapshot)
        {
            List<CheckRow> items = new List<CheckRow>();
            int usable = 0;
            foreach (WindowEntry entry in snapshot.Windows)
            {
                if (entry.IsBrowser) continue;
                CheckRow row = AppRow(entry);
                if (row.Enabled) usable++;
                items.Add(row);
            }
            // What cannot be opened goes last, the rest by name.
            items.Sort(delegate(CheckRow a, CheckRow b)
            {
                if (a.Enabled != b.Enabled) return a.Enabled ? -1 : 1;
                int byName = string.Compare(a.Text, b.Text, L.Culture, CompareOptions.IgnoreCase);
                return byName != 0 ? byName : string.Compare(a.Note, b.Note, L.Culture, CompareOptions.IgnoreCase);
            });

            CheckRow section = new CheckRow(RowKind.Section, L.T("main.apps"), usable.ToString(L.Culture));
            foreach (CheckRow item in items) section.Add(item);
            return section;
        }

        private static CheckRow AppRow(WindowEntry entry)
        {
            string name, note;
            if (!string.IsNullOrEmpty(entry.Folder))
            {
                name = Path.GetFileName(entry.Folder.TrimEnd('\\'));
                if (string.IsNullOrEmpty(name)) name = entry.Folder;
                note = L.T("row.folder") + "  ·  " + entry.Folder;
            }
            else if (entry.IsUwp)
            {
                name = entry.Title;
                note = "";
            }
            else
            {
                name = ProgramName(entry);
                note = string.Equals(entry.Title, name, StringComparison.CurrentCultureIgnoreCase) ? "" : entry.Title;
            }

            CheckRow row = new CheckRow(RowKind.Item, name, note);
            row.Tag = entry;
            row.Tip = entry.Title;
            if (!entry.Restorable)
            {
                row.Enabled = false;
                row.State = CheckState.Unchecked;
                row.Note = L.T("row.cannotOpen");
            }
            return row;
        }

        /// <summary>"Telegram Desktop" rather than "Telegram.exe".</summary>
        private static string ProgramName(WindowEntry entry)
        {
            try
            {
                if (!string.IsNullOrEmpty(entry.ExePath) && !entry.ExePath.StartsWith(@"\\")
                    && File.Exists(entry.ExePath))
                {
                    string described = FileVersionInfo.GetVersionInfo(entry.ExePath).FileDescription;
                    if (!string.IsNullOrEmpty(described) && described.Trim().Length > 0) return described.Trim();
                }
            }
            catch { }
            return string.IsNullOrEmpty(entry.ProcessName) ? entry.Title : entry.ProcessName;
        }

        private CheckRow TabRows(SnapshotData snapshot)
        {
            CheckRow section = new CheckRow(RowKind.Section, L.T("main.tabs"), "");
            foreach (BrowserEntry browser in snapshot.Browsers)
            {
                foreach (BrowserProfileEntry profile in browser.Profiles)
                {
                    foreach (BrowserWindowEntry window in profile.Windows)
                    {
                        CheckRow row = new CheckRow(RowKind.Item,
                            browser.Profiles.Count > 1 ? browser.Name + "  ·  " + profile.Name : browser.Name, "");
                        row.Tag = browser;
                        List<string> titles = new List<string>();
                        foreach (TabEntry tab in window.Tabs)
                        {
                            if (!tab.IsRestorable) continue;
                            string title = string.IsNullOrEmpty(tab.Title) ? tab.Url : tab.Title;
                            titles.Add(title);
                            CheckRow child = row.Add(new CheckRow(RowKind.Tab, title,
                                tab.Pinned ? L.T("row.pinned") : ""));
                            child.Tip = tab.Url;
                            child.Tag = Restorer.TabKey(browser, profile, window, tab);
                        }
                        if (row.Children.Count == 0) continue;

                        _totalTabs += row.Children.Count;
                        row.Note = L.N("count.tabs", row.Children.Count) + Staleness(snapshot, profile)
                            + "  ·  " + string.Join(", ", titles.ToArray());
                        section.Add(row);
                    }
                }
            }
            section.Note = _totalTabs.ToString(L.Culture);
            return section;
        }

        /// <summary>
        /// A browser that has not been used for days still has its old tabs on disk.
        /// Say so, or they look like tabs from the chosen moment.
        /// </summary>
        private static string Staleness(SnapshotData snapshot, BrowserProfileEntry profile)
        {
            DateTime stamp;
            if (string.IsNullOrEmpty(profile.SessionFileUtc) ||
                !DateTime.TryParse(profile.SessionFileUtc, null, DateTimeStyles.RoundtripKind, out stamp)) return "";
            if ((snapshot.CreatedLocal - stamp.ToLocalTime()).TotalDays < 1) return "";
            return "  ·  " + L.N("time.daysAgo", (int)(DateTime.Now - stamp.ToLocalTime()).TotalDays);
        }

        /// <summary>Icons come from the shell and may be slow, so the list appears without them first.</summary>
        private void LoadIcons(List<CheckRow> sections)
        {
            List<KeyValuePair<CheckRow, string>> wanted = new List<KeyValuePair<CheckRow, string>>();
            foreach (CheckRow section in sections)
                foreach (CheckRow row in section.Children)
                {
                    WindowEntry entry = row.Tag as WindowEntry;
                    BrowserEntry browser = row.Tag as BrowserEntry;
                    string source = entry != null ? ShellIcons.SourceFor(entry) : browser != null ? browser.ExePath : null;
                    if (source != null) wanted.Add(new KeyValuePair<CheckRow, string>(row, source));
                }
            if (wanted.Count == 0) return;

            int size = Ui.S(24);
            InBackground(delegate
            {
                foreach (KeyValuePair<CheckRow, string> pair in wanted)
                    pair.Key.Icon = ShellIcons.Get(pair.Value, size);
            }, delegate { _list.Invalidate(); });
        }

        // --------------------------------------------------------------- selection
        private void Selection(out HashSet<string> windowKeys, out HashSet<string> tabKeys, out int apps)
        {
            windowKeys = new HashSet<string>();
            tabKeys = new HashSet<string>();
            apps = 0;
            foreach (CheckRow row in _list.CheckedLeaves())
            {
                WindowEntry entry = row.Tag as WindowEntry;
                string tab = row.Tag as string;
                if (entry != null) { windowKeys.Add(entry.RowKey); apps++; }
                else if (tab != null) tabKeys.Add(tab);
            }
        }

        private void UpdateButton()
        {
            if (_busy) return;
            if (_time.Selected == null)
            {
                _mainButton.Text = L.T("main.saveNow");
                _mainButton.Enabled = true;
                return;
            }

            HashSet<string> windowKeys, tabKeys;
            int apps;
            Selection(out windowKeys, out tabKeys, out apps);
            string appsText = L.N("open.apps", apps), tabsText = L.N("open.tabs", tabKeys.Count);
            _mainButton.Enabled = apps + tabKeys.Count > 0;
            _mainButton.Text =
                apps > 0 && tabKeys.Count > 0 ? L.T("main.openBoth", appsText, tabsText)
                : apps > 0 ? L.T("main.openOne", appsText)
                : tabKeys.Count > 0 ? L.T("main.openOne", tabsText)
                : L.T("main.openNothing");
        }

        private void OnMainButton(object sender, EventArgs e)
        {
            if (_busy) return;
            if (_time.Selected == null) SaveNow();
            else Restore();
        }

        private void OnSettings(object sender, EventArgs e)
        {
            using (SettingsForm dialog = new SettingsForm()) dialog.ShowDialog(this);
        }

        // ----------------------------------------------------------------- actions
        private void SaveNow()
        {
            if (_busy) return;
            SetBusy(true, L.T("main.saving"));
            string path = null;
            InBackground(delegate
            {
                path = SnapshotStore.Save(SnapshotStore.Create("manual", true, false));
            },
            delegate(Exception failure)
            {
                SetBusy(false, null);
                if (failure != null)
                {
                    Log.Error("manual snapshot failed", failure);
                    SetStatus(L.T("main.saveFailed", failure.Message));
                    return;
                }
                Reload(path);
                SnapshotSummary saved = _time.Selected;
                if (saved != null) SetStatus(L.T("main.saved", saved.CountsText));
            });
        }

        private void Restore()
        {
            if (_snapshot == null) return;
            HashSet<string> windowKeys, tabKeys;
            int apps;
            Selection(out windowKeys, out tabKeys, out apps);
            if (apps + tabKeys.Count == 0) return;

            RestoreOptions options = new RestoreOptions();
            options.RestoreWindows = windowKeys.Count > 0;
            options.RestoreTabs = tabKeys.Count > 0;
            options.WindowKeys = windowKeys;
            options.AllTabsChosen = tabKeys.Count == _totalTabs;
            options.TabKeys = options.AllTabsChosen ? null : tabKeys;

            SetBusy(true, L.T("run.looking"));
            SnapshotData snapshot = _snapshot;
            RestoreResult result = null;
            InBackground(delegate { result = Restorer.Run(snapshot, options, ReportProgress); },
            delegate(Exception failure)
            {
                SetBusy(false, null);
                if (failure != null)
                {
                    Log.Error("restore failed", failure);
                    SetStatus(L.T("common.error", failure.Message));
                    return;
                }
                string text = L.T("main.done", result.AppsLaunched, result.BrowserTabs);
                if (result.AppsAlreadyOpen > 0) text += L.T("main.doneAlready", result.AppsAlreadyOpen);
                if (result.AppsFailed > 0) text += L.T("main.doneFailed", result.AppsFailed);
                SetStatus(text);
                Log.Write(string.Format("restore done: {0} started, {1} already open, {2} failed, {3} tabs in {4} windows",
                    result.AppsLaunched, result.AppsAlreadyOpen, result.AppsFailed,
                    result.BrowserTabs, result.BrowserWindows));
            });
        }

        private void ReportProgress(string text, int percent)
        {
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    if (!_busy) return;
                    _mainButton.Text = text;
                    _mainButton.Progress = percent / 100.0;
                });
            }
            catch { }
        }

        private void SetBusy(bool busy, string text)
        {
            _busy = busy;
            _mainButton.Progress = busy ? 0 : -1;
            _list.Enabled = _time.Enabled = _settingsButton.Enabled = _saveButton.Enabled = !busy;
            _mainButton.Enabled = true;
            if (busy)
            {
                SetStatus(null);
                _mainButton.Text = text;
            }
            else UpdateButton();
        }

        /// <summary>
        /// Runs work on its own STA thread (the shell needs one), then reports back here.
        /// The window may be closed by then, in which case there is nobody to tell.
        /// </summary>
        private void InBackground(Action work, Action<Exception> done)
        {
            IntPtr unused = Handle;
            Thread worker = new Thread(delegate()
            {
                Exception failure = null;
                try { work(); }
                catch (Exception ex) { failure = ex; }
                try { BeginInvoke((MethodInvoker)delegate { done(failure); }); }
                catch { if (failure != null) Log.Error("background work failed", failure); }
            });
            worker.IsBackground = true;
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
        }
    }
}
