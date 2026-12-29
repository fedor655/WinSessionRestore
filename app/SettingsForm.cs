using System;
using System.Drawing;
using System.Windows.Forms;

namespace SessionRestore
{
    internal class SettingsForm : Form
    {
        private FlatCheck _startWithWindows, _saveOnShutdown, _restorePositions, _nativeRestore;
        private NumericUpDown _interval, _keep;
        private LanguageBox _language;
        private readonly AppConfig _config;

        public SettingsForm()
        {
            _config = Settings.Load();
            Build();
        }

        private void Build()
        {
            Ui.StyleForm(this);
            Text = L.T("main.settings");
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;

            TableLayoutPanel grid = new TableLayoutPanel();
            grid.AutoSize = true;
            grid.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            grid.Padding = Ui.Pad(28, 24, 28, 24);
            grid.MinimumSize = new Size(Ui.S(440), 0);
            grid.ColumnCount = 2;
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            _language = new LanguageBox(_config.Language);
            AddPair(grid, L.T("set.language"), _language, 20);

            _startWithWindows = AddCheck(grid, "set.autostart", "set.autostartHint");
            _saveOnShutdown = AddCheck(grid, "set.shutdown", null);
            _restorePositions = AddCheck(grid, "set.positions", null);
            _nativeRestore = AddCheck(grid, "set.native", "set.nativeHint");
            _nativeRestore.Margin = Ui.Pad(0, 0, 0, 20);

            _interval = Number(1, 240);
            _keep = Number(5, 500);
            AddPair(grid, L.T("set.interval"), _interval, 8);
            AddPair(grid, L.T("set.keep"), _keep, 16);

            _startWithWindows.Checked = Autostart.IsEnabled();
            _saveOnShutdown.Checked = _config.SaveOnShutdown;
            _restorePositions.Checked = _config.RestoreWindowPositions;
            _nativeRestore.Checked = _config.PreferNativeBrowserRestore;
            _interval.Value = Math.Max(1, Math.Min(240, _config.SnapshotIntervalMinutes));
            _keep.Value = Math.Max(5, Math.Min(500, _config.KeepSnapshots));

            FlatButton folder = new FlatButton(L.T("set.openFolder"), ButtonLook.Link);
            folder.Margin = Ui.Pad(0, 0, 0, 24);
            folder.Click += delegate
            {
                try
                {
                    Paths.EnsureDataDirs();
                    System.Diagnostics.Process.Start("explorer.exe", "\"" + Paths.DataDir + "\"");
                }
                catch { }
            };
            AddWide(grid, folder);

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.AutoSize = true;
            buttons.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            buttons.WrapContents = false;
            buttons.Margin = new Padding(0);
            FlatButton ok = new FlatButton(L.T("common.save"), ButtonLook.Primary);
            ok.Margin = Ui.Pad(0, 0, 8, 0);
            ok.Click += OnSave;
            FlatButton cancel = new FlatButton(L.T("common.cancel"), ButtonLook.Outline);
            cancel.DialogResult = DialogResult.Cancel;
            buttons.Controls.Add(ok);
            buttons.Controls.Add(cancel);
            AddWide(grid, buttons);

            Controls.Add(grid);
            ClientSize = grid.PreferredSize;
            AcceptButton = ok;
            CancelButton = cancel;
            ActiveControl = ok;
        }

        private static void AddWide(TableLayoutPanel grid, Control control)
        {
            int row = grid.RowCount++;
            grid.Controls.Add(control, 0, row);
            grid.SetColumnSpan(control, 2);
        }

        private static FlatCheck AddCheck(TableLayoutPanel grid, string text, string hint)
        {
            FlatCheck box = new FlatCheck(L.T(text), hint == null ? null : L.T(hint));
            AddWide(grid, box);
            return box;
        }

        private static void AddPair(TableLayoutPanel grid, string text, Control control, int gapBelow)
        {
            Label label = Ui.Label(text, Ui.BaseFont, Theme.Text);
            label.Anchor = AnchorStyles.Left;
            label.Margin = Ui.Pad(0, 0, 16, gapBelow);
            control.Anchor = AnchorStyles.Right;
            control.Margin = Ui.Pad(0, 0, 0, gapBelow);
            control.AccessibleName = text;
            int row = grid.RowCount++;
            grid.Controls.Add(label, 0, row);
            grid.Controls.Add(control, 1, row);
        }

        private static NumericUpDown Number(int min, int max)
        {
            NumericUpDown box = new NumericUpDown();
            box.Minimum = min;
            box.Maximum = max;
            box.Width = Ui.S(72);
            box.Font = Ui.BaseFont;
            box.TextAlign = HorizontalAlignment.Right;
            return box;
        }

        private void OnSave(object sender, EventArgs e)
        {
            _config.Language = _language.Code;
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
            L.Use(_config.Language);
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
