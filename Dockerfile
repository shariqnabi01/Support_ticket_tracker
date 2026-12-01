# Hosts that build from the repository root (Render and similar) use this file.
# Compose still builds the API from backend/src/SupportTickets.Api/Dockerfile.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY backend/src/SupportTickets.Api/SupportTickets.Api.csproj backend/src/SupportTickets.Api/
RUN dotnet restore backend/src/SupportTickets.Api/SupportTickets.Api.csproj
COPY backend/src/SupportTickets.Api/ backend/src/SupportTickets.Api/
RUN dotnet publish backend/src/SupportTickets.Api/SupportTickets.Api.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
EXPOSE 8080
ENTRYPOINT ["sh", "-c", "export ASPNETCORE_URLS=http://+:${PORT:-8080}; exec dotnet SupportTickets.Api.dll"]
