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
        private TextBox _folderBox;
        private Button _browseButton, _installButton, _uninstallButton, _closeButton;
        private CheckBox _autostart, _saveOnShutdown, _desktopShortcut, _startNow;
        private Label _statusLabel, _headline, _subhead;
        private ProgressBar _progress;
        private bool _busy;

        public SetupForm()
        {
            Build();
            RefreshMode();
        }

        private void Build()
        {
            Text = "Установка SessionRestore";
            Icon = Ui.AppIcon();
            Font = Ui.BaseFont;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = Ui.Sz(600, 442);

            Panel banner = new Panel();
            banner.Dock = DockStyle.Top;
            banner.Height = Ui.S(78);
            banner.BackColor = Color.FromArgb(0x1F, 0x4E, 0x79);

            _headline = new Label();
            _headline.Text = "SessionRestore";
            _headline.ForeColor = Color.White;
            _headline.Font = new Font("Segoe UI", 15f, FontStyle.Bold);
            _headline.AutoSize = true;
            _headline.Location = new Point(Ui.S(20), Ui.S(14));
            banner.Controls.Add(_headline);

            _subhead = new Label();
            _subhead.Text = "Возвращает окна и вкладки браузера после перезагрузки";
            _subhead.ForeColor = Color.FromArgb(0xCF, 0xE2, 0xF3);
            _subhead.AutoSize = true;
            _subhead.Location = new Point(Ui.S(22), Ui.S(46));
            banner.Controls.Add(_subhead);

            Panel body = new Panel();
            body.Dock = DockStyle.Fill;
            body.Padding = Ui.Pad(20, 16, 20, 8);

            // Coordinates below are relative to the body panel, which starts under
            // the banner.
            Label folderLabel = new Label();
            folderLabel.Text = "Куда установить";
            folderLabel.AutoSize = true;
            folderLabel.Location = new Point(Ui.S(20), Ui.S(14));

            _folderBox = new TextBox();
            _folderBox.Text = Paths.DefaultInstallDir;
            _folderBox.Location = new Point(Ui.S(20), Ui.S(36));
            _folderBox.Size = Ui.Sz(430, 24);

            _browseButton = Ui.Button("Обзор…", false);
            _browseButton.Location = new Point(Ui.S(458), Ui.S(34));
            _browseButton.Click += OnBrowse;

            _autostart = MakeCheck("Запускать вместе с Windows (нужно для автоматических снимков)", 76);
            _saveOnShutdown = MakeCheck("Сохранять снимок перед выключением компьютера", 104);
            _desktopShortcut = MakeCheck("Создать ярлык на рабочем столе", 132);
            _startNow = MakeCheck("Запустить программу после установки", 160);
            _autostart.Checked = true;
            _saveOnShutdown.Checked = true;
            _desktopShortcut.Checked = true;
            _startNow.Checked = true;

            Label note = new Label();
            note.Text = "Права администратора не нужны: программа ставится только для вас.\r\n"
                      + "Снимки и настройки хранятся в " + Paths.DataDir;
            note.ForeColor = Color.Gray;
            note.AutoSize = false;
            note.Location = new Point(Ui.S(20), Ui.S(198));
            note.Size = Ui.Sz(550, 44);

            _statusLabel = new Label();
            _statusLabel.Location = new Point(Ui.S(20), Ui.S(248));
            _statusLabel.Size = Ui.Sz(550, 20);

            _progress = new ProgressBar();
            _progress.Location = new Point(Ui.S(20), Ui.S(270));
            _progress.Size = Ui.Sz(550, 12);
            _progress.Style = ProgressBarStyle.Marquee;
            _progress.Visible = false;

            body.Controls.Add(folderLabel);
            body.Controls.Add(_folderBox);
            body.Controls.Add(_browseButton);
            body.Controls.Add(_autostart);
            body.Controls.Add(_saveOnShutdown);
            body.Controls.Add(_desktopShortcut);
            body.Controls.Add(_startNow);
            body.Controls.Add(note);
            body.Controls.Add(_statusLabel);
            body.Controls.Add(_progress);

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.Dock = DockStyle.Bottom;
            buttons.FlowDirection = FlowDirection.RightToLeft;
            buttons.Height = Ui.S(56);
            buttons.Padding = Ui.Pad(16, 10, 20, 10);

            _closeButton = Ui.Button("Закрыть", true);
            _closeButton.Click += delegate { Close(); };

            _installButton = Ui.Button("Установить", true);
            _installButton.Font = Ui.BoldFont;
            _installButton.Click += OnInstall;

            _uninstallButton = Ui.Button("Удалить", true);
            _uninstallButton.Click += OnUninstall;

            buttons.Controls.Add(_closeButton);
            buttons.Controls.Add(_installButton);
            buttons.Controls.Add(_uninstallButton);

            Controls.Add(body);
            Controls.Add(buttons);
            Controls.Add(banner);
            AcceptButton = _installButton;
            Shown += delegate { Ui.ForceToFront(this); };
        }

        private CheckBox MakeCheck(string text, int y)
        {
            CheckBox box = new CheckBox();
            box.Text = text;
            box.AutoSize = true;
            box.Location = new Point(Ui.S(20), Ui.S(y));
            return box;
        }

        private void RefreshMode()
        {
            bool installed = Installer.IsInstalled(_folderBox.Text.Trim());
            _installButton.Text = installed ? "Переустановить" : "Установить";
            _uninstallButton.Visible = installed;
            _statusLabel.Text = installed
                ? "Программа уже установлена в этой папке."
                : "";
        }

        private void OnBrowse(object sender, EventArgs e)
        {
            using (FolderBrowserDialog dialog = new FolderBrowserDialog())
            {
                dialog.Description = "Выберите папку для установки";
                dialog.SelectedPath = _folderBox.Text;
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    _folderBox.Text = Path.Combine(dialog.SelectedPath, Paths.AppName);
                    RefreshMode();
                }
            }
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            _progress.Visible = busy;
            _installButton.Enabled = !busy;
            _uninstallButton.Enabled = !busy;
            _closeButton.Enabled = !busy;
            _browseButton.Enabled = !busy;
            _folderBox.Enabled = !busy;
        }

        private void Report(string text)
        {
            try { BeginInvoke((MethodInvoker)delegate { _statusLabel.Text = text; }); }
            catch { }
        }

        private void OnInstall(object sender, EventArgs e)
        {
            if (_busy) return;
            string target = _folderBox.Text.Trim();
            if (target.Length == 0) { _statusLabel.Text = "Укажите папку."; return; }

            InstallOptions options = new InstallOptions();
            options.TargetDir = target;
            options.StartWithWindows = _autostart.Checked;
            options.SaveOnShutdown = _saveOnShutdown.Checked;
            options.CreateDesktopShortcut = _desktopShortcut.Checked;
            options.StartNow = _startNow.Checked;

            SetBusy(true);
            Thread worker = new Thread(delegate()
            {
                Exception failure = null;
                try { Installer.Install(options, Report); }
                catch (Exception ex) { failure = ex; Log.Error("install failed", ex); }
                Exception error = failure;
                BeginInvoke((MethodInvoker)delegate { OnFinished(error, true); });
            });
            worker.IsBackground = true;
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
        }

        private void OnUninstall(object sender, EventArgs e)
        {
            if (_busy) return;
            DialogResult keep = MessageBox.Show(this,
                "Сохранить записанные снимки и журналы?" + Environment.NewLine + Environment.NewLine +
                "Да — оставить их в " + Paths.DataDir + Environment.NewLine +
                "Нет — удалить всё.",
                "Удаление SessionRestore", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (keep == DialogResult.Cancel) return;

            string target = _folderBox.Text.Trim();
            bool keepSnapshots = keep == DialogResult.Yes;

            SetBusy(true);
            Thread worker = new Thread(delegate()
            {
                Exception failure = null;
                try { Installer.Uninstall(target, keepSnapshots, Report); }
                catch (Exception ex) { failure = ex; Log.Error("uninstall failed", ex); }
                Exception error = failure;
                BeginInvoke((MethodInvoker)delegate { OnFinished(error, false); });
            });
            worker.IsBackground = true;
            worker.SetApartmentState(ApartmentState.STA);
            worker.Start();
        }

        private void OnFinished(Exception failure, bool wasInstall)
        {
            SetBusy(false);
            if (failure != null)
            {
                _statusLabel.Text = "Ошибка: " + failure.Message;
                MessageBox.Show(this, failure.Message, "Установка SessionRestore",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            RefreshMode();
            _statusLabel.Text = wasInstall
                ? "Установлено. Программа работает в области уведомлений."
                : "Удалено.";
            if (!wasInstall) _uninstallButton.Visible = false;
        }
    }

    internal static class SetupMain
    {
        [STAThread]
        public static int Main(string[] args)
        {
            Paths.EnsureDataDirs();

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
            Application.Run(new SetupForm());
            return 0;
        }
    }
}
