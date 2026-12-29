using System;
using SystemCoreMonitor.Core;
using SystemCoreMonitor.Core.Mvvm;

namespace SystemCoreMonitor.ViewModels
{
    public class SettingsViewModel : ViewModelBase
    {
        private AppConfig _config;

        public AppConfig Config
        {
            get => _config;
            set => SetProperty(ref _config, value);
        }

        public string TitleTheme => LocalizationManager.Get("SettingsThemeTitle");
        public string DescTheme => LocalizationManager.Get("SettingsThemeDesc");
        public string TitleLanguage => LocalizationManager.Get("SettingsLangTitle");
        public string DescLanguage => LocalizationManager.Get("SettingsLangDesc");
        public string TitleInterval => LocalizationManager.Get("SettingsIntervalTitle");
        public string DescInterval => LocalizationManager.Get("SettingsIntervalDesc");
        public string Interval1sText => LocalizationManager.Get("SettingsInterval1s");
        public string Interval2sText => LocalizationManager.Get("SettingsInterval2s");
        public string Interval3sText => LocalizationManager.Get("SettingsInterval3s");
        public string Interval5sText => LocalizationManager.Get("SettingsInterval5s");
        public string Interval10sText => LocalizationManager.Get("SettingsInterval10s");
        public string TitleAccelerators => LocalizationManager.Get("SettingsAccelTitle");
        public string DescAccelerators => LocalizationManager.Get("SettingsAccelDesc");
        public string AccelEnabledText => LocalizationManager.Get("SettingsAccelEnabled");
        public string AccelDisabledText => LocalizationManager.Get("SettingsAccelDisabled");

        public string TitleAutoRam => LocalizationManager.Get("SettingsAutoRamTitle");
        public string DescAutoRam => LocalizationManager.Get("SettingsAutoRamDesc");
        public string AutoRamOffText => LocalizationManager.Get("SettingsAutoRamOff");
        public string AutoRam85Text => LocalizationManager.Get("SettingsAutoRam85");
        public string AutoRam90Text => LocalizationManager.Get("SettingsAutoRam90");
        public string AutoRam95Text => LocalizationManager.Get("SettingsAutoRam95");

        public string TitleRetention => LocalizationManager.Get("SettingsRetentionTitle");
        public string DescRetention => LocalizationManager.Get("SettingsRetentionDesc");
        public string Retention3dText => LocalizationManager.Get("SettingsRetention3d");
        public string Retention7dText => LocalizationManager.Get("SettingsRetention7d");
        public string Retention14dText => LocalizationManager.Get("SettingsRetention14d");
        public string Retention30dText => LocalizationManager.Get("SettingsRetention30d");

        public string TitleWidgets => LocalizationManager.Get("SettingsWidgetsTitle");
        public string DescWidgets => LocalizationManager.Get("SettingsWidgetsDesc");
        public string BtnRegisterWidgetsText => LocalizationManager.Get("BtnRegisterWidgets");
        public string BtnUnregisterWidgetsText => LocalizationManager.Get("BtnUnregisterWidgets");
        public string BtnOpenWidgetsBoardText => LocalizationManager.Get("BtnOpenWidgetsBoard");

        // Mini Widget & Tray Customization
        public string TitleMiniWidget => LocalizationManager.Get("SettingsMiniWidgetTitle");
        public string DescMiniWidget => LocalizationManager.Get("SettingsMiniWidgetDesc");
        public string TrayClickLabel => LocalizationManager.Get("SettingsTrayClickLabel");
        public string TrayClickWidgetText => LocalizationManager.Get("SettingsTrayClickWidget");
        public string TrayClickDashboardText => LocalizationManager.Get("SettingsTrayClickDashboard");
        public string WidgetLayoutLabel => LocalizationManager.Get("SettingsWidgetLayoutLabel");
        public string WidgetLayoutAutoText => LocalizationManager.Get("WidgetLayoutAuto");
        public string WidgetLayoutHorizontalText => LocalizationManager.Get("WidgetLayoutHorizontal");
        public string WidgetLayoutGridText => LocalizationManager.Get("WidgetLayoutGrid");
        public string WidgetLayoutVerticalText => LocalizationManager.Get("WidgetLayoutVertical");
        public string WidgetMetricsLabel => LocalizationManager.Get("SettingsWidgetMetricsLabel");
        public string WidgetMetricNetText => LocalizationManager.Get("WidgetMetricNetLabel");
        public string WidgetMetricDiskText => LocalizationManager.Get("WidgetMetricDiskLabel");
        public string WidgetMetricAiText => LocalizationManager.Get("WidgetMetricAiLabel");
        public string WidgetBehaviorLabel => LocalizationManager.Get("SettingsWidgetBehaviorLabel");
        public string WidgetAutoHideText => LocalizationManager.Get("WidgetAutoHide");
        public string WidgetPinnedText => LocalizationManager.Get("SettingsWidgetPinned");

        public bool IsTrayClickWidget => string.Equals(Config.TrayClickAction, "Widget", StringComparison.OrdinalIgnoreCase);
        public bool IsTrayClickDashboard => !IsTrayClickWidget;
        public bool IsWidgetLayoutAuto => string.IsNullOrEmpty(Config.WidgetLayout) || Config.WidgetLayout == "Auto";
        public bool IsWidgetLayoutHorizontal => Config.WidgetLayout == "Horizontal";
        public bool IsWidgetLayoutGrid => Config.WidgetLayout == "Grid";
        public bool IsWidgetLayoutVertical => Config.WidgetLayout == "Vertical";
        public bool WidgetShowCpu => Config.WidgetShowCpu;
        public bool WidgetShowRam => Config.WidgetShowRam;
        public bool WidgetShowGpu => Config.WidgetShowGpu;
        public bool WidgetShowNpu => Config.WidgetShowNpu;
        public bool WidgetShowNet => Config.WidgetShowNet;
        public bool WidgetShowDisk => Config.WidgetShowDisk;
        public bool WidgetShowAiAgents => Config.WidgetShowAiAgents;
        public bool WidgetAutoHide => Config.WidgetAutoHide;
        public bool WidgetPinned => Config.WidgetPinned;
        public bool IsWidgetOpacity80 => Math.Abs(Config.WidgetOpacity - 0.80) < 0.05;
        public bool IsWidgetOpacity90 => Math.Abs(Config.WidgetOpacity - 0.90) < 0.05;
        public bool IsWidgetOpacity100 => Config.WidgetOpacity >= 0.96;

        public string TitleBehavior => LocalizationManager.Get("SettingsBehaviorTitle");
        public string DescBehavior => LocalizationManager.Get("SettingsBehaviorDesc");
        public string MinToTrayText => LocalizationManager.Get("SettingsMinToTray");
        public string CloseToTrayText => LocalizationManager.Get("SettingsCloseToTray");
        public string RunAtStartupText => LocalizationManager.Get("SettingsRunAtStartup");

        private bool _isWidgetsRegistered;
        public bool IsWidgetsRegistered
        {
            get => _isWidgetsRegistered;
            set => SetProperty(ref _isWidgetsRegistered, value);
        }
        public string WidgetsStatusDisplay => IsWidgetsRegistered
            ? LocalizationManager.Get("WidgetsStatusRegistered")
            : LocalizationManager.Get("WidgetsStatusNotRegistered");

        public string CurrentTheme => Config.Theme;
        public string CurrentLanguage => Config.Language;
        public int CurrentInterval => Config.RefreshIntervalSeconds;
        public bool IsInterval1s => Config.RefreshIntervalSeconds == 1;
        public bool IsInterval3s => Config.RefreshIntervalSeconds == 3;
        public bool IsInterval5s => Config.RefreshIntervalSeconds == 5;
        public bool IsInterval10s => Config.RefreshIntervalSeconds == 10;
        public bool EnableAcceleratorsMonitoring => Config.EnableAcceleratorsMonitoring;
        public bool MinimizeToTray => Config.MinimizeToTray;
        public bool CloseToTray => Config.CloseToTray;
        public bool RunAtStartup => Config.RunAtStartup;

        public int CurrentAutoRamThreshold => Config.AutoOptimizeRamThresholdPercent;
        public bool IsAutoRamOff => Config.AutoOptimizeRamThresholdPercent <= 0;
        public bool IsAutoRam85 => Config.AutoOptimizeRamThresholdPercent == 85;
        public bool IsAutoRam90 => Config.AutoOptimizeRamThresholdPercent == 90;
        public bool IsAutoRam95 => Config.AutoOptimizeRamThresholdPercent == 95;

        public int CurrentRetention => Config.TranscriptRetentionDays;
        public bool IsRetention3d => Config.TranscriptRetentionDays == 3;
        public bool IsRetention7d => Config.TranscriptRetentionDays == 7;
        public bool IsRetention14d => Config.TranscriptRetentionDays == 14;
        public bool IsRetention30d => Config.TranscriptRetentionDays == 30;

        public RelayCommand<string> SetThemeCommand { get; }
        public RelayCommand<string> SetLanguageCommand { get; }
        public RelayCommand<object> SetIntervalCommand { get; }
        public RelayCommand<object> SetAutoRamThresholdCommand { get; }
        public RelayCommand<object> SetRetentionCommand { get; }
        public RelayCommand EnableAcceleratorsCommand { get; }
        public RelayCommand DisableAcceleratorsCommand { get; }
        public RelayCommand ToggleMinimizeToTrayCommand { get; }
        public RelayCommand ToggleCloseToTrayCommand { get; }
        public RelayCommand ToggleRunAtStartupCommand { get; }
        public RelayCommand<string> SetTrayClickActionCommand { get; }
        public RelayCommand<string> SetWidgetLayoutCommand { get; }
        public RelayCommand<string> ToggleWidgetMetricCommand { get; }
        public RelayCommand ToggleWidgetAutoHideCommand { get; }
        public RelayCommand ToggleWidgetPinnedCommand { get; }
        public RelayCommand<string> SetWidgetOpacityCommand { get; }
        public AsyncRelayCommand RegisterWidgetsCommand { get; }
        public AsyncRelayCommand UnregisterWidgetsCommand { get; }
        public RelayCommand OpenWidgetsBoardCommand { get; }

        public event Action<string>? ThemeChanged;
        public event Action<string>? LanguageChanged;
        public event Action<bool>? AcceleratorsMonitoringChanged;
        public event Action<int>? IntervalChanged;
        public event Action<int>? AutoRamThresholdChanged;
        public event Action<int>? RetentionChanged;
        public event Action<bool, bool, bool>? BehaviorChanged;
        public event Action<AppConfig>? WidgetConfigChanged;
        public event Action<string, Models.NotificationType>? ShowToastRequested;

        public SettingsViewModel()
        {
            _config = ConfigManager.Load();
            LocalizationManager.LanguageChanged += () => OnPropertyChanged(string.Empty);

            SetThemeCommand = new RelayCommand<string>(theme =>
            {
                if (string.IsNullOrEmpty(theme)) return;
                Config.Theme = theme;
                ConfigManager.Save(Config);
                ThemeChanged?.Invoke(theme);
                OnPropertyChanged(nameof(Config));
                OnPropertyChanged(nameof(CurrentTheme));
            });

            SetLanguageCommand = new RelayCommand<string>(lang =>
            {
                if (string.IsNullOrEmpty(lang)) return;
                Config.Language = lang;
                ConfigManager.Save(Config);
                LocalizationManager.CurrentLanguage = lang;
                LanguageChanged?.Invoke(lang);
                OnPropertyChanged(nameof(Config));
                OnPropertyChanged(nameof(CurrentLanguage));
            });

            SetIntervalCommand = new RelayCommand<object>(param =>
            {
                int sec = 0;
                if (param is int i) sec = i;
                else if (param != null && int.TryParse(param.ToString(), out int parsed)) sec = parsed;

                if (sec <= 0) return;
                Config.RefreshIntervalSeconds = sec;
                ConfigManager.Save(Config);
                IntervalChanged?.Invoke(sec);
                OnPropertyChanged(nameof(Config));
                OnPropertyChanged(nameof(CurrentInterval));
                OnPropertyChanged(nameof(IsInterval1s));
                OnPropertyChanged(nameof(IsInterval3s));
                OnPropertyChanged(nameof(IsInterval5s));
                OnPropertyChanged(nameof(IsInterval10s));
            });

            SetRetentionCommand = new RelayCommand<object>(param =>
            {
                int days = 0;
                if (param is int d) days = d;
                else if (param != null && int.TryParse(param.ToString(), out int parsed)) days = parsed;

                if (days <= 0) return;
                Config.TranscriptRetentionDays = days;
                ConfigManager.Save(Config);
                RetentionChanged?.Invoke(days);
                OnPropertyChanged(nameof(Config));
                OnPropertyChanged(nameof(CurrentRetention));
                OnPropertyChanged(nameof(IsRetention3d));
                OnPropertyChanged(nameof(IsRetention7d));
                OnPropertyChanged(nameof(IsRetention14d));
                OnPropertyChanged(nameof(IsRetention30d));
            });

            SetAutoRamThresholdCommand = new RelayCommand<object>(param =>
            {
                int threshold = 0;
                if (param is int t) threshold = t;
                else if (param != null && int.TryParse(param.ToString(), out int parsed)) threshold = parsed;

                if (threshold < 0) threshold = 0;
                Config.AutoOptimizeRamThresholdPercent = threshold;
                ConfigManager.Save(Config);
                AutoRamThresholdChanged?.Invoke(threshold);
                OnPropertyChanged(nameof(Config));
                OnPropertyChanged(nameof(CurrentAutoRamThreshold));
                OnPropertyChanged(nameof(IsAutoRamOff));
                OnPropertyChanged(nameof(IsAutoRam85));
                OnPropertyChanged(nameof(IsAutoRam90));
                OnPropertyChanged(nameof(IsAutoRam95));
            });

            EnableAcceleratorsCommand = new RelayCommand(() => SetAcceleratorsMonitoring(true));
            DisableAcceleratorsCommand = new RelayCommand(() => SetAcceleratorsMonitoring(false));

            ToggleMinimizeToTrayCommand = new RelayCommand(() =>
            {
                Config.MinimizeToTray = !Config.MinimizeToTray;
                SaveAndNotifyBehavior(nameof(MinimizeToTray));
            });

            ToggleCloseToTrayCommand = new RelayCommand(() =>
            {
                Config.CloseToTray = !Config.CloseToTray;
                SaveAndNotifyBehavior(nameof(CloseToTray));
            });

            ToggleRunAtStartupCommand = new RelayCommand(() =>
            {
                Config.RunAtStartup = !Config.RunAtStartup;
                SaveAndNotifyBehavior(nameof(RunAtStartup));
            });

            SetTrayClickActionCommand = new RelayCommand<string>(action =>
            {
                if (string.IsNullOrEmpty(action)) return;
                Config.TrayClickAction = action;
                SaveAndNotifyWidgetConfig();
            });

            SetWidgetLayoutCommand = new RelayCommand<string>(layout =>
            {
                if (string.IsNullOrEmpty(layout)) return;
                Config.WidgetLayout = layout;
                SaveAndNotifyWidgetConfig();
            });

            ToggleWidgetMetricCommand = new RelayCommand<string>(metric =>
            {
                switch (metric)
                {
                    case "Cpu": Config.WidgetShowCpu = !Config.WidgetShowCpu; break;
                    case "Ram": Config.WidgetShowRam = !Config.WidgetShowRam; break;
                    case "Gpu": Config.WidgetShowGpu = !Config.WidgetShowGpu; break;
                    case "Npu": Config.WidgetShowNpu = !Config.WidgetShowNpu; break;
                    case "Net": Config.WidgetShowNet = !Config.WidgetShowNet; break;
                    case "Disk": Config.WidgetShowDisk = !Config.WidgetShowDisk; break;
                    case "AiAgents": Config.WidgetShowAiAgents = !Config.WidgetShowAiAgents; break;
                }
                SaveAndNotifyWidgetConfig();
            });

            ToggleWidgetAutoHideCommand = new RelayCommand(() =>
            {
                Config.WidgetAutoHide = !Config.WidgetAutoHide;
                SaveAndNotifyWidgetConfig();
            });

            ToggleWidgetPinnedCommand = new RelayCommand(() =>
            {
                Config.WidgetPinned = !Config.WidgetPinned;
                SaveAndNotifyWidgetConfig();
            });

            SetWidgetOpacityCommand = new RelayCommand<string>(val =>
            {
                if (double.TryParse(val, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double op))
                {
                    Config.WidgetOpacity = Math.Clamp(op, 0.75, 1.0);
                    SaveAndNotifyWidgetConfig();
                }
            });

            RegisterWidgetsCommand = new AsyncRelayCommand(async () =>
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
                var res = await System.Threading.Tasks.Task.Run(() => Widgets.WidgetRegistrationManager.RegisterPackage(baseDir));
                CheckWidgetStatus();
                if (res.Success)
                {
                    ShowToastRequested?.Invoke(LocalizationManager.Get("ToastWidgetsRegistered"), Models.NotificationType.Success);
                }
                else
                {
                    string err = string.Format(LocalizationManager.Get("ToastWidgetsFailed"), res.Message);
                    ShowToastRequested?.Invoke(err, Models.NotificationType.Error);
                }
            });

            UnregisterWidgetsCommand = new AsyncRelayCommand(async () =>
            {
                var res = await System.Threading.Tasks.Task.Run(() => Widgets.WidgetRegistrationManager.UnregisterPackage());
                CheckWidgetStatus();
                ShowToastRequested?.Invoke(LocalizationManager.Get("ToastWidgetsUnregistered"), Models.NotificationType.Info);
            });

            OpenWidgetsBoardCommand = new RelayCommand(() =>
            {
                Widgets.WidgetRegistrationManager.OpenWidgetsBoard();
            });

            System.Threading.Tasks.Task.Run(() => CheckWidgetStatus());
        }

        public void CheckWidgetStatus()
        {
            try
            {
                bool reg = Widgets.WidgetRegistrationManager.IsPackageRegistered();
                IsWidgetsRegistered = reg;
                OnPropertyChanged(nameof(IsWidgetsRegistered));
                OnPropertyChanged(nameof(WidgetsStatusDisplay));
            }
            catch { }
        }

        private void SetAcceleratorsMonitoring(bool enabled)
        {
            Config.EnableAcceleratorsMonitoring = enabled;
            ConfigManager.Save(Config);
            AcceleratorsMonitoringChanged?.Invoke(enabled);
            OnPropertyChanged(nameof(Config));
            OnPropertyChanged(nameof(EnableAcceleratorsMonitoring));
        }

        private void SaveAndNotifyBehavior(string propertyName)
        {
            ConfigManager.Save(Config);
            OnPropertyChanged(nameof(Config));
            OnPropertyChanged(propertyName);
            BehaviorChanged?.Invoke(Config.MinimizeToTray, Config.CloseToTray, Config.RunAtStartup);
        }

        public void ReloadWidgetState(AppConfig updated)
        {
            _config = updated;
            NotifyAllWidgetProperties();
        }

        private void SaveAndNotifyWidgetConfig()
        {
            ConfigManager.Save(Config);
            NotifyAllWidgetProperties();
            WidgetConfigChanged?.Invoke(Config);
        }

        private void NotifyAllWidgetProperties()
        {
            OnPropertyChanged(nameof(Config));
            OnPropertyChanged(nameof(IsTrayClickWidget));
            OnPropertyChanged(nameof(IsTrayClickDashboard));
            OnPropertyChanged(nameof(IsWidgetLayoutAuto));
            OnPropertyChanged(nameof(IsWidgetLayoutHorizontal));
            OnPropertyChanged(nameof(IsWidgetLayoutGrid));
            OnPropertyChanged(nameof(IsWidgetLayoutVertical));
            OnPropertyChanged(nameof(WidgetShowCpu));
            OnPropertyChanged(nameof(WidgetShowRam));
            OnPropertyChanged(nameof(WidgetShowGpu));
            OnPropertyChanged(nameof(WidgetShowNpu));
            OnPropertyChanged(nameof(WidgetShowNet));
            OnPropertyChanged(nameof(WidgetShowDisk));
            OnPropertyChanged(nameof(WidgetShowAiAgents));
            OnPropertyChanged(nameof(WidgetAutoHide));
            OnPropertyChanged(nameof(WidgetPinned));
            OnPropertyChanged(nameof(IsWidgetOpacity80));
            OnPropertyChanged(nameof(IsWidgetOpacity90));
            OnPropertyChanged(nameof(IsWidgetOpacity100));
        }
    }
}