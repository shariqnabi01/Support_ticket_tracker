FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/SupportTickets.Api/SupportTickets.Api.csproj src/SupportTickets.Api/
RUN dotnet restore src/SupportTickets.Api/SupportTickets.Api.csproj
COPY src/SupportTickets.Api/ src/SupportTickets.Api/
RUN dotnet publish src/SupportTickets.Api/SupportTickets.Api.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "SupportTickets.Api.dll"]
