# TwinEngine AAS Environment Example

## Overview

This folder provides a complete, containerized setup to demonstrate how **TwinEngine.DataEngine** can be integrated and run locally. It creates a fully functional environment for managing Asset Administration Shells (AAS), submodels, and related digital asset components using Docker Compose.

The setup includes a complete tech stack with services for AAS registry, repository, submodel management, data persistence, UI access, and a plugin system—all orchestrated through Docker containers on a shared network.

> **Note:** This example uses the BaSyx Go standard AAS APIs for the AAS registry and repository.

## Included Submodel Templates

This example includes 6 standardized submodel templates from the **Digital Product Passport for Industry 4.0**:

- **Nameplate**
- **MaintenanceInstructions**
- **TechnicalData**
- **CarbonFootprint**
- **HandoverDocumentation**
- **DPP Metadata**

The shared [Nameplate](../shared/aas/Nameplate.xml) and [TechnicalData](../shared/aas/TechnicalData.xml) templates set every `ManufacturerName` value to `M&M Software`. DataEngine reuses these populated template values instead of requesting manufacturer names from the plugin. The other included templates do not contain a `ManufacturerName` element.

## Quick Start

### Prerequisites

Before running the demonstrator, ensure you have installed:

- **Docker** (v20.10+) — [Install Docker](https://docs.docker.com/get-docker/)
- **Docker Compose** (v1.29+) — Usually included with Docker Desktop
- **Available Ports** — The following ports must be available on your machine:
  - `8080` — Main API Gateway (nginx)
  - `8081` - PGAdmin

### Running the Demonstrator Using Prebuilt Images

1. **Clone or extract this repository:**
   ```bash
   git clone https://github.com/AAS-TwinEngine/AAS.TwinEngine.DataEngine.git
   ```
2. **Go Inside example Folder**

```bash
cd AAS.TwinEngine.DataEngine\examples\AAS.TwinEngine.Minimal
```

3. **Start all services:**

   ```bash
   docker-compose up -d
   ```

4. **Access the Web UI:**
   Open your browser and navigate to:

   ```
   http://localhost:8080/aas-ui/
   ```

5. **Stop all services:**
   ```bash
   docker-compose down
   ```

### Building Images Locally

If you want to test local code changes instead of using prebuilt container images from GitHub Container Registry (GHCR), build the images directly from source.

#### Repository Structure

**Clone both repositories into the same root directory:**

```bash
mkdir TwinEngine
cd TwinEngine
```

```bash
git clone https://github.com/AAS-TwinEngine/AAS.TwinEngine.DataEngine.git
git clone https://github.com/AAS-TwinEngine/AAS.TwinEngine.Plugin.DPP.git
```

**Your folder structure should look like this:**

    TwinEngine/
    ├── AAS.TwinEngine.DataEngine/
    │   ├── source/
    │   └── examples/
    │       └── AAS.TwinEngine.Minimal/
    │           └── docker-compose.yml
    └── AAS.TwinEngine.Plugin.DPP/
        └── source/

Build and Run

1. **Navigate to the example folder of the DataEngine repository:**

```bash
cd AAS.TwinEngine.DataEngine\examples\AAS.TwinEngine.Minimal
```

2. **Build and start all services:**

```bash
docker compose up -d --build
```

This command will:

- Build twinengine-dataengine image from local source
- Build dpp-plugin image from local source
- Start all services using freshly built images

#### When to use : `--build`

Use the build option when:

- You have modified DataEngine source code
- You have modified Plugin source code
- You want to validate local changes before publishing
- You want to avoid using prebuilt GHCR images

## Architecture & Services

The docker-compose setup includes the following services, all running on a shared `twinengine-network`:

### Core Services

| Service                          | Port | Image                                              | Purpose                               |
| -------------------------------- | ---- | -------------------------------------------------- | ------------------------------------- |
| **nginx**                        | 8080 | `nginx:1.31.11`                                     | API Gateway & Web UI proxy            |
| **twinengine-dataengine**        | -    | `ghcr.io/aas-twinengine/dataengine:v1.3.0`         | Main TwinEngine DataEngine service    |
| **template-registry-repository** | -    | `eclipsebasyx/aasenvironment-go:1.0.12`            | AAS Environment & Submodel repository |
| **dpp-plugin**                   | -    | `ghcr.io/aas-twinengine/plugindpp:v1.3.0`          | Digital Product Passport Plugin       |
| **basyx_configuration**          | -    | `eclipsebasyx/basyxconfigurationservice-go:1.0.12` | AAS environment configuration service |
| **aas-web-ui**                   | -    | `eclipsebasyx/aas-gui:v2-260801`                   | Web User Interface (served via nginx) |

### Infrastructure Services

| Service      | Port | Image                 | Purpose                                 |
| ------------ | ---- | --------------------- | --------------------------------------- |
| **postgres** | -    | `postgres:16-alpine`  | Relational database for plugin data     |
| **pgadmin**  | 8081 | `dpage/pgadmin4:9.20.0` | Web UI for managing PostgreSQL database |

## Creating/Changing Your AAS-Data

### Using PGAdmin

PGAdmin provides a web-based interface to manage the PostgreSQL database without writing SQL queries.

**Access PGAdmin:**

1. Navigate to `http://localhost:8081`
2. Login with:
   - **Email:** admin@example.com
   - **Password:** admin

**Connect to PostgreSQL Server:**

1. In PGAdmin, click **"Add New Server"**
2. Fill in the connection details:
   - **Name:** twinengine
   - **Host name:** postgres
   - **Port:** 5432
   - **Username:** postgres
   - **Password:** admin
   - **Database:** twinengine
3. Click **"Save"**

**Browse and Modify Data:**

- In the left sidebar, navigate to: **Servers → twinengine → Databases → twinengine → Schemas → public → Tables**
- Right-click any table and select **"View/Edit Data"** to manage records
- Create new records or modify existing ones directly through the UI

**How changes affect the Plugin:**

- Updates to application data (e.g., shell records, submodels, submodel element values) are reflected in what the Plugin serves.
- Submodel and shell templates are managed by the AAS environment services and are not modified via PostgreSQL.

---

> [!IMPORTANT]
> **DPP plugin upgrade: PostgreSQL volume reset required**
>
> If you are upgrading from a previous version of the DPP plugin, the PostgreSQL schema has changed. Remove the existing PostgreSQL volume before restarting:
>
> ```bash
> docker compose down -v
> docker compose up -d
> ```

## Additional Notes

### PostgreSQL Database (Plugin)

If desired, you can edit credentials in `docker-compose.yml`:

```yaml
POSTGRES_PASSWORD: admin
```

Update plugin connection string to match. Edit `example/postgres/init.sql` for custom schema/data.

**Using an External Database:**  
To use your own database instead:

1. Change `RelationalDatabaseConfiguration__ConnectionString` in the plugin service environment variables
2. Remove the postgres container from `docker-compose.yml`

**Database Initialization:**  
The initial database script is located in `postgres/init.sql`. Modify this file as needed for your requirements.

**Security and Production Notice**

Change all default passwords before any use beyond local development. Default credentials (postgres: admin) are for **development** only.

In production, hosting and managing the PostgreSQL database is the customer's responsibility, not the DataEngine's. Use a managed or self-hosted, production-grade PostgreSQL instance and configure the plugin connection string accordingly.

### Port Changes

Modify port mappings in `docker-compose.yml`. Update corresponding environment variables in affected services.

### Security Note

**Change default passwords before any use beyond local development.** Default credentials (postgres: admin) are for development only.

In production: use a secure API gateway (Azure API Management, AWS API Gateway, Kong), and manage database security (encryption, access control, backups) is a customer responsibility.
_Do not use this Docker Compose configuration in production._

---

## Troubleshooting

**UI not loading:** `docker-compose logs nginx` - Verify ports 8080-8086 are available.

**Port conflicts:** `netstat -ano | findstr :8080` (Windows) to find conflicts. Change ports in `docker-compose.yml`.

**Startup issues:** Run `docker-compose pull` followed by `docker-compose up -d --force-recreate`

**Database errors:** Check `docker-compose ps` for health status. Verify connection strings match credentials.

**PGAdmin not accessible:** Verify the postgres service is healthy with `docker-compose ps`. Check port mappings are correctly configured.

## Additional Resources

- [TwinEngine Documentation](https://github.com/AAS-TwinEngine/AAS.TwinEngine.DataEngine/wiki)
