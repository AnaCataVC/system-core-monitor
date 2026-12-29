using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using SystemCoreMonitor.Core;
using SystemCoreMonitor.Core.Mvvm;
using SystemCoreMonitor.Models;
using SystemCoreMonitor.UI;

namespace SystemCoreMonitor.ViewModels
{
    public class ProcessesViewModel : ViewModelBase
    {
        private ObservableCollection<ProcessMetric> _processes = new();
        private ProcessMetric? _selectedProcess;
        private string _searchFilter = string.Empty;
        private string _sortColumn = "Cpu";
        private bool _sortDescending = true;

        public ObservableCollection<ProcessMetric> Processes
        {
            get => _processes;
            set => SetProperty(ref _processes, value);
        }

        public ProcessMetric? SelectedProcess
        {
            get => _selectedProcess;
            set => SetProperty(ref _selectedProcess, value);
        }

        public string SearchFilter
        {
            get => _searchFilter;
            set
            {
                if (SetProperty(ref _searchFilter, value))
                {
                    OnPropertyChanged(nameof(HasSearchFilter));
                    ApplyFilter();
                }
            }
        }

        public bool HasSearchFilter => !string.IsNullOrEmpty(_searchFilter);

        public string SortColumn => _sortColumn;
        public bool SortDescending => _sortDescending;
        public bool IsSortCpu => _sortColumn == "Cpu";
        public bool IsSortRam => _sortColumn == "Ram";
        public bool IsSortName => _sortColumn == "Name";
        public bool IsSortPid => _sortColumn == "Pid";

        private string SortArrow(string col) => _sortColumn == col ? (_sortDescending ? " ▼" : " ▲") : string.Empty;

        public string SearchPlaceholderText => LocalizationManager.Get("ProcSearchPlaceholder");
        public string SortByText => LocalizationManager.Get("ProcSortBy");
        public string SortCpuLabel => LocalizationManager.Get("ProcSortCpu") + SortArrow("Cpu");
        public string SortRamLabel => LocalizationManager.Get("ProcSortRam") + SortArrow("Ram");
        public string SortNameLabel => LocalizationManager.Get("ProcSortName") + SortArrow("Name");
        public string SortPidLabel => LocalizationManager.Get("ProcSortPid") + SortArrow("Pid");
        public string DetailsButtonText => LocalizationManager.Get("ProcDetailsBtn");
        public string CloseButtonText => LocalizationManager.Get("ProcCloseBtn");
        public string DetailsTooltipText => LocalizationManager.Get("ProcDetailsTooltip");
        public string CloseTooltipText => LocalizationManager.Get("ProcCloseTooltip");
        public string MenuInspectText => LocalizationManager.Get("ProcMenuInspect");
        public string MenuOpenFolderText => LocalizationManager.Get("ProcMenuOpenFolder");
        public string MenuSearchOnlineText => LocalizationManager.Get("ProcMenuSearchOnline");
        public string MenuTrimRamText => LocalizationManager.Get("ProcMenuTrimRam");
        public string MenuSuspendText => LocalizationManager.Get("ProcMenuSuspend");
        public string MenuResumeText => LocalizationManager.Get("ProcMenuResume");
        public string MenuPriorityText => LocalizationManager.Get("ProcMenuPriority");
        public string MenuTerminateText => LocalizationManager.Get("ProcMenuTerminate");

        private readonly ObservableCollection<RunawayProcess> _runawayProcesses = new();

        public ObservableCollection<RunawayProcess> RunawayProcesses => _runawayProcesses;
        public bool HasRunaway => _runawayProcesses.Count > 0;
        public string RunawayTitle => string.Format(LocalizationManager.Get("CardRunawayTitle"), _runawayProcesses.Count);
        public string RunawaySubtitle => LocalizationManager.Get("CardRunawaySubtitle");
        public string RunawayEndLabel => LocalizationManager.Get("ButtonRunawayEnd");

        public AsyncRelayCommand<ProcessMetric> TerminateProcessCommand { get; }
        public AsyncRelayCommand<ProcessMetric> TrimProcessMemoryCommand { get; }
        public AsyncRelayCommand<RunawayProcess> EndRunawayCommand { get; }
        public RelayCommand<ProcessMetric> InspectProcessCommand { get; }
        public RelayCommand<ProcessMetric> OpenFolderCommand { get; }
        public RelayCommand<ProcessMetric> SearchOnlineCommand { get; }
        public RelayCommand<ProcessMetric> SuspendProcessCommand { get; }
        public RelayCommand<ProcessMetric> ResumeProcessCommand { get; }
        public RelayCommand<ProcessMetric> SetPriorityHighCommand { get; }
        public RelayCommand<ProcessMetric> SetPriorityAboveNormalCommand { get; }
        public RelayCommand<ProcessMetric> SetPriorityNormalCommand { get; }
        public RelayCommand<ProcessMetric> SetPriorityBelowNormalCommand { get; }
        public RelayCommand<ProcessMetric> SetPriorityIdleCommand { get; }
        public RelayCommand<string> SortCommand { get; }
        public RelayCommand ClearSearchCommand { get; }

        public event Action<string, NotificationType>? ShowToastRequested;
        public event Func<Task>? RefreshTelemetryRequested;

        private List<ProcessMetric> _allProcesses = new();

        public ProcessesViewModel()
        {
            LocalizationManager.LanguageChanged += () =>
            {
                OnPropertyChanged(string.Empty);
                _processes.Clear();
                ApplyFilter();
            };
            ClearSearchCommand = new RelayCommand(() => SearchFilter = string.Empty);

            TerminateProcessCommand = new AsyncRelayCommand<ProcessMetric>(async item =>
            {
                if (item == null) return;

                string contextLine = !string.IsNullOrWhiteSpace(item.WindowTitle)
                    ? item.WindowTitle
                    : item.SubtitleText;
                string prompt = string.Format(
                    LocalizationManager.Get("ConfirmTerminateBody"),
                    item.Name,
                    item.Id,
                    contextLine);
                bool confirmed = ModernDialog.Confirm(
                    prompt,
                    LocalizationManager.Get("ConfirmTerminateTitle"),
                    DialogKind.Danger);
                if (!confirmed) return;

                // Two-phase close: attempts graceful close first, then escalates to reverse-topological
                // tree termination with (PID, StartTime) PID-reuse protection (AGENTS rule 12).
                var (success, message) = await Task.Run(() =>
                    ProcessManager.CloseProcessWithEscalationAsync(item.Id, item.Name, item.StartTime));

                if (success)
                {
                    _allProcesses.Remove(item);
                    _processes.Remove(item);
                    ShowToastRequested?.Invoke(
                        string.Format(LocalizationManager.Get("ToastProcessEnded"), $"{item.Name} (PID {item.Id})"),
                        NotificationType.Success);
                }
                else
                {
                    ShowToastRequested?.Invoke(
                        string.Format(LocalizationManager.Get("ToastProcessCloseFailed"), item.Name, item.Id, message),
                        NotificationType.Error);
                }
            });

            EndRunawayCommand = new AsyncRelayCommand<RunawayProcess>(async item =>
            {
                if (item == null) return;

                // Detection is a filter for human attention, never a verdict (AGENTS rule 13).
                string prompt = string.Format(LocalizationManager.Get("ConfirmRunawayKill"), item.Name, item.Pid, item.Reason, item.CommandLine);
                if (!ModernDialog.Confirm(prompt, LocalizationManager.Get("ConfirmRunawayTitle"), DialogKind.Danger)) return;

                // The sampled StartTime aborts the kill if the PID was recycled since the sample (AGENTS rule 12).
                string message = string.Empty;
                bool killed = await Task.Run(() => ProcessManager.TerminateProcessTree(item.Pid, true, out message, item.StartTime));
                if (killed)
                {
                    _runawayProcesses.Remove(item);
                    NotifyRunawayChanged();
                    ShowToastRequested?.Invoke(string.Format(LocalizationManager.Get("ToastRunawayKilled"), item.Name, item.Pid), NotificationType.Success);
                }
                else
                {
                    ShowToastRequested?.Invoke(string.Format(LocalizationManager.Get("ToastRunawayKillFailed"), item.Name, item.Pid, message), NotificationType.Error);
                }
            });

            InspectProcessCommand = new RelayCommand<ProcessMetric>(item =>
            {
                var target = item ?? SelectedProcess;
                if (target == null) return;

                var win = new ProcessDetailsWindow(target);
                if (Application.Current?.MainWindow != null && Application.Current.MainWindow.IsVisible)
                {
                    win.Owner = Application.Current.MainWindow;
                }
                win.ShowDialog();
            });

            OpenFolderCommand = new RelayCommand<ProcessMetric>(item =>
            {
                var target = item ?? SelectedProcess;
                if (target == null) return;

                if (!ProcessManager.OpenProcessLocation(target.Id, out string error))
                {
                    ShowToastRequested?.Invoke(error, NotificationType.Warning);
                }
            });

            SearchOnlineCommand = new RelayCommand<ProcessMetric>(item =>
            {
                var target = item ?? SelectedProcess;
                if (target != null) ProcessManager.SearchProcessOnline(target.Name);
            });

            TrimProcessMemoryCommand = new AsyncRelayCommand<ProcessMetric>(async item =>
            {
                var target = item ?? SelectedProcess;
                if (target == null) return;

                var (ok, freedMB, error) = await Task.Run(() =>
                {
                    bool trimmed = MemoryOptimizer.TrimProcessWorkingSet(target.Id, target.Name, out double freed, out string err, target.StartTime);
                    return (trimmed, freed, err);
                });

                if (ok)
                {
                    if (RefreshTelemetryRequested != null)
                    {
                        await RefreshTelemetryRequested.Invoke();
                    }

                    string msg = freedMB >= 0.5
                        ? string.Format(LocalizationManager.Get("ToastProcessRamTrimmed"), target.Name, freedMB)
                        : string.Format(LocalizationManager.Get("ToastProcessRamTrimmedMinimal"), target.Name);
                    ShowToastRequested?.Invoke(msg, NotificationType.Success);
                }
                else
                {
                    ShowToastRequested?.Invoke(error, NotificationType.Warning);
                }
            });

            SuspendProcessCommand = new RelayCommand<ProcessMetric>(item =>
            {
                var target = item ?? SelectedProcess;
                if (target == null) return;

                if (ProcessManager.SuspendProcess(target.Id, target.Name, out string msg))
                {
                    ShowToastRequested?.Invoke(string.Format(LocalizationManager.Get("ToastProcessSuspended"), target.Name), NotificationType.Info);
                }
                else
                {
                    ShowToastRequested?.Invoke(msg, NotificationType.Error);
                }
            });

            ResumeProcessCommand = new RelayCommand<ProcessMetric>(item =>
            {
                var target = item ?? SelectedProcess;
                if (target == null) return;

                if (ProcessManager.ResumeProcess(target.Id, target.Name, out string msg))
                {
                    ShowToastRequested?.Invoke(string.Format(LocalizationManager.Get("ToastProcessResumed"), target.Name), NotificationType.Success);
                }
                else
                {
                    ShowToastRequested?.Invoke(msg, NotificationType.Error);
                }
            });

            SetPriorityHighCommand = new RelayCommand<ProcessMetric>(item => ApplyPriority(item, ProcessPriorityClass.High));
            SetPriorityAboveNormalCommand = new RelayCommand<ProcessMetric>(item => ApplyPriority(item, ProcessPriorityClass.AboveNormal));
            SetPriorityNormalCommand = new RelayCommand<ProcessMetric>(item => ApplyPriority(item, ProcessPriorityClass.Normal));
            SetPriorityBelowNormalCommand = new RelayCommand<ProcessMetric>(item => ApplyPriority(item, ProcessPriorityClass.BelowNormal));
            SetPriorityIdleCommand = new RelayCommand<ProcessMetric>(item => ApplyPriority(item, ProcessPriorityClass.Idle));

            SortCommand = new RelayCommand<string>(col =>
            {
                if (col == _sortColumn) _sortDescending = !_sortDescending;
                else { _sortColumn = col ?? "Cpu"; _sortDescending = true; }
                OnPropertyChanged(nameof(SortColumn));
                OnPropertyChanged(nameof(SortDescending));
                OnPropertyChanged(nameof(IsSortCpu));
                OnPropertyChanged(nameof(IsSortRam));
                OnPropertyChanged(nameof(IsSortName));
                OnPropertyChanged(nameof(IsSortPid));
                OnPropertyChanged(nameof(SortCpuLabel));
                OnPropertyChanged(nameof(SortRamLabel));
                OnPropertyChanged(nameof(SortNameLabel));
                OnPropertyChanged(nameof(SortPidLabel));
                ApplyFilter();
            });
        }

        private void ApplyPriority(ProcessMetric? item, ProcessPriorityClass priority)
        {
            var target = item ?? SelectedProcess;
            if (target == null) return;

            if (ProcessManager.SetProcessPriority(target.Id, priority, out string msg))
            {
                target.PriorityClass = priority.ToString();
                ShowToastRequested?.Invoke(
                    string.Format(LocalizationManager.Get("ToastPriorityChanged"), target.Name, priority),
                    NotificationType.Success);
            }
            else
            {
                ShowToastRequested?.Invoke(msg, NotificationType.Error);
            }
        }

        public void Update(List<ProcessMetric> processes)
        {
            _allProcesses = processes ?? new();
            ApplyFilter();
        }

        public void UpdateRunaway(List<RunawayProcess> runaway)
        {
            var target = runaway ?? new List<RunawayProcess>();
            for (int i = 0; i < target.Count; i++)
            {
                var item = target[i];
                if (i >= _runawayProcesses.Count)
                {
                    _runawayProcesses.Add(item);
                    continue;
                }

                var current = _runawayProcesses[i];
                if (current.Pid != item.Pid || current.StartTime != item.StartTime ||
                    current.CpuPercent != item.CpuPercent || current.Reason != item.Reason || current.AgeDisplay != item.AgeDisplay)
                {
                    _runawayProcesses[i] = item;
                }
            }

            while (_runawayProcesses.Count > target.Count)
            {
                _runawayProcesses.RemoveAt(_runawayProcesses.Count - 1);
            }
            NotifyRunawayChanged();
        }

        private void NotifyRunawayChanged()
        {
            OnPropertyChanged(nameof(HasRunaway));
            OnPropertyChanged(nameof(RunawayTitle));
        }

        private void ApplyFilter()
        {
            var query = _allProcesses.AsEnumerable();
            if (!string.IsNullOrWhiteSpace(_searchFilter))
            {
                query = query.Where(p =>
                    p.Name.Contains(_searchFilter, StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrEmpty(p.FriendlyName) && p.FriendlyName.Contains(_searchFilter, StringComparison.OrdinalIgnoreCase)) ||
                    p.Id.ToString().Contains(_searchFilter));
            }

            query = _sortColumn switch
            {
                "Ram" => _sortDescending ? query.OrderByDescending(p => p.MemoryMB) : query.OrderBy(p => p.MemoryMB),
                "Name" => _sortDescending ? query.OrderByDescending(p => p.Name) : query.OrderBy(p => p.Name),
                "Pid" => _sortDescending ? query.OrderByDescending(p => p.Id) : query.OrderBy(p => p.Id),
                _ => _sortDescending ? query.OrderByDescending(p => p.CpuPercent) : query.OrderBy(p => p.CpuPercent)
            };

            var targetList = query.ToList();
            _processes.SyncInPlace(targetList, (a, b) =>
                a.Id == b.Id && a.CpuPercent == b.CpuPercent && a.MemoryMB == b.MemoryMB &&
                a.PrivateMemoryMB == b.PrivateMemoryMB && a.IsResponding == b.IsResponding);
        }
    }
}