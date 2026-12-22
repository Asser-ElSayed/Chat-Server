FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /source
COPY src/ReliableChatServer/ReliableChatServer.csproj ./
RUN dotnet restore ReliableChatServer.csproj
COPY src/ReliableChatServer/ ./
RUN dotnet publish ReliableChatServer.csproj -c Release --no-restore -o /out /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /out/ ./
ENV ASPNETCORE_HTTP_PORTS=8080 ASPNETCORE_ENVIRONMENT=Production
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "ReliableChatServer.dll"]
