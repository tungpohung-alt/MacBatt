using System;
using System.IO;
using System.Management;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace MacBatt
{
    public sealed class AppSettings
    {
        public int TargetLimit = 60;
        public bool IsPaused = false;

        // 航行模式（上下限區間）
        public bool SailingEnabled = true;
        public int SailingLowLimit = 50;
        public bool IsSailingCoast = false;

        // 高溫保護
        public bool HeatProtectionEnabled = true;
        public int HeatPauseTempC = 40;

        // 定期保養提醒 / 排程
        public int CalibrationReminderDays = 30;
        public string LastCalibrationDate = "";

        // 系統匣圖示樣式：0=Ring, 1=MinimalBar, 2=Capsule
        public int TrayStyle = 0;

        // 介面語言："auto" | "zh" | "en"
        public string Language = "auto";
    }

    public sealed class BatterySnapshot
    {
        public int Percent;
        public int TargetLimit;
        public int? BclmLimit;
        public int? BfclLimit;
        public int? ChlcLed;
        public int? CurrentMa;
        public int? VoltageMv;
        public int? RemainingMah;
        public int? FullChargeMah;
        public int? CycleCount;
        public int? TimeToFullMin;
        public double? BatteryTempC;
        public double? CpuTempC;
        public bool AcConnected;
        public bool IsCharging;
        public bool IsDischarging;
        public bool IsPaused;
        public bool IsSailingCoast;
        public bool IsHeatPaused;
        public bool IsForceDischarging;
        public bool IsMaintaining;
        public string MaintenanceStage;
        public bool CanForceDischarge;
        public string DischargeKeyName;
        public int DischargeTarget;
        public string MacModel;
        public string TransportName;

        public double PowerWatts
        {
            get
            {
                if (!CurrentMa.HasValue || !VoltageMv.HasValue) return 0.0;
                return (CurrentMa.Value / 1000.0) * (VoltageMv.Value / 1000.0);
            }
        }

        public string StateLabel
        {
            get
            {
                if (IsForceDischarging) return string.Format(L10n.T("放電至 {0}%", "Discharge {0}%"), DischargeTarget);
                if (IsMaintaining)      return string.IsNullOrEmpty(MaintenanceStage) ? L10n.T("保養中", "Calibrating") : MaintenanceStage;
                if (IsHeatPaused)       return L10n.T("高溫暫停", "Heat Guard");
                if (IsPaused && AcConnected) return L10n.T("已暫停充電", "Paused");
                if (IsCharging)         return L10n.T("充電中", "Charging");
                if (AcConnected && !IsDischarging)
                {
                    if (IsSailingCoast) return L10n.T("航行待命", "Sailing");
                    if (BclmLimit.HasValue && Percent >= (BclmLimit.Value - 2)) return L10n.T("已達上限 · 直供", "At Limit · AC");
                    return L10n.T("AC 直供", "AC Direct");
                }
                return L10n.T("電池供電", "On Battery");
            }
        }
    }

    /// <summary>
    /// 整合 Apple SMC、Windows WMI 與自動化保養邏輯：
    /// 上限 (BCLM) / MagSafe 燈號同步 (BFCL) / 航行模式 / 高溫保護 /
    /// 安全強制放電 (CH0I 或 ACEN，防呆自動復原) / 定期保養 / 開機自啟。
    /// </summary>
    public sealed class BatteryService : IDisposable
    {
        private const string RunRegPath = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";
        private const string RunValueName = "MacBatt";

        private readonly object _stateLock = new object();
        private readonly SmcClient _smc;
        private readonly string _settingsPath;
        private readonly string _macModel;
        private readonly string _dischargeKey; // "CH0I" (T2) or "ACEN" (pre-T2) or null
        private AppSettings _settings;

        private bool _isSailingCoast = false;
        private bool _isHeatPaused = false;
        private bool _isForceDischarging = false;
        private int _dischargeTarget = 60;
        private bool _isMaintaining = false;
        private DateTime _soakStartUtc = DateTime.MinValue;
        private string _maintenanceStage = "";
        private bool? _lastAcConnected = null;

        public BatteryService(SmcClient smc)
        {
            _smc = smc;
            string dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MacBatt");
            Directory.CreateDirectory(dataDir);
            _settingsPath = Path.Combine(dataDir, "settings.json");
            _settings = LoadSettings();
            _macModel = QueryMacModel();

            // 偵測強制放電支援鍵：T2/較新機型優先使用 CH0I，2012-2017 使用 ACEN
            if (_smc.KeyExists("CH0I"))      _dischargeKey = "CH0I";
            else if (_smc.KeyExists("ACEN")) _dischargeKey = "ACEN";
            else                             _dischargeKey = null;

            _isSailingCoast = _settings.IsSailingCoast;

            // 若目前硬體有合法 BCLM (20-100) 且未處於暫停狀態，同步 TargetLimit
            // 但若正處於航行待命狀態且硬體 BCLM 等於 SailingLowLimit，絕不覆蓋 TargetLimit
            int? hwBclm = _smc.ReadUInt8("BCLM");
            if (hwBclm.HasValue && hwBclm.Value >= 20 && hwBclm.Value <= 100 && !_settings.IsPaused)
            {
                bool isCoastingAtLow = _settings.SailingEnabled && _settings.IsSailingCoast && hwBclm.Value == _settings.SailingLowLimit;
                if (!isCoastingAtLow && hwBclm.Value != _settings.TargetLimit)
                {
                    _settings.TargetLimit = hwBclm.Value;
                    _isSailingCoast = false;
                    _settings.IsSailingCoast = false;
                    if (_settings.SailingLowLimit >= _settings.TargetLimit)
                    {
                        _settings.SailingLowLimit = Math.Max(20, _settings.TargetLimit - 10);
                    }
                    SaveSettings();
                }
            }
        }

        public string MacModel { get { return _macModel; } }
        public AppSettings Settings { get { return _settings; } }
        public bool CanForceDischarge { get { return _dischargeKey != null; } }
        public string DischargeKeyName { get { return _dischargeKey ?? L10n.T("不支援", "N/A"); } }
        public bool IsForceDischarging { get { return _isForceDischarging; } }
        public bool IsMaintaining { get { return _isMaintaining; } }

        private AppSettings LoadSettings()
        {
            try
            {
                if (File.Exists(_settingsPath))
                {
                    JavaScriptSerializer ser = new JavaScriptSerializer();
                    AppSettings s = ser.Deserialize<AppSettings>(File.ReadAllText(_settingsPath));
                    if (s != null)
                    {
                        if (s.TargetLimit < 20 || s.TargetLimit > 100) s.TargetLimit = 60;
                        if (s.SailingLowLimit < 20) s.SailingLowLimit = 50;
                        if (s.SailingLowLimit >= s.TargetLimit) s.SailingLowLimit = Math.Max(20, s.TargetLimit - 10);
                        if (s.HeatPauseTempC < 35 || s.HeatPauseTempC > 50) s.HeatPauseTempC = 40;
                        if (s.TrayStyle < 0 || s.TrayStyle > 2) s.TrayStyle = 0;
                        if (string.IsNullOrEmpty(s.Language)) s.Language = "auto";
                        return s;
                    }
                }
            }
            catch { }
            return new AppSettings();
        }

        public void SaveSettings()
        {
            try
            {
                JavaScriptSerializer ser = new JavaScriptSerializer();
                File.WriteAllText(_settingsPath, ser.Serialize(_settings));
            }
            catch { }
        }

        private static string QueryMacModel()
        {
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT Model FROM Win32_ComputerSystem"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        if (o["Model"] != null) return o["Model"].ToString().Trim();
                    }
                }
            }
            catch { }
            return "Intel MacBook";
        }

        public static int CalculateBfcl(int limitPercent)
        {
            if (limitPercent >= 100) return 95;
            int v = limitPercent - 2;
            return v < 1 ? 1 : v;
        }

        private void ApplyHardwareLimit(int bclmVal, int bfclVal)
        {
            if (_smc.KeyExists("CH0B")) _smc.WriteUInt8Verified("CH0B", 0);
            if (_smc.KeyExists("CH0C")) _smc.WriteUInt8Verified("CH0C", 0);
            _smc.WriteUInt8Verified("BCLM", (byte)bclmVal);
            if (_smc.KeyExists("BFCL"))
            {
                _smc.WriteUInt8Verified("BFCL", (byte)bfclVal);
            }
        }

        private void EnterSailingCoast()
        {
            _isSailingCoast = true;
            _settings.IsSailingCoast = true;
            SaveSettings();
            ApplyHardwareLimit(_settings.SailingLowLimit, CalculateBfcl(_settings.SailingLowLimit));
        }

        private void ExitSailingCoast()
        {
            _isSailingCoast = false;
            _settings.IsSailingCoast = false;
            SaveSettings();
            ApplyHardwareLimit(_settings.TargetLimit, CalculateBfcl(_settings.TargetLimit));
        }

        public void SetChargeLimit(int percent)
        {
            lock (_stateLock)
            {
                if (percent < 20) percent = 20;
                if (percent > 100) percent = 100;

                if (_isForceDischarging) RestoreAcPowerInternal();
                _isMaintaining = false;
                _soakStartUtc = DateTime.MinValue;
                _maintenanceStage = "";
                _isSailingCoast = false;
                _settings.IsSailingCoast = false;
                _isHeatPaused = false;
                _settings.IsPaused = false;
                _settings.TargetLimit = percent;
                if (_settings.SailingLowLimit >= percent)
                {
                    _settings.SailingLowLimit = Math.Max(20, percent - 10);
                }
                SaveSettings();

                ApplyHardwareLimit(percent, CalculateBfcl(percent));
            }
        }

        public void PauseCharging()
        {
            lock (_stateLock)
            {
                if (_isForceDischarging) RestoreAcPowerInternal();
                _isMaintaining = false;
                _isSailingCoast = false;
                _settings.IsSailingCoast = false;
                _isHeatPaused = false;
                _settings.IsPaused = true;
                SaveSettings();
                ApplyHardwareLimit(10, 8);
            }
        }

        public void ResumeCharging()
        {
            lock (_stateLock)
            {
                if (_isForceDischarging) RestoreAcPowerInternal();
                _isMaintaining = false;
                _soakStartUtc = DateTime.MinValue;
                _maintenanceStage = "";
                _isHeatPaused = false;
                _settings.IsPaused = false;

                BatterySnapshot cur = ReadSnapshotRaw();
                if (_settings.SailingEnabled && _settings.TargetLimit < 100 && cur.Percent > _settings.SailingLowLimit)
                {
                    EnterSailingCoast();
                }
                else
                {
                    ExitSailingCoast();
                }
            }
        }

        // ---- 安全強制放電 (CH0I / ACEN) ----
        public bool StartDischargeTo(int targetPercent)
        {
            lock (_stateLock)
            {
                if (_dischargeKey == null) return false;
                if (targetPercent < 20) targetPercent = 20;
                if (targetPercent > 95) targetPercent = 95;

                BatterySnapshot snap = ReadSnapshotRaw();
                if (!snap.AcConnected || snap.Percent <= targetPercent || snap.Percent <= 20) return false;
                if (snap.BatteryTempC.HasValue && snap.BatteryTempC.Value >= 45.0) return false;

                _isMaintaining = false;
                _soakStartUtc = DateTime.MinValue;
                _maintenanceStage = "";
                _dischargeTarget = targetPercent;

                // CH0I: 1=切斷充電進入放電, 0=正常; ACEN: 0=關閉AC進入放電, 1=開啟AC
                byte inhibitVal = (_dischargeKey == "CH0I") ? (byte)1 : (byte)0;
                bool ok = _smc.WriteUInt8Verified(_dischargeKey, inhibitVal);
                if (ok)
                {
                    _isForceDischarging = true;
                    _settings.IsPaused = false;
                    _isHeatPaused = false;
                    _isSailingCoast = false;
                    _settings.IsSailingCoast = false;
                    SaveSettings();
                }
                return ok;
            }
        }

        private void RestoreAcPowerInternal()
        {
            if (_dischargeKey != null)
            {
                byte normalVal = (_dischargeKey == "CH0I") ? (byte)0 : (byte)1;
                try { _smc.WriteUInt8Verified(_dischargeKey, normalVal); } catch { }
            }
            _isForceDischarging = false;
        }

        public void RestoreAcPower()
        {
            lock (_stateLock)
            {
                RestoreAcPowerInternal();
            }
        }

        // ---- 定期電池保養 / 校正（充至 100% 靜置 60 分鐘後自動恢復目標上限） ----
        public void StartMaintenance()
        {
            lock (_stateLock)
            {
                if (_isForceDischarging) RestoreAcPowerInternal();
                _settings.IsPaused = false;
                _isSailingCoast = false;
                _settings.IsSailingCoast = false;
                _isHeatPaused = false;
                _isMaintaining = true;
                _soakStartUtc = DateTime.MinValue;
                _maintenanceStage = L10n.T("保養充電中", "Calibrating");
                SaveSettings();
                ApplyHardwareLimit(100, 95);
            }
        }

        public void StopMaintenance()
        {
            lock (_stateLock)
            {
                _isMaintaining = false;
                _soakStartUtc = DateTime.MinValue;
                _maintenanceStage = "";
                BatterySnapshot cur = ReadSnapshotRaw();
                if (_settings.SailingEnabled && _settings.TargetLimit < 100 && cur.Percent > _settings.SailingLowLimit)
                {
                    EnterSailingCoast();
                }
                else
                {
                    ExitSailingCoast();
                }
            }
        }

        // ---- 設定更新 ----
        public void UpdateSailing(bool enabled, int lowLimit)
        {
            lock (_stateLock)
            {
                _settings.SailingEnabled = enabled;
                if (lowLimit < 20) lowLimit = 20;
                if (lowLimit >= _settings.TargetLimit) lowLimit = Math.Max(20, _settings.TargetLimit - 5);
                _settings.SailingLowLimit = lowLimit;

                if (!enabled)
                {
                    if (!_settings.IsPaused && !_isMaintaining && !_isForceDischarging && !_isHeatPaused)
                    {
                        ExitSailingCoast();
                    }
                    else
                    {
                        _isSailingCoast = false;
                        _settings.IsSailingCoast = false;
                        SaveSettings();
                    }
                    return;
                }

                if (_settings.TargetLimit < 100 && !_settings.IsPaused && !_isMaintaining && !_isForceDischarging && !_isHeatPaused)
                {
                    BatterySnapshot cur = ReadSnapshotRaw();
                    if (cur.Percent > _settings.SailingLowLimit)
                    {
                        EnterSailingCoast();
                        return;
                    }
                    else if (_isSailingCoast && cur.Percent <= _settings.SailingLowLimit)
                    {
                        ExitSailingCoast();
                        return;
                    }
                }
                SaveSettings();
            }
        }

        public void UpdateHeatProtection(bool enabled, int tempC)
        {
            lock (_stateLock)
            {
                _settings.HeatProtectionEnabled = enabled;
                if (tempC < 35) tempC = 35;
                if (tempC > 50) tempC = 50;
                _settings.HeatPauseTempC = tempC;
                if (!enabled && _isHeatPaused)
                {
                    _isHeatPaused = false;
                    BatterySnapshot cur = ReadSnapshotRaw();
                    if (_settings.SailingEnabled && _settings.TargetLimit < 100 && cur.Percent > _settings.SailingLowLimit)
                    {
                        EnterSailingCoast();
                    }
                    else
                    {
                        ApplyHardwareLimit(_settings.TargetLimit, CalculateBfcl(_settings.TargetLimit));
                    }
                }
                SaveSettings();
            }
        }

        public void UpdateMaintenanceDays(int days)
        {
            lock (_stateLock)
            {
                _settings.CalibrationReminderDays = days;
                SaveSettings();
            }
        }

        public void UpdateTrayStyle(TrayIconStyle style)
        {
            lock (_stateLock)
            {
                _settings.TrayStyle = (int)style;
                SaveSettings();
            }
        }

        public void UpdateLanguage(string lang)
        {
            lock (_stateLock)
            {
                _settings.Language = lang;
                SaveSettings();
                L10n.SetLanguage(lang);
            }
        }

        public int? DaysSinceLastCalibration()
        {
            if (string.IsNullOrEmpty(_settings.LastCalibrationDate)) return null;
            DateTime dt;
            if (DateTime.TryParse(_settings.LastCalibrationDate, out dt))
            {
                return Math.Max(0, (int)(DateTime.Today - dt.Date).TotalDays);
            }
            return null;
        }

        private BatterySnapshot ReadSnapshotRaw()
        {
            BatterySnapshot snap = new BatterySnapshot();
            snap.MacModel = _macModel;
            snap.TransportName = _smc.TransportName;
            snap.TargetLimit = _settings.TargetLimit;
            snap.CanForceDischarge = CanForceDischarge;
            snap.DischargeKeyName = DischargeKeyName;
            snap.DischargeTarget = _dischargeTarget;

            snap.BclmLimit     = _smc.ReadUInt8("BCLM");
            snap.BfclLimit     = _smc.ReadUInt8("BFCL");
            snap.ChlcLed       = _smc.ReadUInt8("CHLC");
            snap.CurrentMa     = _smc.ReadInt16("B0AC");
            snap.VoltageMv     = _smc.ReadUInt16("B0AV");
            snap.RemainingMah  = _smc.ReadUInt16("B0RM");
            snap.FullChargeMah = _smc.ReadUInt16("B0FC");
            snap.CycleCount    = _smc.ReadUInt16("B0CT");
            snap.TimeToFullMin = _smc.ReadUInt16("B0TF");
            snap.BatteryTempC  = _smc.ReadFirstSp78(new string[] { "TB0T", "TB1T", "TB2T" });
            snap.CpuTempC      = _smc.ReadFirstSp78(new string[] { "TC0P", "TC0D", "TC0E", "TC0F" });

            int? brsc = _smc.ReadUInt16("BRSC");
            if (brsc.HasValue && brsc.Value >= 0 && brsc.Value <= 100) snap.Percent = brsc.Value;

            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("SELECT EstimatedChargeRemaining FROM Win32_Battery"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        if (o["EstimatedChargeRemaining"] != null)
                        {
                            snap.Percent = Convert.ToInt32(o["EstimatedChargeRemaining"]);
                            break;
                        }
                    }
                }
            }
            catch { }

            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher("root\\wmi", "SELECT PowerOnline, Charging, Discharging, Voltage FROM BatteryStatus"))
                {
                    foreach (ManagementObject o in s.Get())
                    {
                        snap.AcConnected = o["PowerOnline"] != null && Convert.ToBoolean(o["PowerOnline"]);
                        snap.IsCharging = o["Charging"] != null && Convert.ToBoolean(o["Charging"]);
                        snap.IsDischarging = o["Discharging"] != null && Convert.ToBoolean(o["Discharging"]);
                        if (!snap.VoltageMv.HasValue && o["Voltage"] != null) snap.VoltageMv = Convert.ToInt32(o["Voltage"]);
                        break;
                    }
                }
            }
            catch { }

            // B0AC 即時性高於 WMI（避免 WMI Charging 狀態延遲好幾秒，導致 0.00A 時仍誤顯示「充電中」）
            if (snap.CurrentMa.HasValue)
            {
                if (snap.CurrentMa.Value > 50)
                {
                    snap.IsCharging = true;
                    snap.IsDischarging = false;
                }
                else if (snap.CurrentMa.Value < -50)
                {
                    snap.IsCharging = false;
                    snap.IsDischarging = true;
                }
                else
                {
                    snap.IsCharging = false;
                    snap.IsDischarging = false;
                }
            }

            snap.IsPaused = _settings.IsPaused;
            snap.IsSailingCoast = _isSailingCoast;
            snap.IsHeatPaused = _isHeatPaused;
            snap.IsForceDischarging = _isForceDischarging;
            snap.IsMaintaining = _isMaintaining;
            snap.MaintenanceStage = _maintenanceStage;
            return snap;
        }

        public BatterySnapshot GetSnapshotAndRunAutomation()
        {
            lock (_stateLock)
            {
                BatterySnapshot snap = ReadSnapshotRaw();
                bool isFirstPoll = !_lastAcConnected.HasValue;
                bool justPluggedIn = _lastAcConnected.HasValue && !_lastAcConnected.Value && snap.AcConnected;
                _lastAcConnected = snap.AcConnected;

                // 1. 安全強制放電監控（達目標 / <=20% / 電池過熱 >=45°C / 拔掉電源 -> 立即復原 AC）
                if (_isForceDischarging)
                {
                    bool shouldStop = !snap.AcConnected ||
                                      snap.Percent <= _dischargeTarget ||
                                      snap.Percent <= 20 ||
                                      (snap.BatteryTempC.HasValue && snap.BatteryTempC.Value >= 45.0);
                    if (shouldStop)
                    {
                        RestoreAcPowerInternal();
                        if (_settings.SailingEnabled && _settings.TargetLimit < 100 && snap.Percent > _settings.SailingLowLimit)
                        {
                            EnterSailingCoast();
                            snap.IsSailingCoast = true;
                            snap.BclmLimit = _settings.SailingLowLimit;
                            snap.BfclLimit = CalculateBfcl(_settings.SailingLowLimit);
                        }
                        else
                        {
                            ApplyHardwareLimit(_settings.TargetLimit, CalculateBfcl(_settings.TargetLimit));
                        }
                        snap.IsForceDischarging = false;
                    }
                    return snap;
                }

                // 2. 定期保養模式（充至 100% 靜置 60 分鐘後自動恢復目標上限）
                if (_isMaintaining)
                {
                    if (snap.Percent >= 99)
                    {
                        if (_soakStartUtc == DateTime.MinValue)
                        {
                            _soakStartUtc = DateTime.UtcNow;
                        }
                        double elapsedMin = (DateTime.UtcNow - _soakStartUtc).TotalMinutes;
                        int remainMin = Math.Max(0, 60 - (int)Math.Floor(elapsedMin));
                        _maintenanceStage = string.Format(L10n.T("靜置 {0} 分", "Hold {0}m"), remainMin);
                        snap.MaintenanceStage = _maintenanceStage;
                        if (elapsedMin >= 60.0)
                        {
                            _settings.LastCalibrationDate = DateTime.Today.ToString("yyyy-MM-dd");
                            SaveSettings();
                            _isMaintaining = false;
                            _soakStartUtc = DateTime.MinValue;
                            _maintenanceStage = "";
                            if (_settings.SailingEnabled && _settings.TargetLimit < 100 && snap.Percent > _settings.SailingLowLimit)
                            {
                                EnterSailingCoast();
                                snap.IsSailingCoast = true;
                                snap.BclmLimit = _settings.SailingLowLimit;
                                snap.BfclLimit = CalculateBfcl(_settings.SailingLowLimit);
                            }
                            else
                            {
                                ExitSailingCoast();
                            }
                            snap.IsMaintaining = false;
                        }
                    }
                    else
                    {
                        _maintenanceStage = L10n.T("保養充電中", "Calibrating");
                        snap.MaintenanceStage = _maintenanceStage;
                    }
                    return snap;
                }

                // 若使用者手動暫停，不介入自動調整
                if (_settings.IsPaused) return snap;

                // 3. 高溫保護（達門檻自動暫停充電，降溫 4°C 後自動恢復）
                if (_settings.HeatProtectionEnabled && snap.BatteryTempC.HasValue)
                {
                    double temp = snap.BatteryTempC.Value;
                    if (!_isHeatPaused && snap.IsCharging && temp >= _settings.HeatPauseTempC)
                    {
                        _isHeatPaused = true;
                        ApplyHardwareLimit(10, 8);
                        snap.IsHeatPaused = true;
                        snap.BclmLimit = 10;
                        snap.BfclLimit = 8;
                        return snap;
                    }
                    if (_isHeatPaused && temp <= (_settings.HeatPauseTempC - 4.0))
                    {
                        _isHeatPaused = false;
                        if (_settings.SailingEnabled && _settings.TargetLimit < 100 && snap.Percent > _settings.SailingLowLimit)
                        {
                            EnterSailingCoast();
                            snap.IsSailingCoast = true;
                            snap.BclmLimit = _settings.SailingLowLimit;
                            snap.BfclLimit = CalculateBfcl(_settings.SailingLowLimit);
                        }
                        else
                        {
                            ApplyHardwareLimit(_settings.TargetLimit, CalculateBfcl(_settings.TargetLimit));
                            snap.BclmLimit = _settings.TargetLimit;
                            snap.BfclLimit = CalculateBfcl(_settings.TargetLimit);
                        }
                        snap.IsHeatPaused = false;
                    }
                    if (_isHeatPaused) return snap;
                }

                // 4. 航行模式（上下限區間：在 (SailingLowLimit, TargetLimit] 區間內插電或達上限皆鎖定待命，直到 <= SailingLowLimit 才補電）
                if (_settings.SailingEnabled && _settings.TargetLimit < 100 && _settings.SailingLowLimit < _settings.TargetLimit)
                {
                    bool reachedUpper = snap.AcConnected &&
                        (snap.Percent >= _settings.TargetLimit ||
                         (snap.Percent >= (_settings.TargetLimit - 2) && !snap.IsCharging && !snap.IsDischarging &&
                          (!snap.CurrentMa.HasValue || Math.Abs(snap.CurrentMa.Value) <= 50)));
                    bool enteredBandOnPlugOrBoot = (isFirstPoll || justPluggedIn) && snap.Percent > _settings.SailingLowLimit;

                    if (!_isSailingCoast && (reachedUpper || enteredBandOnPlugOrBoot))
                    {
                        EnterSailingCoast();
                        snap.IsSailingCoast = true;
                        snap.BclmLimit = _settings.SailingLowLimit;
                        snap.BfclLimit = CalculateBfcl(_settings.SailingLowLimit);
                    }
                    else if (_isSailingCoast && snap.Percent <= _settings.SailingLowLimit)
                    {
                        ExitSailingCoast();
                        snap.IsSailingCoast = false;
                        snap.BclmLimit = _settings.TargetLimit;
                        snap.BfclLimit = CalculateBfcl(_settings.TargetLimit);
                    }
                    else if (_isSailingCoast && snap.BclmLimit.HasValue && snap.BclmLimit.Value != _settings.SailingLowLimit)
                    {
                        ApplyHardwareLimit(_settings.SailingLowLimit, CalculateBfcl(_settings.SailingLowLimit));
                        snap.BclmLimit = _settings.SailingLowLimit;
                        snap.BfclLimit = CalculateBfcl(_settings.SailingLowLimit);
                    }
                }

                return snap;
            }
        }

        // ---- 開機自動啟動 (HKCU\...\Run) ----
        public static bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegPath, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(RunValueName);
                    return val != null && !string.IsNullOrEmpty(val.ToString());
                }
            }
            catch { return false; }
        }

        public static void SetAutoStart(bool enabled)
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegPath, true))
            {
                if (key == null) return;
                if (enabled)
                {
                    string exePath = System.Reflection.Assembly.GetExecutingAssembly().Location;
                    key.SetValue(RunValueName, "\"" + exePath + "\"");
                }
                else
                {
                    key.DeleteValue(RunValueName, false);
                }
            }
        }

        public void Dispose()
        {
            lock (_stateLock)
            {
                if (_isForceDischarging)
                {
                    RestoreAcPowerInternal();
                }
                if (_smc != null) _smc.Dispose();
            }
        }
    }
}
