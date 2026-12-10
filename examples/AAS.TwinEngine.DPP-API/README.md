# TwinEngine DPP API Example

## Overview

This example shows the full path from product data to **Digital Product Passports (DPP)**:

1. **DataEngine** and the **DPP Plugin** generate AAS shells and submodels from templates and database values (the **source**).
2. The **Export Service** periodically copies them to a second, independent AAS environment (the **target**).
    - For more info : [Export Service](https://github.com/AAS-TwinEngine/AAS.TwinEngine.DataEngine/wiki/Export-Service)
3. The **DPP API** reads the exported data from the target database and serves Digital Product Passports through standard DPP retrieval operations.

> **Note:** This example uses the BaSyx Go standard AAS APIs for the source and target AAS registries and repositories, and the BaSyx Go DPP API.

```mermaid
flowchart LR
    subgraph Source
        DB[("PostgreSQL<br/>product data")] --> PL["DPP Plugin"]
        PL --> DE["DataEngine"]
        TPL["Templates<br/>(source AAS environment)"] --> DE
    end

    DE -->|"read shells, submodels,<br/>descriptors"| EX["Export Service<br/>(cron, every 3 min)"]
    EX <-->|"ownership ledger"| ST[("PostgreSQL<br/>export state")]
    EX -->|"create / update / delete"| TG[("Target AAS environment<br/>PostgreSQL")]
    TG --> UI["Target AAS UI<br/>via Nginx :8080"]
    TG --> API["DPP API<br/>:8083 (Swagger)"]
    C["Client"] --> API
```

The target already contains one target-owned shell (`PreExistingTargetAsset`). The Export Service never modifies it, because it only manages entities recorded in its own ownership ledger. The DPP API reads from the target database; it does not call DataEngine for each request.

## Included Submodel Templates

**Nameplate**, **MaintenanceInstructions**, **TechnicalData**, **CarbonFootprint**, **HandoverDocumentation** and **DPP Metadata**.

## Quick Start

**Prerequisites:** Docker and Docker Compose, and free ports `8080` (target gateway and UI), `8081` (pgAdmin), `8083` (DPP API), `8092` (target registry/repository), `9999` (PostgreSQL), `3000` (Grafana) and `9090` (Prometheus).

Clone both repositories side by side:

```
TwinEngine/
├── AAS.TwinEngine.DataEngine/
└── AAS.TwinEngine.Plugin.DPP/
```

Start the demo:

```bash
cd AAS.TwinEngine.DataEngine/examples/AAS.TwinEngine.DPP-API
docker compose up -d --build
docker compose ps
```

The `--build` flag is required because this example builds the Export Service (and the DPP Plugin) from local source. Do not run another TwinEngine example at the same time, because the examples share container names and ports.

## CPU and Memory Limits

The DataEngine, DPP Plugin and PostgreSQL limits use the same defaults as the Observability Compose file. Override them using environment variables or an `.env` file in this example directory:

| Service | CPU variable (default) | Memory variable (default) |
|---|---|---|
| DataEngine | `TWINENGINE_CPU` (`0.5`) | `TWINENGINE_MEMORY` (`1g`) |
| DPP Plugin | `DPP_PLUGIN_CPU` (`0.5`) | `DPP_PLUGIN_MEMORY` (`1g`) |
| PostgreSQL | `POSTGRES_CPU` (`2`) | `POSTGRES_MEMORY` (`4g`) |
| Export Service | `EXPORT_SERVICE_CPU` (`1`) | `EXPORT_SERVICE_MEMORY` (`1g`) |

CPU values are the number of cores; memory values use Docker units such as `m` or `g`. Other services are not limited by this configuration.

Export throughput settings can also be overridden: `EXPORT_CRON` (`*/3 * * * *`), `EXPORT_RUN_TIMEOUT_MINUTES` (`120`), `EXPORT_PARALLELISM` (`10`), `EXPORT_SOURCE_LIMIT` (`500`, page size for shell, submodel and descriptor reads) and `EXPORT_HTTP_TIMEOUT_SECONDS` (`30`).

## Performance Scenarios

The [performance](performance) folder contains a scenario harness that resets this stack, bulk-loads assets, runs one export, and evaluates the result. It checks run status, duration, failures, ledger counts, idempotent re-runs, and peak CPU and memory of DataEngine, DPP Plugin, PostgreSQL and Export Service. The `ExportServicePerformanceTuner` agent uses it to search for the minimum passing configuration. See [performance/README.md](performance/README.md).

## Using the DPP API

After the first export run has finished, open Swagger at [http://localhost:8083/swagger](http://localhost:8083/swagger) and call `ReadDPPById` or `ReadDPPByProductId`. Use the server `http://localhost:8083` in Swagger (port `8080` is the AAS gateway). Identifiers must be URL-encoded when used in the path (for example with `encodeURIComponent`).

Identifiers in the shared seed:

| Product | DPP ID (shell ID) for `ReadDPPById` | Product ID (global asset ID) for `ReadDPPByProductId` |
|---|---|---|
| Product1 | `https://mm-software.com/ids/aas/000-001` | `https://mm-software.com/ids/assets/000-001` |
| Product2 | `https://mm-software.com/ids/aas/000-002` | `https://mm-software.com/ids/assets/000-002` |
| Product3 | `https://mm-software.com/ids/aas/001-001` | `https://mm-software.com/ids/assets/001-001` |

For successful retrieval, the DPP metadata, shell IDs and referenced submodels must match the plugin and API mappings.

The [apiCollection](apiCollection) folder contains ready-to-use requests (Bruno / OpenCollection) for reading a DPP by DPP ID or product ID, a compressed or full representation, a single data element and historical DPP versions. The target repository runs with audit history enabled, which the historical versions require.

## Services and Ports

| Service | Port | Role |
|---|---|---|
| **nginx** | 8080 | Target API gateway and target UI at `/aas-ui/` |
| **twinengine-dataengine** | - | Source: builds AAS data from templates and plugin data |
| **dpp-plugin** | - | Source: Digital Product Passport plugin (PostgreSQL backed) |
| **source-registry-repository** | - | Source: AAS environment with the 6 templates |
| **export-service** | - | Reads from the source and writes to the target on a cron schedule |
| **target-registry-repository** | 8092 | Target: independent AAS environment with one target-owned shell |
| **aas-ui-target** | - | Target AAS UI, reachable only through nginx |
| **dpp-api** | 8083 | Serves Digital Product Passports from the target data |
| **postgres** | 9999 | Hosts the `twinengine`, `basyxSourceDB`, `basyxTargetDB` and `exportstate` databases |
| **pgadmin** | 8081 | Database administration (`admin@example.com` / `admin`) |
| **otel-lgtm** | 3000, 9090 | Grafana and Prometheus |
| **otel-docker-stats-collector** | - | Collects Docker CPU and memory usage |
| **docker-resource-exporter** | - | Exposes configured Docker CPU and memory limits |

## Observability

DataEngine, the DPP Plugin and the Export Service send traces, logs and metrics to Grafana at `http://localhost:3000` (no login). In **Explore → Tempo**, search for the service `ExportService` to follow one export run end to end. This is a development setup without authentication or persistence.

For CPU and memory usage, open **Dashboards → Containers → TwinEngine Core Services Observability** in Grafana. The shared dashboard and collector configuration monitor `twinengine-dataengine`, `dpp-plugin`, `postgres` and `export-service`. CPU usage is shown as a percentage of each container's configured CPU limit.

If the stack was already running when the dashboard or collector configuration changed, recreate those two services to load the updated files:

```bash
docker compose up -d --no-deps --force-recreate otel-lgtm otel-docker-stats-collector
```

Both metrics containers access the Docker socket as root. A read-only socket mount does not restrict Docker API operations; only use this setup on a trusted local development host.

## Troubleshooting

| Symptom | Check |
|---|---|
| Entities are missing in the target | `docker compose logs export-service` for `Failed to Create` or `failed with status` errors |
| Run status is `Aborted` | The source returned an error. Check `docker compose logs twinengine-dataengine`. After a plugin rebuild, restart DataEngine because it reads the plugin's supported Semantic IDs at startup |
| DPP retrieval returns `404` | Check that the first export has finished and that the DPP metadata, shell IDs and submodels match the configured mappings |
| Swagger reports CORS or `Failed to fetch` | In Swagger, use the server `http://localhost:8083`. Port `8080` is the AAS gateway |
| Target repository is unhealthy | `docker compose logs target-registry-repository basyx_configuration_target postgres`, and wait for database initialization |
| Export Service does not start | `docker compose ps`; make sure `postgres` is healthy and `target-registry-repository` has started |
| Port already in use | Change the host-side port mapping in `docker-compose.yml` |

## More Information

- For more info : [Export Service](https://github.com/AAS-TwinEngine/AAS.TwinEngine.DataEngine/wiki/Export-Service) - architecture, configuration and behavior of the Export Service
- [Large datasets](../AAS.TwinEngine.Observability/databaseBulkDataLoader/README.md) - bulk data loader (raise the cron interval, timeout and parallelism first)
