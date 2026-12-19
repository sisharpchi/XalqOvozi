FROM node:24-bookworm-slim AS ui
WORKDIR /src
COPY frontend/package*.json ./
RUN npm ci
COPY frontend/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY backend/src/ backend/src/
RUN dotnet restore backend/src/XalqOvozi.Api --locked-mode
RUN dotnet publish backend/src/XalqOvozi.Api -c Release --no-restore -o /out

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
USER root
RUN apt-get update && apt-get install -y --no-install-recommends ffmpeg curl \
    && rm -rf /var/lib/apt/lists/* \
    && install -d -m 0700 -o app -g app /data/media /data/keys
WORKDIR /app
COPY --from=build /out/ ./
COPY --from=ui /src/dist/ ./wwwroot/
ENV Media__Path=/data/media DataProtectionPath=/data/keys
EXPOSE 8443
USER app
ENTRYPOINT ["dotnet", "XalqOvozi.Api.dll"]
