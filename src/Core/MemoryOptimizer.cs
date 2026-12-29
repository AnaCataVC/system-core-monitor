using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Threading;

namespace SystemCoreMonitor.Core
{
    public sealed class MemoryOptimizationResult
    {
        public double FreedMB { get; init; }
        public int ProcessesTrimmed { get; init; }
        public int ProtectedForegroundCount { get; init; }
        public double BeforeLoadPercent { get; init; }
        public double AfterLoadPercent { get; init; }
        public long DurationMs { get; init; }
        public bool SkippedBusy { get; init; }
    }

    public static class MemoryOptimizer
    {
        /// <summary>
        /// Processes below 8 MB working set yield negligible physical memory savings while paying
        /// soft/hard page-fault overhead on their next wake-up, so the optimizer leaves them untouched.
        /// </summary>
        public const ulong MinimumTrimWorkingSetBytes = 8UL * 1024UL * 1024UL;

        private static int _isOptimizing;

        /// <summary>
        /// Latency-sensitive desktop shell, input, audio, and security processes excluded from
        /// working-set trimming in addition to <see cref="ProcessManager.IsProtected"/>.
        /// </summary>
        private static readonly HashSet<string> LatencySensitiveExclusions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Memory Compression",
            "Registry",
            "ShellExperienceHost",
            "StartMenuExperienceHost",
            "SearchHost",
            "TextInputHost",
            "ctfmon",
            "chsime",
            "Widgets",
            "WidgetService",
            "GameBar",
            "GameBarFTServer",
            "MsMpEng",
            "NisSrv",
            "SecurityHealthService"
        };

        public static bool IsOptimizationRunning => Volatile.Read(ref _isOptimizing) != 0;

        public static bool IsTrimExcluded(string? processName)
        {
            if (string.IsNullOrWhiteSpace(processName)) return true;

            string normalized = processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                ? Path.GetFileNameWithoutExtension(processName)
                : processName;

            if (string.IsNullOrEmpty(normalized)) return true;
            return ProcessManager.IsProtected(normalized) || LatencySensitiveExclusions.Contains(normalized);
        }

        /// <summary>
        /// Backward-compatible entrypoint returning net freed physical RAM in MB.
        /// </summary>
        public static double OptimizeWorkingSet(out int processesTrimmed)
        {
            var result = OptimizeMemoryDetailed();
            processesTrimmed = result.ProcessesTrimmed;
            return result.FreedMB;
        }

        /// <summary>
        /// Safely trims working sets of eligible background user-session processes using minimal
        /// Win32 privileges (PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_SET_QUOTA), protecting
        /// Session 0 services, shell/audio components, and the entire foreground application tree.
        /// </summary>
        public static MemoryOptimizationResult OptimizeMemoryDetailed()
        {
            if (Interlocked.CompareExchange(ref _isOptimizing, 1, 0) != 0)
            {
                return new MemoryOptimizationResult { SkippedBusy = true };
            }

            var sw = Stopwatch.StartNew();
            int processesTrimmed = 0;
            int protectedForegroundCount = 0;

            try
            {
                var memBefore = NativeMethods.MEMORYSTATUSEX.Create();
                bool hasBefore = NativeMethods.GlobalMemoryStatusEx(ref memBefore) && memBefore.ullTotalPhys > 0;
                double beforePct = hasBefore
                    ? Math.Round(((memBefore.ullTotalPhys - Math.Min(memBefore.ullAvailPhys, memBefore.ullTotalPhys)) * 100.0) / memBefore.ullTotalPhys, 1)
                    : 0.0;

                int selfPid = 0;
                uint selfSessionId = 1;
                try
                {
                    using var selfProc = Process.GetCurrentProcess();
                    selfPid = selfProc.Id;
                    selfSessionId = (uint)selfProc.SessionId;
                }
                catch { }

                int foregroundPid = GetActiveForegroundPid();

                // 1. Compact LOH and trim our own CLR + native working set using 64-bit safe SIZE_T (-1)
                try
                {
                    GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
                    GC.WaitForPendingFinalizers();
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);

                    using var selfProc = Process.GetCurrentProcess();
                    if (NativeMethods.SetProcessWorkingSetSize(selfProc.Handle, new IntPtr(-1), new IntPtr(-1)))
                    {
                        processesTrimmed++;
                    }
                }
                catch { }

                // 2. Capture atomic Toolhelp32 process snapshot (<1 ms, zero System.Diagnostics.Process allocations)
                var snapshotEntries = CaptureProcessSnapshot(out var parentToChildren);

                // If the user is actively interacting with another application (e.g. optimizing via Tray,
                // Mini Widget, or Auto-Trim), protect both its root window PID and its active child processes
                // (renderers, GPU workers, language servers) to avoid UI page-fault stutters.
                var foregroundTree = new HashSet<int>();
                if (foregroundPid > 4 && foregroundPid != selfPid)
                {
                    CollectProcessSubtree(foregroundPid, parentToChildren, foregroundTree);
                    protectedForegroundCount = foregroundTree.Count;
                }

                uint trimAccess = NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION | NativeMethods.PROCESS_SET_QUOTA;
                uint pmcSize = (uint)Marshal.SizeOf<NativeMethods.PROCESS_MEMORY_COUNTERS>();

                foreach (var entry in snapshotEntries)
                {
                    int pid = entry.Pid;
                    if (pid <= 4 || pid == selfPid) continue;
                    if (foregroundTree.Contains(pid)) continue;
                    if (IsTrimExcluded(entry.ExeName)) continue;

                    // Isolate Session 0 system services and processes belonging to other user sessions
                    if (!NativeMethods.ProcessIdToSessionId((uint)pid, out uint procSessionId) ||
                        procSessionId == 0 ||
                        (selfSessionId > 0 && procSessionId != selfSessionId))
                    {
                        continue;
                    }

                    IntPtr hProc = NativeMethods.OpenProcess(trimAccess, false, pid);
                    if (hProc == IntPtr.Zero) continue;

                    try
                    {
                        if (NativeMethods.GetProcessMemoryInfo(hProc, out var pmc, pmcSize) &&
                            pmc.WorkingSetSize < MinimumTrimWorkingSetBytes)
                        {
                            continue;
                        }

                        if (NativeMethods.EmptyWorkingSet(hProc))
                        {
                            processesTrimmed++;
                        }
                    }
                    catch { }
                    finally
                    {
                        NativeMethods.CloseHandle(hProc);
                    }
                }

                var memAfter = NativeMethods.MEMORYSTATUSEX.Create();
                bool hasAfter = NativeMethods.GlobalMemoryStatusEx(ref memAfter) && memAfter.ullTotalPhys > 0;
                double afterPct = hasAfter
                    ? Math.Round(((memAfter.ullTotalPhys - Math.Min(memAfter.ullAvailPhys, memAfter.ullTotalPhys)) * 100.0) / memAfter.ullTotalPhys, 1)
                    : beforePct;

                double freedMB = 0.0;
                if (hasBefore && hasAfter && memAfter.ullAvailPhys > memBefore.ullAvailPhys)
                {
                    ulong freedBytes = memAfter.ullAvailPhys - memBefore.ullAvailPhys;
                    freedMB = Math.Round((double)freedBytes / (1024.0 * 1024.0), 1);
                }

                sw.Stop();
                return new MemoryOptimizationResult
                {
                    FreedMB = freedMB,
                    ProcessesTrimmed = processesTrimmed,
                    ProtectedForegroundCount = protectedForegroundCount,
                    BeforeLoadPercent = beforePct,
                    AfterLoadPercent = afterPct,
                    DurationMs = sw.ElapsedMilliseconds,
                    SkippedBusy = false
                };
            }
            finally
            {
                Volatile.Write(ref _isOptimizing, 0);
            }
        }

        /// <summary>
        /// Safely trims the physical working set of a single user process without terminating it.
        /// Validates live session isolation, optional <paramref name="expectedStartTime"/> (PID reuse guard),
        /// and live executable name against <see cref="IsTrimExcluded"/> before trimming.
        /// </summary>
        public static bool TrimProcessWorkingSet(
            int pid,
            string? processName,
            out double freedMB,
            out string errorMessage,
            DateTime expectedStartTime = default)
        {
            freedMB = 0.0;
            errorMessage = string.Empty;
            bool isEs = LocalizationManager.CurrentLanguage != "en";

            if (pid <= 4 || IsTrimExcluded(processName))
            {
                errorMessage = isEs
                    ? $"El proceso '{processName}' está protegido por el sistema y no admite recorte de memoria."
                    : $"Process '{processName}' is protected by the system and cannot be trimmed.";
                return false;
            }

            int selfPid = 0;
            uint selfSessionId = 1;
            try
            {
                using var self = Process.GetCurrentProcess();
                selfPid = self.Id;
                selfSessionId = (uint)self.SessionId;
            }
            catch { }

            if (!NativeMethods.ProcessIdToSessionId((uint)pid, out uint sessionId) ||
                sessionId == 0 ||
                (selfSessionId > 0 && sessionId != selfSessionId))
            {
                errorMessage = isEs
                    ? $"El proceso '{processName}' pertenece a otra sesión o a la Sesión 0 del sistema."
                    : $"Process '{processName}' belongs to another session or System Session 0.";
                return false;
            }

            if (expectedStartTime != default)
            {
                DateTime liveStart = ProcessManager.TryGetStartTime(pid);
                if (liveStart != DateTime.MinValue && liveStart != expectedStartTime)
                {
                    errorMessage = isEs
                        ? $"El PID {pid} ya no corresponde al proceso seleccionado '{processName}'."
                        : $"PID {pid} no longer identifies the sampled process '{processName}'.";
                    return false;
                }
            }

            string? liveExePath = ProcessManager.GetProcessExecutablePath(pid);
            string? liveName = !string.IsNullOrEmpty(liveExePath) ? Path.GetFileNameWithoutExtension(liveExePath) : null;
            if (!string.IsNullOrEmpty(liveName) && IsTrimExcluded(liveName))
            {
                errorMessage = isEs
                    ? $"El proceso '{liveName}' está protegido por el sistema y no admite recorte de memoria."
                    : $"Process '{liveName}' is protected by the system and cannot be trimmed.";
                return false;
            }

            uint access = NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION | NativeMethods.PROCESS_SET_QUOTA;
            IntPtr hProc = NativeMethods.OpenProcess(access, false, pid);
            if (hProc == IntPtr.Zero)
            {
                errorMessage = isEs
                    ? $"Acceso denegado al optimizar '{processName}' (requiere permisos elevados)."
                    : $"Access denied while trimming '{processName}' (requires elevated privileges).";
                return false;
            }

            try
            {
                uint pmcSize = (uint)Marshal.SizeOf<NativeMethods.PROCESS_MEMORY_COUNTERS>();
                bool hasBefore = NativeMethods.GetProcessMemoryInfo(hProc, out var before, pmcSize);

                bool ok;
                if (pid == selfPid)
                {
                    GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
                    ok = NativeMethods.SetProcessWorkingSetSize(hProc, new IntPtr(-1), new IntPtr(-1));
                }
                else
                {
                    ok = NativeMethods.EmptyWorkingSet(hProc);
                }

                if (!ok)
                {
                    errorMessage = isEs
                        ? $"No se pudo reducir el conjunto de trabajo de '{processName}'."
                        : $"Could not trim working set for '{processName}'.";
                    return false;
                }

                if (hasBefore && NativeMethods.GetProcessMemoryInfo(hProc, out var after, pmcSize) &&
                    before.WorkingSetSize > after.WorkingSetSize)
                {
                    ulong delta = (ulong)(before.WorkingSetSize - after.WorkingSetSize);
                    freedMB = Math.Round((double)delta / (1024.0 * 1024.0), 1);
                }

                return true;
            }
            finally
            {
                NativeMethods.CloseHandle(hProc);
            }
        }

        private static int GetActiveForegroundPid()
        {
            try
            {
                IntPtr fgHwnd = NativeMethods.GetForegroundWindow();
                if (fgHwnd != IntPtr.Zero)
                {
                    NativeMethods.GetWindowThreadProcessId(fgHwnd, out uint fgPid);
                    return (int)fgPid;
                }
            }
            catch { }
            return 0;
        }

        private readonly struct ProcessSnapshotNode
        {
            public int Pid { get; init; }
            public int ParentPid { get; init; }
            public string ExeName { get; init; }
        }

        private static List<ProcessSnapshotNode> CaptureProcessSnapshot(out Dictionary<int, List<int>> parentToChildren)
        {
            var nodes = new List<ProcessSnapshotNode>(256);
            parentToChildren = new Dictionary<int, List<int>>();

            IntPtr hSnap = NativeMethods.CreateToolhelp32Snapshot(NativeMethods.TH32CS_SNAPPROCESS, 0);
            if (hSnap == IntPtr.Zero || hSnap == new IntPtr(-1))
            {
                return nodes;
            }

            try
            {
                var pe = new NativeMethods.PROCESSENTRY32
                {
                    dwSize = (uint)Marshal.SizeOf<NativeMethods.PROCESSENTRY32>()
                };

                if (NativeMethods.Process32First(hSnap, ref pe))
                {
                    do
                    {
                        int pid = (int)pe.th32ProcessID;
                        int ppid = (int)pe.th32ParentProcessID;
                        string name = pe.szExeFile ?? string.Empty;

                        nodes.Add(new ProcessSnapshotNode
                        {
                            Pid = pid,
                            ParentPid = ppid,
                            ExeName = name
                        });

                        if (!parentToChildren.TryGetValue(ppid, out var children))
                        {
                            children = new List<int>(4);
                            parentToChildren[ppid] = children;
                        }
                        children.Add(pid);
                    } while (NativeMethods.Process32Next(hSnap, ref pe));
                }
            }
            finally
            {
                NativeMethods.CloseHandle(hSnap);
            }

            return nodes;
        }

        public static void CollectProcessSubtree(int rootPid, Dictionary<int, List<int>> parentToChildren, HashSet<int> result)
        {
            if (rootPid <= 4 || parentToChildren == null || result == null) return;

            DateTime rootStart = ProcessManager.TryGetStartTime(rootPid);
            var queue = new Queue<(int Pid, DateTime Start)>();
            queue.Enqueue((rootPid, rootStart));
            result.Add(rootPid);

            while (queue.Count > 0 && result.Count < 512)
            {
                var current = queue.Dequeue();
                if (!parentToChildren.TryGetValue(current.Pid, out var children)) continue;

                foreach (int childPid in children)
                {
                    if (childPid <= 4 || result.Contains(childPid)) continue;

                    DateTime childStart = ProcessManager.TryGetStartTime(childPid);
                    // Respect PID-reuse invariant: a real child cannot have started before its parent
                    if (current.Start != DateTime.MinValue &&
                        childStart != DateTime.MinValue &&
                        childStart < current.Start)
                    {
                        continue;
                    }

                    result.Add(childPid);
                    queue.Enqueue((childPid, childStart));
                }
            }
        }
    }
}
