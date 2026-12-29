FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY Directory.Build.props ./
COPY src/LedgerFlow.Core/LedgerFlow.Core.csproj src/LedgerFlow.Core/packages.lock.json src/LedgerFlow.Core/
COPY src/LedgerFlow.Infrastructure/LedgerFlow.Infrastructure.csproj src/LedgerFlow.Infrastructure/packages.lock.json src/LedgerFlow.Infrastructure/
COPY src/LedgerFlow.Api/LedgerFlow.Api.csproj src/LedgerFlow.Api/packages.lock.json src/LedgerFlow.Api/

RUN dotnet restore src/LedgerFlow.Api/LedgerFlow.Api.csproj --locked-mode

COPY src/ src/
RUN dotnet publish src/LedgerFlow.Api/LedgerFlow.Api.csproj -c Release --no-restore -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

COPY --from=build /app/publish .
USER $APP_UID

ENTRYPOINT ["dotnet", "LedgerFlow.Api.dll"]
