FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props ./
COPY src/api/EnterpriseSaaS.Api.csproj src/api/
RUN dotnet restore src/api/EnterpriseSaaS.Api.csproj
COPY src/api/ src/api/
RUN dotnet publish src/api/EnterpriseSaaS.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
RUN apt-get update \
    && apt-get install -y --no-install-recommends curl \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
COPY --from=build /app/publish .
RUN mkdir -p /home/app/.aspnet/DataProtection-Keys /app/storage \
    && chown -R "$APP_UID" /home/app /app
USER $APP_UID
ENTRYPOINT ["dotnet", "EnterpriseSaaS.Api.dll"]
