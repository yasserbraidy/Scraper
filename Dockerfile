# One Dockerfile, one image per component (select with --target):
#   api | worker | migrator | testsite
# The API image also serves the built React client from wwwroot (one origin).

FROM node:22-alpine AS client-build
WORKDIR /client
COPY src/Scraper.Client/package.json src/Scraper.Client/package-lock.json ./
RUN --mount=type=cache,target=/root/.npm npm ci --no-audit --no-fund
COPY src/Scraper.Client/ ./
ENV VITE_API_BASE_URL=/api/v1
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src
COPY Directory.Build.props Directory.Build.targets Scraper.slnx ./
COPY src/Scraper.Domain/Scraper.Domain.csproj src/Scraper.Domain/
COPY src/Scraper.Application/Scraper.Application.csproj src/Scraper.Application/
COPY src/Scraper.Infrastructure/Scraper.Infrastructure.csproj src/Scraper.Infrastructure/
COPY src/Scraper.Api/Scraper.Api.csproj src/Scraper.Api/
COPY src/Scraper.Worker/Scraper.Worker.csproj src/Scraper.Worker/
COPY src/Scraper.Migrator/Scraper.Migrator.csproj src/Scraper.Migrator/
COPY src/Scraper.TestSite/Scraper.TestSite.csproj src/Scraper.TestSite/
RUN mkdir -p /src/config && touch /src/config/sites.json /src/config/sites.local.json
RUN for p in Api Worker Migrator TestSite; do dotnet restore src/Scraper.$p/Scraper.$p.csproj; done
COPY src/ src/
COPY config/ config/
COPY prompts/ prompts/
COPY --from=client-build /client/build src/Scraper.Client/build
RUN dotnet publish src/Scraper.Api/Scraper.Api.csproj -c Release --no-restore -p:SkipClientBuild=true -o /out/api \
 && dotnet publish src/Scraper.Worker/Scraper.Worker.csproj -c Release --no-restore -o /out/worker \
 && dotnet publish src/Scraper.Migrator/Scraper.Migrator.csproj -c Release --no-restore -o /out/migrator \
 && dotnet publish src/Scraper.TestSite/Scraper.TestSite.csproj -c Release --no-restore -o /out/testsite

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS api
WORKDIR /app
COPY --from=build /out/api ./
COPY config/ ./config/
ENV ASPNETCORE_URLS=http://0.0.0.0:8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "Scraper.Api.dll"]

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS migrator
WORKDIR /app
COPY --from=build /out/migrator ./
USER $APP_UID
ENTRYPOINT ["dotnet", "Scraper.Migrator.dll"]

FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS testsite
WORKDIR /app
COPY --from=build /out/testsite ./
ENV ASPNETCORE_URLS=http://0.0.0.0:8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "Scraper.TestSite.dll"]

# Worker: stateless; based on Microsoft's Playwright image (Chromium and its OS libraries preinstalled) with the
# .NET 11 runtime copied in. Chromium is only started for sites configured with fetchMode "Browser".
FROM mcr.microsoft.com/dotnet/aspnet:11.0 AS dotnet-runtime

FROM mcr.microsoft.com/playwright/dotnet:v1.65.1-noble AS worker
COPY --from=dotnet-runtime /usr/share/dotnet /opt/dotnet11
ENV DOTNET_ROOT=/opt/dotnet11 \
    PATH=/opt/dotnet11:$PATH \
    DOTNET_NOLOGO=1 \
    PLAYWRIGHT_NO_SANDBOX=1
WORKDIR /app
COPY --from=build /out/worker ./
COPY config/ ./config/
RUN chmod +x /app/.playwright/node/linux-x64/node
USER pwuser
ENTRYPOINT ["/opt/dotnet11/dotnet", "Scraper.Worker.dll"]
