# Scenario: A-smoke-100

| Result | Date | Docker host | CPU/memory ceiling |
|---|---|---|---|
| FAIL | 2026-12-10 16:43 | 16 CPUs, 15 GB | 90% |

## Configuration

| Assets | Batch size | Run timeout (min) | Parallelism | Page size | HTTP timeout (s) |
|---|---|---|---|---|---|
| 100 | 100 | 15 | 10 | 500 | 30 |

## Duration

| Step | Duration | Status | Result |
|---|---|---|---|
| Bulk load | 2.5s | 100 assets | PASS |
| Export run | 59s | Success | PASS |
| Re-run (idempotency) | 11.5s | Success | PASS |

## Resources (export run)

| Container | CPU limit | CPU peak % | CPU avg % | Memory limit | Memory peak % | Memory peak (MB) | CPU result | Memory result |
|---|---|---|---|---|---|---|---|---|
| DataEngine | 0.5 | 58.7 | 32.1 | 1g | 45.4 | 465 | PASS | PASS |
| DPP Plugin | 0.5 | 40.1 | 17.6 | 1g | 12.6 | 129 | PASS | PASS |
| PostgreSQL | 2 | 100 | 47.6 | 4g | 15.5 | 637 | FAIL | PASS |
| Export Service | 1 | 47.1 | 20.1 | 1g | 31.9 | 327 | PASS | PASS |

## Entities (export run)

| Entity kind | Created | Updated | Deleted | Skipped | Failed | Ledger |
|---|---|---|---|---|---|---|
| Shell | 100 | 0 | 0 | 0 | 0 | 100 |
| ShellDescriptor | 0 | 100 | 0 | 0 | 0 | 100 |
| Submodel | 600 | 0 | 0 | 0 | 0 | 600 |
| SubmodelDescriptor | 0 | 600 | 0 | 0 | 0 | 600 |

## Checks

| Check | Result | Detail |
|---|---|---|
| BulkLoadCount | PASS | Loaded 100 of 100 assets in 2.5s |
| HarnessWait | PASS | Waited up to 20 minutes for 2 run(s) |
| NoOverlappingRuns | PASS | Skipped ticks while a run was in progress: 0 |
| ExportRunSucceeded | PASS | Status=Success Duration=59s TimeoutMinutes=15 |
| NoFailedEntities | PASS | Failed=0 |
| peakCpuPercent:twinengine-dataengine | PASS | 58.7% (ceiling 90%) |
| peakMemoryPercent:twinengine-dataengine | PASS | 45.4% (ceiling 90%) |
| peakCpuPercent:dpp-plugin | PASS | 40.1% (ceiling 90%) |
| peakMemoryPercent:dpp-plugin | PASS | 12.6% (ceiling 90%) |
| peakCpuPercent:postgres | FAIL | 100% (ceiling 90%) |
| peakMemoryPercent:postgres | PASS | 15.5% (ceiling 90%) |
| peakCpuPercent:export-service | PASS | 47.1% (ceiling 90%) |
| peakMemoryPercent:export-service | PASS | 31.9% (ceiling 90%) |
| LedgerShells | PASS | Shell=100 ShellDescriptor=100 expected=100 |
| LedgerSubmodels | PASS | Submodel=600 SubmodelDescriptor=600 |
| IdempotentRerun | PASS | Status=Success Created=0 Updated=0 Deleted=0 |

## Notes

-
