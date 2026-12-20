FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source

COPY src/Library.Contracts/Library.Contracts.csproj src/Library.Contracts/
COPY src/Library.Infrastructure/Library.Infrastructure.csproj src/Library.Infrastructure/
COPY src/Library.Worker/Library.Worker.csproj src/Library.Worker/
RUN dotnet restore src/Library.Worker/Library.Worker.csproj

COPY . .
RUN dotnet publish src/Library.Worker/Library.Worker.csproj --no-restore --configuration Release --output /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
USER $APP_UID
ENTRYPOINT ["dotnet", "Library.Worker.dll"]
