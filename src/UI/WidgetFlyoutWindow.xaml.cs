using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using SystemCoreMonitor.Core;
using SystemCoreMonitor.Models;

namespace SystemCoreMonitor.UI
{
    public partial class WidgetFlyoutWindow : Window
    {
        public event Action? OpenDashboardRequested;
        public event Action? OpenSettingsRequested;
        public event Action? OptimizeRamRequested;
        public event Action<AppConfig>? ConfigChanged;

        private AppConfig _config;
        private long _lastDeactivatedTick;
        private double _netPeakKbps = 512.0; // Dynamic scale baseline (512 KB/s)
        private bool _isSyncingMenus;
        private bool _forceAllowClose;

        // Cached tile visual references keyed by metric ID
        private readonly Dictionary<string, MetricTileVisual> _tiles = new();

        private CpuMetric? _lastCpu;
        private MemoryMetric? _lastMem;
        private GpuMetric? _lastGpu;
        private NpuMetric? _lastNpu;
        private NetworkMetric? _lastNet;
        private List<DiskMetric>? _lastDrives;
        private AiAgentMetric? _lastAi;

        private sealed class MetricTileVisual
        {
            public required string Key { get; init; }
            public required Border Root { get; init; }
            public required TextBlock Label { get; init; }
            public required TextBlock Value { get; init; }
            public required TextBlock Subtitle { get; init; }
            public required ProgressBar Bar { get; init; }
            public required string AccentResourceKey { get; init; }
        }

        public WidgetFlyoutWindow(AppConfig config)
        {
            _config = config;
            InitializeComponent();
            InitializeTiles();
            ApplyConfigVisuals();
            ApplyLocalization();

            Deactivated += OnWindowDeactivated;
            PreviewKeyDown += OnPreviewKeyDown;
            Closing += (s, e) =>
            {
                if (!_forceAllowClose)
                {
                    e.Cancel = true;
                    Hide();
                }
            };
        }

        public bool IsPinned => _config.WidgetPinned;
        public bool WantsAiAgents => _config.WidgetShowAiAgents;
        public bool WantsAccelerators => _config.EnableAcceleratorsMonitoring && (_config.WidgetShowGpu || _config.WidgetShowNpu);

        public void SetLogo(ImageSource? source)
        {
            if (source != null) ImgLogo.Source = source;
        }

        public void UpdateConfig(AppConfig config)
        {
            _config = config;
            ApplyConfigVisuals();
            RefreshTilesLayoutAndValues();
            if (IsVisible)
            {
                UpdateLayout();
                EnsureWithinWorkArea();
            }
        }

        public void AllowClose() => _forceAllowClose = true;

        /// <summary>
        /// Toggles visibility anchored to the tray area, ignoring a tray click immediately after blur-hide.
        /// </summary>
        public void ToggleNearTray()
        {
            if (IsVisible)
            {
                Hide();
                return;
            }
            if (Environment.TickCount64 - _lastDeactivatedTick < 250)
                return;

            ShowNearTray();
        }

        public void ShowNearTray()
        {
            ApplyConfigVisuals();
            RefreshTilesLayoutAndValues();

            if (!IsVisible) Show();
            UpdateLayout();

            if (_config.WidgetPinned && _config.WidgetLeft.HasValue && _config.WidgetTop.HasValue)
            {
                Left = _config.WidgetLeft.Value;
                Top = _config.WidgetTop.Value;
                EnsureWithinWorkArea();
            }
            else
            {
                PositionNearTray();
            }

            Activate();
        }

        public void ApplyLocalization()
        {
            string pinTip = LocalizationManager.Get("WidgetPin");
            string restoreTip = LocalizationManager.Get("WidgetRestore");
            string settingsTip = LocalizationManager.Get("WidgetSettings");
            string closeTip = LocalizationManager.Get("Close");

            BtnPin.ToolTip = pinTip;
            AutomationProperties.SetName(BtnPin, pinTip);

            BtnSettings.ToolTip = settingsTip;
            AutomationProperties.SetName(BtnSettings, settingsTip);

            BtnExpand.ToolTip = restoreTip;
            AutomationProperties.SetName(BtnExpand, restoreTip);

            BtnClose.ToolTip = closeTip;
            AutomationProperties.SetName(BtnClose, closeTip);

            BtnOptimizeRam.Content = LocalizationManager.Get("WidgetOptimizeRam");
            BtnOpenDashboard.Content = LocalizationManager.Get("WidgetOpenDashboard");
            TxtEmptyState.Text = LocalizationManager.Get("WidgetEmptyState");
            BtnRestoreDefaults.Content = LocalizationManager.Get("WidgetRestoreDefaults");

            CtxOpenDashboard.Header = LocalizationManager.Get("WidgetOpenDashboard");
            CtxOpenSettings.Header = LocalizationManager.Get("WidgetSettings");
            CtxLayoutHeader.Header = LocalizationManager.Get("WidgetLayoutMenu");
            CtxLayoutAuto.Header = LocalizationManager.Get("WidgetLayoutAuto");
            CtxLayoutHorizontal.Header = LocalizationManager.Get("WidgetLayoutHorizontal");
            CtxLayoutGrid.Header = LocalizationManager.Get("WidgetLayoutGrid");
            CtxLayoutVertical.Header = LocalizationManager.Get("WidgetLayoutVertical");
            CtxMetricsHeader.Header = LocalizationManager.Get("WidgetMetricsMenu");
            CtxMetricCpu.Header = "CPU";
            CtxMetricRam.Header = "RAM";
            CtxMetricGpu.Header = "GPU";
            CtxMetricNpu.Header = "NPU";
            CtxMetricNet.Header = LocalizationManager.Get("WidgetMetricNetLabel");
            CtxMetricDisk.Header = LocalizationManager.Get("WidgetMetricDiskLabel");
            CtxMetricAi.Header = LocalizationManager.Get("WidgetMetricAiLabel");
            CtxPin.Header = pinTip;
            CtxAutoHide.Header = LocalizationManager.Get("WidgetAutoHide");
            CtxSnap.Header = LocalizationManager.Get("WidgetSnapPlain");
            CtxHide.Header = LocalizationManager.Get("WidgetHide");

            if (_tiles.TryGetValue("AiAgents", out var aiTile))
            {
                aiTile.Label.Text = LocalizationManager.CurrentLanguage == "es" ? "IA" : "AI";
            }
            if (_tiles.TryGetValue("Disk", out var diskTile))
            {
                diskTile.Label.Text = LocalizationManager.CurrentLanguage == "es" ? "DISCO" : "DISK";
            }
        }

        public void UpdateMetrics(
            CpuMetric? cpu,
            MemoryMetric? mem,
            GpuMetric? gpu,
            NpuMetric? npu,
            NetworkMetric? net,
            List<DiskMetric>? drives,
            AiAgentMetric? ai)
        {
            if (cpu != null) _lastCpu = cpu;
            if (mem != null) _lastMem = mem;
            if (gpu != null) _lastGpu = gpu;
            if (npu != null) _lastNpu = npu;
            if (net != null) _lastNet = net;
            if (drives != null) _lastDrives = drives;
            if (ai != null) _lastAi = ai;

            RefreshTilesLayoutAndValues();
        }

        public void RefreshTheme()
        {
            UpdatePinVisual();
            RefreshTilesLayoutAndValues();
        }

        private void OnWindowDeactivated(object? sender, EventArgs e)
        {
            if (_config.WidgetPinned || !_config.WidgetAutoHide) return;
            _lastDeactivatedTick = Environment.TickCount64;
            Hide();
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Hide();
                e.Handled = true;
            }
        }

        private void InitializeTiles()
        {
            _tiles["Cpu"] = CreateTile("Cpu", "CPU", "AccentCpu");
            _tiles["Ram"] = CreateTile("Ram", "RAM", "AccentRam");
            _tiles["Gpu"] = CreateTile("Gpu", "GPU", "AccentGpu");
            _tiles["Npu"] = CreateTile("Npu", "NPU", "AccentNpu");
            _tiles["Net"] = CreateTile("Net", "NET", "AccentNetwork");
            _tiles["Disk"] = CreateTile("Disk", "DISCO", "AccentDisk");
            _tiles["AiAgents"] = CreateTile("AiAgents", "IA", "AccentNpu");
        }

        private MetricTileVisual CreateTile(string key, string labelText, string accentResourceKey)
        {
            var border = new Border
            {
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(3)
            };
            border.SetResourceReference(Border.BackgroundProperty, "BgCard");
            border.SetResourceReference(Border.BorderBrushProperty, "BorderSubtle");

            var stack = new StackPanel();

            var topGrid = new Grid();
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var label = new TextBlock
            {
                Text = labelText,
                FontSize = 10,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, accentResourceKey);
            Grid.SetColumn(label, 0);

            var value = new TextBlock
            {
                Text = "—",
                FontSize = 12.5,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            value.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");
            Grid.SetColumn(value, 1);

            topGrid.Children.Add(label);
            topGrid.Children.Add(value);
            stack.Children.Add(topGrid);

            var subtitle = new TextBlock
            {
                Text = string.Empty,
                FontSize = 9.5,
                Margin = new Thickness(0, 1, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis,
                Visibility = Visibility.Collapsed
            };
            subtitle.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");
            stack.Children.Add(subtitle);

            var bar = new ProgressBar
            {
                Value = 0,
                Margin = new Thickness(0, 5, 0, 0)
            };
            bar.SetResourceReference(FrameworkElement.StyleProperty, "MicroProgressBarStyle");
            bar.SetResourceReference(ProgressBar.ForegroundProperty, accentResourceKey);
            stack.Children.Add(bar);

            border.Child = stack;

            return new MetricTileVisual
            {
                Key = key,
                Root = border,
                Label = label,
                Value = value,
                Subtitle = subtitle,
                Bar = bar,
                AccentResourceKey = accentResourceKey
            };
        }

        private List<string> GetVisibleMetricKeys()
        {
            var keys = new List<string>(7);
            if (_config.WidgetShowCpu) keys.Add("Cpu");
            if (_config.WidgetShowRam) keys.Add("Ram");
            if (_config.WidgetShowGpu && _config.EnableAcceleratorsMonitoring) keys.Add("Gpu");
            if (_config.WidgetShowNpu && _config.EnableAcceleratorsMonitoring) keys.Add("Npu");
            if (_config.WidgetShowNet) keys.Add("Net");
            if (_config.WidgetShowDisk) keys.Add("Disk");
            if (_config.WidgetShowAiAgents) keys.Add("AiAgents");
            return keys;
        }

        private static (int Columns, double WindowWidth) ComputeSmartLayout(string mode, int count, double maxWidth)
        {
            if (count <= 0) return (1, 360);

            int cols;
            double tileWidth = 112;

            switch (mode)
            {
                case "Vertical":
                    cols = 1;
                    tileWidth = 236;
                    break;
                case "Grid":
                    cols = count == 1 ? 1 : 2;
                    tileWidth = 152;
                    break;
                case "Horizontal":
                    cols = count;
                    tileWidth = count >= 6 ? 98 : 112;
                    break;
                default: // "Auto": horizontal strip for 1-4, balanced 2-row grid for 5+
                    cols = count <= 4 ? count : (int)Math.Ceiling(count / 2.0);
                    tileWidth = count <= 2 ? 156 : (cols == 3 ? 128 : 112);
                    break;
            }

            double desiredWidth = Math.Max(316, (cols * tileWidth) + 46);
            if (desiredWidth > maxWidth) desiredWidth = maxWidth;
            return (cols, desiredWidth);
        }

        private void ApplyConfigVisuals()
        {
            Opacity = Math.Clamp(_config.WidgetOpacity, 0.75, 1.0);
            Topmost = _config.WidgetPinned;
            UpdatePinVisual();
            SyncContextMenuStates();
        }

        private void UpdatePinVisual()
        {
            PathPin.Fill = (Brush)FindResource(_config.WidgetPinned ? "AccentCpu" : "TextMuted");
            RootBorder.BorderBrush = (Brush)FindResource(_config.WidgetPinned ? "AccentCpu" : "BorderCard");
        }

        private void SyncContextMenuStates()
        {
            _isSyncingMenus = true;
            try
            {
                string layout = string.IsNullOrEmpty(_config.WidgetLayout) ? "Auto" : _config.WidgetLayout;
                CtxLayoutAuto.IsChecked = layout == "Auto";
                CtxLayoutHorizontal.IsChecked = layout == "Horizontal";
                CtxLayoutGrid.IsChecked = layout == "Grid";
                CtxLayoutVertical.IsChecked = layout == "Vertical";

                CtxMetricCpu.IsChecked = _config.WidgetShowCpu;
                CtxMetricRam.IsChecked = _config.WidgetShowRam;
                CtxMetricGpu.IsChecked = _config.WidgetShowGpu;
                CtxMetricGpu.IsEnabled = _config.EnableAcceleratorsMonitoring;
                CtxMetricNpu.IsChecked = _config.WidgetShowNpu;
                CtxMetricNpu.IsEnabled = _config.EnableAcceleratorsMonitoring;
                CtxMetricNet.IsChecked = _config.WidgetShowNet;
                CtxMetricDisk.IsChecked = _config.WidgetShowDisk;
                CtxMetricAi.IsChecked = _config.WidgetShowAiAgents;

                CtxPin.IsChecked = _config.WidgetPinned;
                CtxAutoHide.IsChecked = _config.WidgetAutoHide;
                CtxAutoHide.IsEnabled = !_config.WidgetPinned;
            }
            finally
            {
                _isSyncingMenus = false;
            }
        }

        private void RefreshTilesLayoutAndValues()
        {
            var keys = GetVisibleMetricKeys();
            var workArea = SystemParameters.WorkArea;
            double maxWidth = Math.Max(320, workArea.Width - 24);

            bool isEmpty = keys.Count == 0;
            EmptyState.Visibility = isEmpty ? Visibility.Visible : Visibility.Collapsed;
            TilesGrid.Visibility = isEmpty ? Visibility.Collapsed : Visibility.Visible;

            if (isEmpty)
            {
                Width = 360;
                return;
            }

            var (cols, width) = ComputeSmartLayout(_config.WidgetLayout, keys.Count, maxWidth);
            bool changedStructure = TilesGrid.Children.Count != keys.Count || TilesGrid.Columns != cols;
            if (!changedStructure)
            {
                for (int i = 0; i < keys.Count; i++)
                {
                    if (!ReferenceEquals(TilesGrid.Children[i], _tiles[keys[i]].Root))
                    {
                        changedStructure = true;
                        break;
                    }
                }
            }

            if (changedStructure)
            {
                TilesGrid.Children.Clear();
                TilesGrid.Columns = cols;
                foreach (var key in keys)
                {
                    TilesGrid.Children.Add(_tiles[key].Root);
                }
            }

            if (Math.Abs(Width - width) > 1.0)
            {
                Width = width;
            }

            bool showSubtitles = keys.Count <= 2 || _config.WidgetLayout == "Vertical" || _config.WidgetLayout == "Grid";
            foreach (var key in keys)
            {
                PopulateTile(_tiles[key], showSubtitles);
            }

            if (IsVisible && changedStructure)
            {
                UpdateLayout();
                EnsureWithinWorkArea();
            }
        }

        private void PopulateTile(MetricTileVisual tile, bool showSubtitle)
        {
            switch (tile.Key)
            {
                case "Cpu":
                    if (_lastCpu != null)
                    {
                        tile.Value.Text = $"{_lastCpu.LoadPercent:F0}%";
                        tile.Bar.Value = Math.Clamp(_lastCpu.LoadPercent, 0, 100);
                        ApplyThresholdColor(tile, _lastCpu.LoadPercent);
                        SetSubtitle(tile, showSubtitle ? _lastCpu.CoreCountDisplay : string.Empty);
                    }
                    break;

                case "Ram":
                    if (_lastMem != null)
                    {
                        tile.Value.Text = $"{_lastMem.LoadPercent:F0}%";
                        tile.Bar.Value = Math.Clamp(_lastMem.LoadPercent, 0, 100);
                        ApplyThresholdColor(tile, _lastMem.LoadPercent);
                        SetSubtitle(tile, showSubtitle ? $"{_lastMem.UsedGB:F1}/{_lastMem.TotalGB:F0} GB" : string.Empty);
                        tile.Root.ToolTip = $"{_lastMem.UsageBreakdown}\nCommit: {_lastMem.CommitDisplay}  •  Cache: {_lastMem.CachedDisplay}";
                    }
                    break;

                case "Gpu":
                    if (_lastGpu != null && _config.EnableAcceleratorsMonitoring)
                    {
                        tile.Value.Text = $"{_lastGpu.LoadPercent:F0}%";
                        tile.Bar.Value = Math.Clamp(_lastGpu.LoadPercent, 0, 100);
                        ApplyThresholdColor(tile, _lastGpu.LoadPercent);
                        SetSubtitle(tile, showSubtitle ? _lastGpu.Name : string.Empty);
                    }
                    break;

                case "Npu":
                    if (_lastNpu != null && _config.EnableAcceleratorsMonitoring && _lastNpu.IsPresent)
                    {
                        tile.Value.Text = $"{_lastNpu.LoadPercent:F0}%";
                        tile.Bar.Value = Math.Clamp(_lastNpu.LoadPercent, 0, 100);
                        ApplyThresholdColor(tile, _lastNpu.LoadPercent);
                        SetSubtitle(tile, showSubtitle ? _lastNpu.Name : string.Empty);
                    }
                    else
                    {
                        tile.Value.Text = "—";
                        tile.Bar.Value = 0;
                        ResetTileAccent(tile);
                        SetSubtitle(tile, showSubtitle ? (LocalizationManager.CurrentLanguage == "es" ? "No disponible" : "Unavailable") : string.Empty);
                    }
                    break;

                case "Net":
                    if (_lastNet != null)
                    {
                        tile.Value.Text = _lastNet.DownloadDisplay;
                        double kbps = _lastNet.DownloadSpeedKbps;
                        if (kbps > _netPeakKbps) _netPeakKbps = kbps;
                        else _netPeakKbps = Math.Max(512.0, _netPeakKbps * 0.96);

                        double pct = Math.Clamp((kbps / _netPeakKbps) * 100.0, 0, 100);
                        tile.Bar.Value = pct;
                        ResetTileAccent(tile);
                        SetSubtitle(tile, showSubtitle ? $"↑ {_lastNet.UploadDisplay}" : string.Empty);
                        tile.Root.ToolTip = $"↓ {_lastNet.DownloadDisplay}  •  ↑ {_lastNet.UploadDisplay}";
                    }
                    break;

                case "Disk":
                    if (_lastDrives != null && _lastDrives.Count > 0)
                    {
                        var primary = _lastDrives[0];
                        tile.Value.Text = $"{primary.PercentUsed:F0}%";
                        tile.Bar.Value = Math.Clamp(primary.PercentUsed, 0, 100);
                        ApplyThresholdColor(tile, primary.PercentUsed);
                        SetSubtitle(tile, showSubtitle ? $"{primary.Name} {primary.FreeGB:F0} GB" : string.Empty);
                        tile.Root.ToolTip = $"{primary.Name} {primary.UsedGB:F1}/{primary.TotalGB:F0} GB";
                    }
                    break;

                case "AiAgents":
                    if (_lastAi != null)
                    {
                        int count = _lastAi.ActiveSessionsCount;
                        tile.Value.Text = $"{count}";
                        tile.Bar.Value = Math.Clamp(count * 20.0, 0, 100);
                        ResetTileAccent(tile);
                        string sub = count > 0 ? _lastAi.TotalAggregatedRamDisplay : (LocalizationManager.CurrentLanguage == "es" ? "Sin sesiones" : "No sessions");
                        SetSubtitle(tile, showSubtitle ? sub : string.Empty);
                        tile.Root.ToolTip = $"{count} • {_lastAi.TotalAggregatedRamDisplay}";
                    }
                    break;
            }
        }

        private void SetSubtitle(MetricTileVisual tile, string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                tile.Subtitle.Visibility = Visibility.Collapsed;
                return;
            }
            tile.Subtitle.Text = text;
            tile.Subtitle.Visibility = Visibility.Visible;
        }

        private void ApplyThresholdColor(MetricTileVisual tile, double percent)
        {
            string status = MetricFormatting.ClassifyStatus(percent);
            if (status == "Crit")
            {
                var crit = (Brush)FindResource("StatusCrit");
                tile.Bar.Foreground = crit;
                tile.Value.Foreground = crit;
            }
            else if (status == "Warn")
            {
                var warn = (Brush)FindResource("StatusWarn");
                tile.Bar.Foreground = warn;
                tile.Value.Foreground = warn;
            }
            else
            {
                ResetTileAccent(tile);
            }
        }

        private void ResetTileAccent(MetricTileVisual tile)
        {
            tile.Bar.Foreground = (Brush)FindResource(tile.AccentResourceKey);
            tile.Value.Foreground = (Brush)FindResource("TextPrimary");
        }

        private void PositionNearTray()
        {
            var workArea = SystemParameters.WorkArea;
            const double margin = 12;
            Left = Math.Max(workArea.Left + margin, workArea.Right - ActualWidth - margin);
            Top = Math.Max(workArea.Top + margin, workArea.Bottom - ActualHeight - margin);
        }

        private void EnsureWithinWorkArea()
        {
            var workArea = SystemParameters.WorkArea;
            const double margin = 8;
            if (Left + ActualWidth > workArea.Right - margin) Left = Math.Max(workArea.Left + margin, workArea.Right - ActualWidth - margin);
            if (Top + ActualHeight > workArea.Bottom - margin) Top = Math.Max(workArea.Top + margin, workArea.Bottom - ActualHeight - margin);
            if (Left < workArea.Left + margin) Left = workArea.Left + margin;
            if (Top < workArea.Top + margin) Top = workArea.Top + margin;
        }

        private void PersistConfig()
        {
            ConfigManager.Save(_config);
            ConfigChanged?.Invoke(_config);
            SyncContextMenuStates();
            RefreshTilesLayoutAndValues();
        }

        #region Event Handlers

        private void Root_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                OpenDashboard_Click(sender, e);
                return;
            }

            if (_config.WidgetPinned)
            {
                try
                {
                    DragMove();
                    _config.WidgetLeft = Left;
                    _config.WidgetTop = Top;
                    ConfigManager.Save(_config);
                }
                catch { }
            }
        }

        private void Pin_Click(object sender, RoutedEventArgs e)
        {
            if (_isSyncingMenus) return;
            _config.WidgetPinned = !_config.WidgetPinned;
            Topmost = _config.WidgetPinned;
            if (_config.WidgetPinned)
            {
                _config.WidgetLeft = Left;
                _config.WidgetTop = Top;
            }
            UpdatePinVisual();
            PersistConfig();
        }

        private void AutoHide_Click(object sender, RoutedEventArgs e)
        {
            if (_isSyncingMenus) return;
            _config.WidgetAutoHide = !_config.WidgetAutoHide;
            PersistConfig();
        }

        private void LayoutMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (_isSyncingMenus || sender is not MenuItem { Tag: string layout }) return;
            _config.WidgetLayout = layout;
            PersistConfig();
            PositionNearTray();
        }

        private void MetricToggle_Click(object sender, RoutedEventArgs e)
        {
            if (_isSyncingMenus || sender is not MenuItem { Tag: string key }) return;
            switch (key)
            {
                case "Cpu": _config.WidgetShowCpu = !_config.WidgetShowCpu; break;
                case "Ram": _config.WidgetShowRam = !_config.WidgetShowRam; break;
                case "Gpu": _config.WidgetShowGpu = !_config.WidgetShowGpu; break;
                case "Npu": _config.WidgetShowNpu = !_config.WidgetShowNpu; break;
                case "Net": _config.WidgetShowNet = !_config.WidgetShowNet; break;
                case "Disk": _config.WidgetShowDisk = !_config.WidgetShowDisk; break;
                case "AiAgents": _config.WidgetShowAiAgents = !_config.WidgetShowAiAgents; break;
            }
            PersistConfig();
        }

        private void RestoreDefaultMetrics_Click(object sender, RoutedEventArgs e)
        {
            _config.WidgetShowCpu = true;
            _config.WidgetShowRam = true;
            _config.WidgetShowGpu = true;
            _config.WidgetShowNet = true;
            PersistConfig();
        }

        private void SnapBottomRight_Click(object sender, RoutedEventArgs e)
        {
            PositionNearTray();
            if (_config.WidgetPinned)
            {
                _config.WidgetLeft = Left;
                _config.WidgetTop = Top;
                ConfigManager.Save(_config);
            }
        }

        private void OptimizeRam_Click(object sender, RoutedEventArgs e) => OptimizeRamRequested?.Invoke();

        private void OpenDashboard_Click(object sender, RoutedEventArgs e)
        {
            if (!_config.WidgetPinned) Hide();
            OpenDashboardRequested?.Invoke();
        }

        private void OpenSettings_Click(object sender, RoutedEventArgs e)
        {
            if (!_config.WidgetPinned) Hide();
            OpenSettingsRequested?.Invoke();
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Hide();

        #endregion
    }
}
