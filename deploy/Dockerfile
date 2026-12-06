FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY . .
RUN dotnet publish src/CoreHr.Api --configuration Release --output /out/api
RUN dotnet publish src/CoreHr.Web --configuration Release --output /out/web
RUN dotnet tool restore \
    && dotnet tool run dotnet-ef migrations bundle --project src/CoreHr.Infrastructure \
        --configuration Release --output /out/migrations/efbundle

# One-off job that creates the local development certificate.
FROM build AS certs
COPY deploy/certs/create-certificate.sh /usr/local/bin/create-certificate
ENTRYPOINT ["sh", "/usr/local/bin/create-certificate"]

# One-off job that applies the migrations with the migration role.
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS migrations
WORKDIR /app
COPY --from=build /out/migrations .
USER $APP_UID
ENTRYPOINT ["./efbundle"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS api
WORKDIR /app
COPY --from=build /out/api .
# A named volume mounted here inherits this owner, so the app user can write its keys.
RUN mkdir /keys && chown $APP_UID /keys
USER $APP_UID
ENTRYPOINT ["dotnet", "CoreHr.Api.dll"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS web
WORKDIR /app
COPY --from=build /out/web .
RUN mkdir /keys && chown $APP_UID /keys
USER $APP_UID
ENTRYPOINT ["dotnet", "CoreHr.Web.dll"]
