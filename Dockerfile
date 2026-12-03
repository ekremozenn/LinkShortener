FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/LinkShortener.Api/LinkShortener.Api.csproj src/LinkShortener.Api/
RUN dotnet restore src/LinkShortener.Api/LinkShortener.Api.csproj
COPY src/ src/
RUN dotnet publish src/LinkShortener.Api -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /app .
RUN mkdir /app/data && chown $APP_UID /app/data
USER $APP_UID
ENV ASPNETCORE_HTTP_PORTS=8080 \
    ConnectionStrings__Links="Data Source=/app/data/links.db"
EXPOSE 8080
VOLUME /app/data
ENTRYPOINT ["dotnet", "LinkShortener.Api.dll"]
