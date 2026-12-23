FROM --platform=$BUILDPLATFORM node:24-alpine AS web
WORKDIR /src/src/web
COPY src/web/package.json src/web/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY src/web ./
RUN npm run build

# The build output runs on any processor, so only the last stage is built for each one.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0 AS api
ENV DOTNET_CLI_TELEMETRY_OPTOUT=1
WORKDIR /src
COPY global.json Directory.Build.props .editorconfig ./
COPY src/ClaimsDesk.Api/ClaimsDesk.Api.csproj src/ClaimsDesk.Api/packages.lock.json src/ClaimsDesk.Api/
RUN dotnet restore src/ClaimsDesk.Api --locked-mode
COPY src/ClaimsDesk.Api src/ClaimsDesk.Api
COPY --from=web /src/src/ClaimsDesk.Api/wwwroot src/ClaimsDesk.Api/wwwroot
RUN dotnet publish src/ClaimsDesk.Api --no-restore -c Release -o /app -p:UseAppHost=false && mkdir /keys

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=api /app ./
# Holds the keys that protect session cookies. Mount a volume here to keep sessions over restarts.
COPY --from=api --chown=$APP_UID /keys /keys
ENV DataProtection__KeysPath=/keys
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "ClaimsDesk.Api.dll"]
