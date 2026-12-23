FROM mcr.microsoft.com/dotnet/sdk:10.0.404@sha256:046c6df62a10abcd536338aeefa0aba0faa63d028f35250e50ef62feb2a034db AS build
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
FROM mcr.microsoft.com/dotnet/aspnet:10.0.15-alpine3.24@sha256:21c3f9798416cba4c0576a947c286231cb71ea2884896cb968253f5c9668f930
# Install time zone data and pull patched Alpine packages (e.g. OpenSSL, BusyBox) until they are included in the base image
RUN apk add --no-cache tzdata krb5-libs \
    && apk upgrade --no-cache
USER app
WORKDIR /App
COPY --from=build /App/out .
ENTRYPOINT ["dotnet", "AAS.TwinEngine.ExportService.dll"]
