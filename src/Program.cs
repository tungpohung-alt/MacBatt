using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Threading;
using Microsoft.Win32;
using Application = System.Windows.Application;

namespace MacBatt
{
    public static class Program
    {
        private static Mutex _mutex;
        private static NotifyIcon _notifyIcon;
        private static MainWindow _window;
        private static BatteryService _battery;
        private static DispatcherTimer _pollTimer;
        private static Icon _currentIcon;
        private static BatterySnapshot _latestSnap;
        private static ToolStripMenuItem _menuOpen;
        private static ToolStripMenuItem _menuCare;
        private static ToolStripMenuItem _menuPause;
        private static ToolStripMenuItem _menuDischarge;
        private static ToolStripMenuItem _menuAutoStart;
        private static ToolStripMenuItem _menuLang;
        private static ToolStripMenuItem _menuExit;
        private static ToolStripMenuItem[] _menuLimits;
        private static readonly object _queueLock = new object();
        private static readonly Queue<Action> _actionQueue = new Queue<Action>();
        private static bool _isWorkerRunning = false;

        [STAThread]
        public static void Main(string[] args)
        {
            L10n.SetLanguage("auto");

            bool showOnStart = false;
            int initialTab = 0;
            string exportScreenshotsDir = null;
            string cliLang = null;

            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = args[i];
                    if (string.Equals(a, "--show", StringComparison.OrdinalIgnoreCase)) showOnStart = true;
                    else if (string.Equals(a, "--tab=care", StringComparison.OrdinalIgnoreCase)) initialTab = 1;
                    else if (a.StartsWith("--lang=", StringComparison.OrdinalIgnoreCase))
                    {
                        cliLang = a.Substring("--lang=".Length).Trim();
                        L10n.SetLanguage(cliLang);
                    }
                    else if (a.StartsWith("--export-screenshots=", StringComparison.OrdinalIgnoreCase))
                    {
                        exportScreenshotsDir = a.Substring("--export-screenshots=".Length).Trim('"');
                    }
                    else if (a.StartsWith("--export-icons=", StringComparison.OrdinalIgnoreCase))
                    {
                        string outPath = a.Substring("--export-icons=".Length).Trim('"');
                        string parent = Path.GetDirectoryName(outPath);
                        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                        TrayIconRenderer.RenderPreviewStrip(outPath);
                        return;
                    }
                }
            }

            bool createdNew;
            _mutex = new Mutex(true, "Local\\MacBatt_SingleInstance_v2", out createdNew);
            if (!createdNew) return;

            if (!SmcClient.DllExists())
            {
                System.Windows.MessageBox.Show(
                    L10n.T(
                        "找不到 inpoutx64.dll，請確認它與 MacBatt.exe 放在同一個資料夾內。",
                        "inpoutx64.dll not found. Please place it in the same folder as MacBatt.exe."),
                    L10n.T("MacBatt 啟動失敗", "MacBatt Error"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                return;
            }

            if (!SmcClient.IsDriverReady())
            {
                if (!IsRunningElevated())
                {
                    DialogResult dr = System.Windows.Forms.MessageBox.Show(
                        L10n.T(
                            "首次執行需要「系統管理員權限」來載入 Apple SMC 通訊驅動 (InpOut)。\n\n按「確定」後於 UAC 視窗選「是」，完成一次後以後即可直接開啟。",
                            "First launch requires Administrator permission once to load the Apple SMC driver (InpOut).\n\nClick OK and select Yes in UAC. Subsequent launches will work normally."),
                        L10n.T("MacBatt — 需要初始化驅動", "MacBatt — Driver Setup"),
                        MessageBoxButtons.OKCancel,
                        MessageBoxIcon.Information);
                    if (dr == DialogResult.OK)
                    {
                        try
                        {
                            ProcessStartInfo psi = new ProcessStartInfo();
                            psi.FileName = Assembly.GetExecutingAssembly().Location;
                            psi.Arguments = "--show";
                            psi.UseShellExecute = true;
                            psi.Verb = "runas";
                            Process.Start(psi);
                        }
                        catch { }
                    }
                    return;
                }
            }

            SmcClient smc;
            try
            {
                smc = SmcClient.Open();
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(
                    L10n.T("無法開啟 Apple SMC 介面：\n", "Failed to open Apple SMC interface:\n") + ex.Message,
                    L10n.T("MacBatt 錯誤", "MacBatt Error"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                return;
            }

            _battery = new BatteryService(smc);
            if (string.IsNullOrEmpty(cliLang))
            {
                L10n.SetLanguage(_battery.Settings.Language);
            }

            // 安全性防呆：進入睡眠或程序結束時，若正在強制放電，無條件恢復 AC 供電
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            AppDomain.CurrentDomain.ProcessExit += delegate { SafeRestoreAc(); };

            System.Windows.Forms.Application.EnableVisualStyles();
            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            _window = new MainWindow();
            _window.SetAutoStartChecked(BatteryService.IsAutoStartEnabled());
            _window.LimitSelected += OnLimitSelected;
            _window.PauseToggleRequested += OnPauseToggle;
            _window.DischargeToggleRequested += OnDischargeToggle;
            _window.MaintenanceToggleRequested += OnMaintenanceToggle;
            _window.RefreshRequested += delegate { RefreshNow(); };
            _window.AutoStartToggled += OnAutoStartToggled;
            _window.SailingChanged += OnSailingChanged;
            _window.HeatProtectionChanged += OnHeatChanged;
            _window.MaintenanceDaysChanged += OnMaintDaysChanged;
            _window.TrayStyleChanged += OnTrayStyleChanged;
            _window.LanguageToggleRequested += OnLanguageToggle;
            _window.ApplyLanguage();

            if (!string.IsNullOrEmpty(exportScreenshotsDir))
            {
                Directory.CreateDirectory(exportScreenshotsDir);
                _window.SuppressAutoHide = true;
                L10n.SetLanguage("zh");
                _window.ApplyLanguage();
                _window.SwitchTab(0);
                RefreshNow();
                _window.PositionBottomRight();
                _window.Show();

                int step = 0;
                DispatcherTimer exportTimer = new DispatcherTimer();
                exportTimer.Interval = TimeSpan.FromMilliseconds(350);
                exportTimer.Tick += delegate
                {
                    exportTimer.Stop();
                    if (step == 0)
                    {
                        RefreshNow();
                        _window.SaveScreenshot(Path.Combine(exportScreenshotsDir, "macbatt-overview-zh.png"));
                        _window.SwitchTab(1);
                        RefreshNow();
                        step = 1;
                        exportTimer.Interval = TimeSpan.FromMilliseconds(220);
                        exportTimer.Start();
                    }
                    else if (step == 1)
                    {
                        RefreshNow();
                        _window.SaveScreenshot(Path.Combine(exportScreenshotsDir, "macbatt-care-zh.png"));
                        L10n.SetLanguage("en");
                        _window.ApplyLanguage();
                        _window.SwitchTab(0);
                        RefreshNow();
                        step = 2;
                        exportTimer.Interval = TimeSpan.FromMilliseconds(250);
                        exportTimer.Start();
                    }
                    else if (step == 2)
                    {
                        RefreshNow();
                        _window.SaveScreenshot(Path.Combine(exportScreenshotsDir, "macbatt-overview-en.png"));
                        _window.SwitchTab(1);
                        RefreshNow();
                        step = 3;
                        exportTimer.Interval = TimeSpan.FromMilliseconds(220);
                        exportTimer.Start();
                    }
                    else
                    {
                        RefreshNow();
                        _window.SaveScreenshot(Path.Combine(exportScreenshotsDir, "macbatt-care-en.png"));
                        Application.Current.Shutdown();
                    }
                };
                exportTimer.Start();
            }
            else
            {
                SetupNotifyIcon();
                RefreshNow();

                _pollTimer = new DispatcherTimer();
                _pollTimer.Interval = TimeSpan.FromSeconds(Theme.PollIntervalSeconds);
                _pollTimer.Tick += delegate { if (!IsBusy()) RefreshNow(); };
                _pollTimer.Start();

                if (showOnStart)
                {
                    _window.SwitchTab(initialTab);
                    ShowPanel();
                }
            }

            app.Exit += delegate { Cleanup(); };
            app.Run();
        }

        private static bool IsRunningElevated()
        {
            try
            {
                System.Security.Principal.WindowsIdentity id = System.Security.Principal.WindowsIdentity.GetCurrent();
                System.Security.Principal.WindowsPrincipal pr = new System.Security.Principal.WindowsPrincipal(id);
                return pr.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }

        private static bool IsBusy()
        {
            lock (_queueLock)
            {
                return _isWorkerRunning || _actionQueue.Count > 0;
            }
        }

        private static void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Suspend)
            {
                SafeRestoreAc();
            }
            else if (e.Mode == PowerModes.Resume && _window != null)
            {
                _window.Dispatcher.BeginInvoke(new Action(delegate
                {
                    DispatcherTimer t = new DispatcherTimer();
                    t.Interval = TimeSpan.FromMilliseconds(1500);
                    t.Tick += delegate { t.Stop(); RefreshNow(); };
                    t.Start();
                }));
            }
        }

        private static void SafeRestoreAc()
        {
            try
            {
                if (_battery != null && _battery.IsForceDischarging)
                {
                    _battery.RestoreAcPower();
                }
            }
            catch { }
        }

        private static void SetupNotifyIcon()
        {
            _notifyIcon = new NotifyIcon();
            _notifyIcon.Visible = true;
            _notifyIcon.Text = "MacBatt...";
            _currentIcon = TrayIconRenderer.CreateIcon(null, (TrayIconStyle)_battery.Settings.TrayStyle);
            _notifyIcon.Icon = _currentIcon;

            _notifyIcon.MouseClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) TogglePanel();
            };

            ContextMenuStrip menu = new ContextMenuStrip();
            _menuOpen = new ToolStripMenuItem("");
            _menuOpen.Font = new Font(_menuOpen.Font, System.Drawing.FontStyle.Bold);
            _menuOpen.Click += delegate { _window.SwitchTab(0); ShowPanel(); };
            menu.Items.Add(_menuOpen);

            _menuCare = new ToolStripMenuItem("");
            _menuCare.Click += delegate { _window.SwitchTab(1); ShowPanel(); };
            menu.Items.Add(_menuCare);

            menu.Items.Add(new ToolStripSeparator());

            _menuLimits = new ToolStripMenuItem[Theme.PresetLimits.Length];
            for (int i = 0; i < Theme.PresetLimits.Length; i++)
            {
                int val = Theme.PresetLimits[i];
                ToolStripMenuItem mi = new ToolStripMenuItem("");
                mi.Click += delegate { OnLimitSelected(val); };
                _menuLimits[i] = mi;
                menu.Items.Add(mi);
            }

            menu.Items.Add(new ToolStripSeparator());

            _menuPause = new ToolStripMenuItem("");
            _menuPause.Click += delegate { OnPauseToggle(); };
            menu.Items.Add(_menuPause);

            _menuDischarge = new ToolStripMenuItem("");
            _menuDischarge.Enabled = _battery.CanForceDischarge;
            _menuDischarge.Click += delegate { OnDischargeToggle(); };
            menu.Items.Add(_menuDischarge);

            _menuAutoStart = new ToolStripMenuItem("");
            _menuAutoStart.CheckOnClick = true;
            _menuAutoStart.Checked = BatteryService.IsAutoStartEnabled();
            _menuAutoStart.Click += delegate { OnAutoStartToggled(_menuAutoStart.Checked); };
            menu.Items.Add(_menuAutoStart);

            _menuLang = new ToolStripMenuItem("");
            _menuLang.Click += delegate { OnLanguageToggle(); };
            menu.Items.Add(_menuLang);

            menu.Items.Add(new ToolStripSeparator());

            _menuExit = new ToolStripMenuItem("");
            _menuExit.Click += delegate { Application.Current.Shutdown(); };
            menu.Items.Add(_menuExit);

            _notifyIcon.ContextMenuStrip = menu;
            UpdateMenuLanguage();
        }

        private static void UpdateMenuLanguage()
        {
            if (_menuOpen != null) _menuOpen.Text = L10n.T("開啟控制面板", "Open Panel");
            if (_menuCare != null) _menuCare.Text = L10n.T("保養與圖示設定", "Care & Icon Settings");
            if (_menuLimits != null)
            {
                for (int i = 0; i < Theme.PresetLimits.Length; i++)
                {
                    int val = Theme.PresetLimits[i];
                    _menuLimits[i].Text = val >= 100
                        ? L10n.T("充滿至 100%（無限制）", "Charge to 100% (No Limit)")
                        : string.Format(L10n.T("充電上限 {0}%", "Charge Limit {0}%"), val);
                }
            }
            if (_menuAutoStart != null) _menuAutoStart.Text = L10n.T("開機自動啟動", "Launch at Startup");
            if (_menuLang != null) _menuLang.Text = L10n.T("Switch to English", "切換為繁體中文");
            if (_menuExit != null) _menuExit.Text = L10n.T("結束 MacBatt", "Quit MacBatt");
        }

        private static void TogglePanel()
        {
            if (_window.IsVisible) { _window.Hide(); return; }
            if ((DateTime.UtcNow - _window.LastDeactivatedUtc).TotalMilliseconds < 220) return;
            ShowPanel();
        }

        private static void ShowPanel()
        {
            RefreshNow();
            _window.PositionBottomRight();
            _window.Show();
            _window.Activate();
        }

        private static void RefreshNow()
        {
            try
            {
                BatterySnapshot snap = _battery.GetSnapshotAndRunAutomation();
                _latestSnap = snap;
                _window.UpdateSnapshot(snap, _battery.Settings, _battery.DaysSinceLastCalibration());
                UpdateTrayVisual(snap);
            }
            catch { }
        }

        private static void UpdateTrayVisual(BatterySnapshot snap)
        {
            if (_notifyIcon == null) return;
            TrayIconStyle style = (TrayIconStyle)_battery.Settings.TrayStyle;
            Icon newIcon = TrayIconRenderer.CreateIcon(snap, style);
            Icon oldIcon = _currentIcon;
            _currentIcon = newIcon;
            _notifyIcon.Icon = newIcon;
            if (oldIcon != null) oldIcon.Dispose();

            string cur = snap.CurrentMa.HasValue ? string.Format("{0:+0.00;-0.00;0.00}A", snap.CurrentMa.Value / 1000.0) : "--A";
            string tip = string.Format("MacBatt {0}% | {1} | {2}", snap.Percent, snap.StateLabel, cur);
            if (tip.Length > 63) tip = tip.Substring(0, 63);
            _notifyIcon.Text = tip;

            if (_menuPause != null) _menuPause.Text = snap.IsPaused ? L10n.T("恢復充電", "Resume Charging") : L10n.T("暫停充電", "Pause Charging");
            if (_menuDischarge != null)
            {
                _menuDischarge.Text = snap.IsForceDischarging ? L10n.T("停止放電（恢復 AC）", "Stop Discharge (AC)") : L10n.T("強制放電至上限", "Discharge to Limit");
                _menuDischarge.Enabled = snap.IsForceDischarging ||
                    (snap.CanForceDischarge && snap.AcConnected && snap.Percent > _battery.Settings.TargetLimit && snap.Percent > 20);
            }
        }

        private static void RunAsyncAction(Action work)
        {
            bool shouldStart = false;
            lock (_queueLock)
            {
                _actionQueue.Enqueue(work);
                if (!_isWorkerRunning)
                {
                    _isWorkerRunning = true;
                    shouldStart = true;
                }
            }
            if (!shouldStart) return;

            ThreadPool.QueueUserWorkItem(delegate
            {
                while (true)
                {
                    Action next;
                    lock (_queueLock)
                    {
                        if (_actionQueue.Count == 0)
                        {
                            _isWorkerRunning = false;
                            break;
                        }
                        next = _actionQueue.Dequeue();
                    }
                    try { next(); } catch { }
                }
                if (_window != null)
                {
                    _window.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        RefreshNow();
                    }));
                }
            });
        }

        private static void OnLimitSelected(int percent)
        {
            RunAsyncAction(delegate { _battery.SetChargeLimit(percent); });
        }

        private static void OnPauseToggle()
        {
            BatterySnapshot s = _latestSnap;
            RunAsyncAction(delegate
            {
                if (s != null && s.IsPaused) _battery.ResumeCharging();
                else _battery.PauseCharging();
            });
        }

        private static void OnDischargeToggle()
        {
            BatterySnapshot s = _latestSnap;
            RunAsyncAction(delegate
            {
                if (s != null && s.IsForceDischarging) _battery.RestoreAcPower();
                else _battery.StartDischargeTo(_battery.Settings.TargetLimit);
            });
        }

        private static void OnMaintenanceToggle()
        {
            BatterySnapshot s = _latestSnap;
            RunAsyncAction(delegate
            {
                if (s != null && s.IsMaintaining) _battery.StopMaintenance();
                else _battery.StartMaintenance();
            });
        }

        private static void OnSailingChanged(bool enabled, int lowLimit)
        {
            RunAsyncAction(delegate { _battery.UpdateSailing(enabled, lowLimit); });
        }

        private static void OnHeatChanged(bool enabled, int tempC)
        {
            RunAsyncAction(delegate { _battery.UpdateHeatProtection(enabled, tempC); });
        }

        private static void OnMaintDaysChanged(int days)
        {
            _battery.UpdateMaintenanceDays(days);
            RefreshNow();
        }

        private static void OnTrayStyleChanged(TrayIconStyle style)
        {
            _battery.UpdateTrayStyle(style);
            RefreshNow();
        }

        private static void OnLanguageToggle()
        {
            string next = L10n.IsEnglish ? "zh" : "en";
            _battery.UpdateLanguage(next);
            if (_window != null) _window.ApplyLanguage();
            UpdateMenuLanguage();
            RefreshNow();
        }

        private static void OnAutoStartToggled(bool enabled)
        {
            try
            {
                BatteryService.SetAutoStart(enabled);
                if (_window != null) _window.SetAutoStartChecked(enabled);
                if (_menuAutoStart != null) _menuAutoStart.Checked = enabled;
            }
            catch { }
        }

        private static void Cleanup()
        {
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            if (_pollTimer != null) { _pollTimer.Stop(); _pollTimer = null; }
            if (_notifyIcon != null) { _notifyIcon.Visible = false; _notifyIcon.Dispose(); _notifyIcon = null; }
            if (_currentIcon != null) { _currentIcon.Dispose(); _currentIcon = null; }
            if (_battery != null) { _battery.Dispose(); _battery = null; }
            if (_mutex != null) { try { _mutex.ReleaseMutex(); } catch { } _mutex.Dispose(); _mutex = null; }
        }
    }
}
