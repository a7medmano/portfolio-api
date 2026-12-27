# syntax=docker/dockerfile:1

# Build stage: the SDK image is never the image that runs. Restoring the project file on its own
# first means a change to a source file does not re-download the package graph.
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

COPY PortfolioApi.csproj ./
RUN dotnet restore PortfolioApi.csproj

COPY . ./
RUN dotnet publish PortfolioApi.csproj -c Release -o /app --no-restore /p:UseAppHost=false

# Runtime stage: the ASP.NET image only, no SDK, no source, no build artefacts.
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS runtime
WORKDIR /app

# curl is here for the container health check below; it is the only reason the runtime image
# carries anything beyond the framework.
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/* \
    && useradd --create-home --uid 64198 appuser

COPY --from=build /app ./

ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    DOTNET_RUNNING_IN_CONTAINER=true

# The process never needs to write to its own image, so it does not run as root.
USER appuser
EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=5s --start-period=25s --retries=3 \
    CMD curl -fsS http://127.0.0.1:8080/health/live || exit 1

ENTRYPOINT ["dotnet", "PortfolioApi.dll"]
