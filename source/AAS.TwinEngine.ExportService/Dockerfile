FROM mcr.microsoft.com/dotnet/sdk:11.0.101@sha256:d50f6bd1a60bcc7a16eb0ea542e5663a7ddba5308a35f106c53e5c4465873831 AS build
# Install CycloneDX SBOM Generator Package
RUN dotnet tool install --global CycloneDX --version 6.3.2
ENV PATH="$PATH:/root/.dotnet/tools"
# Build application
ARG BUILD_CONFIGURATION=Release
WORKDIR /App
COPY ["AAS.TwinEngine.ExportService/", "AAS.TwinEngine.ExportService/"]
RUN dotnet restore "AAS.TwinEngine.ExportService/AAS.TwinEngine.ExportService.csproj" --locked-mode
RUN dotnet publish "AAS.TwinEngine.ExportService/AAS.TwinEngine.ExportService.csproj" \
    -c "$BUILD_CONFIGURATION" \
    -o out \
    --no-restore
# Generate Application SBOM at sbom/bom.xml (omitting dev/test dependencies as they do not appear in final build)
RUN dotnet-CycloneDX "AAS.TwinEngine.ExportService/AAS.TwinEngine.ExportService.csproj" \
    -o "sbom/" \
    --exclude-dev \
    --exclude-test-projects \
    --set-nuget-purl \
    --spec-version 1.6 \
    --disable-package-restore

# Create an "app-sbom-artifact" image which can be use to extract the pure APP SBOM after completing the docker build (we want to keep the SBOM for the application separate from the pure linux image SBOM as this provides more details and simplifies vuln management)
FROM scratch AS app-sbom-artifact
COPY --from=build /App/sbom/bom.xml /sbom_application.cyclonedx.xml

# Create final image containing application
FROM mcr.microsoft.com/dotnet/aspnet:11.0.1-alpine3.24@sha256:2ed709f1f77e0d3fd033bbf28d8b183ad636e0fe7aae11eb6a58c78b5d5ea11c
# Install time zone data and pull patched Alpine packages (e.g. OpenSSL, BusyBox) until they are included in the base image
RUN apk add --no-cache tzdata \
    && apk upgrade --no-cache
USER app
WORKDIR /App
COPY --from=build /App/out .
ENTRYPOINT ["dotnet", "AAS.TwinEngine.ExportService.dll"]
