using System;
using System.Collections.Generic;
using SystemCoreMonitor.Core;
using SystemCoreMonitor.Models;

namespace SystemCoreMonitor.Modules
{
    public class MemoryCollector
    {
        public const int MaxHistorySamples = 24;

        private readonly object _historyLock = new object();
        private readonly Queue<double> _history = new Queue<double>(MaxHistorySamples);

        public MemoryMetric Sample()
        {
            // Stack-allocated Win32 structs: zero GC heap pressure and completely thread-safe
            var memStatus = NativeMethods.MEMORYSTATUSEX.Create();
            if (!NativeMethods.GlobalMemoryStatusEx(ref memStatus) || memStatus.ullTotalPhys == 0)
            {
                return new MemoryMetric();
            }

            ulong totalPhysBytes = memStatus.ullTotalPhys;
            ulong availPhysBytes = Math.Min(memStatus.ullAvailPhys, totalPhysBytes);
            ulong usedPhysBytes  = totalPhysBytes - availPhysBytes;

            // Exact byte-derived metrics avoid double-rounding drift and integer truncation
            double totalGB = MetricFormatting.BytesToGB(totalPhysBytes);
            double freeGB  = MetricFormatting.BytesToGB(availPhysBytes);
            double usedGB  = MetricFormatting.BytesToGB(usedPhysBytes);
            double loadPct = Math.Clamp(Math.Round((usedPhysBytes * 100.0) / totalPhysBytes, 1), 0.0, 100.0);

            // Fallback commit values from MEMORYSTATUSEX (ullTotalPageFile is system/process commit limit)
            ulong commitLimitBytes = memStatus.ullTotalPageFile;
            ulong commitUsedBytes  = memStatus.ullTotalPageFile >= memStatus.ullAvailPageFile
                ? memStatus.ullTotalPageFile - memStatus.ullAvailPageFile
                : 0UL;
            ulong commitPeakBytes      = commitUsedBytes;
            ulong cachedBytes          = 0UL;
            ulong kernelTotalBytes     = 0UL;
            ulong kernelPagedBytes     = 0UL;
            ulong kernelNonPagedBytes  = 0UL;

            var perfInfo = NativeMethods.PERFORMANCE_INFORMATION.Create();
            if (NativeMethods.GetPerformanceInfo(ref perfInfo, perfInfo.cb) && perfInfo.PageSize > 0)
            {
                ulong pageSize = (ulong)perfInfo.PageSize;
                commitUsedBytes     = (ulong)perfInfo.CommitTotal * pageSize;
                commitLimitBytes    = (ulong)perfInfo.CommitLimit * pageSize;
                commitPeakBytes     = (ulong)perfInfo.CommitPeak * pageSize;
                cachedBytes         = (ulong)perfInfo.SystemCache * pageSize;
                kernelTotalBytes    = (ulong)perfInfo.KernelTotal * pageSize;
                kernelPagedBytes    = (ulong)perfInfo.KernelPaged * pageSize;
                kernelNonPagedBytes = (ulong)perfInfo.KernelNonpaged * pageSize;
            }

            double commitUsedGB  = MetricFormatting.BytesToGB(commitUsedBytes);
            double commitLimitGB = MetricFormatting.BytesToGB(commitLimitBytes);
            double commitPeakGB  = MetricFormatting.BytesToGB(commitPeakBytes);
            double commitPct     = commitLimitBytes > 0
                ? Math.Clamp(Math.Round((commitUsedBytes * 100.0) / commitLimitBytes, 1), 0.0, 100.0)
                : 0.0;

            // Actual PageFile capacity is CommitLimit minus PhysicalTotal
            ulong pageFileTotalBytes = commitLimitBytes > totalPhysBytes ? (commitLimitBytes - totalPhysBytes) : 0UL;
            ulong pageFileUsedBytes  = commitUsedBytes > usedPhysBytes ? Math.Min(commitUsedBytes - usedPhysBytes, pageFileTotalBytes) : 0UL;

            double pfTotalGB = MetricFormatting.BytesToGB(pageFileTotalBytes);
            double pfUsedGB  = MetricFormatting.BytesToGB(pageFileUsedBytes);

            // Effective memory pressure factors in both physical exhaustion and system commit limit proximity (OOM risk)
            double effectivePressure = Math.Max(loadPct, commitPct >= 85.0 ? commitPct : 0.0);
            string status = MetricFormatting.ClassifyStatus(effectivePressure);

            List<double> historySnapshot;
            lock (_historyLock)
            {
                if (_history.Count == 0)
                {
                    // Pre-seed history on first sample so the dashboard sparkline renders cleanly from tick 1
                    for (int i = 0; i < MaxHistorySamples; i++)
                    {
                        _history.Enqueue(loadPct);
                    }
                }
                else
                {
                    while (_history.Count >= MaxHistorySamples)
                    {
                        _history.Dequeue();
                    }
                    _history.Enqueue(loadPct);
                }

                historySnapshot = new List<double>(_history);
            }

            return new MemoryMetric
            {
                LoadPercent     = loadPct,
                TotalGB         = totalGB,
                UsedGB          = usedGB,
                FreeGB          = freeGB,
                CachedGB        = MetricFormatting.BytesToGB(cachedBytes),
                CommitUsedGB    = commitUsedGB,
                CommitLimitGB   = commitLimitGB,
                CommitPeakGB    = commitPeakGB,
                CommitPercent   = commitPct,
                PageFileTotalGB = pfTotalGB,
                PageFileUsedGB  = pfUsedGB,
                KernelPoolMB    = MetricFormatting.BytesToMB(kernelTotalBytes, 0),
                KernelPagedMB   = MetricFormatting.BytesToMB(kernelPagedBytes, 0),
                KernelNonPagedMB = MetricFormatting.BytesToMB(kernelNonPagedBytes, 0),
                Status          = status,
                HistoryLoads    = historySnapshot
            };
        }
    }
}
