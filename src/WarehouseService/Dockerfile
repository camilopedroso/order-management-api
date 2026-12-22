# syntax=docker/dockerfile:1

# Built by compose.yaml. The build context is the root of the repository,
# because of the build files every project shares. By hand, from the root:
#   docker build -f src/WarehouseService/Dockerfile .

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restores from the project files alone, so this layer stays in the cache
# until a dependency changes.
COPY global.json Directory.Build.props Directory.Packages.props \
    .editorconfig ./
COPY src/WarehouseService/OrderManagement.WarehouseService.csproj \
    src/WarehouseService/
RUN dotnet restore src/WarehouseService/OrderManagement.WarehouseService.csproj

COPY src/WarehouseService/ src/WarehouseService/
RUN dotnet publish \
    src/WarehouseService/OrderManagement.WarehouseService.csproj \
    --configuration Release --no-restore \
    --output /app/publish /p:UseAppHost=false

# The runtime image, without ASP.NET Core: a worker with no HTTP endpoint,
# and so no port to expose.
FROM mcr.microsoft.com/dotnet/runtime:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
# The user without root privileges that the .NET images already include.
USER $APP_UID
ENTRYPOINT ["dotnet", "OrderManagement.WarehouseService.dll"]
