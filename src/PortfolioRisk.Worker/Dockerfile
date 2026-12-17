# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo
COPY src src
COPY contracts contracts
RUN dotnet restore src/PortfolioRisk.Worker/PortfolioRisk.Worker.csproj
RUN dotnet publish src/PortfolioRisk.Worker/PortfolioRisk.Worker.csproj -c Release --no-restore -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build --chown=app:app /app/publish .
ENV DOTNET_ENVIRONMENT=Production
USER app
ENTRYPOINT ["dotnet", "PortfolioRisk.Worker.dll"]
