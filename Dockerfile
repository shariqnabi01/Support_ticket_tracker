# Hosts that build from the repository root (Render and similar) use this file.
# Compose still builds the API from backend/src/SupportTickets.Api/Dockerfile.
FROM node:24-alpine AS web
WORKDIR /web
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci
COPY frontend/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY backend/src/SupportTickets.Api/SupportTickets.Api.csproj backend/src/SupportTickets.Api/
RUN dotnet restore backend/src/SupportTickets.Api/SupportTickets.Api.csproj
COPY backend/src/SupportTickets.Api/ backend/src/SupportTickets.Api/
RUN dotnet publish backend/src/SupportTickets.Api/SupportTickets.Api.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
COPY --from=web /web/dist ./wwwroot
ENV Database__Provider=Sqlite
ENV ConnectionStrings__Default=Data Source=/tmp/support-tickets.db
ENV Database__ApplyMigrations=true
EXPOSE 8080
ENTRYPOINT ["sh", "-c", "export ASPNETCORE_URLS=http://+:${PORT:-8080}; exec dotnet SupportTickets.Api.dll"]
