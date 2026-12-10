# Export Service Performance Scenarios

This folder contains a harness for checking whether the Export Service completes a full export with a given resource and throughput configuration, without CPU or memory of the core containers reaching their limits.

It supports [AAS.TwinEngine.PM#2765](https://github.com/AAS-TwinEngine/AAS.TwinEngine.PM/issues/2765).

| File | Purpose |
|---|---|
| `Invoke-ExportScenario.ps1` | Runs and evaluates one scenario |
| `ConvertTo-ScenarioMarkdown.ps1` | Writes `scenarios/<ScenarioName>.md` from a run's `result.json` |
| `scenario-plan.json` | Phased scenario plan used by the `ExportServicePerformanceTuner` agent |
| `scenarios/` | One plain Markdown report per scenario (committed) |
| `results/` | Generated per-run folders and `summary.csv` (not committed) |

## What One Scenario Does

1. Deletes the DPP-API stack and its PostgreSQL volume (`docker compose down -v`), so the target and state store are empty.
2. Starts the stack with the requested CPU and memory limits, without the Export Service.
3. Bulk-loads `AssetCount` assets with the [database bulk loader](../../AAS.TwinEngine.Observability/databaseBulkDataLoader/README.md).
4. Starts the Export Service with a one-minute cron and waits for the first run. With `-VerifyIdempotency`, it also waits for the next run.
5. Reads peak CPU and memory from Prometheus for `twinengine-dataengine`, `dpp-plugin`, `postgres` and `export-service`, as a percentage of each container's Docker limit. These are the values shown in the Grafana dashboard **TwinEngine Core Services Observability**.
6. Evaluates the checks below, writes `result.json`, logs and `scenario.env` to `results/<timestamp>_<scenario>/`, appends a row to `results/summary.csv`, and writes `scenarios/<ScenarioName>.md`.

## Scenario Reports

Each scenario has its own file, for example [scenarios/A-smoke-100.md](scenarios/A-smoke-100.md). It contains plain tables only: result, configuration, duration, CPU and memory per container (limit, peak and PASS/FAIL), entity counts, and all checks with PASS, FAIL or UNKNOWN. Rerunning a scenario replaces its file.

The files are plain Markdown, so you can edit them by hand, for example to add observations under **Notes** or to record a manual run in the same format. To regenerate a file from a run:

```powershell
./ConvertTo-ScenarioMarkdown.ps1 -ResultPath ./results/<timestamp>_<scenario>/result.json
```

Regenerating overwrites manual edits.

The stack stays running after a scenario so you can inspect Grafana at `http://localhost:3000`. Use `-TearDown` to stop it.

> **Warning:** `-ResetStack` is required and permanently deletes the data in the `twinengine-dpp-api_postgres-data` volume.

## Checks

| Check | Passes when |
|---|---|
| `BulkLoadCount` | The plugin database contains exactly `AssetCount` assets |
| `ExportRunSucceeded` | The first run finished with status `Success` (not `PartialFailure`, `Aborted`, `FullFailure` or timed out) |
| `NoFailedEntities` | No phase reported failed entities |
| `peakCpuPercent:<container>` | Peak CPU is below the ceiling (default 90%) of the container's CPU limit |
| `peakMemoryPercent:<container>` | Peak memory is below the ceiling of the container's memory limit |
| `ContainerStable:<container>` | No OOM kill, stop or restart during the export |
| `LedgerShells` | The ledger has `AssetCount` shells and shell descriptors |
| `LedgerSubmodels` | The ledger has equal, non-zero submodel and submodel descriptor counts |
| `NoOverlappingRuns` | No run started before the previous one finished |
| `IdempotentRerun` | With `-VerifyIdempotency`: the second run succeeded with 0 creates, updates and deletes |
| `HarnessWait` | The required runs finished within `MaxWaitMinutes` |

Verdicts: `Pass` (exit code 0), `Fail` (10), `Inconclusive` (20, for example missing Prometheus samples). Treat `Inconclusive` as not passed.

## Run a Scenario

PowerShell 7 and Docker Compose are required. The DPP Plugin repository must be cloned next to this repository when using `-Build`.

```powershell
cd AAS.TwinEngine.DataEngine/examples/AAS.TwinEngine.DPP-API/performance

# Smoke test: builds local images, 100 assets, verifies the idempotent re-run
./Invoke-ExportScenario.ps1 -ScenarioName smoke -AssetCount 100 -ResetStack -Build -VerifyIdempotency

# Constrained scenario
./Invoke-ExportScenario.ps1 -ScenarioName export-1cpu-1g-10k -AssetCount 10000 -ResetStack `
  -ExportServiceCpu 1 -ExportServiceMemory 1g -Parallelism 20 -SourceLimit 500 -RunTimeoutMinutes 60
```

Main parameters (defaults match `docker-compose.yml`):

| Parameter | Default | Compose variable |
|---|---|---|
| `AssetCount` / `BatchSize` | `1000` / `1000` | Bulk loader |
| `TwinEngineCpu` / `TwinEngineMemory` | `0.5` / `1g` | `TWINENGINE_CPU` / `TWINENGINE_MEMORY` |
| `DppPluginCpu` / `DppPluginMemory` | `0.5` / `1g` | `DPP_PLUGIN_CPU` / `DPP_PLUGIN_MEMORY` |
| `PostgresCpu` / `PostgresMemory` | `2` / `4g` | `POSTGRES_CPU` / `POSTGRES_MEMORY` |
| `ExportServiceCpu` / `ExportServiceMemory` | `1` / `1g` | `EXPORT_SERVICE_CPU` / `EXPORT_SERVICE_MEMORY` |
| `RunTimeoutMinutes` | `120` | `EXPORT_RUN_TIMEOUT_MINUTES` |
| `Parallelism` | `10` | `EXPORT_PARALLELISM` |
| `SourceLimit` | `500` | `EXPORT_SOURCE_LIMIT` |
| `HttpTimeoutSeconds` | `30` | `EXPORT_HTTP_TIMEOUT_SECONDS` |
| `UtilizationCeilingPercent` | `90` | Pass/fail ceiling for peak CPU and memory |

## Automated Tuning

The `ExportServicePerformanceTuner` agent (`.github/agents/ExportServicePerformanceTuner.agent.md` in the workspace) runs the phases in `scenario-plan.json`. It evaluates each `result.json`, adjusts the next scenario, and produces a report with duration, CPU and memory limits and peaks, bulk-load settings, and run timeout. It also writes the recommended values to `results/recommended.env`.

## Limitations

- Results depend on the host. Docker Desktop shares the host CPUs and memory between all containers, so record the host specification with the results.
- Only the four core containers are gated. The target registry/repository is not limited or gated; check its logs if entities fail.
- The scenario cron is fixed at one minute to start runs quickly. Choose the production cron interval from the measured duration.
