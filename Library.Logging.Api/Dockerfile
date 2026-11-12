FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

COPY Directory.Build.props ./
COPY Library.Logging.Api/Library.Logging.Api.csproj Library.Logging.Api/
RUN dotnet restore Library.Logging.Api/Library.Logging.Api.csproj

COPY Shared/ Shared/
COPY Library.Logging.Api/ Library.Logging.Api/
RUN dotnet publish Library.Logging.Api/Library.Logging.Api.csproj -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:9.0
WORKDIR /app
COPY --from=build /app/ ./
ENV ASPNETCORE_URLS=http://+:8080
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Library.Logging.Api.dll"]
