using System;
using System.Drawing;
using System.Windows.Forms;

namespace SessionRestore
{
    internal class SettingsForm : Form
    {
        private CheckBox _startWithWindows, _saveOnShutdown, _restorePositions, _nativeRestore;
        private NumericUpDown _interval, _keep;
        private readonly AppConfig _config;

        public SettingsForm()
        {
            _config = Settings.Load();
            Build();
        }

        private void Build()
        {
            Text = "Настройки";
            Icon = Ui.AppIcon();
            Font = Ui.BaseFont;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = Ui.Sz(520, 330);

            TableLayoutPanel grid = new TableLayoutPanel();
            grid.Dock = DockStyle.Fill;
            grid.Padding = Ui.Pad(18, 16, 18, 8);
            grid.ColumnCount = 2;
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            _startWithWindows = AddCheck(grid, "Запускать вместе с Windows",
                "Программа работает в трее и сама делает снимки.");
            _saveOnShutdown = AddCheck(grid, "Сохранять снимок при выключении",
                "Перед завершением работы запоминает, что было открыто.");
            _restorePositions = AddCheck(grid, "Возвращать окна на прежние места и размеры", null);
            _nativeRestore = AddCheck(grid, "Восстанавливать вкладки средствами браузера",
                "Сохраняет порядок вкладок и историю, грузит вкладки по мере надобности.");

            _interval = AddNumber(grid, "Снимок каждые, минут", 1, 240);
            _keep = AddNumber(grid, "Сколько снимков хранить", 5, 500);

            _startWithWindows.Checked = Autostart.IsEnabled();
            _saveOnShutdown.Checked = _config.SaveOnShutdown;
            _restorePositions.Checked = _config.RestoreWindowPositions;
            _nativeRestore.Checked = _config.PreferNativeBrowserRestore;
            _interval.Value = Math.Max(1, Math.Min(240, _config.SnapshotIntervalMinutes));
            _keep.Value = Math.Max(5, Math.Min(500, _config.KeepSnapshots));

            LinkLabel dataLink = new LinkLabel();
            dataLink.Text = "Открыть папку со снимками и журналами";
            dataLink.AutoSize = true;
            dataLink.Margin = Ui.Pad(0, 12, 0, 0);
            dataLink.LinkClicked += delegate
            {
                try
                {
                    Paths.EnsureDataDirs();
                    System.Diagnostics.Process.Start("explorer.exe", "\"" + Paths.DataDir + "\"");
                }
                catch { }
            };
            grid.Controls.Add(dataLink, 0, grid.RowCount);
            grid.SetColumnSpan(dataLink, 2);
            grid.RowCount++;

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.Dock = DockStyle.Bottom;
            buttons.FlowDirection = FlowDirection.RightToLeft;
            buttons.Height = Ui.S(52);
            buttons.Padding = Ui.Pad(14, 8, 14, 8);

            Button cancel = Ui.Button("Отмена", true);
            cancel.DialogResult = DialogResult.Cancel;
            Button ok = Ui.Button("Сохранить", true);
            ok.Click += OnSave;
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(ok);

            Controls.Add(grid);
            Controls.Add(buttons);
            AcceptButton = ok;
            CancelButton = cancel;
        }

        private CheckBox AddCheck(TableLayoutPanel grid, string text, string hint)
        {
            CheckBox box = new CheckBox();
            box.Text = text;
            box.AutoSize = true;
            box.Margin = Ui.Pad(0, 6, 0, hint == null ? 6 : 0);
            grid.Controls.Add(box, 0, grid.RowCount);
            grid.SetColumnSpan(box, 2);
            grid.RowCount++;

            if (hint != null)
            {
                Label label = new Label();
                label.Text = hint;
                label.AutoSize = true;
                label.ForeColor = Color.Gray;
                label.Margin = Ui.Pad(22, 0, 0, 6);
                grid.Controls.Add(label, 0, grid.RowCount);
                grid.SetColumnSpan(label, 2);
                grid.RowCount++;
            }
            return box;
        }

        private NumericUpDown AddNumber(TableLayoutPanel grid, string text, int min, int max)
        {
            Label label = new Label();
            label.Text = text;
            label.AutoSize = true;
            label.Anchor = AnchorStyles.Left;
            label.Margin = Ui.Pad(0, 10, 0, 6);

            NumericUpDown box = new NumericUpDown();
            box.Minimum = min;
            box.Maximum = max;
            box.Width = Ui.S(80);
            box.Margin = Ui.Pad(0, 6, 0, 6);

            grid.Controls.Add(label, 0, grid.RowCount);
            grid.Controls.Add(box, 1, grid.RowCount);
            grid.RowCount++;
            return box;
        }

        private void OnSave(object sender, EventArgs e)
        {
            _config.SaveOnShutdown = _saveOnShutdown.Checked;
            _config.RestoreWindowPositions = _restorePositions.Checked;
            _config.PreferNativeBrowserRestore = _nativeRestore.Checked;
            _config.SnapshotIntervalMinutes = (int)_interval.Value;
            _config.KeepSnapshots = (int)_keep.Value;
            _config.StartWithWindows = _startWithWindows.Checked;
            Settings.Save(_config);

            if (_startWithWindows.Checked) Autostart.Enable(Application.ExecutablePath);
            else Autostart.Disable();

            TrayAgent.NotifySettingsChanged();
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
