ARG ASPNET_IMAGE=mcr.microsoft.com/dotnet/aspnet:10.0@sha256:aac50ceef10391e78a899e3d2ccd00bbafa2dcb56ccf4586cbccf00edb84fc21
FROM mcr.microsoft.com/dotnet/sdk:10.0.404 AS publish
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/server/ src/server/
COPY src/web/ src/web/
COPY src/shared/Presentation/ThaiApiMessages.cs src/shared/Presentation/
ARG PROJECT
RUN dotnet publish "$PROJECT" --configuration Release --output /out -p:UseAppHost=false

FROM ${ASPNET_IMAGE} AS app
WORKDIR /app
COPY --from=publish --chown=app:app /out/ ./
RUN install -d -o app -g app /app/media /app/artists \
    && install -d -m 0700 -o app -g app /home/app/.aspnet /home/app/.aspnet/DataProtection-Keys
USER app
