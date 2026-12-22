# syntax=docker/dockerfile:1

# Built by compose.yaml. The build context is the root of the repository,
# because of the build files every project shares. By hand, from the root:
#   docker build -f src/Api/Dockerfile .

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restores from the project files alone, so this layer stays in the cache
# until a dependency changes.
COPY global.json Directory.Build.props Directory.Packages.props \
    .editorconfig ./
COPY src/Domain/OrderManagement.Domain.csproj src/Domain/
COPY src/Application/OrderManagement.Application.csproj src/Application/
COPY src/Contracts/OrderManagement.Contracts.csproj src/Contracts/
COPY src/Infrastructure/OrderManagement.Infrastructure.csproj \
    src/Infrastructure/
COPY src/Api/OrderManagement.Api.csproj src/Api/
RUN dotnet restore src/Api/OrderManagement.Api.csproj

# Only the projects of the orders service: the payment and warehouse
# services have images of their own.
COPY src/Domain/ src/Domain/
COPY src/Application/ src/Application/
COPY src/Contracts/ src/Contracts/
COPY src/Infrastructure/ src/Infrastructure/
COPY src/Api/ src/Api/
RUN dotnet publish src/Api/OrderManagement.Api.csproj \
    --configuration Release --no-restore \
    --output /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
# The user without root privileges that the .NET images already include.
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "OrderManagement.Api.dll"]
