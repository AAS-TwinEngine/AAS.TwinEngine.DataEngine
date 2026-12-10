#Requires -Version 7.0
<#
.SYNOPSIS
    Writes a plain Markdown report for one scenario to scenarios/<ScenarioName>.md.

.DESCRIPTION
    Invoke-ExportScenario.ps1 calls this after every scenario. A rerun of the same scenario
    replaces its file. The output is plain text tables, so it can also be edited by hand.

.EXAMPLE
    ./ConvertTo-ScenarioMarkdown.ps1 -ResultPath ./results/20261210-164009_A-smoke-100/result.json
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$ResultPath,

    [string]$OutputDirectory = (Join-Path $PSScriptRoot 'scenarios')
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3.0

$result = Get-Content -Raw $ResultPath | ConvertFrom-Json
$configuration = $result.configuration
$compose = $configuration.compose

$containers = [ordered]@{
    'twinengine-dataengine' = @{ Title = 'DataEngine'; Cpu = 'TWINENGINE_CPU'; Memory = 'TWINENGINE_MEMORY' }
    'dpp-plugin'            = @{ Title = 'DPP Plugin'; Cpu = 'DPP_PLUGIN_CPU'; Memory = 'DPP_PLUGIN_MEMORY' }
    'postgres'              = @{ Title = 'PostgreSQL'; Cpu = 'POSTGRES_CPU'; Memory = 'POSTGRES_MEMORY' }
    'export-service'        = @{ Title = 'Export Service'; Cpu = 'EXPORT_SERVICE_CPU'; Memory = 'EXPORT_SERVICE_MEMORY' }
}

function Get-Property($Object, [string]$Name) {
    if ($null -eq $Object) { return $null }
    $property = $Object.PSObject.Properties[$Name]
    if ($property) { $property.Value } else { $null }
}

function Format-Value($Value) {
    if ($null -eq $Value -or "$Value" -eq '') { '-' } else { "$Value" }
}

function Format-Duration($Seconds) {
    if ($null -eq $Seconds) { return '-' }
    $span = [TimeSpan]::FromSeconds([double]$Seconds)
    if ($span.TotalHours -ge 1) { return '{0}h {1:00}m {2:00}s' -f [math]::Floor($span.TotalHours), $span.Minutes, $span.Seconds }
    if ($span.TotalMinutes -ge 1) { return '{0}m {1:00}s' -f [math]::Floor($span.TotalMinutes), $span.Seconds }
    '{0}s' -f [math]::Round($span.TotalSeconds, 1)
}

function Format-Check($Passed) {
    if ($null -eq $Passed) { 'UNKNOWN' } elseif ($Passed) { 'PASS' } else { 'FAIL' }
}

function Get-CheckResult([string]$Name) {
    $check = @($result.checks | Where-Object name -eq $Name) | Select-Object -First 1
    if ($check) { Format-Check $check.passed } else { '-' }
}

$ceiling = Format-Value $configuration.utilizationCeilingPercent
$dockerHost = Get-Property $result 'dockerHost'
$timestamp = [DateTime](Get-Property $result 'timestampUtc')

$lines = [System.Collections.Generic.List[string]]::new()
$lines.Add("# Scenario: $($result.scenario)")
$lines.Add('')
$lines.Add('| Result | Date | Docker host | CPU/memory ceiling |')
$lines.Add('|---|---|---|---|')
$lines.Add("| $($result.verdict.ToUpperInvariant()) | $($timestamp.ToString('yyyy-MM-dd HH:mm')) | $(Format-Value $dockerHost) | $ceiling% |")

$lines.Add('')
$lines.Add('## Configuration')
$lines.Add('')
$lines.Add('| Assets | Batch size | Run timeout (min) | Parallelism | Page size | HTTP timeout (s) |')
$lines.Add('|---|---|---|---|---|---|')
$lines.Add("| $($configuration.assetCount) | $($configuration.batchSize) | $($configuration.runTimeoutMinutes) | $($configuration.parallelism) | $($configuration.sourceLimit) | $($configuration.httpTimeoutSeconds) |")

$lines.Add('')
$lines.Add('## Duration')
$lines.Add('')
$lines.Add('| Step | Duration | Status | Result |')
$lines.Add('|---|---|---|---|')
$lines.Add("| Bulk load | $(Format-Duration $result.bulkLoad.durationSeconds) | $($result.bulkLoad.loadedAssets) assets | $(Get-CheckResult 'BulkLoadCount') |")
$lines.Add("| Export run | $(Format-Duration $result.export.durationSeconds) | $(Format-Value $result.export.status) | $(Get-CheckResult 'ExportRunSucceeded') |")
$rerun = Get-Property $result 'idempotentRerun'
if ($rerun) {
    $lines.Add("| Re-run (idempotency) | $(Format-Duration $rerun.durationSeconds) | $(Format-Value $rerun.status) | $(Get-CheckResult 'IdempotentRerun') |")
}

$lines.Add('')
$lines.Add('## Resources (export run)')
$lines.Add('')
$lines.Add('| Container | CPU limit | CPU peak % | CPU avg % | Memory limit | Memory peak % | Memory peak (MB) | CPU result | Memory result |')
$lines.Add('|---|---|---|---|---|---|---|---|---|')
foreach ($name in $containers.Keys) {
    $info = $containers[$name]
    $peak = Get-Property $result.exportResources $name
    $memoryMb = if ($peak -and $null -ne $peak.peakMemoryBytes) { [math]::Round($peak.peakMemoryBytes / 1MB) } else { $null }
    $lines.Add(('| {0} | {1} | {2} | {3} | {4} | {5} | {6} | {7} | {8} |' -f
            $info.Title,
            (Format-Value (Get-Property $compose $info.Cpu)),
            (Format-Value (Get-Property $peak 'peakCpuPercent')),
            (Format-Value (Get-Property $peak 'avgCpuPercent')),
            (Format-Value (Get-Property $compose $info.Memory)),
            (Format-Value (Get-Property $peak 'peakMemoryPercent')),
            (Format-Value $memoryMb),
            (Get-CheckResult "peakCpuPercent:$name"),
            (Get-CheckResult "peakMemoryPercent:$name")))
}

$lines.Add('')
$lines.Add('## Entities (export run)')
$lines.Add('')
$lines.Add('| Entity kind | Created | Updated | Deleted | Skipped | Failed | Ledger |')
$lines.Add('|---|---|---|---|---|---|---|')
$phases = @(Get-Property $result.export 'phases')
foreach ($kind in @('Shell', 'ShellDescriptor', 'Submodel', 'SubmodelDescriptor')) {
    $kindPhases = @($phases | Where-Object { $_ -and $_.EntityKind -eq $kind })
    $sum = { param($field) ($kindPhases | Measure-Object -Property $field -Sum).Sum }
    $lines.Add(('| {0} | {1} | {2} | {3} | {4} | {5} | {6} |' -f
            $kind, (& $sum 'Created'), (& $sum 'Updated'), (& $sum 'Deleted'), (& $sum 'Skipped'), (& $sum 'Failed'),
            (Format-Value (Get-Property $result.ledger $kind))))
}

$lines.Add('')
$lines.Add('## Checks')
$lines.Add('')
$lines.Add('| Check | Result | Detail |')
$lines.Add('|---|---|---|')
foreach ($check in $result.checks) {
    $lines.Add("| $($check.name) | $(Format-Check $check.passed) | $("$($check.detail)".Replace('|', '\|')) |")
}

$lines.Add('')
$lines.Add('## Notes')
$lines.Add('')
$lines.Add('-')

New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$outputPath = Join-Path $OutputDirectory "$($result.scenario).md"
$lines | Set-Content -Path $outputPath -Encoding utf8
Write-Host "Scenario report: $outputPath"
