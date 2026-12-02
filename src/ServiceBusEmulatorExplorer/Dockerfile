# syntax=docker/dockerfile:1
# Build context: the repository root.
#   docker build -f src/ServiceBusEmulatorExplorer/Dockerfile -t servicebus-emulator-explorer:local .

FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:11.0.100-resolute AS build
WORKDIR /source

# Restore first, from the lock file, so the layer is reused until a package changes.
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/ServiceBusEmulatorExplorer/ServiceBusEmulatorExplorer.csproj src/ServiceBusEmulatorExplorer/packages.lock.json src/ServiceBusEmulatorExplorer/
RUN dotnet restore src/ServiceBusEmulatorExplorer/ServiceBusEmulatorExplorer.csproj --locked-mode

# After the restore layer, so a release (which changes version.txt) does not invalidate it.
COPY version.txt ./
COPY src/ServiceBusEmulatorExplorer/ src/ServiceBusEmulatorExplorer/
RUN dotnet publish src/ServiceBusEmulatorExplorer/ServiceBusEmulatorExplorer.csproj \
    --configuration Release --no-restore --output /app -p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:11.0.0-resolute-chiseled AS runtime
WORKDIR /app
COPY --from=build /app ./

USER $APP_UID
EXPOSE 8390

# Liveness through the app itself: the chiseled image has no shell, curl or wget.
HEALTHCHECK --interval=10s --timeout=3s --start-period=10s --retries=3 \
    CMD ["dotnet", "ServiceBusEmulatorExplorer.dll", "--healthcheck"]

ENTRYPOINT ["dotnet", "ServiceBusEmulatorExplorer.dll"]
