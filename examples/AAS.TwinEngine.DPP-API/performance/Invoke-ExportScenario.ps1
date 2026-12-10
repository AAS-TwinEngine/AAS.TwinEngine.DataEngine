#Requires -Version 7.0
<#
.SYNOPSIS
    Runs one Export Service performance scenario against the DPP-API example stack and evaluates it.

.DESCRIPTION
    1. Resets the DPP-API Compose stack, including its PostgreSQL volume.
    2. Starts the stack without the Export Service and bulk-loads AssetCount assets.
    3. Starts the Export Service and waits for the first run (and optionally an idempotent re-run).
    4. Reads peak CPU and memory for DataEngine, DPP Plugin, PostgreSQL and Export Service from
       Prometheus, relative to each container's configured Docker limits.
    5. Verifies run status, timeout, overlap, OOM kills/restarts and state-store ledger counts.
    6. Writes result.json and logs to a per-run folder and appends a row to results/summary.csv.

    Exit codes: 0 = Pass, 10 = Fail, 20 = Inconclusive (for example, missing metrics).
    Harness errors throw and return exit code 1.

.EXAMPLE
    ./Invoke-ExportScenario.ps1 -ScenarioName smoke -AssetCount 100 -ResetStack -Build -VerifyIdempotency
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^[A-Za-z0-9._-]+$')]
    [string]$ScenarioName,

    [ValidateRange(1, 1000000)][int]$AssetCount = 1000,
    [ValidateRange(1, 100000)][int]$BatchSize = 1000,

    [ValidatePattern('^\d+(\.\d+)?$')][string]$TwinEngineCpu = '0.5',
    [ValidatePattern('^\d+[kmg]$')][string]$TwinEngineMemory = '1g',
    [ValidatePattern('^\d+(\.\d+)?$')][string]$DppPluginCpu = '0.5',
    [ValidatePattern('^\d+[kmg]$')][string]$DppPluginMemory = '1g',
    [ValidatePattern('^\d+(\.\d+)?$')][string]$PostgresCpu = '2',
    [ValidatePattern('^\d+[kmg]$')][string]$PostgresMemory = '4g',
    [ValidatePattern('^\d+(\.\d+)?$')][string]$ExportServiceCpu = '1',
    [ValidatePattern('^\d+[kmg]$')][string]$ExportServiceMemory = '1g',

    [ValidateRange(1, 1440)][int]$RunTimeoutMinutes = 120,
    [ValidateRange(1, 256)][int]$Parallelism = 10,
    [ValidateRange(1, 10000)][int]$SourceLimit = 500,
    [ValidateRange(1, 600)][int]$HttpTimeoutSeconds = 30,

    [ValidateRange(1, 100)][double]$UtilizationCeilingPercent = 90,
    [ValidateRange(0, 2880)][int]$MaxWaitMinutes = 0,

    [switch]$VerifyIdempotency,
    [switch]$ResetStack,
    [switch]$Build,
    [switch]$TearDown,

    [string]$ResultsDirectory = (Join-Path $PSScriptRoot 'results'),
    [string]$PrometheusUrl = 'http://localhost:9090'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3.0

if (-not $ResetStack) {
    throw 'Each scenario needs an empty target and state store. Pass -ResetStack to confirm that the DPP-API stack and its PostgreSQL volume may be deleted.'
}

$exampleDirectory = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$composeFile = Join-Path $exampleDirectory 'docker-compose.yml'
$loaderDirectory = (Resolve-Path (Join-Path $exampleDirectory '..\AAS.TwinEngine.Observability\databaseBulkDataLoader')).Path
$networkName = 'twinengine-network-dpp-api'
$monitoredContainers = @('twinengine-dataengine', 'dpp-plugin', 'postgres', 'export-service')
$requiredRuns = if ($VerifyIdempotency) { 2 } else { 1 }
if ($MaxWaitMinutes -eq 0) {
    $MaxWaitMinutes = ($RunTimeoutMinutes * $requiredRuns) + 10
}

$runFolder = Join-Path $ResultsDirectory ('{0}_{1}' -f (Get-Date -Format 'yyyyMMdd-HHmmss'), $ScenarioName)
New-Item -ItemType Directory -Force -Path $runFolder | Out-Null

# A one-minute cron starts the first run quickly and the idempotent re-run right after it;
# the Export Service run lock prevents overlapping runs.
$composeSettings = [ordered]@{
    TWINENGINE_CPU              = $TwinEngineCpu
    TWINENGINE_MEMORY           = $TwinEngineMemory
    DPP_PLUGIN_CPU              = $DppPluginCpu
    DPP_PLUGIN_MEMORY           = $DppPluginMemory
    POSTGRES_CPU                = $PostgresCpu
    POSTGRES_MEMORY             = $PostgresMemory
    EXPORT_SERVICE_CPU          = $ExportServiceCpu
    EXPORT_SERVICE_MEMORY       = $ExportServiceMemory
    EXPORT_CRON                 = '* * * * *'
    EXPORT_RUN_TIMEOUT_MINUTES  = "$RunTimeoutMinutes"
    EXPORT_PARALLELISM          = "$Parallelism"
    EXPORT_SOURCE_LIMIT         = "$SourceLimit"
    EXPORT_HTTP_TIMEOUT_SECONDS = "$HttpTimeoutSeconds"
}

function Write-Step([string]$Message) {
    Write-Host ('[{0:HH:mm:ss}] {1}' -f (Get-Date), $Message)
}

function Invoke-Native {
    param([string]$FilePath, [string[]]$Arguments, [string]$LogFile)
    if ($LogFile) {
        & $FilePath @Arguments *>> $LogFile
    }
    else {
        & $FilePath @Arguments 2>&1 | Out-Host
    }
    if ($LASTEXITCODE -ne 0) {
        throw "$FilePath $($Arguments -join ' ') failed with exit code $LASTEXITCODE. See $LogFile"
    }
}

function Invoke-Compose([string[]]$Arguments, [string]$LogFile) {
    Invoke-Native -FilePath 'docker' -Arguments (@('compose', '-f', $composeFile) + $Arguments) -LogFile $LogFile
}

function Get-ContainerInfo([string]$Name) {
    $json = & docker inspect $Name 2>$null
    if ($LASTEXITCODE -ne 0) {
        return $null
    }
    $info = ($json | ConvertFrom-Json)[0]
    $health = $null
    if ($info.State.PSObject.Properties['Health'] -and $info.State.Health) {
        $health = $info.State.Health.Status
    }
    [pscustomobject]@{
        Name             = $Name
        Status           = $info.State.Status
        Health           = $health
        OomKilled        = [bool]$info.State.OOMKilled
        RestartCount     = [int]$info.RestartCount
        CpuLimitCores    = [double]$info.HostConfig.NanoCpus / 1e9
        MemoryLimitBytes = [double]$info.HostConfig.Memory
    }
}

function Wait-Container([string]$Name, [int]$TimeoutSeconds = 600) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        $info = Get-ContainerInfo $Name
        if ($info -and $info.Status -eq 'running' -and ($null -eq $info.Health -or $info.Health -eq 'healthy')) {
            return
        }
        Start-Sleep -Seconds 5
    }
    throw "Container '$Name' did not become running/healthy within $TimeoutSeconds seconds."
}

function Wait-Url([string]$Url, [int]$TimeoutSeconds = 300) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        try {
            $response = Invoke-WebRequest -Uri $Url -TimeoutSec 5 -SkipHttpErrorCheck
            if ($response.StatusCode -eq 200) {
                return
            }
        }
        catch {
            Write-Verbose "Waiting for ${Url}: $($_.Exception.Message)"
        }
        Start-Sleep -Seconds 5
    }
    throw "$Url was not ready within $TimeoutSeconds seconds."
}

function Invoke-Psql([string]$Database, [string]$Sql) {
    $output = & docker exec postgres psql -U postgres -d $Database -tA -F '|' -c $Sql 2>&1
    if ($LASTEXITCODE -ne 0) {
        throw "psql on '$Database' failed: $output"
    }
    @($output | ForEach-Object { "$_" } | Where-Object { $_.Trim() })
}

function ConvertTo-Seconds([string]$Value) {
    [double]::Parse($Value.Replace(',', '.'), [Globalization.CultureInfo]::InvariantCulture)
}

function Get-ExportRuns([string[]]$Lines) {
    $runs = [System.Collections.Generic.List[object]]::new()
    $current = $null
    $overlap = $false
    $skippedTicks = 0
    $timeouts = 0
    $errorLines = 0
    foreach ($line in $Lines) {
        if ($line -match '\[(Error|Fatal|Critical)\]') { $errorLines++ }
        if ($line -match 'Skipping scheduled export tick') { $skippedTicks++ }
        if ($line -match 'Export run started at (\S+)') {
            if ($current -and -not $current.Finished) { $overlap = $true }
            $current = [pscustomobject]@{
                StartedAt       = [DateTimeOffset]::Parse($Matches[1], [Globalization.CultureInfo]::InvariantCulture)
                FinishedAt      = $null
                Status          = $null
                DurationSeconds = $null
                Finished        = $false
                TimedOut        = $false
                Phases          = [System.Collections.Generic.List[object]]::new()
            }
            $runs.Add($current)
            continue
        }
        if (-not $current) { continue }
        if ($line -match 'Phase (\w+) finished\. Created=(\d+) Updated=(\d+) Deleted=(\d+) Skipped=(\d+) Failed=(\d+)') {
            $current.Phases.Add([pscustomobject]@{
                    EntityKind = $Matches[1]
                    Created    = [int]$Matches[2]
                    Updated    = [int]$Matches[3]
                    Deleted    = [int]$Matches[4]
                    Skipped    = [int]$Matches[5]
                    Failed     = [int]$Matches[6]
                })
        }
        elseif ($line -match 'Export run finished at (\S+) with status (\w+)\. Duration: ([\d.,]+)s') {
            $current.FinishedAt = [DateTimeOffset]::Parse($Matches[1], [Globalization.CultureInfo]::InvariantCulture)
            $current.Status = $Matches[2]
            $current.DurationSeconds = ConvertTo-Seconds $Matches[3]
            $current.Finished = $true
        }
        elseif ($line -match 'exceeded configured timeout of (\d+) minutes') {
            $timeouts++
            $current.TimedOut = $true
            $current.Finished = $true
            if (-not $current.Status -or $current.Status -eq 'Aborted') { $current.Status = 'TimedOut' }
        }
    }
    [pscustomobject]@{ Runs = $runs; Overlap = $overlap; SkippedTicks = $skippedTicks; Timeouts = $timeouts; ErrorLines = $errorLines }
}

function Get-RunTotals($Run) {
    $totals = [ordered]@{ Created = 0; Updated = 0; Deleted = 0; Skipped = 0; Failed = 0 }
    foreach ($phase in $Run.Phases) {
        foreach ($key in @($totals.Keys)) { $totals[$key] += $phase.$key }
    }
    $totals
}

function Get-PrometheusValues([string]$Query, [DateTimeOffset]$Start, [DateTimeOffset]$End) {
    $uri = '{0}/api/v1/query_range?query={1}&start={2}&end={3}&step=5' -f $PrometheusUrl, [uri]::EscapeDataString($Query), $Start.ToUnixTimeSeconds(), $End.ToUnixTimeSeconds()
    $response = Invoke-RestMethod -Uri $uri -TimeoutSec 60
    $values = foreach ($series in $response.data.result) {
        foreach ($point in $series.values) {
            $value = [double]::Parse($point[1], [Globalization.CultureInfo]::InvariantCulture)
            if (-not [double]::IsNaN($value) -and -not [double]::IsInfinity($value)) { $value }
        }
    }
    @($values)
}

function Get-ResourcePeaks([DateTimeOffset]$Start, [DateTimeOffset]$End, [hashtable]$Limits) {
    $peaks = [ordered]@{}
    foreach ($name in $monitoredContainers) {
        $limit = $Limits[$name]
        $cpuCores = @(Get-PrometheusValues "rate(container_cpu_usage_nanoseconds_total{container_name=`"$name`"}[30s]) / 1e9" $Start $End)
        $memoryBytes = @(Get-PrometheusValues "container_memory_usage_total_bytes{container_name=`"$name`"}" $Start $End)
        $entry = [ordered]@{
            cpuLimitCores     = if ($limit) { $limit.CpuLimitCores } else { $null }
            memoryLimitBytes  = if ($limit) { $limit.MemoryLimitBytes } else { $null }
            samples           = $cpuCores.Count
            peakCpuPercent    = $null
            avgCpuPercent     = $null
            peakMemoryBytes   = $null
            peakMemoryPercent = $null
        }
        if ($cpuCores.Count -gt 0 -and $entry.cpuLimitCores -gt 0) {
            $stats = $cpuCores | Measure-Object -Maximum -Average
            $entry.peakCpuPercent = [math]::Round(100 * $stats.Maximum / $entry.cpuLimitCores, 1)
            $entry.avgCpuPercent = [math]::Round(100 * $stats.Average / $entry.cpuLimitCores, 1)
        }
        if ($memoryBytes.Count -gt 0) {
            $entry.peakMemoryBytes = ($memoryBytes | Measure-Object -Maximum).Maximum
            if ($entry.memoryLimitBytes -gt 0) {
                $entry.peakMemoryPercent = [math]::Round(100 * $entry.peakMemoryBytes / $entry.memoryLimitBytes, 1)
            }
        }
        $peaks[$name] = $entry
    }
    $peaks
}

$checks = [System.Collections.Generic.List[object]]::new()
function Add-Check([string]$Name, [Nullable[bool]]$Passed, [string]$Detail) {
    $checks.Add([pscustomobject]@{ name = $Name; passed = $Passed; detail = $Detail })
}

$previousEnvironment = @{}
foreach ($key in $composeSettings.Keys) {
    $previousEnvironment[$key] = [Environment]::GetEnvironmentVariable($key)
    [Environment]::SetEnvironmentVariable($key, $composeSettings[$key])
}

$exitCode = 1
try {
    $composeSettings.GetEnumerator() | ForEach-Object { '{0}={1}' -f $_.Key, $_.Value } | Set-Content (Join-Path $runFolder 'scenario.env')
    $composeLog = Join-Path $runFolder 'compose.log'

    Write-Step "Scenario '$ScenarioName': resetting stack (docker compose down -v)"
    Invoke-Compose @('down', '-v', '--remove-orphans') $composeLog

    if ($Build) {
        Write-Step 'Building local images'
        Invoke-Compose @('build') $composeLog
    }

    Write-Step 'Starting stack without the Export Service'
    Invoke-Compose @('up', '-d', '--scale', 'export-service=0') $composeLog
    foreach ($name in @('postgres', 'dpp-plugin', 'twinengine-dataengine', 'target-registry-repository', 'otel-docker-stats-collector')) {
        Wait-Container $name
    }
    Wait-Url "$PrometheusUrl/-/ready"

    Write-Step "Bulk loading $AssetCount assets (batch size $BatchSize)"
    $loadStart = [DateTimeOffset]::UtcNow
    Invoke-Native -FilePath 'docker' -LogFile (Join-Path $runFolder 'bulk-load.log') -Arguments @(
        'run', '--rm', '--network', $networkName,
        '-v', "${loaderDirectory}:/workspace:ro",
        '-e', 'PG_CONN_STRING=postgresql://postgres:admin@postgres:5432/twinengine',
        '-e', "ASSET_COUNT=$AssetCount",
        '-e', "BATCH_SIZE=$BatchSize",
        'postgres:16-alpine', 'sh', '-c', "tr -d '\r' < /workspace/load.sh > /tmp/load.sh && sh /tmp/load.sh")
    $loadEnd = [DateTimeOffset]::UtcNow
    $loadedAssets = [int]@(Invoke-Psql 'twinengine' 'SELECT count(*) FROM "Asset";')[0]
    Add-Check 'BulkLoadCount' ($loadedAssets -eq $AssetCount) "Loaded $loadedAssets of $AssetCount assets in $([math]::Round(($loadEnd - $loadStart).TotalSeconds, 1))s"

    $baselineRestarts = @{}
    foreach ($name in $monitoredContainers) {
        $info = Get-ContainerInfo $name
        $baselineRestarts[$name] = if ($info) { $info.RestartCount } else { 0 }
    }

    Write-Step 'Starting Export Service'
    $exportContainerStart = [DateTimeOffset]::UtcNow
    Invoke-Compose @('up', '-d', '--no-deps', 'export-service') $composeLog

    $deadline = $exportContainerStart.AddMinutes($MaxWaitMinutes)
    $since = $exportContainerStart.AddSeconds(-5).ToString('o')
    $lines = @()
    $parsed = $null
    $unstable = @()
    $harnessTimedOut = $false
    while ($true) {
        Start-Sleep -Seconds 15
        $lines = @(& docker logs --since $since export-service 2>&1 | ForEach-Object { "$_" })
        $parsed = Get-ExportRuns $lines
        $finishedRuns = @($parsed.Runs | Where-Object Finished)
        $unstable = @(foreach ($name in $monitoredContainers) {
                $info = Get-ContainerInfo $name
                if (-not $info -or $info.OomKilled -or $info.Status -ne 'running' -or $info.RestartCount -gt $baselineRestarts[$name]) {
                    [pscustomobject]@{ Name = $name; Info = $info }
                }
            })
        $elapsed = [math]::Round(([DateTimeOffset]::UtcNow - $exportContainerStart).TotalMinutes, 1)
        $lastPhase = $lines | Where-Object { $_ -match 'Starting export phase|Phase \w+ finished' } | Select-Object -Last 1
        Write-Step "Elapsed ${elapsed}m, finished runs $($finishedRuns.Count)/$requiredRuns. $lastPhase"

        if ($unstable.Count -gt 0) { break }
        if (@($parsed.Runs | Where-Object TimedOut).Count -gt 0) { break }
        if ($finishedRuns.Count -ge $requiredRuns) { break }
        if ([DateTimeOffset]::UtcNow -gt $deadline) { $harnessTimedOut = $true; break }
    }
    $lines | Set-Content (Join-Path $runFolder 'export-service.log')

    $limits = @{}
    foreach ($name in $monitoredContainers) { $limits[$name] = Get-ContainerInfo $name }

    foreach ($entry in $unstable) {
        $detail = if ($entry.Info) { "Status=$($entry.Info.Status) OOMKilled=$($entry.Info.OomKilled) Restarts=$($entry.Info.RestartCount)" } else { 'Container missing' }
        Add-Check "ContainerStable:$($entry.Name)" $false $detail
    }
    Add-Check 'HarnessWait' (-not $harnessTimedOut) "Waited up to $MaxWaitMinutes minutes for $requiredRuns run(s)"
    Add-Check 'NoOverlappingRuns' (-not $parsed.Overlap) "Skipped ticks while a run was in progress: $($parsed.SkippedTicks)"

    $firstRun = $parsed.Runs | Select-Object -First 1
    $exportResult = [ordered]@{ status = 'NotStarted'; durationSeconds = $null; startedAt = $null; finishedAt = $null; totals = $null; phases = @() }
    $exportPeaks = $null
    if ($firstRun) {
        $exportResult.status = if ($firstRun.Status) { $firstRun.Status } else { 'Incomplete' }
        $exportResult.durationSeconds = $firstRun.DurationSeconds
        $exportResult.startedAt = $firstRun.StartedAt
        $exportResult.finishedAt = $firstRun.FinishedAt
        $exportResult.totals = Get-RunTotals $firstRun
        $exportResult.phases = $firstRun.Phases
        $windowEnd = if ($firstRun.FinishedAt) { $firstRun.FinishedAt.AddSeconds(10) } else { [DateTimeOffset]::UtcNow }
        # Allow the collector to push the final samples of the run window.
        Start-Sleep -Seconds 20
        $exportPeaks = Get-ResourcePeaks $firstRun.StartedAt.AddSeconds(-5) $windowEnd $limits
    }
    Add-Check 'ExportRunSucceeded' ($exportResult.status -eq 'Success') "Status=$($exportResult.status) Duration=$($exportResult.durationSeconds)s TimeoutMinutes=$RunTimeoutMinutes"
    if ($exportResult.totals) {
        Add-Check 'NoFailedEntities' ($exportResult.totals.Failed -eq 0) "Failed=$($exportResult.totals.Failed)"
    }

    if ($exportPeaks) {
        foreach ($name in $monitoredContainers) {
            $peak = $exportPeaks[$name]
            foreach ($metric in @('peakCpuPercent', 'peakMemoryPercent')) {
                $value = $peak[$metric]
                if ($null -eq $value) {
                    Add-Check "$($metric):$name" $null 'No Prometheus samples or no Docker limit configured'
                }
                else {
                    Add-Check "$($metric):$name" ($value -lt $UtilizationCeilingPercent) "$value% (ceiling $UtilizationCeilingPercent%)"
                }
            }
        }
    }

    $ledger = [ordered]@{}
    try {
        foreach ($row in Invoke-Psql 'exportstate' 'SELECT entity_kind, count(*) FROM export_service.exported_entities GROUP BY entity_kind ORDER BY entity_kind;') {
            $parts = $row.Split('|')
            $ledger[$parts[0].Trim()] = [int]$parts[1]
        }
    }
    catch {
        Write-Warning "Could not read the ledger: $($_.Exception.Message)"
    }
    function Get-LedgerCount([string]$Kind) { if ($ledger.Contains($Kind)) { $ledger[$Kind] } else { 0 } }
    $shells = Get-LedgerCount 'Shell'
    $shellDescriptors = Get-LedgerCount 'ShellDescriptor'
    $submodels = Get-LedgerCount 'Submodel'
    $submodelDescriptors = Get-LedgerCount 'SubmodelDescriptor'
    Add-Check 'LedgerShells' ($shells -eq $AssetCount -and $shellDescriptors -eq $AssetCount) "Shell=$shells ShellDescriptor=$shellDescriptors expected=$AssetCount"
    Add-Check 'LedgerSubmodels' ($submodels -gt 0 -and $submodels -eq $submodelDescriptors) "Submodel=$submodels SubmodelDescriptor=$submodelDescriptors"

    $rerun = $null
    if ($VerifyIdempotency) {
        $secondRun = $parsed.Runs | Select-Object -Skip 1 -First 1
        if ($secondRun -and $secondRun.Finished) {
            $totals = Get-RunTotals $secondRun
            $rerun = [ordered]@{ status = $secondRun.Status; durationSeconds = $secondRun.DurationSeconds; totals = $totals }
            Add-Check 'IdempotentRerun' ($secondRun.Status -eq 'Success' -and ($totals.Created + $totals.Updated + $totals.Deleted) -eq 0) "Status=$($secondRun.Status) Created=$($totals.Created) Updated=$($totals.Updated) Deleted=$($totals.Deleted)"
        }
        else {
            Add-Check 'IdempotentRerun' $false 'Second run did not finish'
        }
    }

    $loadPeaks = Get-ResourcePeaks $loadStart $loadEnd $limits

    $failed = @($checks | Where-Object { $_.passed -eq $false })
    $unknown = @($checks | Where-Object { $null -eq $_.passed })
    $verdict = if ($failed.Count -gt 0) { 'Fail' } elseif ($unknown.Count -gt 0) { 'Inconclusive' } else { 'Pass' }
    $failureReasons = @(@($failed) + @($unknown) | ForEach-Object { "$($_.name): $($_.detail)" })
    $dockerHost = $null
    $dockerInfo = & docker info --format '{{.NCPU}}|{{.MemTotal}}' 2>$null
    if ($LASTEXITCODE -eq 0 -and "$dockerInfo" -match '^(\d+)\|(\d+)$') {
        $dockerHost = '{0} CPUs, {1:N0} GB' -f $Matches[1], ([double]$Matches[2] / 1GB)
    }

    $result = [ordered]@{
        scenario        = $ScenarioName
        timestampUtc    = [DateTimeOffset]::UtcNow
        dockerHost      = $dockerHost
        verdict         = $verdict
        failureReasons  = $failureReasons
        configuration   = [ordered]@{
            assetCount                = $AssetCount
            batchSize                 = $BatchSize
            runTimeoutMinutes         = $RunTimeoutMinutes
            parallelism               = $Parallelism
            sourceLimit               = $SourceLimit
            httpTimeoutSeconds        = $HttpTimeoutSeconds
            utilizationCeilingPercent = $UtilizationCeilingPercent
            compose                   = $composeSettings
        }
        bulkLoad        = [ordered]@{ loadedAssets = $loadedAssets; durationSeconds = [math]::Round(($loadEnd - $loadStart).TotalSeconds, 1); resources = $loadPeaks }
        export          = $exportResult
        exportResources = $exportPeaks
        idempotentRerun = $rerun
        scheduling      = [ordered]@{ overlapDetected = $parsed.Overlap; skippedTicks = $parsed.SkippedTicks; timeouts = $parsed.Timeouts; errorLogLines = $parsed.ErrorLines }
        ledger          = $ledger
        checks          = $checks
    }
    $resultPath = Join-Path $runFolder 'result.json'
    $result | ConvertTo-Json -Depth 8 | Set-Content $resultPath

    $row = [ordered]@{
        Timestamp             = (Get-Date -Format 's')
        Scenario              = $ScenarioName
        Verdict               = $verdict
        AssetCount            = $AssetCount
        BatchSize             = $BatchSize
        ExportStatus          = $exportResult.status
        ExportDurationSeconds = $exportResult.durationSeconds
        RunTimeoutMinutes     = $RunTimeoutMinutes
        Parallelism           = $Parallelism
        SourceLimit           = $SourceLimit
        HttpTimeoutSeconds    = $HttpTimeoutSeconds
        TwinEngineCpu         = $TwinEngineCpu
        TwinEngineMemory      = $TwinEngineMemory
        DppPluginCpu          = $DppPluginCpu
        DppPluginMemory       = $DppPluginMemory
        PostgresCpu           = $PostgresCpu
        PostgresMemory        = $PostgresMemory
        ExportServiceCpu      = $ExportServiceCpu
        ExportServiceMemory   = $ExportServiceMemory
        BulkLoadSeconds       = [math]::Round(($loadEnd - $loadStart).TotalSeconds, 1)
        CeilingPercent        = $UtilizationCeilingPercent
    }
    foreach ($name in $monitoredContainers) {
        $peak = if ($exportPeaks) { $exportPeaks[$name] } else { $null }
        $row["PeakCpuPct_$name"] = if ($peak) { $peak.peakCpuPercent } else { $null }
        $row["PeakMemPct_$name"] = if ($peak) { $peak.peakMemoryPercent } else { $null }
    }
    $row.FailureReasons = $failureReasons -join '; '
    # Rewrite the whole file so older rows are aligned to the current column set.
    $summaryPath = Join-Path $ResultsDirectory 'summary.csv'
    $allRows = @(if (Test-Path $summaryPath) { Import-Csv $summaryPath }) + [pscustomobject]$row
    $allRows | Select-Object -Property @($row.Keys) | Export-Csv -Path $summaryPath -NoTypeInformation
    & (Join-Path $PSScriptRoot 'ConvertTo-ScenarioMarkdown.ps1') -ResultPath $resultPath

    Write-Step "Verdict: $verdict"
    $failureReasons | ForEach-Object { Write-Host "  - $_" }
    Write-Host "Result: $resultPath"

    if ($TearDown) {
        Write-Step 'Stopping stack'
        Invoke-Compose @('down') $composeLog
    }

    $exitCode = switch ($verdict) {
        'Pass' { 0 }
        'Fail' { 10 }
        default { 20 }
    }
}
finally {
    foreach ($key in $previousEnvironment.Keys) {
        [Environment]::SetEnvironmentVariable($key, $previousEnvironment[$key])
    }
}

exit $exitCode
