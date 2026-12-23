FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY . .
RUN dotnet publish src/Thumela.Api -c Release -o /app

FROM mcr.microsoft.com/dotnet/aspnet:11.0

# Npgsql probes for GSSAPI on its first connection. Without this library the probe writes a raw
# "Cannot load library libgssapi_krb5.so.2" error to stdout on every cold start — harmless, but it
# is the first thing anyone sees in the logs and it is not structured, so it reads as a fault.
RUN apt-get update \
    && apt-get install -y --no-install-recommends libgssapi-krb5-2 \
    && rm -rf /var/lib/apt/lists/*

WORKDIR /app
COPY --from=build /app .
# $APP_UID is the non-root user built into Microsoft's runtime images (SEC-7).
USER $APP_UID
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Thumela.Api.dll"]
