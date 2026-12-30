using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace MacBatt
{
    /// <summary>
    /// AlDente / macOS Sonoma 深色玻璃雙分頁控制面板（總覽 | 保養與排程）。
    /// 維持優雅對稱排版，進階保養與圖示切換收納在第二頁，絕不雜亂。
    /// </summary>
    public sealed class MainWindow : Window
    {
        public event Action<int> LimitSelected;
        public event Action PauseToggleRequested;
        public event Action DischargeToggleRequested;
        public event Action MaintenanceToggleRequested;
        public event Action RefreshRequested;
        public event Action<bool> AutoStartToggled;
        public event Action<bool, int> SailingChanged;
        public event Action<bool, int> HeatProtectionChanged;
        public event Action<int> MaintenanceDaysChanged;
        public event Action<TrayIconStyle> TrayStyleChanged;
        public event Action LanguageToggleRequested;

        // Header & Tabs
        private readonly Border _statusBadgeBorder;
        private readonly Ellipse _statusDot;
        private readonly TextBlock _txtStatusBadge;
        private readonly TextBlock _txtUpdated;
        private readonly Button _btnLang;
        private readonly Button _btnRefresh;
        private readonly Button _btnHide;
        private readonly Button _tabBtnOverview;
        private readonly Button _tabBtnCare;
        private readonly StackPanel _panelOverview;
        private readonly StackPanel _panelCare;

        // Overview Tab Controls
        private readonly TextBlock _lblChargeLimit;
        private readonly TextBlock _txtLimitBig;
        private readonly TextBlock _txtLimitSub;
        private readonly Slider _sliderLimit;
        private readonly List<Button> _presetButtons = new List<Button>();
        private readonly Button _btnTopUp;
        private readonly Button _btnPause;
        private readonly Button _btnDischarge;

        private readonly TextBlock _lblPercentTitle;
        private readonly TextBlock _lblCurrentTitle;
        private readonly TextBlock _lblSourceTitle;
        private readonly TextBlock _lblCareTitle;
        private readonly TextBlock _lblTempTitle;
        private readonly TextBlock _lblCycleTitle;
        private readonly Border _cardCare;

        private readonly TextBlock _valPercent;
        private readonly TextBlock _subPercent;
        private readonly Border _barPercentTrack;
        private readonly Border _barPercentFill;
        private readonly TextBlock _valCurrent;
        private readonly TextBlock _subPower;
        private readonly TextBlock _valSource;
        private readonly TextBlock _subVoltage;
        private readonly TextBlock _valCare;
        private readonly TextBlock _subCare;
        private readonly TextBlock _valTemp;
        private readonly TextBlock _subTemp;
        private readonly TextBlock _valCycle;
        private readonly TextBlock _subTime;

        // Care Tab Controls
        private readonly CheckBox _chkSailing;
        private readonly TextBlock _txtSailingVal;
        private readonly Slider _sliderSailingLow;
        private readonly TextBlock _txtSailingDesc;

        private readonly CheckBox _chkHeat;
        private readonly List<Button> _heatButtons = new List<Button>();
        private readonly TextBlock _lblHeatDesc;

        private readonly TextBlock _lblMaintTitle;
        private readonly List<Button> _maintDayButtons = new List<Button>();
        private readonly TextBlock _txtLastMaint;
        private readonly Button _btnMaintAction;
        private readonly TextBlock _lblMaintDesc;

        private readonly TextBlock _lblIconTitle;
        private readonly List<Button> _iconStyleButtons = new List<Button>();

        // Footer
        private readonly CheckBox _chkAutoStart;
        private readonly TextBlock _txtFooterModel;

        // State
        private bool _isDraggingLimit = false;
        private bool _isDraggingSailing = false;
        private int _lastCommittedLimit = -1;
        private int _lastCommittedSailingLow = -1;
        private bool _suppressEvents = false;
        private DateTime _lastDeactivatedUtc = DateTime.MinValue;
        private BatterySnapshot _lastSnapshot;
        private AppSettings _settings;
        private int? _lastDaysSinceMaint;

        public bool SuppressAutoHide = false;
        public DateTime LastDeactivatedUtc { get { return _lastDeactivatedUtc; } }

        public MainWindow()
        {
            Title = "MacBatt";
            Width = Theme.WindowWidth + 28;
            SizeToContent = SizeToContent.Height;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            FontFamily = new FontFamily(Theme.FontFamilyName);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);

            Deactivated += OnWindowDeactivated;
            KeyDown += OnWindowKeyDown;
            SizeChanged += delegate { if (IsVisible) PositionBottomRight(); };
            Loaded += delegate { PositionBottomRight(); };

            Border mainCard = new Border();
            mainCard.Margin = new Thickness(14);
            mainCard.CornerRadius = new CornerRadius(Theme.CornerRadiusMain);
            mainCard.Background = Theme.Brush(Theme.WindowBgHex);
            mainCard.BorderBrush = Theme.Brush(Theme.WindowBorderHex);
            mainCard.BorderThickness = new Thickness(1);
            DropShadowEffect shadow = new DropShadowEffect();
            shadow.BlurRadius = 26;
            shadow.ShadowDepth = 6;
            shadow.Opacity = 0.65;
            shadow.Color = Colors.Black;
            mainCard.Effect = shadow;

            StackPanel root = new StackPanel();
            root.Margin = new Thickness(16, 13, 16, 11);
            mainCard.Child = root;
            Content = mainCard;

            // ================= Header =================
            Grid header = new Grid { Margin = new Thickness(0, 0, 0, 9) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Border iconBox = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(8), Background = Theme.Brush("#260A84FF"), Margin = new Thickness(0, 0, 9, 0) };
            iconBox.Child = new TextBlock { Text = "⚡", FontSize = 14, Foreground = Theme.Brush(Theme.AppleBlueHex), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            titleRow.Children.Add(iconBox);

            StackPanel titleText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            titleText.Children.Add(new TextBlock { Text = "MacBatt", FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Theme.Brush(Theme.TextPrimaryHex) });
            _txtUpdated = new TextBlock { Text = "SMC 讀取中...", FontSize = 10.5, Foreground = Theme.Brush(Theme.TextMutedHex) };
            titleText.Children.Add(_txtUpdated);
            titleRow.Children.Add(titleText);
            Grid.SetColumn(titleRow, 0);
            header.Children.Add(titleRow);

            StackPanel headerRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _statusBadgeBorder = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 3, 9, 3), Margin = new Thickness(0, 0, 5, 0), Background = Theme.Brush("#26FF9F0A") };
            StackPanel badgeSp = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _statusDot = new Ellipse { Width = 6, Height = 6, Fill = Theme.Brush(Theme.AppleAmberHex), Margin = new Thickness(0, 0, 5, 0) };
            _txtStatusBadge = new TextBlock { Text = "讀取中", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Theme.Brush(Theme.AppleAmberHex) };
            badgeSp.Children.Add(_statusDot);
            badgeSp.Children.Add(_txtStatusBadge);
            _statusBadgeBorder.Child = badgeSp;
            headerRight.Children.Add(_statusBadgeBorder);

            _btnLang = CreateIconButton("EN", "Switch to English");
            _btnLang.Width = 28;
            _btnLang.FontSize = 10.5;
            _btnLang.FontWeight = FontWeights.SemiBold;
            _btnLang.Click += delegate { if (LanguageToggleRequested != null) LanguageToggleRequested(); };
            headerRight.Children.Add(_btnLang);

            _btnRefresh = CreateIconButton("↻", "立即重新讀取 SMC");
            _btnRefresh.Click += delegate { if (RefreshRequested != null) RefreshRequested(); };
            headerRight.Children.Add(_btnRefresh);

            _btnHide = CreateIconButton("—", "收合至右下角系統匣");
            _btnHide.FontSize = 11;
            _btnHide.Click += delegate { Hide(); };
            headerRight.Children.Add(_btnHide);
            Grid.SetColumn(headerRight, 1);
            header.Children.Add(headerRight);
            root.Children.Add(header);

            // ================= macOS Segmented Tab Bar =================
            Border segTrack = new Border { Background = Theme.Brush(Theme.SegBgHex), CornerRadius = new CornerRadius(9), Padding = new Thickness(3), Margin = new Thickness(0, 0, 0, 10) };
            UniformGrid segGrid = new UniformGrid { Columns = 2, Rows = 1 };
            _tabBtnOverview = CreateTabButton("總覽");
            _tabBtnOverview.Click += delegate { SwitchTab(0); };
            _tabBtnCare = CreateTabButton("保養與排程");
            _tabBtnCare.Click += delegate { SwitchTab(1); };
            segGrid.Children.Add(_tabBtnOverview);
            segGrid.Children.Add(_tabBtnCare);
            segTrack.Child = segGrid;
            root.Children.Add(segTrack);

            // ================= TAB 0: 總覽 =================
            _panelOverview = new StackPanel();

            // Hero Charge Limit Card
            Border limitCard = CreateInnerCard(new Thickness(14, 10, 14, 10));
            limitCard.Margin = new Thickness(0, 0, 0, 8);
            StackPanel limitSp = new StackPanel();

            Grid limitTop = new Grid();
            limitTop.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            limitTop.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel limLeft = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _lblChargeLimit = new TextBlock { Text = "充電上限 (BCLM)", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Theme.Brush(Theme.TextSecondaryHex) };
            limLeft.Children.Add(_lblChargeLimit);
            _txtLimitSub = new TextBlock { Text = "BCLM --% · BFCL --%", FontSize = 10.5, Foreground = Theme.Brush(Theme.TextMutedHex), Margin = new Thickness(0, 2, 0, 0) };
            limLeft.Children.Add(_txtLimitSub);
            Grid.SetColumn(limLeft, 0);
            limitTop.Children.Add(limLeft);

            _txtLimitBig = new TextBlock { Text = "--%", FontFamily = new FontFamily(Theme.MonoFontFamily), FontSize = 28, FontWeight = FontWeights.Bold, Foreground = Theme.Brush(Theme.TextPrimaryHex), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(_txtLimitBig, 1);
            limitTop.Children.Add(_txtLimitBig);
            limitSp.Children.Add(limitTop);

            _sliderLimit = new Slider { Minimum = 20, Maximum = 100, Value = 60, TickFrequency = 5, SmallChange = 5, LargeChange = 5, IsSnapToTickEnabled = true, IsMoveToPointEnabled = true, Margin = new Thickness(0, 8, 0, 9), Cursor = Cursors.Hand };
            _sliderLimit.Style = BuildAppleSliderStyle(Theme.AppleBlueHex);
            _sliderLimit.ValueChanged += OnLimitSliderValueChanged;
            _sliderLimit.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler(delegate { _isDraggingLimit = true; }));
            _sliderLimit.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler(OnLimitSliderDragCompleted));
            _sliderLimit.MouseLeftButtonUp += OnLimitSliderMouseUp;
            _sliderLimit.KeyUp += OnLimitSliderKeyUp;
            limitSp.Children.Add(_sliderLimit);

            UniformGrid presetGrid = new UniformGrid { Columns = Theme.PresetLimits.Length, Rows = 1 };
            for (int i = 0; i < Theme.PresetLimits.Length; i++)
            {
                int val = Theme.PresetLimits[i];
                Button pb = CreatePresetButton(string.Format("{0}%", val), 28);
                pb.Margin = new Thickness(i == 0 ? 0 : 3, 0, i == Theme.PresetLimits.Length - 1 ? 0 : 3, 0);
                pb.Click += delegate { TriggerSetLimit(val); };
                _presetButtons.Add(pb);
                presetGrid.Children.Add(pb);
            }
            limitSp.Children.Add(presetGrid);
            limitCard.Child = limitSp;
            _panelOverview.Children.Add(limitCard);

            // 3-Button Action Row
            UniformGrid actionRow = new UniformGrid { Columns = 3, Rows = 1, Margin = new Thickness(0, 0, 0, 8) };
            _btnTopUp = CreateActionButton("充滿 100%", Theme.Brush("#2230D158"), Theme.Brush("#4430D158"), Theme.Brush("#7BF29A"));
            _btnTopUp.Margin = new Thickness(0, 0, 3, 0);
            _btnTopUp.Click += delegate { TriggerSetLimit(100); };
            actionRow.Children.Add(_btnTopUp);

            _btnPause = CreateActionButton("暫停充電", Theme.Brush("#22FF9F0A"), Theme.Brush("#44FF9F0A"), Theme.Brush("#FFD074"));
            _btnPause.Margin = new Thickness(3, 0, 3, 0);
            _btnPause.Click += delegate { if (PauseToggleRequested != null) PauseToggleRequested(); };
            actionRow.Children.Add(_btnPause);

            _btnDischarge = CreateActionButton("放電至上限", Theme.Brush("#220A84FF"), Theme.Brush("#440A84FF"), Theme.Brush("#7AC0FF"));
            _btnDischarge.Margin = new Thickness(3, 0, 0, 0);
            _btnDischarge.Click += delegate { if (DischargeToggleRequested != null) DischargeToggleRequested(); };
            actionRow.Children.Add(_btnDischarge);
            _panelOverview.Children.Add(actionRow);

            // 2x3 Live Telemetry Grid
            Grid grid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(7) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(7) });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // (0,0) 電池電量
            Border cPct = CreateInnerCard(new Thickness(11, 8, 11, 8));
            StackPanel spPct = new StackPanel();
            _lblPercentTitle = CreateMetricTitle("電池電量");
            spPct.Children.Add(_lblPercentTitle);
            _valPercent = CreateMetricValue("--%", 16.5);
            spPct.Children.Add(_valPercent);
            _barPercentTrack = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Theme.Brush(Theme.TrackBgHex), Margin = new Thickness(0, 5, 0, 4) };
            _barPercentFill = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Theme.Brush(Theme.AppleBlueHex), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
            _barPercentTrack.Child = _barPercentFill;
            spPct.Children.Add(_barPercentTrack);
            _subPercent = CreateMetricSub("-- / -- mAh");
            spPct.Children.Add(_subPercent);
            cPct.Child = spPct;
            AddToGrid(grid, cPct, 0, 0);

            // (2,0) 即時電流 / 功率
            Border cCur = CreateInnerCard(new Thickness(11, 8, 11, 8));
            StackPanel spCur = new StackPanel();
            _lblCurrentTitle = CreateMetricTitle("即時電流 (B0AC)");
            spCur.Children.Add(_lblCurrentTitle);
            _valCurrent = CreateMetricValue("-- A", 16.5);
            spCur.Children.Add(_valCurrent);
            _subPower = CreateMetricSub("-- W");
            _subPower.Margin = new Thickness(0, 6, 0, 0);
            spCur.Children.Add(_subPower);
            cCur.Child = spCur;
            AddToGrid(grid, cCur, 2, 0);

            // (0,2) 供電來源
            Border cSrc = CreateInnerCard(new Thickness(11, 8, 11, 8));
            StackPanel spSrc = new StackPanel();
            _lblSourceTitle = CreateMetricTitle("供電來源");
            spSrc.Children.Add(_lblSourceTitle);
            _valSource = CreateMetricValue("--", 15);
            spSrc.Children.Add(_valSource);
            _subVoltage = CreateMetricSub("電壓 -- V");
            _subVoltage.Margin = new Thickness(0, 6, 0, 0);
            spSrc.Children.Add(_subVoltage);
            cSrc.Child = spSrc;
            AddToGrid(grid, cSrc, 0, 2);

            // (2,2) 保養與保護 (Clickable!)
            _cardCare = CreateInnerCard(new Thickness(11, 8, 11, 8));
            _cardCare.Cursor = Cursors.Hand;
            _cardCare.ToolTip = "點擊開啟「保養與排程」設定";
            _cardCare.MouseEnter += delegate { _cardCare.Background = Theme.Brush("#20FFFFFF"); };
            _cardCare.MouseLeave += delegate { _cardCare.Background = Theme.Brush(Theme.CardBgHex); };
            _cardCare.MouseLeftButtonUp += delegate { SwitchTab(1); };
            StackPanel spCare = new StackPanel();
            _lblCareTitle = CreateMetricTitle("保養與保護  ›");
            spCare.Children.Add(_lblCareTitle);
            _valCare = CreateMetricValue("航行保護中", 15);
            _valCare.Foreground = Theme.Brush("#7AC0FF");
            spCare.Children.Add(_valCare);
            _subCare = CreateMetricSub("高溫 40°C · 定期保養");
            _subCare.Margin = new Thickness(0, 6, 0, 0);
            spCare.Children.Add(_subCare);
            _cardCare.Child = spCare;
            AddToGrid(grid, _cardCare, 2, 2);

            // (0,4) 溫度監測
            Border cTmp = CreateInnerCard(new Thickness(11, 8, 11, 8));
            StackPanel spTmp = new StackPanel();
            _lblTempTitle = CreateMetricTitle("溫度監測");
            spTmp.Children.Add(_lblTempTitle);
            _valTemp = CreateMetricValue("-- °C", 15);
            spTmp.Children.Add(_valTemp);
            _subTemp = CreateMetricSub("CPU -- °C");
            _subTemp.Margin = new Thickness(0, 6, 0, 0);
            spTmp.Children.Add(_subTemp);
            cTmp.Child = spTmp;
            AddToGrid(grid, cTmp, 0, 4);

            // (2,4) 循環 / 充滿預估
            Border cCyc = CreateInnerCard(new Thickness(11, 8, 11, 8));
            StackPanel spCyc = new StackPanel();
            _lblCycleTitle = CreateMetricTitle("循環 / 預估");
            spCyc.Children.Add(_lblCycleTitle);
            _valCycle = CreateMetricValue("-- 次", 15);
            spCyc.Children.Add(_valCycle);
            _subTime = CreateMetricSub("--");
            _subTime.Margin = new Thickness(0, 6, 0, 0);
            spCyc.Children.Add(_subTime);
            cCyc.Child = spCyc;
            AddToGrid(grid, cCyc, 2, 4);

            _panelOverview.Children.Add(grid);
            root.Children.Add(_panelOverview);

            // ================= TAB 1: 保養與排程 =================
            _panelCare = new StackPanel { Visibility = Visibility.Collapsed };

            // Card 1: 航行模式 (Sailing Mode)
            Border cardSail = CreateInnerCard(new Thickness(13, 10, 13, 10));
            cardSail.Margin = new Thickness(0, 0, 0, 8);
            StackPanel spSail = new StackPanel();
            Grid sailHdr = new Grid();
            sailHdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sailHdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _chkSailing = CreateToggleCheckBox("航行模式（上下限區間）");
            _chkSailing.Checked += OnSailingUiChanged;
            _chkSailing.Unchecked += OnSailingUiChanged;
            Grid.SetColumn(_chkSailing, 0);
            sailHdr.Children.Add(_chkSailing);
            _txtSailingVal = new TextBlock { Text = "50%", FontFamily = new FontFamily(Theme.MonoFontFamily), FontSize = 13.5, FontWeight = FontWeights.Bold, Foreground = Theme.Brush(Theme.AppleBlueHex), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(_txtSailingVal, 1);
            sailHdr.Children.Add(_txtSailingVal);
            spSail.Children.Add(sailHdr);

            _sliderSailingLow = new Slider { Minimum = 20, Maximum = 95, Value = 50, TickFrequency = 5, SmallChange = 5, LargeChange = 5, IsSnapToTickEnabled = true, IsMoveToPointEnabled = true, Margin = new Thickness(0, 6, 0, 3), Cursor = Cursors.Hand };
            _sliderSailingLow.Style = BuildAppleSliderStyle(Theme.AppleBlueHex);
            _sliderSailingLow.ValueChanged += OnSailingSliderValueChanged;
            _sliderSailingLow.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler(delegate { _isDraggingSailing = true; }));
            _sliderSailingLow.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler(delegate { _isDraggingSailing = false; CommitSailingIfChanged(); }));
            _sliderSailingLow.MouseLeftButtonUp += delegate { if (!_isDraggingSailing) CommitSailingIfChanged(); };
            _sliderSailingLow.KeyUp += OnSailingSliderKeyUp;
            spSail.Children.Add(_sliderSailingLow);

            _txtSailingDesc = new TextBlock { Text = "充至 60% 停止，低於 50% 才重新補電（防微充）", FontSize = 10.5, Foreground = Theme.Brush(Theme.TextMutedHex) };
            spSail.Children.Add(_txtSailingDesc);
            cardSail.Child = spSail;
            _panelCare.Children.Add(cardSail);

            // Card 2: 高溫保護 (Heat Protection)
            Border cardHeat = CreateInnerCard(new Thickness(13, 10, 13, 10));
            cardHeat.Margin = new Thickness(0, 0, 0, 8);
            StackPanel spHeat = new StackPanel();
            _chkHeat = CreateToggleCheckBox("高溫保護（電池過熱暫停充電）");
            _chkHeat.Margin = new Thickness(0, 0, 0, 7);
            _chkHeat.Checked += OnHeatToggleChanged;
            _chkHeat.Unchecked += OnHeatToggleChanged;
            spHeat.Children.Add(_chkHeat);

            UniformGrid heatGrid = new UniformGrid { Columns = Theme.HeatThresholds.Length, Rows = 1, Margin = new Thickness(0, 0, 0, 4) };
            for (int i = 0; i < Theme.HeatThresholds.Length; i++)
            {
                int t = Theme.HeatThresholds[i];
                Button hb = CreatePresetButton(string.Format("{0}°C", t), 25);
                hb.Margin = new Thickness(i == 0 ? 0 : 3, 0, i == Theme.HeatThresholds.Length - 1 ? 0 : 3, 0);
                hb.Click += delegate { if (!_suppressEvents && HeatProtectionChanged != null) HeatProtectionChanged(true, t); };
                _heatButtons.Add(hb);
                heatGrid.Children.Add(hb);
            }
            spHeat.Children.Add(heatGrid);
            _lblHeatDesc = new TextBlock { Text = "電池達門檻即暫停充電，降溫 4°C 後自動恢復", FontSize = 10.5, Foreground = Theme.Brush(Theme.TextMutedHex) };
            spHeat.Children.Add(_lblHeatDesc);
            cardHeat.Child = spHeat;
            _panelCare.Children.Add(cardHeat);

            // Card 3: 定期電池保養 / 校正
            Border cardMaint = CreateInnerCard(new Thickness(13, 10, 13, 10));
            cardMaint.Margin = new Thickness(0, 0, 0, 8);
            StackPanel spMaint = new StackPanel();
            Grid mHdr = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            mHdr.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            mHdr.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _lblMaintTitle = new TextBlock { Text = "定期電池保養 / 校正", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Theme.Brush(Theme.TextPrimaryHex), VerticalAlignment = VerticalAlignment.Center };
            mHdr.Children.Add(_lblMaintTitle);
            _txtLastMaint = new TextBlock { Text = "上次：尚未執行", FontSize = 10.5, Foreground = Theme.Brush(Theme.TextMutedHex), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(_txtLastMaint, 1);
            mHdr.Children.Add(_txtLastMaint);
            spMaint.Children.Add(mHdr);

            Grid mCtrl = new Grid { Margin = new Thickness(0, 0, 0, 4) };
            mCtrl.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.6, GridUnitType.Star) });
            mCtrl.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7) });
            mCtrl.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });

            UniformGrid dayGrid = new UniformGrid { Columns = Theme.MaintenanceCycles.Length, Rows = 1 };
            for (int i = 0; i < Theme.MaintenanceCycles.Length; i++)
            {
                int d = Theme.MaintenanceCycles[i];
                string lbl = d == 0 ? "關閉" : string.Format("{0} 天", d);
                Button db = CreatePresetButton(lbl, 27);
                db.Margin = new Thickness(i == 0 ? 0 : 2, 0, i == Theme.MaintenanceCycles.Length - 1 ? 0 : 2, 0);
                db.Click += delegate { if (!_suppressEvents && MaintenanceDaysChanged != null) MaintenanceDaysChanged(d); };
                _maintDayButtons.Add(db);
                dayGrid.Children.Add(db);
            }
            Grid.SetColumn(dayGrid, 0);
            mCtrl.Children.Add(dayGrid);

            _btnMaintAction = CreateActionButton("開始保養", Theme.Brush("#26BF5AF2"), Theme.Brush("#48BF5AF2"), Theme.Brush("#E2B3FF"));
            _btnMaintAction.Height = 27;
            _btnMaintAction.FontSize = 11.5;
            _btnMaintAction.Click += delegate { if (MaintenanceToggleRequested != null) MaintenanceToggleRequested(); };
            Grid.SetColumn(_btnMaintAction, 2);
            mCtrl.Children.Add(_btnMaintAction);
            spMaint.Children.Add(mCtrl);

            _lblMaintDesc = new TextBlock { Text = "充至 100% 靜置 1 小時後，自動切回設定上限", FontSize = 10.5, Foreground = Theme.Brush(Theme.TextMutedHex) };
            spMaint.Children.Add(_lblMaintDesc);
            cardMaint.Child = spMaint;
            _panelCare.Children.Add(cardMaint);

            // Card 4: 系統匣圖示風格（三風格即時切換）
            Border cardIcon = CreateInnerCard(new Thickness(13, 10, 13, 10));
            cardIcon.Margin = new Thickness(0, 0, 0, 8);
            StackPanel spIcon = new StackPanel();
            _lblIconTitle = new TextBlock { Text = "右下角系統匣圖示風格", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Theme.Brush(Theme.TextPrimaryHex), Margin = new Thickness(0, 0, 0, 7) };
            spIcon.Children.Add(_lblIconTitle);
            UniformGrid styleGrid = new UniformGrid { Columns = 3, Rows = 1 };
            string[] sNames = new string[] { "圓環數字", "大字光條", "電池膠囊" };
            for (int i = 0; i < 3; i++)
            {
                int si = i;
                Button sb = CreatePresetButton(sNames[i], 27);
                sb.Margin = new Thickness(i == 0 ? 0 : 3, 0, i == 2 ? 0 : 3, 0);
                sb.Click += delegate { if (TrayStyleChanged != null) TrayStyleChanged((TrayIconStyle)si); };
                _iconStyleButtons.Add(sb);
                styleGrid.Children.Add(sb);
            }
            spIcon.Children.Add(styleGrid);
            cardIcon.Child = spIcon;
            _panelCare.Children.Add(cardIcon);

            root.Children.Add(_panelCare);

            // ================= Footer =================
            root.Children.Add(new Border { Height = 1, Background = Theme.Brush(Theme.DividerHex), Margin = new Thickness(0, 1, 0, 8) });
            Grid footer = new Grid();
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _chkAutoStart = CreateToggleCheckBox("開機自動啟動");
            _chkAutoStart.FontSize = 11.5;
            _chkAutoStart.Foreground = Theme.Brush(Theme.TextSecondaryHex);
            _chkAutoStart.Checked += delegate { if (!_suppressEvents && AutoStartToggled != null) AutoStartToggled(true); };
            _chkAutoStart.Unchecked += delegate { if (!_suppressEvents && AutoStartToggled != null) AutoStartToggled(false); };
            Grid.SetColumn(_chkAutoStart, 0);
            footer.Children.Add(_chkAutoStart);

            _txtFooterModel = new TextBlock { Text = "Intel MacBook · MIT", FontSize = 10.5, Foreground = Theme.Brush(Theme.TextMutedHex), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(_txtFooterModel, 1);
            footer.Children.Add(_txtFooterModel);
            root.Children.Add(footer);

            SwitchTab(0);
        }

        public void SwitchTab(int index)
        {
            if (index == 1)
            {
                _panelOverview.Visibility = Visibility.Collapsed;
                _panelCare.Visibility = Visibility.Visible;
                _tabBtnOverview.Background = Brushes.Transparent;
                _tabBtnOverview.Foreground = Theme.Brush(Theme.TextSecondaryHex);
                _tabBtnCare.Background = Theme.Brush(Theme.SegActiveHex);
                _tabBtnCare.Foreground = Brushes.White;
            }
            else
            {
                _panelCare.Visibility = Visibility.Collapsed;
                _panelOverview.Visibility = Visibility.Visible;
                _tabBtnCare.Background = Brushes.Transparent;
                _tabBtnCare.Foreground = Theme.Brush(Theme.TextSecondaryHex);
                _tabBtnOverview.Background = Theme.Brush(Theme.SegActiveHex);
                _tabBtnOverview.Foreground = Brushes.White;
            }
            if (IsVisible) PositionBottomRight();
        }

        public void PositionBottomRight()
        {
            UpdateLayout();
            Measure(new Size(Width, double.PositiveInfinity));
            Rect wa = SystemParameters.WorkArea;
            double actualW = ActualWidth > 0 ? ActualWidth : Width;
            double actualH = ActualHeight > 0 ? ActualHeight : DesiredSize.Height;
            Left = wa.Right - actualW + 2;
            Top = wa.Bottom - actualH + 6;
            if (Top < wa.Top) Top = wa.Top;
        }

        public void SetAutoStartChecked(bool isChecked)
        {
            _suppressEvents = true;
            _chkAutoStart.IsChecked = isChecked;
            _suppressEvents = false;
        }

        public void ApplyLanguage()
        {
            _btnLang.Content = L10n.IsEnglish ? "繁" : "EN";
            _btnLang.ToolTip = L10n.IsEnglish ? "切換為繁體中文" : "Switch to English";
            _btnRefresh.ToolTip = L10n.T("立即重新讀取 SMC", "Refresh SMC readings");
            _btnHide.ToolTip = L10n.T("收合至右下角系統匣", "Hide to system tray");
            _tabBtnOverview.Content = L10n.T("總覽", "Overview");
            _tabBtnCare.Content = L10n.T("保養與排程", "Care & Settings");

            _lblChargeLimit.Text = L10n.T("充電上限 (BCLM)", "Charge Limit (BCLM)");
            _btnTopUp.Content = L10n.T("充滿 100%", "Top Up 100%");

            _lblPercentTitle.Text = L10n.T("電池電量", "Battery Level");
            _lblCurrentTitle.Text = L10n.T("即時電流 (B0AC)", "Current (B0AC)");
            _lblSourceTitle.Text = L10n.T("供電來源", "Power Source");
            _lblCareTitle.Text = L10n.T("保養與保護  ›", "Care & Guards  ›");
            _cardCare.ToolTip = L10n.T("點擊開啟「保養與排程」設定", "Open Care & Settings tab");
            _lblTempTitle.Text = L10n.T("溫度監測", "Temperatures");
            _lblCycleTitle.Text = L10n.T("循環 / 預估", "Cycles / ETA");

            _chkSailing.Content = L10n.T("航行模式（上下限區間）", "Sailing Mode (Charge Range)");
            _chkHeat.Content = L10n.T("高溫保護（電池過熱暫停充電）", "Heat Protection (Pause on Hot)");
            _lblHeatDesc.Text = L10n.T("電池達門檻即暫停充電，降溫 4°C 後自動恢復", "Pause at threshold, resume after -4°C cooldown");

            _lblMaintTitle.Text = L10n.T("定期電池保養 / 校正", "Periodic Calibration");
            for (int i = 0; i < Theme.MaintenanceCycles.Length; i++)
            {
                int d = Theme.MaintenanceCycles[i];
                _maintDayButtons[i].Content = d == 0
                    ? L10n.T("關閉", "Off")
                    : string.Format(L10n.T("{0} 天", "{0}d"), d);
            }
            _lblMaintDesc.Text = L10n.T("充至 100% 靜置 1 小時後，自動切回設定上限", "Charge to 100%, hold 1h, then restore limit");

            _lblIconTitle.Text = L10n.T("右下角系統匣圖示風格", "System Tray Icon Style");
            string[] zhStyles = new string[] { "圓環數字", "大字光條", "電池膠囊" };
            string[] enStyles = new string[] { "Ring", "Minimal Bar", "Capsule" };
            for (int i = 0; i < 3; i++)
            {
                _iconStyleButtons[i].Content = L10n.IsEnglish ? enStyles[i] : zhStyles[i];
            }

            _chkAutoStart.Content = L10n.T("開機自動啟動", "Launch at Startup");

            if (_lastSnapshot != null && _settings != null)
            {
                UpdateSnapshot(_lastSnapshot, _settings, _lastDaysSinceMaint);
            }
        }

        public void UpdateSnapshot(BatterySnapshot snap, AppSettings settings, int? daysSinceMaint)
        {
            _lastSnapshot = snap;
            _settings = settings;
            _lastDaysSinceMaint = daysSinceMaint;

            _txtUpdated.Text = string.Format(L10n.T("更新於 {0}", "Updated {0}"), DateTime.Now.ToString("HH:mm:ss"));
            _txtFooterModel.Text = string.Format("{0} · {1} · MIT", snap.MacModel, snap.TransportName);

            // Header badge
            Color badgeColor;
            string badgeBg;
            if (snap.IsForceDischarging) { badgeColor = Theme.ColorFromHex(Theme.AppleBlueHex); badgeBg = "#260A84FF"; }
            else if (snap.IsMaintaining) { badgeColor = Theme.ColorFromHex(Theme.ApplePurpleHex); badgeBg = "#26BF5AF2"; }
            else if (snap.IsHeatPaused || (snap.IsPaused && snap.AcConnected)) { badgeColor = Theme.ColorFromHex(Theme.AppleRedHex); badgeBg = "#26FF453A"; }
            else if (snap.IsCharging) { badgeColor = Theme.ColorFromHex(Theme.AppleAmberHex); badgeBg = "#26FF9F0A"; }
            else if (snap.AcConnected) { badgeColor = Theme.ColorFromHex(Theme.AppleGreenHex); badgeBg = "#2630D158"; }
            else { badgeColor = Theme.ColorFromHex(Theme.AppleBlueHex); badgeBg = "#260A84FF"; }

            SolidColorBrush bBrush = new SolidColorBrush(badgeColor);
            bBrush.Freeze();
            _statusDot.Fill = bBrush;
            _txtStatusBadge.Foreground = bBrush;
            _txtStatusBadge.Text = snap.StateLabel;
            _statusBadgeBorder.Background = Theme.Brush(badgeBg);

            // Overview Hero Card
            int bclm = snap.BclmLimit.HasValue ? snap.BclmLimit.Value : settings.TargetLimit;
            int bfcl = snap.BfclLimit.HasValue ? snap.BfclLimit.Value : BatteryService.CalculateBfcl(bclm);

            if (snap.IsPaused)
            {
                _txtLimitBig.Text = L10n.T("暫停", "Paused");
                _txtLimitBig.Foreground = Theme.Brush(Theme.AppleAmberHex);
                _txtLimitSub.Text = string.Format(L10n.T("BCLM {0}% · 目標上限 {1}%", "BCLM {0}% · Target {1}%"), bclm, settings.TargetLimit);
                _btnPause.Content = L10n.T("恢復充電", "Resume");
            }
            else if (snap.IsMaintaining)
            {
                _txtLimitBig.Text = "100%";
                _txtLimitBig.Foreground = Theme.Brush(Theme.ApplePurpleHex);
                _txtLimitSub.Text = string.Format(L10n.T("保養模式（完成後恢復 {0}%）", "Calibrating (restore {0}% after)"), settings.TargetLimit);
                _btnPause.Content = L10n.T("暫停充電", "Pause");
            }
            else
            {
                _txtLimitBig.Foreground = Theme.Brush(Theme.TextPrimaryHex);
                if (!_isDraggingLimit)
                {
                    _suppressEvents = true;
                    _sliderLimit.Value = Math.Max(20, Math.Min(100, settings.TargetLimit));
                    _lastCommittedLimit = (int)Math.Round(_sliderLimit.Value);
                    _suppressEvents = false;
                    _txtLimitBig.Text = string.Format("{0}%", settings.TargetLimit);
                }
                string sailNote = snap.IsSailingCoast ? string.Format(L10n.T(" · 航行底限 {0}%", " · Sailing min {0}%"), settings.SailingLowLimit) : "";
                _txtLimitSub.Text = string.Format("BCLM {0}% · BFCL {1}%{2}", bclm, bfcl, sailNote);
                _btnPause.Content = L10n.T("暫停充電", "Pause");
            }
            HighlightButtons(_presetButtons, Theme.PresetLimits, (snap.IsPaused || snap.IsMaintaining) ? -1 : settings.TargetLimit);

            // Discharge button state
            if (!snap.CanForceDischarge)
            {
                _btnDischarge.IsEnabled = false;
                _btnDischarge.Content = L10n.T("不支援放電", "No Disch.");
                _btnDischarge.ToolTip = L10n.T("此機型 SMC 不支援強制放電", "Force discharge not supported on this Mac");
                _btnDischarge.Opacity = 0.45;
                _btnDischarge.Background = Theme.Brush("#220A84FF");
                _btnDischarge.Foreground = Theme.Brush("#7AC0FF");
            }
            else if (snap.IsForceDischarging)
            {
                _btnDischarge.IsEnabled = true;
                _btnDischarge.Content = L10n.T("停止放電", "Stop Disch.");
                _btnDischarge.ToolTip = L10n.T("立即停止放電並恢復 AC 供電", "Stop discharging and restore AC");
                _btnDischarge.Opacity = 1.0;
                _btnDischarge.Background = Theme.Brush(Theme.AppleBlueHex);
                _btnDischarge.Foreground = Brushes.White;
            }
            else
            {
                bool canStartDisch = snap.AcConnected && snap.Percent > settings.TargetLimit && snap.Percent > 20;
                _btnDischarge.IsEnabled = canStartDisch;
                _btnDischarge.Content = L10n.T("放電至上限", "Discharge");
                _btnDischarge.ToolTip = canStartDisch
                    ? L10n.T("暫時改用電池放電降至上限", "Discharge on battery down to limit")
                    : L10n.T("需插電且電量高於上限 (>20%) 才能放電", "Requires AC and battery above limit (>20%)");
                _btnDischarge.Opacity = canStartDisch ? 1.0 : 0.45;
                _btnDischarge.Background = Theme.Brush("#220A84FF");
                _btnDischarge.Foreground = Theme.Brush("#7AC0FF");
            }

            // Overview Telemetry Grid
            _valPercent.Text = string.Format("{0}%", snap.Percent);
            double maxBarW = _barPercentTrack.ActualWidth > 0 ? _barPercentTrack.ActualWidth : 138.0;
            _barPercentFill.Width = Math.Max(4.0, maxBarW * (Math.Max(0, Math.Min(100, snap.Percent)) / 100.0));
            _barPercentFill.Background = bBrush;
            _subPercent.Text = (snap.RemainingMah.HasValue && snap.FullChargeMah.HasValue)
                ? string.Format("{0:N0} / {1:N0} mAh", snap.RemainingMah.Value, snap.FullChargeMah.Value)
                : L10n.T("mAh 讀取中", "Reading mAh...");

            if (snap.CurrentMa.HasValue)
            {
                double amps = snap.CurrentMa.Value / 1000.0;
                _valCurrent.Text = string.Format("{0:+0.00;-0.00;0.00} A", amps);
                _subPower.Text = string.Format("{0:+0.0;-0.0;0.0} W", snap.PowerWatts);
                _valCurrent.Foreground = snap.CurrentMa.Value > 50 ? Theme.Brush(Theme.AppleAmberHex)
                                      : (snap.CurrentMa.Value < -50 ? Theme.Brush(Theme.AppleBlueHex)
                                      : Theme.Brush(Theme.AppleGreenHex));
            }
            else
            {
                _valCurrent.Text = "-- A";
                _subPower.Text = "-- W";
            }

            if (snap.IsForceDischarging)   _valSource.Text = L10n.T("強制放電中", "Force Disch.");
            else if (snap.IsCharging)      _valSource.Text = L10n.T("AC 充電中", "AC Charging");
            else if (snap.AcConnected && !snap.IsDischarging) _valSource.Text = L10n.T("AC 直供", "AC Pass-Through");
            else                           _valSource.Text = L10n.T("電池供電", "Battery Power");
            _subVoltage.Text = snap.VoltageMv.HasValue
                ? string.Format(L10n.T("電壓 {0:0.00} V", "Voltage {0:0.00} V"), snap.VoltageMv.Value / 1000.0)
                : L10n.T("電壓 -- V", "Voltage -- V");

            // Care Summary Card
            if (snap.IsMaintaining)
            {
                _valCare.Text = snap.MaintenanceStage;
                _valCare.Foreground = Theme.Brush("#E2B3FF");
            }
            else if (snap.IsHeatPaused)
            {
                _valCare.Text = L10n.T("高溫保護中", "Heat Guard");
                _valCare.Foreground = Theme.Brush(Theme.AppleRedHex);
            }
            else if (settings.SailingEnabled && settings.TargetLimit < 100)
            {
                _valCare.Text = string.Format(L10n.T("航行 {0}–{1}%", "Sailing {0}–{1}%"), settings.SailingLowLimit, settings.TargetLimit);
                _valCare.Foreground = Theme.Brush("#7AC0FF");
            }
            else
            {
                _valCare.Text = L10n.T("單一上限模式", "Single Limit");
                _valCare.Foreground = Theme.Brush(Theme.TextPrimaryHex);
            }
            string heatSub = settings.HeatProtectionEnabled
                ? string.Format(L10n.T("過熱 {0}°C", "Heat {0}°C"), settings.HeatPauseTempC)
                : L10n.T("過熱關", "Heat Off");
            string maintSub = daysSinceMaint.HasValue
                ? string.Format(L10n.T("{0} 天前保養", "{0}d ago"), daysSinceMaint.Value)
                : L10n.T("點擊設定保養", "Configure");
            _subCare.Text = string.Format("{0} · {1}", heatSub, maintSub);

            _valTemp.Text = snap.BatteryTempC.HasValue
                ? string.Format(L10n.T("電池 {0:0.0} °C", "Batt {0:0.0} °C"), snap.BatteryTempC.Value)
                : L10n.T("電池 -- °C", "Batt -- °C");
            _subTemp.Text = snap.CpuTempC.HasValue ? string.Format("CPU {0:0.0} °C", snap.CpuTempC.Value) : "CPU -- °C";

            _valCycle.Text = snap.CycleCount.HasValue
                ? string.Format(L10n.T("{0} 次循環", "{0} cycles"), snap.CycleCount.Value)
                : L10n.T("-- 次循環", "-- cycles");
            if (snap.IsCharging && snap.TimeToFullMin.HasValue && snap.TimeToFullMin.Value > 0 && snap.TimeToFullMin.Value < 1440)
            {
                int mins = snap.TimeToFullMin.Value;
                _subTime.Text = mins >= 60
                    ? string.Format(L10n.T("約 {0}h {1}m 充滿", "~{0}h {1}m full"), mins / 60, mins % 60)
                    : string.Format(L10n.T("約 {0} 分充滿", "~{0}m full"), mins);
            }
            else if (snap.AcConnected)
            {
                _subTime.Text = snap.IsForceDischarging
                    ? L10n.T("強制放電中", "Discharging")
                    : (snap.IsPaused ? L10n.T("暫停充電中", "Paused")
                    : (snap.IsMaintaining ? L10n.T("保養靜置中", "Holding 100%")
                    : L10n.T("直供待命", "AC Standby")));
            }
            else
            {
                _subTime.Text = L10n.T("使用電池中", "On Battery");
            }

            // Care Tab Sync
            _suppressEvents = true;
            _chkSailing.IsChecked = settings.SailingEnabled;
            _sliderSailingLow.Maximum = Math.Max(25, settings.TargetLimit - 5);
            if (!_isDraggingSailing)
            {
                _sliderSailingLow.Value = Math.Max(20, Math.Min(_sliderSailingLow.Maximum, settings.SailingLowLimit));
                _lastCommittedSailingLow = (int)Math.Round(_sliderSailingLow.Value);
                _txtSailingVal.Text = string.Format("{0}%", _lastCommittedSailingLow);
            }
            _sliderSailingLow.IsEnabled = settings.SailingEnabled && settings.TargetLimit > 25;
            _txtSailingDesc.Text = settings.SailingEnabled
                ? string.Format(L10n.T("充至 {0}% 停，低於 {1}% 才補電（防微充）", "Stop at {0}%, recharge below {1}%"), settings.TargetLimit, settings.SailingLowLimit)
                : L10n.T("已關閉（維持單一上限）", "Off (Single limit)");

            _chkHeat.IsChecked = settings.HeatProtectionEnabled;
            HighlightButtons(_heatButtons, Theme.HeatThresholds, settings.HeatProtectionEnabled ? settings.HeatPauseTempC : -1);

            HighlightButtons(_maintDayButtons, Theme.MaintenanceCycles, settings.CalibrationReminderDays);
            if (daysSinceMaint.HasValue)
            {
                bool due = settings.CalibrationReminderDays > 0 && daysSinceMaint.Value >= settings.CalibrationReminderDays;
                _txtLastMaint.Text = due
                    ? string.Format(L10n.T("已 {0} 天（建議保養）", "{0}d (Due)"), daysSinceMaint.Value)
                    : string.Format(L10n.T("上次：{0} 天前", "Last: {0}d ago"), daysSinceMaint.Value);
                _txtLastMaint.Foreground = due ? Theme.Brush(Theme.AppleAmberHex) : Theme.Brush(Theme.TextMutedHex);
            }
            else
            {
                _txtLastMaint.Text = L10n.T("上次：尚未執行", "Last: Never");
                _txtLastMaint.Foreground = Theme.Brush(Theme.TextMutedHex);
            }
            _btnMaintAction.Content = snap.IsMaintaining ? L10n.T("取消保養", "Cancel") : L10n.T("開始保養", "Calibrate");

            HighlightIndexButtons(_iconStyleButtons, settings.TrayStyle);
            _suppressEvents = false;
        }

        private void HighlightButtons(List<Button> buttons, int[] values, int activeVal)
        {
            for (int i = 0; i < buttons.Count; i++)
            {
                bool active = (values[i] == activeVal);
                buttons[i].Background = active ? Theme.Brush(Theme.AppleBlueHex) : Theme.Brush("#1AFFFFFF");
                buttons[i].Foreground = active ? Brushes.White : Theme.Brush(Theme.TextPrimaryHex);
                buttons[i].BorderBrush = active ? Theme.Brush("#66FFFFFF") : Theme.Brush("#24FFFFFF");
            }
        }

        private void HighlightIndexButtons(List<Button> buttons, int activeIdx)
        {
            for (int i = 0; i < buttons.Count; i++)
            {
                bool active = (i == activeIdx);
                buttons[i].Background = active ? Theme.Brush(Theme.AppleBlueHex) : Theme.Brush("#1AFFFFFF");
                buttons[i].Foreground = active ? Brushes.White : Theme.Brush(Theme.TextPrimaryHex);
                buttons[i].BorderBrush = active ? Theme.Brush("#66FFFFFF") : Theme.Brush("#24FFFFFF");
            }
        }

        private void TriggerSetLimit(int val)
        {
            _lastCommittedLimit = val;
            _txtLimitBig.Text = string.Format("{0}%", val);
            _suppressEvents = true;
            _sliderLimit.Value = val;
            _suppressEvents = false;
            HighlightButtons(_presetButtons, Theme.PresetLimits, val);
            if (LimitSelected != null) LimitSelected(val);
        }

        private void CommitLimitIfChanged()
        {
            int val = (int)Math.Round(_sliderLimit.Value);
            if (val == _lastCommittedLimit) return;
            _lastCommittedLimit = val;
            if (LimitSelected != null) LimitSelected(val);
        }

        private void OnLimitSliderValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_suppressEvents) return;
            int val = (int)Math.Round(_sliderLimit.Value);
            _txtLimitBig.Text = string.Format("{0}%", val);
            HighlightButtons(_presetButtons, Theme.PresetLimits, val);
        }

        private void OnLimitSliderDragCompleted(object sender, DragCompletedEventArgs e)
        {
            _isDraggingLimit = false;
            CommitLimitIfChanged();
        }

        private void OnLimitSliderMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDraggingLimit) CommitLimitIfChanged();
        }

        private void OnLimitSliderKeyUp(object sender, KeyEventArgs e)
        {
            if (IsSliderNavKey(e.Key)) CommitLimitIfChanged();
        }

        private void OnSailingSliderValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_suppressEvents) return;
            _txtSailingVal.Text = string.Format("{0}%", (int)Math.Round(_sliderSailingLow.Value));
        }

        private void CommitSailingIfChanged()
        {
            int val = (int)Math.Round(_sliderSailingLow.Value);
            if (val == _lastCommittedSailingLow) return;
            _lastCommittedSailingLow = val;
            if (SailingChanged != null) SailingChanged(_chkSailing.IsChecked == true, val);
        }

        private void OnSailingSliderKeyUp(object sender, KeyEventArgs e)
        {
            if (IsSliderNavKey(e.Key)) CommitSailingIfChanged();
        }

        private static bool IsSliderNavKey(Key k)
        {
            return k == Key.Left || k == Key.Right || k == Key.Up || k == Key.Down ||
                   k == Key.Home || k == Key.End || k == Key.PageUp || k == Key.PageDown;
        }

        private void OnSailingUiChanged(object sender, RoutedEventArgs e)
        {
            if (_suppressEvents) return;
            int val = (int)Math.Round(_sliderSailingLow.Value);
            _lastCommittedSailingLow = val;
            if (SailingChanged != null) SailingChanged(_chkSailing.IsChecked == true, val);
        }

        private void OnHeatToggleChanged(object sender, RoutedEventArgs e)
        {
            if (_suppressEvents) return;
            int t = _settings != null ? _settings.HeatPauseTempC : 40;
            if (HeatProtectionChanged != null) HeatProtectionChanged(_chkHeat.IsChecked == true, t);
        }

        public void SaveScreenshot(string outPath)
        {
            UpdateLayout();
            double w = ActualWidth > 0 ? ActualWidth : Width;
            double h = ActualHeight > 0 ? ActualHeight : DesiredSize.Height;
            if (w <= 0 || h <= 0) return;

            double pad = 8.0;
            double scale = 2.0;
            int pxW = (int)Math.Ceiling((w + pad * 2.0) * scale);
            int pxH = (int)Math.Ceiling((h + pad * 2.0) * scale);

            DrawingVisual dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                dc.DrawRectangle(Theme.Brush("#0D1117"), null, new Rect(0, 0, w + pad * 2.0, h + pad * 2.0));
                VisualBrush vb = new VisualBrush(this);
                vb.Stretch = Stretch.None;
                dc.DrawRectangle(vb, null, new Rect(pad, pad, w, h));
            }

            RenderTargetBitmap rtb = new RenderTargetBitmap(pxW, pxH, 96.0 * scale, 96.0 * scale, PixelFormats.Pbgra32);
            rtb.Render(dv);

            PngBitmapEncoder enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (FileStream fs = File.Create(outPath))
            {
                enc.Save(fs);
            }
        }

        private void OnWindowDeactivated(object sender, EventArgs e)
        {
            if (SuppressAutoHide) return;
            _lastDeactivatedUtc = DateTime.UtcNow;
            Hide();
        }

        private void OnWindowKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) Hide();
        }

        // ================= UI Factory Helpers =================
        private static Border CreateInnerCard(Thickness padding)
        {
            return new Border
            {
                Background = Theme.Brush(Theme.CardBgHex),
                BorderBrush = Theme.Brush(Theme.CardBorderHex),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(Theme.CornerRadiusCard),
                Padding = padding
            };
        }

        private static TextBlock CreateMetricTitle(string text)
        {
            return new TextBlock { Text = text, FontSize = 10.5, Foreground = Theme.Brush(Theme.TextSecondaryHex), Margin = new Thickness(0, 0, 0, 2) };
        }

        private static TextBlock CreateMetricValue(string text, double size)
        {
            return new TextBlock { Text = text, FontFamily = new FontFamily(Theme.MonoFontFamily), FontSize = size, FontWeight = FontWeights.SemiBold, Foreground = Theme.Brush(Theme.TextPrimaryHex) };
        }

        private static TextBlock CreateMetricSub(string text)
        {
            return new TextBlock { Text = text, FontSize = 10.5, Foreground = Theme.Brush(Theme.TextMutedHex) };
        }

        private static CheckBox CreateToggleCheckBox(string text)
        {
            return new CheckBox { Content = text, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Theme.Brush(Theme.TextPrimaryHex), VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand };
        }

        private static void AddToGrid(Grid grid, UIElement el, int col, int row)
        {
            Grid.SetColumn(el, col);
            Grid.SetRow(el, row);
            grid.Children.Add(el);
        }

        private static Button CreateTabButton(string text)
        {
            Button btn = new Button { Content = text, Height = 26, FontSize = 12, FontWeight = FontWeights.SemiBold, BorderThickness = new Thickness(0), Cursor = Cursors.Hand };
            btn.Template = BuildRoundedButtonTemplate(7, Theme.Brush("#24FFFFFF"), Brushes.White);
            return btn;
        }

        private static Button CreateIconButton(string text, string tooltip)
        {
            Button btn = new Button { Content = text, ToolTip = tooltip, Width = 25, Height = 25, FontSize = 13, Foreground = Theme.Brush(Theme.TextSecondaryHex), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = Cursors.Hand, Margin = new Thickness(2, 0, 0, 0) };
            btn.Template = BuildRoundedButtonTemplate(7, Theme.Brush(Theme.CardHoverHex), Theme.Brush(Theme.TextPrimaryHex));
            return btn;
        }

        private static Button CreatePresetButton(string text, double height)
        {
            Button btn = new Button { Content = text, Height = height, FontSize = 12, FontWeight = FontWeights.SemiBold, Background = Theme.Brush("#1AFFFFFF"), Foreground = Theme.Brush(Theme.TextPrimaryHex), BorderBrush = Theme.Brush("#24FFFFFF"), BorderThickness = new Thickness(1), Cursor = Cursors.Hand };
            btn.Template = BuildRoundedButtonTemplate(8, Theme.Brush("#34FFFFFF"), Brushes.White);
            return btn;
        }

        private static Button CreateActionButton(string text, SolidColorBrush bg, SolidColorBrush hoverBg, SolidColorBrush fg)
        {
            Button btn = new Button { Content = text, Height = 33, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Background = bg, Foreground = fg, BorderBrush = hoverBg, BorderThickness = new Thickness(1), Cursor = Cursors.Hand };
            btn.Template = BuildRoundedButtonTemplate(10, hoverBg, Brushes.White);
            return btn;
        }

        private static ControlTemplate BuildRoundedButtonTemplate(double radius, Brush hoverBg, Brush hoverFg)
        {
            ControlTemplate ct = new ControlTemplate(typeof(Button));
            FrameworkElementFactory bd = new FrameworkElementFactory(typeof(Border), "bd");
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Button.BorderBrushProperty));
            bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Button.BorderThicknessProperty));
            FrameworkElementFactory cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            ct.VisualTree = bd;

            Trigger trHover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            trHover.Setters.Add(new Setter(Border.BackgroundProperty, hoverBg, "bd"));
            trHover.Setters.Add(new Setter(Control.ForegroundProperty, hoverFg));
            ct.Triggers.Add(trHover);
            return ct;
        }

        private static Style BuildAppleSliderStyle(string fillHex)
        {
            string xaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Slider'>" +
                "  <Setter Property='Template'>" +
                "    <Setter.Value>" +
                "      <ControlTemplate TargetType='Slider'>" +
                "        <Grid Height='22' VerticalAlignment='Center'>" +
                "          <Border Height='6' CornerRadius='3' Background='" + Theme.TrackBgHex + "' VerticalAlignment='Center'/>" +
                "          <Track x:Name='PART_Track'>" +
                "            <Track.DecreaseRepeatButton>" +
                "              <RepeatButton Command='Slider.DecreaseLarge'>" +
                "                <RepeatButton.Template>" +
                "                  <ControlTemplate TargetType='RepeatButton'>" +
                "                    <Border Height='6' CornerRadius='3,0,0,3' Background='" + fillHex + "' VerticalAlignment='Center'/>" +
                "                  </ControlTemplate>" +
                "                </RepeatButton.Template>" +
                "              </RepeatButton>" +
                "            </Track.DecreaseRepeatButton>" +
                "            <Track.IncreaseRepeatButton>" +
                "              <RepeatButton Command='Slider.IncreaseLarge'>" +
                "                <RepeatButton.Template>" +
                "                  <ControlTemplate TargetType='RepeatButton'>" +
                "                    <Border Height='18' Background='Transparent'/>" +
                "                  </ControlTemplate>" +
                "                </RepeatButton.Template>" +
                "              </RepeatButton>" +
                "            </Track.IncreaseRepeatButton>" +
                "            <Track.Thumb>" +
                "              <Thumb>" +
                "                <Thumb.Template>" +
                "                  <ControlTemplate TargetType='Thumb'>" +
                "                    <Ellipse Width='17' Height='17' Fill='White' Stroke='#33000000' StrokeThickness='1'>" +
                "                      <Ellipse.Effect>" +
                "                        <DropShadowEffect BlurRadius='6' ShadowDepth='1.5' Opacity='0.45' Color='Black'/>" +
                "                      </Ellipse.Effect>" +
                "                    </Ellipse>" +
                "                  </ControlTemplate>" +
                "                </Thumb.Template>" +
                "              </Thumb>" +
                "            </Track.Thumb>" +
                "          </Track>" +
                "        </Grid>" +
                "      </ControlTemplate>" +
                "    </Setter.Value>" +
                "  </Setter>" +
                "</Style>";
            return (Style)XamlReader.Parse(xaml);
        }
    }
}
