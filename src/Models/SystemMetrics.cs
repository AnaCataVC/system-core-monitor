using System;
using System.Collections.Generic;

namespace SystemCoreMonitor.Models
{
    public enum NotificationType
    {
        InProgress,
        Success,
        Info,
        Warning,
        Error
    }

    public class CpuMetric
    {
        public double LoadPercent { get; set; }
        public int ProcessorCount { get; set; }
        public string Status { get; set; }
        public string LoadDisplay => string.Format("{0:N1}%", LoadPercent);
        public int ActiveCoreCount { get; set; }
        public List<double> CoreLoads { get; set; }
        public string CoreCountDisplay => CoreLoads.Count > 0
            ? string.Format("{0} / {1} Cores en uso", ActiveCoreCount, CoreLoads.Count)
            : string.Format("{0} Cores", ProcessorCount);

        public CpuMetric()
        {
            Status = "Ok";
            CoreLoads = new List<double>();
        }
    }

    public class MemoryMetric
    {
        public double LoadPercent { get; set; }
        public double TotalGB { get; set; }
        public double UsedGB { get; set; }
        public double FreeGB { get; set; }
        public double CachedGB { get; set; }
        public double CommitUsedGB { get; set; }
        public double CommitLimitGB { get; set; }
        public double CommitPeakGB { get; set; }
        public double CommitPercent { get; set; }
        public double PageFileTotalGB { get; set; }
        public double PageFileUsedGB { get; set; }
        public double KernelPoolMB { get; set; }
        public double KernelPagedMB { get; set; }
        public double KernelNonPagedMB { get; set; }
        public string Status { get; set; }
        public List<double> HistoryLoads { get; set; }

        public string MemoryDisplay => string.Format("{0:N1}%", LoadPercent);
        public string DetailDisplay => string.Format("{0:N1} GB / {1:N1} GB", UsedGB, TotalGB);
        public string UsageBreakdown => SystemCoreMonitor.Core.LocalizationManager.CurrentLanguage == "en"
            ? string.Format("{0:N1} / {1:N1} GB Used • {2:N1} GB Free", UsedGB, TotalGB, FreeGB)
            : string.Format("{0:N1} / {1:N1} GB Usado • {2:N1} GB Libre", UsedGB, TotalGB, FreeGB);

        public string CommitDisplay => CommitLimitGB > 0
            ? string.Format("{0:N1}/{1:N1} GB ({2:F0}%)", CommitUsedGB, CommitLimitGB, CommitPercent)
            : "N/A";
        public string CachedDisplay => string.Format("{0:N1} GB", CachedGB);
        public string KernelPoolDisplay => KernelPoolMB >= 1024.0
            ? string.Format("{0:N2} GB", KernelPoolMB / 1024.0)
            : string.Format("{0:F0} MB", KernelPoolMB);
        public string KernelPoolTooltip => SystemCoreMonitor.Core.LocalizationManager.CurrentLanguage == "en"
            ? string.Format("Kernel Pool — Paged: {0:N0} MB • Non-paged: {1:N0} MB", KernelPagedMB, KernelNonPagedMB)
            : string.Format("Pool del Kernel — Paginado: {0:N0} MB • No paginado: {1:N0} MB", KernelPagedMB, KernelNonPagedMB);
        public bool IsHighCommitPressure => CommitPercent >= 85.0;

        public MemoryMetric()
        {
            Status = "Ok";
            HistoryLoads = new List<double>();
        }
    }

    public class DiskMetric
    {
        public string Name { get; set; }
        public string VolumeLabel { get; set; }
        public string DriveFormat { get; set; }
        public double TotalGB { get; set; }
        public double UsedGB { get; set; }
        public double FreeGB { get; set; }
        public double PercentUsed { get; set; }
        public string Status { get; set; }

        public string RootPath => string.IsNullOrEmpty(Name) ? "" : (Name.EndsWith("\\") ? Name : Name + "\\");
        public bool HasDriveFormat => !string.IsNullOrWhiteSpace(DriveFormat);

        public DiskMetric()
        {
            Name = "";
            VolumeLabel = "";
            DriveFormat = "";
            Status = "Ok";
        }
    }

    public class NetworkMetric
    {
        public double DownloadSpeedKbps { get; set; }
        public double UploadSpeedKbps { get; set; }
        public string DownloadDisplay { get; set; }
        public string UploadDisplay { get; set; }
        public double TotalRxGB { get; set; }
        public double TotalTxGB { get; set; }
        public string AdapterName { get; set; }
        public string IPv4Address { get; set; }
        public long LatencyMs { get; set; }
        public string PingDisplay { get; set; }

        public NetworkMetric()
        {
            DownloadDisplay = "0 KB/s";
            UploadDisplay = "0 KB/s";
            AdapterName = "Disconnected";
            IPv4Address = "N/A";
            LatencyMs = 0;
            PingDisplay = "-- ms";
        }
    }

    public class HardwareMetric
    {
        public string ComputerName { get; set; }
        public string OsName { get; set; }
        public string OsBuild { get; set; }
        public string CpuModel { get; set; }
        public string GpuModel { get; set; }
        public string NpuModel { get; set; }
        public bool HasBattery { get; set; }
        public int BatteryPercent { get; set; }
        public bool IsCharging { get; set; }
        public string PowerSource { get; set; }
        public string UptimeDisplay { get; set; }
        public string ActivePowerScheme { get; set; }

        public HardwareMetric()
        {
            ComputerName = "";
            OsName = "";
            OsBuild = "";
            CpuModel = "";
            GpuModel = "";
            NpuModel = "";
            BatteryPercent = 100;
            PowerSource = "AC Power";
            UptimeDisplay = "0d 0h 0m";
            ActivePowerScheme = "Balanced";
        }
    }

    public class GpuEngineBreakdown
    {
        public double Engine3DPercent { get; set; }
        public double ComputePercent { get; set; }
        public double VideoDecodePercent { get; set; }
        public double VideoProcessingPercent { get; set; }
        public double CopyPercent { get; set; }
    }

    public class GpuMetric
    {
        public string Name { get; set; }
        public string Vendor { get; set; }
        public string LuidString { get; set; }
        public bool IsDiscrete { get; set; }
        public bool IsPresent { get; set; }
        public double LoadPercent { get; set; }
        public GpuEngineBreakdown Engines { get; set; }
        public double DedicatedVramUsedMB { get; set; }
        public double DedicatedVramTotalMB { get; set; }
        public double DedicatedVramPercent { get; set; }
        public double SharedVramUsedMB { get; set; }
        public double SharedVramTotalMB { get; set; }
        public string Status { get; set; }

        public GpuMetric()
        {
            Name = "Graphics Adapter (GPU)";
            Vendor = "Unknown";
            LuidString = "";
            Engines = new GpuEngineBreakdown();
            Status = "Ok";
            IsPresent = true;
        }
    }

    public class NpuMetric
    {
        public string Name { get; set; }
        public string Vendor { get; set; }
        public string LuidString { get; set; }
        public bool IsPresent { get; set; }
        public string DeviceClass { get; set; }
        public double LoadPercent { get; set; }
        public string Status { get; set; }

        public NpuMetric()
        {
            Name = "NPU (Neural Processing Unit)";
            Vendor = "N/A";
            LuidString = "";
            IsPresent = false;
            DeviceClass = "ComputeAccelerator";
            Status = "Not Detected";
        }
    }

    public class ProcessMetric
    {
        public int Id { get; set; }
        public DateTime StartTime { get; set; }
        public string Name { get; set; }
        public string FriendlyName { get; set; }
        public string CompanyName { get; set; }
        public string ExecutablePath { get; set; }
        public string WindowTitle { get; set; }
        public double CpuPercent { get; set; }
        public string CpuDisplay { get; set; }
        public double MemoryMB { get; set; }
        public double PrivateMemoryMB { get; set; }
        public string MemoryDisplay { get; set; }
        public double MemoryPercent { get; set; }
        public int Threads { get; set; }
        public bool IsProtected { get; set; }
        public bool IsHeavyConsumer { get; set; }
        public bool IsResponding { get; set; }
        public string PriorityClass { get; set; }

        public string RamBadgeDisplay => string.Format("RAM: {0}", SystemCoreMonitor.Core.MetricFormatting.FormatMegabytesCompact(MemoryMB));

        public string MemoryTooltip => SystemCoreMonitor.Core.LocalizationManager.CurrentLanguage == "en"
            ? string.Format("Physical Working Set: {0:N1} MB ({1:N1}%)\nPrivate Committed: {2:N1} MB", MemoryMB, MemoryPercent, PrivateMemoryMB)
            : string.Format("RAM Física (Working Set): {0:N1} MB ({1:N1}%)\nMemoria Privada (Commit): {2:N1} MB", MemoryMB, MemoryPercent, PrivateMemoryMB);

        public string DisplayTitle
        {
            get { return !string.IsNullOrEmpty(FriendlyName) ? FriendlyName : Name; }
        }

        public string SubtitleText
        {
            get
            {
                if (!string.IsNullOrEmpty(CompanyName))
                {
                    return string.Format("{0} • {1}", Name, CompanyName);
                }
                return Name;
            }
        }

        public ProcessMetric()
        {
            Name = "";
            FriendlyName = "";
            CompanyName = "";
            ExecutablePath = "";
            WindowTitle = "";
            CpuDisplay = "0.0%";
            MemoryDisplay = "";
            IsResponding = true;
            PriorityClass = "Normal";
        }
    }

    public enum RunawayKind
    {
        Scan,
        SustainedLoad
    }

    public class RunawayProcess
    {
        public int Pid { get; set; }
        public DateTime StartTime { get; set; }
        public string Name { get; set; } = "";
        public RunawayKind Kind { get; set; }
        public string KindDisplay { get; set; } = "";
        public string Reason { get; set; } = "";
        public string AgeDisplay { get; set; } = "";
        public double CpuPercent { get; set; }
        public string CommandLine { get; set; } = "";
    }

    public class ProcessDetailedInfo
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string FriendlyName { get; set; }
        public string CompanyName { get; set; }
        public string ExecutablePath { get; set; }
        public string WindowTitle { get; set; }
        public string FileVersion { get; set; }
        public string ProductVersion { get; set; }
        public string Description { get; set; }
        public string Copyright { get; set; }
        public string Architecture { get; set; }
        public string StartTimeDisplay { get; set; }
        public string UptimeDisplay { get; set; }
        public double WorkingSetMB { get; set; }
        public double PeakWorkingSetMB { get; set; }
        public double PrivateMemoryMB { get; set; }
        public double PagedMemoryMB { get; set; }
        public double VirtualMemoryMB { get; set; }
        public double MemoryPercent { get; set; }
        public int ThreadCount { get; set; }
        public int HandleCount { get; set; }
        public string PriorityClass { get; set; }
        public bool IsProtected { get; set; }
        public bool IsResponding { get; set; }

        public ProcessDetailedInfo()
        {
            Name = "";
            FriendlyName = "";
            CompanyName = "";
            ExecutablePath = "";
            WindowTitle = "";
            FileVersion = "N/A";
            ProductVersion = "N/A";
            Description = "";
            Copyright = "";
            Architecture = "64-bit";
            StartTimeDisplay = "N/A";
            UptimeDisplay = "N/A";
            PriorityClass = "Normal";
            IsResponding = true;
        }
    }

    public class ServiceItem : SystemCoreMonitor.Core.Mvvm.ObservableObject
    {
        private string _serviceName = "";
        private string _displayName = "";
        private string _status = "";
        private bool _isRunning;

        public string ServiceName { get => _serviceName; set => SetProperty(ref _serviceName, value); }
        public string DisplayName { get => _displayName; set => SetProperty(ref _displayName, value); }
        public string Status { get => _status; set => SetProperty(ref _status, value); }
        public bool IsRunning { get => _isRunning; set => SetProperty(ref _isRunning, value); }

        public ServiceItem()
        {
        }
    }

    public class ServiceMetric
    {
        public int TotalServices { get; set; }
        public int RunningCount { get; set; }
        public int StoppedCount { get; set; }
        public int OtherCount { get; set; }
        public List<ServiceItem> CriticalServices { get; set; }

        public ServiceMetric()
        {
            CriticalServices = new List<ServiceItem>();
        }
    }

    public class StartupItem : SystemCoreMonitor.Core.Mvvm.ObservableObject
    {
        private string _name = "";
        private string _displayName = "";
        private string _publisher = "";
        private string _command = "";
        private string _executablePath = "";
        private string _location = "";
        private string _locationType = "HKCU";
        private string _status = "Enabled";
        private bool _isEnabled = true;

        public string Name { get => _name; set => SetProperty(ref _name, value); }
        public string DisplayName { get => _displayName; set => SetProperty(ref _displayName, value); }
        public string Publisher { get => _publisher; set => SetProperty(ref _publisher, value); }
        public string Command { get => _command; set => SetProperty(ref _command, value); }
        public string ExecutablePath { get => _executablePath; set => SetProperty(ref _executablePath, value); }
        public string Location { get => _location; set => SetProperty(ref _location, value); }
        public string LocationType { get => _locationType; set => SetProperty(ref _locationType, value); }
        public string Status { get => _status; set => SetProperty(ref _status, value); }
        public bool IsEnabled { get => _isEnabled; set => SetProperty(ref _isEnabled, value); }

        public StartupItem()
        {
        }
    }

    public class FolderSizeEntry
    {
        public string Name { get; set; }
        public string FullPath { get; set; }
        public long SizeBytes { get; set; }
        public string SizeDisplay { get; set; }
        public double PercentOfLargest { get; set; }

        /// <summary>True when part of this subtree could not be measured (access denied, path too long).</summary>
        public bool IsPartial { get; set; }

        public FolderSizeEntry()
        {
            Name = "";
            FullPath = "";
            SizeDisplay = "0 Bytes";
        }
    }

    public class SkippedEntry
    {
        public string Path { get; set; }

        /// <summary>"ReparsePoint" | "AccessDenied" | "PathTooLong" | "IOError"</summary>
        public string Reason { get; set; }

        public SkippedEntry()
        {
            Path = "";
            Reason = "";
        }
    }

    public class FolderSizeScanResult
    {
        public string RootPath { get; set; }
        public List<FolderSizeEntry> TopEntries { get; set; }
        public long TotalScannedBytes { get; set; }
        public int SkippedCount { get; set; }
        public List<SkippedEntry> SkippedEntries { get; set; }
        public bool WasCancelled { get; set; }
        public long ElapsedMilliseconds { get; set; }

        public FolderSizeScanResult()
        {
            RootPath = "";
            TopEntries = new List<FolderSizeEntry>();
            SkippedEntries = new List<SkippedEntry>();
        }
    }

    public class FolderScanProgress
    {
        public string CurrentPath { get; set; }
        public long BytesScannedSoFar { get; set; }
        public int DirectoriesVisited { get; set; }

        public FolderScanProgress()
        {
            CurrentPath = "";
        }
    }

    public class BloatFinding
    {
        public string Title { get; set; }
        public string Path { get; set; }
        public long SizeBytes { get; set; }
        public string SizeDisplay { get; set; }

        /// <summary>"Crit" | "Warn" | "Info"</summary>
        public string Severity { get; set; }
        public string Category { get; set; }

        /// <summary>"SafeDelete" | "LaunchTool" | "Informational"</summary>
        public string ActionKind { get; set; }
        public string ActionHint { get; set; }

        /// <summary>Localized button caption, resolved by the detector.</summary>
        public string ActionLabel { get; set; }

        public bool HasAction
        {
            get { return !string.Equals(ActionKind, "Informational", System.StringComparison.OrdinalIgnoreCase); }
        }

        public bool IsCleanable => string.Equals(ActionKind, "SafeDelete", System.StringComparison.OrdinalIgnoreCase);
        public bool IsInformational => string.Equals(ActionKind, "Informational", System.StringComparison.OrdinalIgnoreCase);
        public bool HasPath => !string.IsNullOrWhiteSpace(Path);
        public bool IsDockerDisk => string.Equals(Category, "DockerVirtualDisk", System.StringComparison.OrdinalIgnoreCase);
        public bool CanCompactVhdx => (IsDockerDisk || string.Equals(Category, "WslVirtualDisk", System.StringComparison.OrdinalIgnoreCase))
            && HasPath && Path.EndsWith(".vhdx", System.StringComparison.OrdinalIgnoreCase);

        public BloatFinding()
        {
            Title = "";
            Path = "";
            SizeDisplay = "0 Bytes";
            Severity = "Info";
            Category = "";
            ActionKind = "Informational";
            ActionHint = "";
            ActionLabel = "";
        }
    }
}
