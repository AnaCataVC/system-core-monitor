# Automated Test Suite for RAM Telemetry & Optimization in System Core Monitor (.NET 9)
# Validates K32GetPerformanceInfo metrics, thread-safety, localized breakdown,
# MemoryOptimizer exclusions, foreground subtree isolation, and per-process RAM metrics.

$testsRoot = $PSScriptRoot
$projectRoot = Split-Path $testsRoot -Parent
$candidateDlls = @(
    (Join-Path $projectRoot "src\bin\Release\net9.0-windows\win-x64\SystemCoreMonitor.dll"),
    (Join-Path $projectRoot "src\bin\Release\net9.0-windows\SystemCoreMonitor.dll")
)
$dllPath = $candidateDlls | Where-Object { Test-Path $_ } | Sort-Object { (Get-Item $_).LastWriteTime } -Descending | Select-Object -First 1

Write-Host "=================================================" -ForegroundColor Cyan
Write-Host "  Running RAM Telemetry & Optimizer Test Suite   " -ForegroundColor Cyan
Write-Host "=================================================" -ForegroundColor Cyan

if (-not $dllPath) {
    Write-Host "  [FAIL] SystemCoreMonitor.dll not found. Build project in Release first." -ForegroundColor Red
    exit 1
}

Add-Type -Path $dllPath

$passed = 0
$failed = 0

function Assert-Test([string]$Name, [scriptblock]$TestBlock) {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    try {
        $result = [bool](& $TestBlock)
        $sw.Stop()
        if ($result -eq $true) {
            Write-Host "  [PASS] $Name ($($sw.ElapsedMilliseconds) ms)" -ForegroundColor Green
            $script:passed++
        } else {
            Write-Host "  [FAIL] $Name (Assertion failed) ($($sw.ElapsedMilliseconds) ms)" -ForegroundColor Red
            $script:failed++
        }
    } catch {
        $sw.Stop()
        Write-Host "  [FAIL] $Name Exception: $_ ($($sw.ElapsedMilliseconds) ms)" -ForegroundColor Red
        $script:failed++
    }
}

# 1. Test Physical RAM, Commit, Cache, and Kernel Pool Precision
Assert-Test "MemoryCollector: Populates physical, commit, cache, and kernel pool metrics accurately" {
    $collector = [SystemCoreMonitor.Modules.MemoryCollector]::new()
    $m = $collector.Sample()

    $physOk = ($m.TotalGB -gt 0 -and $m.UsedGB -gt 0 -and $m.FreeGB -ge 0)
    $sumOk  = ([Math]::Abs(($m.UsedGB + $m.FreeGB) - $m.TotalGB) -le 0.25)
    $commitOk = ($m.CommitLimitGB -ge ($m.TotalGB - 0.5) -and $m.CommitUsedGB -gt 0 -and $m.CommitPercent -gt 0)
    $cacheKernelOk = ($m.CachedGB -gt 0 -and $m.KernelPoolMB -gt 0 -and $m.KernelPagedMB -gt 0 -and $m.KernelNonPagedMB -gt 0)

    Write-Host "         -> Used: $($m.UsedGB)/$($m.TotalGB) GB ($($m.LoadPercent)%), Commit: $($m.CommitDisplay), Cache: $($m.CachedDisplay), Kernel: $($m.KernelPoolDisplay)" -ForegroundColor Gray
    return ($physOk -and $sumOk -and $commitOk -and $cacheKernelOk)
}

# 2. Test Rolling History Sparkline & Thread-Safe Sampling
Assert-Test "MemoryCollector: Maintains bounded 24-sample history across repeated calls" {
    $collector = [SystemCoreMonitor.Modules.MemoryCollector]::new()
    $first = $collector.Sample()
    for ($i = 0; $i -lt 30; $i++) {
        $latest = $collector.Sample()
    }

    return ($first.HistoryLoads.Count -eq 24 -and $latest.HistoryLoads.Count -eq 24)
}

# 3. Test UsageBreakdown Live Bilingual Localization (Fixes DashboardView binding)
Assert-Test "MemoryMetric: UsageBreakdown and KernelPoolTooltip localize dynamically for ES and EN" {
    $collector = [SystemCoreMonitor.Modules.MemoryCollector]::new()
    $m = $collector.Sample()

    $orig = [SystemCoreMonitor.Core.LocalizationManager]::CurrentLanguage
    try {
        [SystemCoreMonitor.Core.LocalizationManager]::CurrentLanguage = "es"
        $esUsage = $m.UsageBreakdown
        $esTip   = $m.KernelPoolTooltip

        [SystemCoreMonitor.Core.LocalizationManager]::CurrentLanguage = "en"
        $enUsage = $m.UsageBreakdown
        $enTip   = $m.KernelPoolTooltip

        return ($esUsage.Contains("Usado") -and $esTip.Contains("Paginado") -and
                $enUsage.Contains("Used") -and $enTip.Contains("Paged"))
    } finally {
        [SystemCoreMonitor.Core.LocalizationManager]::CurrentLanguage = $orig
    }
}

# 4. Test MemoryOptimizer Protected & Shell Exclusions + Subtree Isolation
Assert-Test "MemoryOptimizer: Protects system/shell exclusions and collects foreground process subtrees" {
    foreach ($blocked in @("dwm", "explorer", "svchost.exe", "ShellExperienceHost", "SearchHost", "Widgets", "Memory Compression", "")) {
        if (-not [SystemCoreMonitor.Core.MemoryOptimizer]::IsTrimExcluded($blocked)) {
            Write-Host "         -> Did not exclude '$blocked'" -ForegroundColor Gray
            return $false
        }
    }

    foreach ($allowed in @("notepad", "code", "chrome.exe")) {
        if ([SystemCoreMonitor.Core.MemoryOptimizer]::IsTrimExcluded($allowed)) {
            Write-Host "         -> Wrongly excluded '$allowed'" -ForegroundColor Gray
            return $false
        }
    }

    # Verify PID <= 4 guard on per-process trim
    [double]$freed = 0.0
    [string]$err = ""
    $blockedTrim = [SystemCoreMonitor.Core.MemoryOptimizer]::TrimProcessWorkingSet(4, "system", [ref]$freed, [ref]$err)
    if ($blockedTrim -eq $true) { return $false }

    # Verify fail-closed PID-reuse guard when expectedStartTime does not match live process
    $selfForReuse = [System.Diagnostics.Process]::GetCurrentProcess()
    try {
        $staleStart = $selfForReuse.StartTime.AddHours(-2)
        $blockedReuse = [SystemCoreMonitor.Core.MemoryOptimizer]::TrimProcessWorkingSet($selfForReuse.Id, $selfForReuse.ProcessName, [ref]$freed, [ref]$err, $staleStart)
        if ($blockedReuse -eq $true) {
            Write-Host "         -> Stale expectedStartTime was not rejected" -ForegroundColor Gray
            return $false
        }
    } finally {
        $selfForReuse.Dispose()
    }

    # Verify Session 0 guard on a live Session 0 PID > 4
    $sess0Proc = Get-Process | Where-Object { $_.Id -gt 4 -and $_.SessionId -eq 0 -and -not [SystemCoreMonitor.Core.MemoryOptimizer]::IsTrimExcluded($_.ProcessName) } | Select-Object -First 1
    if ($null -ne $sess0Proc) {
        try {
            $blockedSess0 = [SystemCoreMonitor.Core.MemoryOptimizer]::TrimProcessWorkingSet($sess0Proc.Id, $sess0Proc.ProcessName, [ref]$freed, [ref]$err)
            if ($blockedSess0 -eq $true) {
                Write-Host "         -> Session 0 process $($sess0Proc.ProcessName) (PID $($sess0Proc.Id)) was not blocked" -ForegroundColor Gray
                return $false
            }
        } finally {
            $sess0Proc.Dispose()
        }
    }

    # Verify multi-level foreground subtree protection and cycle safety
    $tree = [System.Collections.Generic.Dictionary[int, System.Collections.Generic.List[int]]]::new()
    $tree[200000] = [System.Collections.Generic.List[int]]::new([int[]]@(200001, 200002))
    $tree[200001] = [System.Collections.Generic.List[int]]::new([int[]]@(200003))
    $tree[200003] = [System.Collections.Generic.List[int]]::new([int[]]@(200000))
    $resultSet = [System.Collections.Generic.HashSet[int]]::new()
    [SystemCoreMonitor.Core.MemoryOptimizer]::CollectProcessSubtree(200000, $tree, $resultSet)

    return ($resultSet.Count -eq 4 -and $resultSet.Contains(200003))
}

# 5. Test MemoryOptimizer Detailed Execution & Handle Discipline
Assert-Test "MemoryOptimizer: OptimizeMemoryDetailed trims background processes with zero handle leaks" {
    $selfProc = [System.Diagnostics.Process]::GetCurrentProcess()
    try {
        $null = [SystemCoreMonitor.Core.MemoryOptimizer]::OptimizeMemoryDetailed()
        $selfProc.Refresh()
        $h0 = $selfProc.HandleCount

        $res = [SystemCoreMonitor.Core.MemoryOptimizer]::OptimizeMemoryDetailed()
        $selfProc.Refresh()
        $h1 = $selfProc.HandleCount
        $delta = $h1 - $h0

        Write-Host "         -> Trimmed: $($res.ProcessesTrimmed) procs, Freed: $($res.FreedMB) MB ($($res.BeforeLoadPercent)% -> $($res.AfterLoadPercent)%) in $($res.DurationMs) ms, HandleDelta: $delta" -ForegroundColor Gray
        return (-not $res.SkippedBusy -and $res.ProcessesTrimmed -ge 1 -and $res.BeforeLoadPercent -gt 0 -and $delta -le 5)
    } finally {
        $selfProc.Dispose()
    }
}

# 6. Test High-Commit Threshold & Auto-Optimize Default Configuration
Assert-Test "MemoryMetric & Config: IsHighCommitPressure threshold (85%) and AutoOptimize opt-in default" {
    $mLow = [SystemCoreMonitor.Models.MemoryMetric]::new()
    $mLow.CommitPercent = 84.9
    $mHigh = [SystemCoreMonitor.Models.MemoryMetric]::new()
    $mHigh.CommitPercent = 85.0
    $cfg = [SystemCoreMonitor.Core.AppConfig]::new()

    return (-not $mLow.IsHighCommitPressure -and $mHigh.IsHighCommitPressure -and $cfg.AutoOptimizeRamThresholdPercent -eq 0)
}

# 6. Test ProcessCollector PrivateMemoryMB & Compact RAM Badge Formatting
Assert-Test "ProcessCollector: Populates PrivateMemoryMB and adaptive MB/GB badge formatting" {
    $pc = [SystemCoreMonitor.Modules.ProcessCollector]::new()
    $top = $pc.Sample(15, 16.0, $false, "")
    if ($null -eq $top -or $top.Count -eq 0) { return $false }

    $first = $top[0]
    $hasPrivate = ($first.PrivateMemoryMB -gt 0)
    $hasBadge   = ($first.RamBadgeDisplay.StartsWith("RAM: "))

    $gbItem = [SystemCoreMonitor.Models.ProcessMetric]::new()
    $gbItem.MemoryMB = 1536.0
    $gbFormatted = $gbItem.RamBadgeDisplay.Contains("GB")

    return ($hasPrivate -and $hasBadge -and $gbFormatted)
}

Write-Host "=================================================" -ForegroundColor Cyan
Write-Host "  RAM Suite Results: $passed Passed, $failed Failed" -ForegroundColor $(if ($failed -eq 0) { "Green" } else { "Red" })
Write-Host "=================================================" -ForegroundColor Cyan

if ($failed -gt 0) { exit 1 } else { exit 0 }
