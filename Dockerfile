# syntax=docker/dockerfile:1
# Tek servis yayını (Render/Koyeb): React derlemesi ASP.NET Core'un wwwroot klasöründen aynı adresle sunulur.
# Ayrı frontend + backend + nginx için docker-compose.yml kullanılır.

FROM node:20-alpine AS frontend
WORKDIR /web
COPY frontend/package*.json ./
RUN npm ci
COPY frontend/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS backend
WORKDIR /src
COPY backend/SelcukSDS.Api.csproj ./
RUN dotnet restore SelcukSDS.Api.csproj
COPY backend/ ./
RUN dotnet publish SelcukSDS.Api.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
ENV DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false \
    TZ=Europe/Istanbul \
    ASPNETCORE_ENVIRONMENT=Production
COPY --from=backend /app/publish .
COPY --from=frontend /web/dist ./wwwroot
EXPOSE 8080
USER $APP_UID
# Render PORT değişkenini verir; yoksa 8080 dinlenir.
ENTRYPOINT ["/bin/sh", "-c", "ASPNETCORE_HTTP_PORTS=${PORT:-8080} exec dotnet SelcukSDS.Api.dll"]
