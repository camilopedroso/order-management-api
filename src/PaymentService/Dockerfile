# syntax=docker/dockerfile:1

# Built by compose.yaml. The build context is the root of the repository,
# because of the build files every project shares. By hand, from the root:
#   docker build -f src/PaymentService/Dockerfile .

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restores from the project files alone, so this layer stays in the cache
# until a dependency changes.
COPY global.json Directory.Build.props Directory.Packages.props \
    .editorconfig ./
COPY src/PaymentService/OrderManagement.PaymentService.csproj \
    src/PaymentService/
RUN dotnet restore src/PaymentService/OrderManagement.PaymentService.csproj

COPY src/PaymentService/ src/PaymentService/
RUN dotnet publish src/PaymentService/OrderManagement.PaymentService.csproj \
    --configuration Release --no-restore \
    --output /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
# The user without root privileges that the .NET images already include.
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "OrderManagement.PaymentService.dll"]
