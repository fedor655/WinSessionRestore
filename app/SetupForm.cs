using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace SessionRestore
{
    /// <summary>The window of SessionRestoreSetup.exe.</summary>
    internal class SetupForm : Form
    {
        private readonly bool _wasInstalled;
        private string _folder, _language;
        private bool _wantAutostart = true, _wantShutdown = true, _wantShortcut = true, _wantStart = true;

        private Label _folderLabel, _status;
        private FlatButton _browseButton, _installButton, _uninstallButton;
        private FlatCheck _autostart, _saveOnShutdown, _shortcut, _startNow;
        private LanguageBox _languageBox;
        private bool _busy;

        public SetupForm(string language)
        {
            _folder = Paths.DefaultInstallDir;
            _language = language;
            _wasInstalled = Installer.IsInstalled(_folder);
            if (_wasInstalled)
            {
                // Updating must not quietly switch back on what the user switched off.
                _wantAutostart = Autostart.IsEnabled();
                _wantShutdown = Settings.Current.SaveOnShutdown;
                _wantShortcut = File.Exists(Installer.DesktopShortcutPath());
            }
            Ui.StyleForm(this);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Build();
            Shown += delegate { Ui.ForceToFront(this); };
        }

        private void Build()
        {
            SuspendLayout();
            while (Controls.Count > 0) Controls[0].Dispose();
            Font = Ui.BaseFont;
            Text = L.T("setup.title");
            int width = Ui.S(424);

            TableLayoutPanel column = new TableLayoutPanel();
            column.AutoSize = true;
            column.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            column.Padding = Ui.Pad(28, 24, 28, 18);
            column.ColumnCount = 1;
            column.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, width));

            PictureBox icon = new PictureBox();
            icon.Size = Ui.Sz(56, 56);
            icon.Image = Ui.AppImage(icon.Width);
            icon.Margin = Ui.Pad(0, 0, 0, 12);

            _languageBox = new LanguageBox(_language);
            _languageBox.AccessibleName = L.T("set.language");
            _languageBox.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            _languageBox.Margin = new Padding(0);
            _languageBox.SelectionChangeCommitted += OnLanguage;

            TableLayoutPanel top = Pair(width, icon, _languageBox);
            top.Margin = new Padding(0);
            column.Controls.Add(top);

            column.Controls.Add(Ui.Label("SessionRestore", Ui.TitleFont, Theme.Text));
            Label tagline = Ui.Label(L.T("app.tagline"), Ui.BaseFont, Theme.Muted);
            tagline.Margin = Ui.Pad(0, 2, 0, 22);
            column.Controls.Add(tagline);

            _autostart = AddCheck(column, "set.autostart", "set.autostartHint", _wantAutostart);
            _saveOnShutdown = AddCheck(column, "set.shutdown", null, _wantShutdown);
            _shortcut = AddCheck(column, "setup.shortcut", null, _wantShortcut);
            _startNow = AddCheck(column, "setup.startNow", null, _wantStart);

            _folderLabel = Ui.Label(_folder, Ui.SmallFont, Theme.Muted);
            _folderLabel.AutoSize = false;
            _folderLabel.AutoEllipsis = true;
            _folderLabel.AccessibleName = L.T("setup.folder") + ": " + _folder;
            _folderLabel.Dock = DockStyle.Fill;
            _folderLabel.TextAlign = ContentAlignment.MiddleLeft;
            _browseButton = new FlatButton(L.T("setup.browse"), ButtonLook.Quiet);
            _browseButton.Anchor = AnchorStyles.Right;
            _browseButton.Click += OnBrowse;
            TableLayoutPanel folder = Pair(width, _folderLabel, _browseButton);
            folder.Margin = Ui.Pad(0, 4, 0, 14);
            column.Controls.Add(folder);

            _installButton = new FlatButton("", ButtonLook.Primary);
            _installButton.AutoSize = false;
            _installButton.Font = Ui.ButtonFont;
            _installButton.Size = new Size(width, Ui.S(48));
            _installButton.Click += OnInstall;
            column.Controls.Add(_installButton);

            _status = Ui.Label("", Ui.SmallFont, Theme.Muted);
            _status.AutoSize = false;
            _status.AutoEllipsis = true;
            _status.Size = new Size(width, Ui.S(20));
            _status.TextAlign = ContentAlignment.MiddleCenter;
            _status.Margin = Ui.Pad(0, 10, 0, 0);
            column.Controls.Add(_status);

            _uninstallButton = new FlatButton(L.T("setup.uninstall"), ButtonLook.Quiet);
            _uninstallButton.Anchor = AnchorStyles.None;
            _uninstallButton.Margin = Ui.Pad(0, 6, 0, 0);
            _uninstallButton.Click += OnUninstall;
            column.Controls.Add(_uninstallButton);

            Controls.Add(column);
            AcceptButton = _installButton;
            ActiveControl = _installButton;
            RefreshMode();
            ClientSize = column.PreferredSize;
            ResumeLayout(true);
        }

        private static TableLayoutPanel Pair(int width, Control left, Control right)
        {
            TableLayoutPanel row = new TableLayoutPanel();
            row.AutoSize = true;
            row.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            row.MinimumSize = new Size(width, 0);
            row.MaximumSize = new Size(width, 0);
            row.ColumnCount = 2;
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            row.Controls.Add(left, 0, 0);
            row.Controls.Add(right, 1, 0);
            return row;
        }

        private static FlatCheck AddCheck(TableLayoutPanel column, string text, string hint, bool on)
        {
            FlatCheck box = new FlatCheck(L.T(text), hint == null ? null : L.T(hint));
            box.Checked = on;
            column.Controls.Add(box);
            return box;
        }

        private void RefreshMode()
        {
            bool installed = Installer.IsInstalled(_folder);
            _installButton.Text = L.T(installed ? "setup.update" : "setup.install");
            _uninstallButton.Visible = installed;
            _status.Text = L.T(installed ? "setup.already" : "setup.note");
        }

        private void OnLanguage(object sender, EventArgs e)
        {
            _language = _languageBox.Code;
            _wantAutostart = _autostart.Checked;
            _wantShutdown = _saveOnShutdown.Checked;
            _wantShortcut = _shortcut.Checked;
            _wantStart = _startNow.Checked;
            L.Use(_language);
            // Let the drop-down finish closing before its control is replaced.
            BeginInvoke((MethodInvoker)delegate { Build(); });
        }

        private void OnBrowse(object sender, EventArgs e)
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = L.T("setup.browseTitle");
                dialog.SelectedPath = _folder;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                _folder = Path.GetFileName(dialog.SelectedPath.TrimEnd('\\'))
                        .Equals(Paths.AppName, StringComparison.OrdinalIgnoreCase)
                    ? dialog.SelectedPath : Path.Combine(dialog.SelectedPath, Paths.AppName);
                _folderLabel.Text = _folder;
                _folderLabel.AccessibleName = L.T("setup.folder") + ": " + _folder;
                RefreshMode();
            }
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            _installButton.Enabled = !busy;
            _uninstallButton.Enabled = !busy;
            _browseButton.Enabled = !busy;
            _languageBox.Enabled = !busy;
            _autostart.Enabled = _saveOnShutdown.Enabled = _shortcut.Enabled = _startNow.Enabled = !busy;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // Closing halfway would leave a half-copied program behind.
            if (_busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            base.OnFormClosing(e);
        }

        private void Report(string text)
        {
            try { BeginInvoke((MethodInvoker)delegate { _status.Text = text; }); }
            catch { }
        }

        private void Run(Action work, bool removing, string doneText)
        {
            SetBusy(true);
            Thread worker = new Thread(delegate()
            {
                Exception failure = null;
                try { work(); }
                catch (Exception ex) { failure = ex; Log.Error("setup failed", ex); }
                BeginInvoke((MethodInvoker)delegate
                {
                    SetBusy(false);
                    RefreshMode();
                    if (removing && failure == null)
                    {
                        // The folder itself disappears a couple of seconds later.
                        _installButton.Text = L.T("setup.install");
                        _uninstallButton.Visible = false;
                    }
                    _status.Text = failure == null ? doneText : L.T("common.error", failure.Message);
                });
            });
            worker.IsBackground = true;
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
        }

        private void OnInstall(object sender, EventArgs e)
        {
            if (_busy) return;
            InstallOptions options = new InstallOptions();
            options.TargetDir = _folder;
            options.StartWithWindows = _autostart.Checked;
            options.SaveOnShutdown = _saveOnShutdown.Checked;
            options.CreateDesktopShortcut = _shortcut.Checked;
            options.StartNow = _startNow.Checked;
            options.SetLanguage = true;
            options.Language = _language;
            Run(delegate { Installer.Install(options, Report); }, false, L.T("setup.installed"));
        }

        private void OnUninstall(object sender, EventArgs e)
        {
            if (_busy) return;
            int answer = Ui.Ask(this, L.T("setup.askKeep"), L.T("setup.askKeepText"),
                L.T("setup.keepData"), L.T("setup.deleteData"), L.T("common.cancel"));
            if (answer != 0 && answer != 1) return;

            string target = _folder;
            Run(delegate { Installer.Uninstall(target, answer == 0, Report); }, true, L.T("setup.removed"));
        }
    }

    internal static class SetupMain
    {
        [STAThread]
        public static int Main(string[] args)
        {
            Paths.EnsureDataDirs();
            L.Use(Settings.Current.Language);

            bool silent = false, uninstall = false, keepSnapshots = true;
            InstallOptions options = new InstallOptions();
            options.TargetDir = Paths.DefaultInstallDir;
            options.StartWithWindows = true;
            options.SaveOnShutdown = true;
            options.CreateDesktopShortcut = true;
            options.StartNow = true;

            foreach (string arg in args)
            {
                string lower = arg.ToLowerInvariant();
                if (lower == "--silent" || lower == "/s") silent = true;
                else if (lower == "--uninstall") uninstall = true;
                else if (lower == "--purge") keepSnapshots = false;
                else if (lower == "--no-autostart") options.StartWithWindows = false;
                else if (lower == "--no-shutdown-save") options.SaveOnShutdown = false;
                else if (lower == "--no-shortcut") options.CreateDesktopShortcut = false;
                else if (lower == "--no-start") options.StartNow = false;
                else if (lower.StartsWith("--dir=")) options.TargetDir = arg.Substring("--dir=".Length).Trim('"');
                else if (lower.StartsWith("--lang="))
                {
                    options.SetLanguage = true;
                    options.Language = lower.Substring("--lang=".Length);
                    if (L.IndexOf(options.Language) < 0) options.Language = null;
                    L.Use(options.Language);
                }
            }

            if (uninstall)
            {
                Installer.Uninstall(options.TargetDir, keepSnapshots, null);
                return 0;
            }
            if (silent)
            {
                try { Installer.Install(options, null); }
                catch (Exception ex) { Log.Error("silent install failed", ex); return 1; }
                return 0;
            }

            Ui.Init();
            Application.Run(new SetupForm(options.SetLanguage ? options.Language : Settings.Current.Language));
            return 0;
        }
    }
}
