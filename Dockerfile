# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore first so the layer is cached until the csproj changes.
COPY src/BoxerSemanticModel/BoxerSemanticModel.csproj src/BoxerSemanticModel/
RUN dotnet restore src/BoxerSemanticModel/BoxerSemanticModel.csproj

COPY src/BoxerSemanticModel/ src/BoxerSemanticModel/
RUN dotnet publish src/BoxerSemanticModel/BoxerSemanticModel.csproj \
    -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

ENV ASPNETCORE_URLS=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    FileLogging__Directory=/app/logs

# Log directory must be writable by the non-root user (the image's built-in "app" user).
RUN mkdir -p /app/logs && chown -R app:app /app/logs
USER app

COPY --from=build --chown=app:app /app/publish .

EXPOSE 8080
VOLUME ["/app/logs"]
ENTRYPOINT ["dotnet", "BoxerSemanticModel.dll"]
