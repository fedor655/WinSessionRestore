using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Windows.Forms;

namespace SessionRestore
{
    /// <summary>The window the user opens to bring a session back.</summary>
    internal class MainForm : Form
    {
        private ComboBox _snapshotBox;
        private Button _snapNowButton, _settingsButton, _restoreButton, _closeButton;
        private Button _allButton, _windowsOnlyButton, _tabsOnlyButton, _noneButton;
        private TreeView _appsTree, _tabsTree;
        private Label _appsLabel, _tabsLabel, _statusLabel;
        private ProgressBar _progress;

        private List<SnapshotSummary> _summaries = new List<SnapshotSummary>();
        private SnapshotData _snapshot;
        private bool _suppressCheck;
        private int _totalWindows, _totalTabs;
        private bool _busy;

        public MainForm()
        {
            BuildLayout();
            LoadSnapshotList(null);
        }

        // ------------------------------------------------------------------ layout
        private void BuildLayout()
        {
            Text = "SessionRestore — восстановление сеанса";
            Icon = Ui.AppIcon();
            Font = Ui.BaseFont;
            ClientSize = Ui.Sz(1000, 660);
            MinimumSize = Ui.Sz(780, 560);
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;

            Panel top = new Panel();
            top.Dock = DockStyle.Top;
            top.Height = Ui.S(88);
            top.Padding = Ui.Pad(14, 10, 14, 6);

            Label header = new Label();
            header.Text = "Что восстановить?";
            header.Font = Ui.TitleFont;
            header.AutoSize = true;
            header.Location = new Point(Ui.S(14), Ui.S(8));
            top.Controls.Add(header);

            _settingsButton = Ui.Button("Настройки", false);
            _settingsButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _settingsButton.Location = new Point(ClientSize.Width - Ui.S(14) - _settingsButton.PreferredSize.Width, Ui.S(8));
            _settingsButton.Click += OnSettings;
            top.Controls.Add(_settingsButton);

            TableLayoutPanel row = new TableLayoutPanel();
            row.Dock = DockStyle.Bottom;
            row.Height = Ui.S(34);
            row.ColumnCount = 3;
            row.RowCount = 1;
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            Label snapLabel = new Label();
            snapLabel.Text = "Снимок:";
            snapLabel.AutoSize = true;
            snapLabel.Anchor = AnchorStyles.Left;
            snapLabel.Margin = Ui.Pad(2, 6, 8, 0);

            _snapshotBox = new ComboBox();
            _snapshotBox.DropDownStyle = ComboBoxStyle.DropDownList;
            _snapshotBox.Dock = DockStyle.Fill;
            _snapshotBox.Margin = Ui.Pad(0, 2, 8, 0);
            _snapshotBox.SelectedIndexChanged += OnSnapshotChanged;

            _snapNowButton = Ui.Button("Снять сейчас", false);
            _snapNowButton.Margin = Ui.Pad(0, 1, 0, 0);
            _snapNowButton.Click += OnSnapshotNow;

            row.Controls.Add(snapLabel, 0, 0);
            row.Controls.Add(_snapshotBox, 1, 0);
            row.Controls.Add(_snapNowButton, 2, 0);
            top.Controls.Add(row);

            SplitContainer split = new SplitContainer();
            split.Dock = DockStyle.Fill;
            split.BorderStyle = BorderStyle.FixedSingle;

            _appsLabel = new Label();
            _appsLabel.Text = "Окна программ";
            _appsLabel.Dock = DockStyle.Top;
            _appsLabel.Height = Ui.S(24);
            _appsLabel.Font = Ui.BoldFont;

            _appsTree = new TreeView();
            _appsTree.CheckBoxes = true;
            _appsTree.Dock = DockStyle.Fill;
            _appsTree.HideSelection = false;
            _appsTree.AfterCheck += OnAfterCheck;
            split.Panel1.Controls.Add(_appsTree);
            split.Panel1.Controls.Add(_appsLabel);

            _tabsLabel = new Label();
            _tabsLabel.Text = "Вкладки браузера";
            _tabsLabel.Dock = DockStyle.Top;
            _tabsLabel.Height = Ui.S(24);
            _tabsLabel.Font = Ui.BoldFont;

            _tabsTree = new TreeView();
            _tabsTree.CheckBoxes = true;
            _tabsTree.Dock = DockStyle.Fill;
            _tabsTree.HideSelection = false;
            _tabsTree.ShowNodeToolTips = true;
            _tabsTree.AfterCheck += OnAfterCheck;
            split.Panel2.Controls.Add(_tabsTree);
            split.Panel2.Controls.Add(_tabsLabel);

            // The bottom strip sizes itself to its contents, so nothing can be clipped
            // at any display scale.
            TableLayoutPanel bottom = new TableLayoutPanel();
            bottom.Dock = DockStyle.Bottom;
            bottom.AutoSize = true;
            bottom.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            bottom.Padding = Ui.Pad(14, 8, 14, 10);
            bottom.ColumnCount = 2;
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            FlowLayoutPanel quick = new FlowLayoutPanel();
            quick.AutoSize = true;
            quick.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            quick.WrapContents = false;
            quick.Margin = Ui.Pad(0, 0, 0, 6);

            _allButton = Ui.Button("Выбрать всё", false);
            _windowsOnlyButton = Ui.Button("Только окна", false);
            _tabsOnlyButton = Ui.Button("Только вкладки", false);
            _noneButton = Ui.Button("Снять всё", false);
            _allButton.Click += delegate { SetAll(true, true); };
            _windowsOnlyButton.Click += delegate { SetAll(true, false); };
            _tabsOnlyButton.Click += delegate { SetAll(false, true); };
            _noneButton.Click += delegate { SetAll(false, false); };
            quick.Controls.Add(_allButton);
            quick.Controls.Add(_windowsOnlyButton);
            quick.Controls.Add(_tabsOnlyButton);
            quick.Controls.Add(_noneButton);

            _progress = new ProgressBar();
            _progress.Height = Ui.S(12);
            _progress.Dock = DockStyle.Fill;
            _progress.Margin = Ui.Pad(2, 0, 2, 6);
            _progress.Visible = false;

            _statusLabel = new Label();
            _statusLabel.AutoSize = false;
            _statusLabel.Dock = DockStyle.Fill;
            _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
            _statusLabel.Margin = Ui.Pad(2, 0, 8, 0);

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.FlowDirection = FlowDirection.RightToLeft;
            buttons.WrapContents = false;
            buttons.AutoSize = true;
            buttons.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            buttons.Margin = new Padding(0);

            _closeButton = Ui.Button("Закрыть", true);
            _closeButton.Margin = Ui.Pad(8, 0, 0, 0);
            _closeButton.Click += delegate { Close(); };

            _restoreButton = Ui.Button("Восстановить", true);
            _restoreButton.Margin = Ui.Pad(8, 0, 0, 0);
            _restoreButton.Font = Ui.BoldFont;
            _restoreButton.Click += OnRestore;

            buttons.Controls.Add(_closeButton);
            buttons.Controls.Add(_restoreButton);

            bottom.Controls.Add(quick, 0, 0);
            bottom.SetColumnSpan(quick, 2);
            bottom.Controls.Add(_progress, 0, 1);
            bottom.SetColumnSpan(_progress, 2);
            bottom.Controls.Add(_statusLabel, 0, 2);
            bottom.Controls.Add(buttons, 1, 2);
            bottom.RowCount = 3;

            // Docking applies in reverse order of the collection, so fill goes first.
            Controls.Add(split);
            Controls.Add(bottom);
            Controls.Add(top);

            AcceptButton = _restoreButton;
            Shown += delegate
            {
                try { split.SplitterDistance = (int)(split.Width * 0.42); }
                catch { }
                Ui.ForceToFront(this);
            };
        }

        // ------------------------------------------------------------- snapshot list
        private void LoadSnapshotList(string selectPath)
        {
            _summaries = SnapshotStore.List();
            _snapshotBox.Items.Clear();
            foreach (SnapshotSummary summary in _summaries) _snapshotBox.Items.Add(summary);

            if (_summaries.Count == 0)
            {
                _appsLabel.Text = "Окна программ";
                _tabsLabel.Text = "Вкладки браузера";
                _statusLabel.Text = "Снимков пока нет. Нажмите «Снять сейчас».";
                _restoreButton.Enabled = false;
                return;
            }

            int index = 0;
            if (selectPath != null)
            {
                for (int i = 0; i < _summaries.Count; i++)
                    if (string.Equals(_summaries[i].Path, selectPath, StringComparison.OrdinalIgnoreCase))
                    { index = i; break; }
            }
            else
            {
                SnapshotSummary preferred = SnapshotStore.Preferred();
                if (preferred != null)
                    for (int i = 0; i < _summaries.Count; i++)
                        if (string.Equals(_summaries[i].Path, preferred.Path, StringComparison.OrdinalIgnoreCase))
                        { index = i; break; }
            }
            _snapshotBox.SelectedIndex = index;
        }

        private void OnSnapshotChanged(object sender, EventArgs e)
        {
            if (_snapshotBox.SelectedIndex < 0) return;
            LoadIntoTrees(_summaries[_snapshotBox.SelectedIndex].Path);
        }

        private void OnSnapshotNow(object sender, EventArgs e)
        {
            Cursor = Cursors.WaitCursor;
            _snapNowButton.Enabled = false;
            try
            {
                string path = SnapshotStore.Save(SnapshotStore.Create("manual", true, false));
                LoadSnapshotList(path);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Не удалось сделать снимок:" + Environment.NewLine + ex.Message,
                    Paths.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                _snapNowButton.Enabled = true;
                Cursor = Cursors.Default;
            }
        }

        private void OnSettings(object sender, EventArgs e)
        {
            using (SettingsForm dialog = new SettingsForm())
            {
                dialog.ShowDialog(this);
            }
        }

        // -------------------------------------------------------------------- trees
        private void LoadIntoTrees(string path)
        {
            _snapshot = SnapshotStore.Load(path);
            if (_snapshot == null) return;

            _suppressCheck = true;
            _appsTree.BeginUpdate();
            _tabsTree.BeginUpdate();
            _appsTree.Nodes.Clear();
            _tabsTree.Nodes.Clear();

            _totalWindows = 0;
            List<WindowEntry> apps = new List<WindowEntry>();
            foreach (WindowEntry entry in _snapshot.Windows)
                if (!entry.IsBrowser) apps.Add(entry);
            apps.Sort(delegate(WindowEntry a, WindowEntry b)
            {
                int byProcess = string.Compare(a.ProcessName, b.ProcessName, StringComparison.CurrentCultureIgnoreCase);
                return byProcess != 0 ? byProcess
                    : string.Compare(a.Title, b.Title, StringComparison.CurrentCultureIgnoreCase);
            });

            foreach (WindowEntry entry in apps)
            {
                string suffix;
                if (!string.IsNullOrEmpty(entry.Folder)) suffix = "  ·  папка";
                else if (entry.IsUwp) suffix = "  ·  приложение Microsoft Store";
                else suffix = "  ·  " + entry.ProcessName;
                if (entry.Minimized) suffix += "  (свёрнуто)";

                TreeNode node = new TreeNode(entry.Title + suffix);
                node.Tag = entry;
                if (entry.Restorable)
                {
                    node.Checked = true;
                    _totalWindows++;
                }
                else
                {
                    node.ForeColor = Color.Gray;
                    node.Text += "  (запустить не получится)";
                }
                _appsTree.Nodes.Add(node);
            }
            _appsLabel.Text = "Окна программ (" + _totalWindows + ")";

            _totalTabs = 0;
            foreach (BrowserEntry browser in _snapshot.Browsers)
            {
                TreeNode browserNode = new TreeNode(browser.Name);
                browserNode.Checked = true;

                foreach (BrowserProfileEntry profile in browser.Profiles)
                {
                    string age = "";
                    DateTime stamp;
                    if (!string.IsNullOrEmpty(profile.SessionFileUtc) &&
                        DateTime.TryParse(profile.SessionFileUtc, null, DateTimeStyles.RoundtripKind, out stamp))
                        age = "  ·  данные " + Ui.Age(stamp.ToLocalTime());

                    TreeNode profileNode = new TreeNode(string.Format(
                        "Профиль «{0}» — {1} {2}, {3} {4}{5}",
                        profile.Name,
                        profile.WindowCount, Ui.Plural(profile.WindowCount, "окно", "окна", "окон"),
                        profile.TabCount, Ui.Plural(profile.TabCount, "вкладка", "вкладки", "вкладок"),
                        age));
                    profileNode.Checked = true;

                    int number = 0;
                    foreach (BrowserWindowEntry window in profile.Windows)
                    {
                        number++;
                        TreeNode windowNode = new TreeNode(string.Format("Окно {0} — {1} {2}",
                            number, window.TabCount,
                            Ui.Plural(window.TabCount, "вкладка", "вкладки", "вкладок")));
                        windowNode.Checked = true;

                        foreach (TabEntry tab in window.Tabs)
                        {
                            string caption = string.IsNullOrEmpty(tab.Title) ? tab.Url : tab.Title;
                            if (caption.Length > 110) caption = caption.Substring(0, 110) + "…";
                            if (tab.Pinned) caption = "[закр.] " + caption;

                            TreeNode tabNode = new TreeNode(caption);
                            tabNode.ToolTipText = tab.Url;
                            tabNode.Tag = Restorer.TabKey(browser, profile, window, tab);
                            tabNode.Checked = true;
                            if (!tab.IsRestorable)
                            {
                                tabNode.Checked = false;
                                tabNode.ForeColor = Color.Gray;
                            }
                            else _totalTabs++;
                            windowNode.Nodes.Add(tabNode);
                        }
                        profileNode.Nodes.Add(windowNode);
                    }
                    browserNode.Nodes.Add(profileNode);
                }
                _tabsTree.Nodes.Add(browserNode);
                browserNode.Expand();
                foreach (TreeNode child in browserNode.Nodes) child.Expand();
            }
            _tabsLabel.Text = "Вкладки браузера (" + _totalTabs + ")";

            // Expanding scrolls the view; put both lists back at the top.
            if (_appsTree.Nodes.Count > 0) _appsTree.TopNode = _appsTree.Nodes[0];
            if (_tabsTree.Nodes.Count > 0) _tabsTree.TopNode = _tabsTree.Nodes[0];

            _appsTree.EndUpdate();
            _tabsTree.EndUpdate();
            _suppressCheck = false;
            UpdateStatus();
        }

        private void OnAfterCheck(object sender, TreeViewEventArgs e)
        {
            if (_suppressCheck || e.Action == TreeViewAction.Unknown) return;
            _suppressCheck = true;
            try
            {
                SetSubtree(e.Node, e.Node.Checked);
                TreeNode parent = e.Node.Parent;
                while (parent != null)
                {
                    bool any = false;
                    foreach (TreeNode child in parent.Nodes) if (child.Checked) { any = true; break; }
                    parent.Checked = any;
                    parent = parent.Parent;
                }
            }
            finally { _suppressCheck = false; }
            UpdateStatus();
        }

        private static void SetSubtree(TreeNode node, bool value)
        {
            foreach (TreeNode child in node.Nodes)
            {
                child.Checked = value;
                SetSubtree(child, value);
            }
        }

        private void SetAll(bool apps, bool tabs)
        {
            _suppressCheck = true;
            _appsTree.BeginUpdate();
            _tabsTree.BeginUpdate();
            foreach (TreeNode node in _appsTree.Nodes)
            {
                WindowEntry entry = node.Tag as WindowEntry;
                if (apps && entry != null && !entry.Restorable) continue;
                node.Checked = apps;
            }
            foreach (TreeNode node in _tabsTree.Nodes)
            {
                node.Checked = tabs;
                SetSubtree(node, tabs);
            }
            _appsTree.EndUpdate();
            _tabsTree.EndUpdate();
            _suppressCheck = false;
            UpdateStatus();
        }

        private void CollectSelection(out HashSet<string> windowKeys, out HashSet<string> tabKeys)
        {
            windowKeys = new HashSet<string>();
            tabKeys = new HashSet<string>();
            foreach (TreeNode node in _appsTree.Nodes)
            {
                WindowEntry entry = node.Tag as WindowEntry;
                if (node.Checked && entry != null) windowKeys.Add(entry.RowKey);
            }
            foreach (TreeNode browserNode in _tabsTree.Nodes)
                foreach (TreeNode profileNode in browserNode.Nodes)
                    foreach (TreeNode windowNode in profileNode.Nodes)
                        foreach (TreeNode tabNode in windowNode.Nodes)
                        {
                            string key = tabNode.Tag as string;
                            if (tabNode.Checked && key != null) tabKeys.Add(key);
                        }
        }

        private void UpdateStatus()
        {
            if (_busy) return;
            HashSet<string> windowKeys, tabKeys;
            CollectSelection(out windowKeys, out tabKeys);
            _statusLabel.Text = string.Format(
                "Выбрано: окон программ — {0} из {1}, вкладок — {2} из {3}",
                windowKeys.Count, _totalWindows, tabKeys.Count, _totalTabs);
            _restoreButton.Enabled = windowKeys.Count + tabKeys.Count > 0;
        }

        // ------------------------------------------------------------------ restore
        private void OnRestore(object sender, EventArgs e)
        {
            if (_snapshot == null || _busy) return;

            HashSet<string> windowKeys, tabKeys;
            CollectSelection(out windowKeys, out tabKeys);
            if (windowKeys.Count + tabKeys.Count == 0) return;

            RestoreOptions options = new RestoreOptions();
            options.RestoreWindows = windowKeys.Count > 0;
            options.RestoreTabs = tabKeys.Count > 0;
            options.WindowKeys = windowKeys;
            options.AllTabsChosen = tabKeys.Count == _totalTabs;
            options.TabKeys = options.AllTabsChosen ? null : tabKeys;

            SetBusy(true);
            SnapshotData snapshot = _snapshot;
            Thread worker = new Thread(delegate()
            {
                RestoreResult result = null;
                Exception failure = null;
                try
                {
                    result = Restorer.Run(snapshot, options, delegate(string text, int percent)
                    {
                        ReportProgress(text, percent);
                    });
                }
                catch (Exception ex) { failure = ex; Log.Error("restore failed", ex); }

                RestoreResult finished = result;
                Exception error = failure;
                BeginInvoke((MethodInvoker)delegate { OnRestoreFinished(finished, error); });
            });
            worker.IsBackground = true;
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
        }

        private void ReportProgress(string text, int percent)
        {
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    _statusLabel.Text = text;
                    _progress.Value = Math.Max(0, Math.Min(100, percent));
                });
            }
            catch { }
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            _progress.Visible = busy;
            _progress.Value = 0;
            _restoreButton.Enabled = !busy;
            _snapNowButton.Enabled = !busy;
            _snapshotBox.Enabled = !busy;
            _allButton.Enabled = !busy;
            _windowsOnlyButton.Enabled = !busy;
            _tabsOnlyButton.Enabled = !busy;
            _noneButton.Enabled = !busy;
            _appsTree.Enabled = !busy;
            _tabsTree.Enabled = !busy;
            _settingsButton.Enabled = !busy;
        }

        private void OnRestoreFinished(RestoreResult result, Exception failure)
        {
            SetBusy(false);
            if (failure != null)
            {
                _statusLabel.Text = "Ошибка: " + failure.Message;
                MessageBox.Show(this, failure.Message, Paths.DisplayName,
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            string summary = string.Format(
                "Программы: запущено {0}, уже было открыто {1}{2}.   Браузер: окон {3}, вкладок {4}.",
                result.AppsLaunched, result.AppsAlreadyOpen,
                result.AppsFailed > 0 ? ", не удалось " + result.AppsFailed : "",
                result.BrowserWindows, result.BrowserTabs);
            _statusLabel.Text = summary;
            Log.Write("restore done. " + summary);
            UpdateStatus();
        }
    }
}
