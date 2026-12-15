FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source

COPY global.json Directory.Build.props Directory.Packages.props AccountingOffice.slnx ./
COPY src/AccountingOffice.Domain/AccountingOffice.Domain.csproj src/AccountingOffice.Domain/
COPY src/AccountingOffice.Application/AccountingOffice.Application.csproj src/AccountingOffice.Application/
COPY src/AccountingOffice.Infrastructure/AccountingOffice.Infrastructure.csproj src/AccountingOffice.Infrastructure/
COPY src/AccountingOffice.Api/AccountingOffice.Api.csproj src/AccountingOffice.Api/
COPY tests/AccountingOffice.DomainTests/AccountingOffice.DomainTests.csproj tests/AccountingOffice.DomainTests/
COPY tests/AccountingOffice.IntegrationTests/AccountingOffice.IntegrationTests.csproj tests/AccountingOffice.IntegrationTests/
COPY tests/AccountingOffice.ArchitectureTests/AccountingOffice.ArchitectureTests.csproj tests/AccountingOffice.ArchitectureTests/
COPY tools/AccountingOffice.Coverage/AccountingOffice.Coverage.csproj tools/AccountingOffice.Coverage/
COPY tests/AccountingOffice.CoverageTests/AccountingOffice.CoverageTests.csproj tests/AccountingOffice.CoverageTests/
RUN dotnet restore AccountingOffice.slnx

COPY src ./src
COPY tests ./tests
RUN dotnet publish src/AccountingOffice.Api/AccountingOffice.Api.csproj \
    --configuration Release \
    --no-restore \
    --output /app/publish

FROM build AS release-validation
COPY samples/business-files ./samples/business-files
RUN apt-get update \
    && apt-get install --yes --no-install-recommends ffmpeg python3 \
    && rm -rf /var/lib/apt/lists/*

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
RUN apt-get update \
    && apt-get install --yes --no-install-recommends curl ffmpeg \
    && rm -rf /var/lib/apt/lists/*
RUN mkdir -p /usr/share/accounting-office/media \
    && dpkg-query -W ffmpeg > /usr/share/accounting-office/media/packages.txt \
    && ffmpeg -version > /usr/share/accounting-office/media/ffmpeg-version.txt \
    && ffprobe -version > /usr/share/accounting-office/media/ffprobe-version.txt \
    && cp /usr/share/doc/ffmpeg/copyright /usr/share/accounting-office/media/copyright
RUN if ffmpeg -buildconf 2>&1 | grep -q -- --enable-nonfree; then exit 1; fi
WORKDIR /app
COPY --from=build --chown=app:app /app/publish .
RUN mkdir -p /var/lib/accounting-office/keys /var/lib/accounting-office/documents /var/lib/accounting-office/recordings /app/password-reset-outbox \
    && chown -R app:app /var/lib/accounting-office /app/password-reset-outbox
USER app
EXPOSE 8080
ENV ASPNETCORE_HTTP_PORTS=8080
HEALTHCHECK --interval=10s --timeout=3s --start-period=20s --retries=5 \
    CMD curl --fail --silent http://localhost:8080/health/live || exit 1
ENTRYPOINT ["dotnet", "AccountingOffice.Api.dll"]


