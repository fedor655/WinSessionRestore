using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SessionRestore
{
    /// <summary>
    /// The background half of the program: keeps a tray icon, records snapshots on a
    /// timer, and - the important part - saves one more when Windows is shutting down.
    /// </summary>
    internal class TrayAgent : ApplicationContext
    {
        /// <summary>A second copy of the program signals this to raise the window.</summary>
        public const string ShowWindowEventName = @"Local\SessionRestore.ShowWindow";

        private static TrayAgent _instance;

        private readonly NotifyIcon _icon;
        private readonly Control _marshal;
        private EventWaitHandle _showRequest;
        private RegisteredWaitHandle _showRegistration;
        private System.Threading.Timer _timer;
        private MainForm _window;
        private int _snapshotInFlight;

        public TrayAgent(bool showWindow)
        {
            _instance = this;

            // Anything arriving on a worker thread is bounced through this control
            // onto the UI thread.
            _marshal = new Control();
            IntPtr unused = _marshal.Handle;

            ListenForShowRequests();

            _icon = new NotifyIcon();
            _icon.Icon = Ui.AppIcon(SystemInformation.SmallIconSize);
            _icon.MouseClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) ShowMainWindow();
            };
            BuildMenu(null, null);
            L.Changed += BuildMenu;
            _icon.Visible = true;

            SystemEvents.SessionEnding += OnSessionEnding;

            CaptureLogonSnapshotIfNeeded();
            RestartTimer();

            if (showWindow) ShowMainWindow();
        }

        private void BuildMenu(object sender, EventArgs e)
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.ShowImageMargin = false;
            menu.Font = Ui.SmallFont;
            ToolStripItem open = menu.Items.Add(L.T("tray.open"), null, delegate { ShowMainWindow(); });
            open.Font = new Font(Ui.SmallFont, FontStyle.Bold);
            menu.Items.Add(L.T("main.saveNow"), null, delegate { CaptureAsync("manual", true, false); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(L.T("main.settings"), null, delegate { ShowSettings(); });
            menu.Items.Add(L.T("tray.exit"), null, delegate { Shutdown(); });
            _icon.ContextMenuStrip = menu;
            _icon.Text = L.T("tray.tip");
        }

        private void ListenForShowRequests()
        {
            try
            {
                bool created;
                _showRequest = new EventWaitHandle(false, EventResetMode.AutoReset,
                                                   ShowWindowEventName, out created);
                _showRegistration = ThreadPool.RegisterWaitForSingleObject(_showRequest,
                    delegate(object state, bool timedOut)
                    {
                        if (timedOut) return;
                        try { _marshal.BeginInvoke((MethodInvoker)delegate { ShowMainWindow(); }); }
                        catch { }
                    }, null, Timeout.Infinite, false);
            }
            catch (Exception ex) { Log.Error("could not listen for show requests", ex); }
        }

        /// <summary>Asks a running agent to bring its window up. False when none is listening.</summary>
        public static bool RequestShowWindow()
        {
            try
            {
                EventWaitHandle handle;
                if (!EventWaitHandle.TryOpenExisting(ShowWindowEventName, out handle)) return false;
                using (handle) { handle.Set(); }
                return true;
            }
            catch { return false; }
        }

        // ------------------------------------------------------------------ capture
        /// <summary>
        /// Browser session files are only readable while no browser is running, so the
        /// first run after a boot is the one chance to read the pre-reboot tabs.
        /// </summary>
        private void CaptureLogonSnapshotIfNeeded()
        {
            try
            {
                DateTime booted = SystemInfo.BootTime();
                foreach (SnapshotSummary summary in SnapshotStore.List())
                {
                    if (summary.Reason == "logon" && summary.CreatedLocal >= booted)
                    {
                        Log.Write("logon snapshot already exists for this boot");
                        return;
                    }
                }
                CaptureAsync("logon", true, true);
            }
            catch (Exception ex) { Log.Error("logon snapshot check failed", ex); }
        }

        private void CaptureAsync(string reason, bool includeBrowsers, bool inheritWindows)
        {
            if (Interlocked.CompareExchange(ref _snapshotInFlight, 1, 0) != 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { SnapshotStore.Capture(reason, includeBrowsers, inheritWindows, true); }
                catch (Exception ex) { Log.Error("snapshot failed", ex); }
                finally { Interlocked.Exchange(ref _snapshotInFlight, 0); }
            });
        }

        private void RestartTimer()
        {
            if (_timer != null) { _timer.Dispose(); _timer = null; }
            int minutes = Settings.Current.SnapshotIntervalMinutes;
            if (minutes < 1) minutes = 5;
            TimeSpan period = TimeSpan.FromMinutes(minutes);
            _timer = new System.Threading.Timer(delegate
            {
                CaptureAsync("periodic", true, false);
            }, null, period, period);
        }

        public static void NotifySettingsChanged()
        {
            if (_instance != null) _instance.RestartTimer();
        }

        /// <summary>
        /// Windows gives a shutting-down app only a few seconds, so this writes the
        /// window layout synchronously and skips the slower browser scan.
        /// </summary>
        private void OnSessionEnding(object sender, SessionEndingEventArgs e)
        {
            if (!Settings.Current.SaveOnShutdown) return;
            try
            {
                Log.Write("session ending (" + e.Reason + ") - saving snapshot");
                SnapshotStore.Capture("shutdown", false, false, true);
            }
            catch (Exception ex) { Log.Error("shutdown snapshot failed", ex); }
        }

        // --------------------------------------------------------------------- ui
        public void ShowMainWindow()
        {
            if (_window == null || _window.IsDisposed)
            {
                _window = new MainForm();
                _window.FormClosed += delegate { _window = null; };
                _window.Show();
            }
            else
            {
                _window.Show();
            }
            Ui.ForceToFront(_window);
        }

        private void ShowSettings()
        {
            using (SettingsForm dialog = new SettingsForm())
            {
                dialog.StartPosition = FormStartPosition.CenterScreen;
                dialog.ShowDialog();
            }
        }

        private void Shutdown()
        {
            try
            {
                SystemEvents.SessionEnding -= OnSessionEnding;
                L.Changed -= BuildMenu;
                if (_timer != null) _timer.Dispose();
                if (_showRegistration != null) _showRegistration.Unregister(null);
                if (_showRequest != null) _showRequest.Close();
                _icon.Visible = false;
                _icon.Dispose();
                if (_window != null && !_window.IsDisposed) _window.Close();
                _marshal.Dispose();
            }
            catch { }
            ExitThread();
        }
    }
}
