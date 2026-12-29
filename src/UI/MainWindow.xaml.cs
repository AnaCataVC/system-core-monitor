using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SystemCoreMonitor.Core;
using SystemCoreMonitor.Models;
using SystemCoreMonitor.Modules;
using SystemCoreMonitor.ViewModels;

namespace SystemCoreMonitor.UI
{
    public partial class MainWindow : Window
    {
        private readonly MainViewModel _viewModel;
        private readonly CpuCollector _cpu = new();
        private readonly GpuCollector _gpu = new();
        private readonly NpuCollector _npu = new();
        private readonly WindowsAcceleratorEngine _accelEngine = new();
        private readonly MemoryCollector _mem = new();
        private readonly DiskCollector _disk = new();
        private readonly NetworkCollector _net = new();
        private readonly HardwareCollector _hw = new();
        private readonly ProcessCollector _proc = new();
        private readonly AiAgentCollector _ai = new();
        private readonly ServiceCollector _svc = new();
        private readonly StartupCollector _startup = new();

        private readonly DispatcherTimer _timer = new();
        private readonly TrayManager _trayManager = new();
        private WidgetFlyoutWindow? _widgetFlyout;
        private AppConfig _config = new();
        private DispatcherTimer? _toastTimer;

        private static readonly TimeSpan AutoRamCooldown = TimeSpan.FromMinutes(5);
        private DateTime _lastAutoRamOptimizeUtc = DateTime.MinValue;

        private bool _isClosing = false;
        private bool _isSampling = false;
        private bool _resampleRequested = false;
        private bool _isPinnedTop = false;

        public MainWindow()
        {
            InitializeComponent();

            _viewModel = new MainViewModel();
            DataContext = _viewModel;

            _config = ConfigManager.Load();
            App.SetTheme(_config.Theme);
            LocalizationManager.CurrentLanguage = _config.Language;

            WireViewModelEvents();

            Loaded += MainWindow_Loaded;
            Closing += MainWindow_Closing;

            // Hidden ticks skip the per-tab work, so refresh as soon as something becomes visible again.
            IsVisibleChanged += (s, e) => { if (IsVisible) _ = SampleTelemetryTickAsync(); };
            StateChanged += (s, e) => { if (WindowState != WindowState.Minimized) _ = SampleTelemetryTickAsync(); };
            _viewModel.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(MainViewModel.CurrentViewModel)) _ = SampleTelemetryTickAsync();
            };

            _timer.Interval = TimeSpan.FromSeconds(Math.Max(1, _config.RefreshIntervalSeconds));
            _timer.Tick += async (s, e) => await SampleTelemetryTickAsync();
        }

        private void WireViewModelEvents()
        {
            _viewModel.Dashboard.ShowToastRequested += (msg, type) => ShowToast(msg, type);
            _viewModel.Dashboard.ShowProgressRequested += msg => ShowToast(msg, NotificationType.InProgress);
            _viewModel.Dashboard.CopySnapshotRequested += CaptureAndCopySnapshotAsync;
            _viewModel.Dashboard.RefreshTelemetryRequested += () => SampleTelemetryTickAsync();

            _viewModel.Processes.ShowToastRequested += (msg, type) => ShowToast(msg, type);
            _viewModel.Processes.RefreshTelemetryRequested += () => SampleTelemetryTickAsync();

            _viewModel.AiAgents.ShowToastRequested += (msg, type) => ShowToast(msg, type);
            _viewModel.AiAgents.ShowProgressRequested += msg => ShowToast(msg, NotificationType.InProgress);

            _viewModel.Storage.ShowToastRequested += (msg, type) => ShowToast(msg, type);
            _viewModel.Storage.ShowProgressRequested += msg => ShowToast(msg, NotificationType.InProgress);
            _viewModel.Storage.RefreshRequested += async () =>
            {
                var freshDrives = await Task.Run(() => _disk.Sample(forceRefresh: true));
                _viewModel.Storage.UpdateDrives(freshDrives);
            };

            _viewModel.Services.ShowToastRequested += (msg, type) => ShowToast(msg, type);
            _viewModel.Startup.ShowToastRequested += (msg, type) => ShowToast(msg, type);
            _viewModel.Settings.ShowToastRequested += (msg, type) => ShowToast(msg, type);

            _viewModel.Settings.ThemeChanged += theme =>
            {
                App.SetTheme(theme);
                _widgetFlyout?.RefreshTheme();
                string themeLabel = theme switch
                {
                    "Light" => "Pastel Light",
                    "Neon" => "Cyber Neon",
                    "Rose" => "Sakura Rose",
                    _ => "Pastel Dark"
                };
                bool isEs = LocalizationManager.CurrentLanguage == "es";
                ShowToast(isEs ? $"Tema visual aplicado: {themeLabel}" : $"Visual theme applied: {themeLabel}", NotificationType.Success);
            };
            _viewModel.Settings.LanguageChanged += lang =>
            {
                LocalizationManager.CurrentLanguage = lang;
                ApplyMainChromeLocalization();
                _widgetFlyout?.ApplyLocalization();
                ShowToast(lang == "es" ? "Idioma cambiado a Español" : "Language set to English", NotificationType.Info);
            };

            _viewModel.Settings.BehaviorChanged += (minToTray, closeToTray, runAtStartup) =>
            {
                _config.MinimizeToTray = minToTray;
                _config.CloseToTray = closeToTray;
                _config.RunAtStartup = runAtStartup;
                SyncTrayMenuCheckStates();
            };

            _viewModel.Accelerators.IsEnabled = _config.EnableAcceleratorsMonitoring;
            _viewModel.SetAcceleratorsVisibility(_config.EnableAcceleratorsMonitoring);
            _viewModel.Settings.AcceleratorsMonitoringChanged += enabled =>
            {
                _config.EnableAcceleratorsMonitoring = enabled;
                _viewModel.Accelerators.IsEnabled = enabled;
                _viewModel.SetAcceleratorsVisibility(enabled);
                if (!enabled)
                {
                    _viewModel.Accelerators.Update(
                        new GpuMetric { Name = "Monitoreo Desactivado", Vendor = "Desactivado en Configuración" },
                        new NpuMetric { Status = "Disabled", Name = "Monitoreo desactivado" });
                    TxtWidgetGpu.Text = "Off";
                    ProgressWidgetGpu.Value = 0;
                }
                _widgetFlyout?.UpdateConfig(_config);
                ShowToast(enabled 
                    ? (LocalizationManager.CurrentLanguage == "es" ? "Monitoreo de aceleradores activado" : "Accelerators monitoring enabled") 
                    : (LocalizationManager.CurrentLanguage == "es" ? "Monitoreo de aceleradores desactivado" : "Accelerators monitoring disabled"), 
                    NotificationType.Info);
            };

            _viewModel.Settings.IntervalChanged += sec =>
            {
                _config.RefreshIntervalSeconds = sec;
                _timer.Interval = TimeSpan.FromSeconds(Math.Max(1, sec));
                ApplyMainChromeLocalization();
                bool isEs = LocalizationManager.CurrentLanguage == "es";
                string msg = isEs
                    ? $"Frecuencia de telemetría: cada {sec} segundo{(sec == 1 ? "" : "s")}"
                    : $"Telemetry sampling rate: every {sec} second{(sec == 1 ? "" : "s")}";
                ShowToast(msg, NotificationType.Info);
            };

            _viewModel.Settings.RetentionChanged += days =>
            {
                _config.TranscriptRetentionDays = days;
                _viewModel.AiAgents.RefreshRetentionDisplay();
                bool isEs = LocalizationManager.CurrentLanguage == "es";
                string msg = isEs
                    ? $"Periodo de retención IA: {days} días"
                    : $"AI transcript retention period: {days} days";
                ShowToast(msg, NotificationType.Info);
            };

            _viewModel.Settings.AutoRamThresholdChanged += threshold =>
            {
                _config.AutoOptimizeRamThresholdPercent = threshold;
                bool isEs = LocalizationManager.CurrentLanguage == "es";
                string msg = threshold <= 0
                    ? (isEs ? "Auto-optimización de RAM desactivada" : "Automatic RAM optimization disabled")
                    : (isEs ? $"Auto-optimización de RAM activada al superar {threshold}%" : $"Automatic RAM optimization enabled above {threshold}%");
                ShowToast(msg, NotificationType.Info);
            };

            _viewModel.Settings.WidgetConfigChanged += cfg =>
            {
                _config = cfg;
                _widgetFlyout?.UpdateConfig(cfg);
            };
        }

        private async Task<bool> CaptureAndCopySnapshotAsync()
        {
            try
            {
                var dash = _viewModel.Dashboard;
                var hw = await Task.Run(() => _hw.Sample());
                var procs = _viewModel.Processes.Processes.Count > 0
                    ? new List<ProcessMetric>(_viewModel.Processes.Processes)
                    : await Task.Run(() => _proc.Sample(30, _cachedTotalRamGB));
                var svc = _viewModel.Services.Metric.TotalServices > 0
                    ? _viewModel.Services.Metric
                    : await Task.Run(() => _svc.Sample());

                bool copied = false;
                await Dispatcher.InvokeAsync(() =>
                {
                    copied = SnapshotExporter.CopySnapshotToClipboard(
                        dash.Cpu,
                        dash.Gpu,
                        dash.Npu,
                        dash.Memory,
                        dash.Drives,
                        dash.Network,
                        hw,
                        procs,
                        svc);
                });
                return copied;
            }
            catch (Exception ex)
            {
                CrashLogger.LogException("MainWindow.CaptureAndCopySnapshotAsync", ex, false);
                return false;
            }
        }

        private void ApplyMainChromeLocalization()
        {
            TxtStatusNotification.Text = string.Format(LocalizationManager.Get("FooterTelemetryStatus"), _config.RefreshIntervalSeconds);
            TxtFooterRight.Text = LocalizationManager.Get("FooterModeLabel");

            BtnPinTop.ToolTip = LocalizationManager.Get(_isPinnedTop ? "Unpin" : "PinAlwaysOnTop");
            BtnMinimize.ToolTip = LocalizationManager.Get("Minimize");
            BtnMaximize.ToolTip = LocalizationManager.Get("Maximize");
            BtnClose.ToolTip = LocalizationManager.Get("Close");

            MenuWidgetRestore.Header = LocalizationManager.Get("WidgetRestore");
            MenuWidgetSnap.Header = LocalizationManager.Get("WidgetSnap");
            MenuWidgetPin.Header = LocalizationManager.Get("WidgetPin");
            MenuWidgetClose.Header = LocalizationManager.Get("WidgetClose");
            BtnWidgetPin.ToolTip = LocalizationManager.Get("WidgetPin");
            BtnWidgetExpand.ToolTip = LocalizationManager.Get("WidgetRestore");
            BtnWidgetClose.ToolTip = LocalizationManager.Get("Close");

            if (FindResource("TrayContextMenu") is System.Windows.Controls.ContextMenu menu)
            {
                foreach (var item in menu.Items)
                {
                    if (item is not System.Windows.Controls.MenuItem mi) continue;
                    switch (mi.Name)
                    {
                        case "TrayMenuOpen": mi.Header = LocalizationManager.Get("TrayOpen"); break;
                        case "TrayMenuPower":
                            mi.Header = LocalizationManager.Get("TrayPower");
                            foreach (var sub in mi.Items)
                            {
                                if (sub is not System.Windows.Controls.MenuItem sm) continue;
                                if (sm.Name == "TrayMenuPlanSaver") sm.Header = LocalizationManager.Get("TrayPlanSaver");
                                else if (sm.Name == "TrayMenuPlanBalanced") sm.Header = LocalizationManager.Get("TrayPlanBalanced");
                                else if (sm.Name == "TrayMenuPlanHighPerf") sm.Header = LocalizationManager.Get("TrayPlanHighPerf");
                            }
                            break;
                        case "TrayMenuOptimize": mi.Header = LocalizationManager.Get("TrayOptimize"); break;
                        case "TrayMenuCleanTemp": mi.Header = LocalizationManager.Get("TrayCleanTemp"); break;
                        case "TrayMenuFlushDns": mi.Header = LocalizationManager.Get("TrayFlushDns"); break;
                        case "TrayMenuViewModes":
                            mi.Header = LocalizationManager.Get("TrayViewModes");
                            foreach (var sub in mi.Items)
                            {
                                if (sub is not System.Windows.Controls.MenuItem sm) continue;
                                if (sm.Name == "TrayMenuViewFull") sm.Header = LocalizationManager.Get("TrayViewFull");
                                else if (sm.Name == "TrayMenuViewWidget") sm.Header = LocalizationManager.Get("TrayViewWidget");
                            }
                            break;
                        case "TrayMenuSettings":
                            mi.Header = LocalizationManager.Get("TraySettings");
                            foreach (var sub in mi.Items)
                            {
                                if (sub is not System.Windows.Controls.MenuItem sm) continue;
                                if (sm.Name == "TrayMenuMinToTray") sm.Header = LocalizationManager.Get("SettingsMinToTray");
                                else if (sm.Name == "TrayMenuCloseToTray") sm.Header = LocalizationManager.Get("SettingsCloseToTray");
                                else if (sm.Name == "TrayMenuRunAtStartup") sm.Header = LocalizationManager.Get("SettingsRunAtStartup");
                                else if (sm.Name == "TrayMenuAlwaysOnTop") sm.Header = LocalizationManager.Get("SettingsAlwaysOnTop");
                            }
                            break;
                        case "TrayMenuTools":
                            mi.Header = LocalizationManager.Get("TrayTools");
                            foreach (var sub in mi.Items)
                            {
                                if (sub is not System.Windows.Controls.MenuItem sm) continue;
                                if (sm.Name == "TrayMenuTaskMgr") sm.Header = LocalizationManager.Get("TrayTaskMgr");
                                else if (sm.Name == "TrayMenuResMon") sm.Header = LocalizationManager.Get("TrayResMon");
                                else if (sm.Name == "TrayMenuServices") sm.Header = LocalizationManager.Get("TrayServices");
                            }
                            break;
                        case "TrayMenuExit": mi.Header = LocalizationManager.Get("TrayExit"); break;
                    }
                }
            }
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            InitHwndHooks();
            InitWidgetFlyout();
            InitAppBranding();
            InitTray();
            SyncTrayMenuCheckStates();
            ApplyMainChromeLocalization();

            _timer.Start();
            _ = SampleTelemetryTickAsync();
            _ = ScanBloatInitialAsync();
        }

        private void InitWidgetFlyout()
        {
            if (_widgetFlyout != null) return;
            _widgetFlyout = new WidgetFlyoutWindow(_config);
            _widgetFlyout.OpenDashboardRequested += () => TrayMenuRestore_Click(this, new RoutedEventArgs());
            _widgetFlyout.OpenSettingsRequested += () =>
            {
                TrayMenuRestore_Click(this, new RoutedEventArgs());
                _viewModel.NavigateCommand.Execute(typeof(SettingsViewModel));
            };
            _widgetFlyout.OptimizeRamRequested += () => _viewModel.Dashboard.OptimizeMemoryCommand.Execute(null);
            _widgetFlyout.ConfigChanged += cfg =>
            {
                _config = cfg;
                _viewModel.Settings.ReloadWidgetState(cfg);
            };
        }

        private async Task ScanBloatInitialAsync()
        {
            try
            {
                // Skip slow WinSxS directory walk on initial launch; full scan runs on manual user action
                var bloat = await Task.Run(() => BloatDetector.Scan(includeComponentStore: false));
                _viewModel.Storage.UpdateBloat(bloat);
            }
            catch (Exception ex)
            {
                CrashLogger.LogException("MainWindow.ScanBloatInitialAsync", ex, false);
            }
        }

        private void InitHwndHooks()
        {
            var helper = new WindowInteropHelper(this);
            var source = HwndSource.FromHwnd(helper.Handle);
            source?.AddHook(WndProc);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_GETMINMAXINFO)
            {
                WmGetMinMaxInfo(hwnd, lParam);
                handled = true;
            }
            else if (msg == NativeMethods.WM_TRAYICON)
            {
                int mouseMsg = (int)(lParam.ToInt64() & 0xFFFF);
                if (mouseMsg == 0x0202) // WM_LBUTTONUP
                {
                    if (string.Equals(_config.TrayClickAction, "Widget", StringComparison.OrdinalIgnoreCase))
                    {
                        InitWidgetFlyout();
                        _widgetFlyout?.ToggleNearTray();
                    }
                    else
                    {
                        TrayMenuRestore_Click(this, new RoutedEventArgs());
                    }
                    handled = true;
                }
                else if (mouseMsg == 0x0203) // WM_LBUTTONDBLCLK
                {
                    TrayMenuRestore_Click(this, new RoutedEventArgs());
                    handled = true;
                }
                else if (mouseMsg == 0x0205 || mouseMsg == 0x007B) // WM_RBUTTONUP or WM_CONTEXTMENU
                {
                    SyncTrayMenuCheckStates();
                    if (FindResource("TrayContextMenu") is System.Windows.Controls.ContextMenu menu)
                    {
                        menu.IsOpen = true;
                    }
                    handled = true;
                }
            }
            return IntPtr.Zero;
        }

        private static void WmGetMinMaxInfo(IntPtr hwnd, IntPtr lParam)
        {
            var mmi = Marshal.PtrToStructure<NativeMethods.MINMAXINFO>(lParam);
            IntPtr monitor = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
            if (monitor != IntPtr.Zero)
            {
                var mi = new NativeMethods.MONITORINFO { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>() };
                if (NativeMethods.GetMonitorInfo(monitor, ref mi))
                {
                    mmi.ptMaxPosition.X = Math.Abs(mi.rcWork.Left - mi.rcMonitor.Left);
                    mmi.ptMaxPosition.Y = Math.Abs(mi.rcWork.Top - mi.rcMonitor.Top);
                    mmi.ptMaxSize.X = Math.Abs(mi.rcWork.Right - mi.rcWork.Left);
                    mmi.ptMaxSize.Y = Math.Abs(mi.rcWork.Bottom - mi.rcWork.Top);
                }
            }
            Marshal.StructureToPtr(mmi, lParam, true);
        }

        private void InitAppBranding()
        {
            try
            {
                string pngPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "icon.png");
                if (File.Exists(pngPath))
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.UriSource = new Uri(pngPath, UriKind.Absolute);
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.EndInit();
                    bmp.Freeze();
                    ImgAppLogo.Source = bmp;
                    ImgWidgetLogo.Source = bmp;
                    _widgetFlyout?.SetLogo(bmp);
                }
            }
            catch { }

            var hw = _hw.Sample();
            TxtHwSummaryBadge.Text = $"{hw.CpuModel} • {hw.OsName}";
            TxtCpuCoresBadge.Text = $"{Environment.ProcessorCount} Cores";
        }

        private void InitTray()
        {
            var helper = new WindowInteropHelper(this);
            _trayManager.Initialize(helper.Handle, "System Core Monitor");
        }

        private double _cachedTotalRamGB = 16.0;

        private async Task SampleTelemetryTickAsync()
        {
            // A tab switch landing mid-tick must not wait a full interval for its data.
            if (_isSampling) { _resampleRequested = true; return; }
            _isSampling = true;

            try
            {
                bool flyoutVisible = _widgetFlyout?.IsVisible == true;

                // Hidden in the tray: only the tooltip is on screen, so sample just what it shows.
                if ((!IsVisible || WindowState == WindowState.Minimized) && !flyoutVisible)
                {
                    var trayCpu = await Task.Run(() => _cpu.Sample());
                    var trayMem = await Task.Run(() => _mem.Sample());
                    _trayManager.UpdateTooltip($"System Core Monitor\nCPU: {trayCpu.LoadPercent:F0}% | RAM: {trayMem.LoadPercent:F0}% ({trayMem.UsedGB:N1}/{trayMem.TotalGB:N1} GB)");
                    TryTriggerAutoRamOptimization(trayMem);
                    return;
                }

                // Per-tab collectors only run while their tab is on screen; switching tabs triggers a tick.
                var activeTab = _viewModel.CurrentViewModel;

                // 1. Fast telemetry collectors (~15-40ms total)
                var cpuTask = Task.Run(() => _cpu.Sample());
                var memTask = Task.Run(() => _mem.Sample());
                var diskTask = Task.Run(() => _disk.Sample());
                var netTask = Task.Run(() => _net.Sample());
                var procsTask = activeTab == _viewModel.Processes
                    ? Task.Run(() => _proc.Sample(150, _cachedTotalRamGB))
                    : null;

                // 2. Slower background analyzers (AI sessions, accelerators, services, startup)
                bool needsAi = activeTab == _viewModel.AiAgents || (flyoutVisible && _widgetFlyout!.WantsAiAgents);
                var aiTask = needsAi ? Task.Run(() => _ai.Sample()) : null;
                var svcTask = activeTab == _viewModel.Services ? Task.Run(() => _svc.Sample()) : null;
                var startupTask = activeTab == _viewModel.Startup ? Task.Run(() => _startup.Sample()) : null;

                bool needsAccelerators = _config.EnableAcceleratorsMonitoring &&
                    (activeTab == _viewModel.Dashboard || activeTab == _viewModel.Accelerators || _isWidgetMode || (flyoutVisible && _widgetFlyout!.WantsAccelerators));
                var accelTask = needsAccelerators
                    ? Task.Run(() => _accelEngine.SampleAllEngines())
                    : null;

                // Await fast metrics first for instant UI response (<40ms)
                await Task.WhenAll(cpuTask, memTask, diskTask, netTask);

                var cpu = cpuTask.Result;
                var mem = memTask.Result;
                var disk = diskTask.Result;
                var net = netTask.Result;

                if (mem?.TotalGB > 0)
                {
                    _cachedTotalRamGB = mem.TotalGB;
                }

                // Immediately update Processes, Fast Storage & Widgets
                if (procsTask != null)
                {
                    _viewModel.Processes.Update(await procsTask);
                    _viewModel.Processes.UpdateRunaway(_proc.LastRunawayProcesses);
                }
                _viewModel.Storage.UpdateDrives(disk);

                TxtWidgetCpu.Text = $"{cpu.LoadPercent:F0}%";
                ProgressWidgetCpu.Value = cpu.LoadPercent;
                TxtWidgetRam.Text = $"{mem.LoadPercent:F0}%";
                ProgressWidgetRam.Value = mem.LoadPercent;
                TxtWidgetNet.Text = net.DownloadDisplay;

                GpuMetric gpu;
                NpuMetric npu;
                if (accelTask != null)
                {
                    var engineLoads = await accelTask;
                    gpu = _gpu.Sample(engineLoads);
                    npu = _npu.Sample(engineLoads, gpu?.LuidString ?? "");
                }
                else
                {
                    gpu = new GpuMetric { Name = "Monitoreo Desactivado", Vendor = "Desactivado en Configuración" };
                    npu = new NpuMetric { Status = "Disabled", Name = "Monitoreo desactivado" };
                }

                // Dispatch remaining ViewModels
                _viewModel.Dashboard.Update(cpu, mem, disk, net, gpu, npu);
                if (needsAccelerators)
                {
                    _viewModel.Accelerators.Update(gpu, npu);
                }
                AiAgentMetric? aiResult = null;
                if (aiTask != null)
                {
                    aiResult = await aiTask;
                    if (activeTab == _viewModel.AiAgents) _viewModel.AiAgents.Update(aiResult);
                }
                if (svcTask != null) _viewModel.Services.Update(await svcTask);
                if (startupTask != null) _viewModel.Startup.Update(await startupTask);

                _widgetFlyout?.UpdateMetrics(cpu, mem, gpu, npu, net, disk, aiResult);

                TxtWidgetGpu.Text = needsAccelerators ? $"{gpu.LoadPercent:F0}%" : "Off";
                ProgressWidgetGpu.Value = needsAccelerators ? gpu.LoadPercent : 0;

                // Uptime (0ms GetTickCount64 lookup without polling battery state)
                TxtUptime.Text = $"Uptime: {HardwareCollector.GetUptimeDisplay()}";

                string trayGpuText = needsAccelerators ? $" | GPU: {gpu.LoadPercent:F0}%" : "";
                _trayManager.UpdateTooltip($"System Core Monitor\nCPU: {cpu.LoadPercent:F0}% | RAM: {mem.LoadPercent:F0}% ({mem.UsedGB:N1}/{mem.TotalGB:N1} GB){trayGpuText}");
                TryTriggerAutoRamOptimization(mem);
            }
            catch (Exception ex)
            {
                CrashLogger.LogException("MainWindow.SampleTelemetryTickAsync", ex, false);
            }
            finally
            {
                _isSampling = false;
                if (_resampleRequested)
                {
                    _resampleRequested = false;
                    _ = SampleTelemetryTickAsync();
                }
            }
        }

        private void TryTriggerAutoRamOptimization(MemoryMetric? mem)
        {
            int threshold = _config.AutoOptimizeRamThresholdPercent;
            if (threshold <= 0 || mem == null || mem.LoadPercent < threshold) return;
            if (MemoryOptimizer.IsOptimizationRunning) return;
            if (DateTime.UtcNow - _lastAutoRamOptimizeUtc < AutoRamCooldown) return;

            _lastAutoRamOptimizeUtc = DateTime.UtcNow;
            _ = RunAutoRamOptimizationAsync(threshold);
        }

        private async Task RunAutoRamOptimizationAsync(int threshold)
        {
            try
            {
                var res = await Task.Run(() => MemoryOptimizer.OptimizeMemoryDetailed());
                if (res.SkippedBusy) return;

                await SampleTelemetryTickAsync();

                if (IsVisible && WindowState != WindowState.Minimized && res.FreedMB >= 1.0)
                {
                    ShowToast(
                        string.Format(LocalizationManager.Get("ToastMemoryAutoOptimized"),
                            threshold, res.FreedMB, res.BeforeLoadPercent, res.AfterLoadPercent),
                        NotificationType.Success);
                }
            }
            catch (Exception ex)
            {
                CrashLogger.LogException("MainWindow.RunAutoRamOptimizationAsync", ex, false);
            }
        }

        public void ShowToast(string message) => ShowToast(message, NotificationType.Info);

        public void ShowToast(string message, NotificationType type)
        {
            Dispatcher.Invoke(() =>
            {
                // 1. Update footer status text
                TxtStatusNotification.Text = message;

                // 2. Configure prominent floating banner
                ToastStatusText.Text = message;
                _toastTimer?.Stop();

                if (type == NotificationType.InProgress)
                {
                    ToastOverlayBanner.BorderBrush = (Brush)FindResource("AccentCpu");
                    ToastStatusIcon.Fill = (Brush)FindResource("AccentCpu");
                    ToastStatusIcon.Data = (Geometry)FindResource("IconSync");
                }
                else if (type == NotificationType.Success)
                {
                    ToastOverlayBanner.BorderBrush = (Brush)FindResource("StatusOk");
                    ToastStatusIcon.Fill = (Brush)FindResource("StatusOk");
                    ToastStatusIcon.Data = (Geometry)FindResource("IconCheck");
                }
                else if (type == NotificationType.Error)
                {
                    ToastOverlayBanner.BorderBrush = (Brush)FindResource("StatusCrit");
                    ToastStatusIcon.Fill = (Brush)FindResource("StatusCrit");
                    ToastStatusIcon.Data = (Geometry)FindResource("IconClose");
                }
                else if (type == NotificationType.Warning)
                {
                    ToastOverlayBanner.BorderBrush = (Brush)FindResource("StatusWarn");
                    ToastStatusIcon.Fill = (Brush)FindResource("StatusWarn");
                    ToastStatusIcon.Data = (Geometry)FindResource("IconAlert");
                }
                else
                {
                    ToastOverlayBanner.BorderBrush = (Brush)FindResource("AccentCpu");
                    ToastStatusIcon.Fill = (Brush)FindResource("AccentCpu");
                    ToastStatusIcon.Data = (Geometry)FindResource("IconInfo");
                }

                ToastOverlayBanner.Visibility = Visibility.Visible;
                var fadeIn = new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(180));
                ToastOverlayBanner.BeginAnimation(UIElement.OpacityProperty, fadeIn);

                if (type != NotificationType.InProgress)
                {
                    double duration = (type == NotificationType.Error || type == NotificationType.Warning) ? 4.5 : 3.5;
                    _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(duration) };
                    _toastTimer.Tick += (s, e) =>
                    {
                        _toastTimer?.Stop();
                        var fadeOut = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(350));
                        fadeOut.Completed += (s2, e2) => ToastOverlayBanner.Visibility = Visibility.Collapsed;
                        ToastOverlayBanner.BeginAnimation(UIElement.OpacityProperty, fadeOut);
                    };
                    _toastTimer.Start();
                }
            });
        }

        #region Window Caption Controls & View Modes

        private double _prevWidth = 1200;
        private double _prevHeight = 760;
        private double _prevLeft = 100;
        private double _prevTop = 100;
        private WindowState _prevWindowState = WindowState.Normal;
        private bool _isWidgetMode = false;

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                BtnMaximize_Click(sender, e);
            }
            else
            {
                DragMove();
            }
        }

        private void Widget_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                MenuViewFull_Click(sender, e);
            }
            else
            {
                DragMove();
            }
        }

        private void BtnMinimize_Click(object sender, RoutedEventArgs e)
        {
            if (_config.MinimizeToTray)
            {
                Hide();
            }
            else
            {
                WindowState = WindowState.Minimized;
            }
        }

        private void BtnMaximize_Click(object sender, RoutedEventArgs e)
        {
            if (_isWidgetMode) return;
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e)
        {
            if (_config.CloseToTray)
            {
                Hide();
            }
            else
            {
                _isClosing = true;
                Close();
            }
        }

        private void BtnPinTop_Click(object sender, RoutedEventArgs e)
        {
            _isPinnedTop = !_isPinnedTop;
            Topmost = _isPinnedTop;
            var pinBrush = _isPinnedTop ? (Brush)FindResource("AccentCpu") : (Brush)FindResource("TextMuted");
            if (PathPin != null) PathPin.Fill = pinBrush;
            if (PathWidgetPin != null) PathWidgetPin.Fill = pinBrush;
            ShowToast(_isPinnedTop ? "Ventana fijada al frente" : "Ventana desfijada");
        }

        public void MenuViewFull_Click(object sender, RoutedEventArgs e)
        {
            _isWidgetMode = false;

            // Remove widget lock constraints
            MaxWidth = double.PositiveInfinity;
            MaxHeight = double.PositiveInfinity;
            MinWidth = 960;
            MinHeight = 600;

            ContainerMainView.Visibility = Visibility.Visible;
            ContainerWidgetView.Visibility = Visibility.Collapsed;

            ResizeMode = ResizeMode.CanResizeWithGrip;

            Width = _prevWidth;
            Height = _prevHeight;
            Left = _prevLeft;
            Top = _prevTop;

            if (_prevWindowState == WindowState.Maximized)
            {
                WindowState = WindowState.Maximized;
            }
        }

        public void MenuViewWidget_Click(object sender, RoutedEventArgs e)
        {
            InitWidgetFlyout();
            _widgetFlyout?.ShowNearTray();
        }

        private void MenuWidgetSnap_Click(object sender, RoutedEventArgs e)
        {
            var workArea = SystemParameters.WorkArea;
            Left = workArea.Right - Width - 30;
            Top = workArea.Bottom - Height - 30;
        }

        #endregion

        #region Tray Context Menu Handlers

        private void SyncTrayMenuCheckStates()
        {
            if (FindResource("TrayContextMenu") is System.Windows.Controls.ContextMenu menu)
            {
                foreach (var item in menu.Items)
                {
                    if (item is System.Windows.Controls.MenuItem subMenu && subMenu.Name == "TrayMenuSettings")
                    {
                        foreach (var sub in subMenu.Items)
                        {
                            if (sub is System.Windows.Controls.MenuItem mi)
                            {
                                switch (mi.Name)
                                {
                                    case "TrayMenuMinToTray": mi.IsChecked = _config.MinimizeToTray; break;
                                    case "TrayMenuCloseToTray": mi.IsChecked = _config.CloseToTray; break;
                                    case "TrayMenuRunAtStartup": mi.IsChecked = _config.RunAtStartup; break;
                                    case "TrayMenuAlwaysOnTop": mi.IsChecked = _isPinnedTop; break;
                                }
                            }
                        }
                    }
                }
            }
        }

        private void TrayMenuRestore_Click(object sender, RoutedEventArgs e)
        {
            Show();
            WindowState = WindowState.Normal;
            Activate();
        }

        private void BtnPlanSaver_Click(object sender, RoutedEventArgs e) => _viewModel.Dashboard.SwitchPowerPlanCommand.Execute("Saver");
        private void BtnPlanBalanced_Click(object sender, RoutedEventArgs e) => _viewModel.Dashboard.SwitchPowerPlanCommand.Execute("Balanced");
        private void BtnPlanHighPerf_Click(object sender, RoutedEventArgs e) => _viewModel.Dashboard.SwitchPowerPlanCommand.Execute("HighPerf");
        private void BtnOptimize_Click(object sender, RoutedEventArgs e) => _viewModel.Dashboard.OptimizeMemoryCommand.Execute(null);
        private void BtnCleanTemp_Click(object sender, RoutedEventArgs e) => _viewModel.Dashboard.CleanTempCommand.Execute(null);
        private void BtnFlushDns_Click(object sender, RoutedEventArgs e) => _viewModel.Dashboard.FlushDnsCommand.Execute(null);
        private void TrayMenuMinToTray_Click(object sender, RoutedEventArgs e)
        {
            _config.MinimizeToTray = !_config.MinimizeToTray;
            ConfigManager.Save(_config);
            SyncTrayMenuCheckStates();
        }

        private void TrayMenuCloseToTray_Click(object sender, RoutedEventArgs e)
        {
            _config.CloseToTray = !_config.CloseToTray;
            ConfigManager.Save(_config);
            SyncTrayMenuCheckStates();
        }

        private void TrayMenuRunAtStartup_Click(object sender, RoutedEventArgs e)
        {
            _config.RunAtStartup = !_config.RunAtStartup;
            ConfigManager.Save(_config);
            SyncTrayMenuCheckStates();
        }
        private void BtnTaskMgr_Click(object sender, RoutedEventArgs e) => ToolLauncher.StartTaskManager();
        private void BtnResMon_Click(object sender, RoutedEventArgs e) => ToolLauncher.StartResourceMonitor();
        private void MenuOpenServices_Click(object sender, RoutedEventArgs e) => ToolLauncher.StartServicesConsole();

        private void TrayMenuExit_Click(object sender, RoutedEventArgs e)
        {
            _isClosing = true;
            Close();
        }

        private void MainWindow_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!_isClosing && _config.CloseToTray)
            {
                e.Cancel = true;
                Hide();
                return;
            }

            _timer.Stop();
            _widgetFlyout?.AllowClose();
            _widgetFlyout?.Close();
            _trayManager.Dispose();
            _accelEngine.Dispose();
        }

        #endregion
    }
}