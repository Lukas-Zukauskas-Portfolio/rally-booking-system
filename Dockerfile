FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /build
COPY src/Rally/Rally.csproj src/Rally/
RUN dotnet restore src/Rally/Rally.csproj
COPY src/Rally/ src/Rally/
RUN dotnet publish src/Rally/Rally.csproj --no-restore --configuration Release --output /out /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out .
RUN mkdir -p /data && chown app:app /data
ENV DataDirectory=/data ASPNETCORE_HTTP_PORTS=8080
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "Rally.dll"]
