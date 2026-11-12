FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

COPY Directory.Build.props ./
COPY Library.Readers.Api/Library.Readers.Api.csproj Library.Readers.Api/
RUN dotnet restore Library.Readers.Api/Library.Readers.Api.csproj

COPY Shared/ Shared/
COPY Library.Readers.Api/ Library.Readers.Api/
RUN dotnet publish Library.Readers.Api/Library.Readers.Api.csproj -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:9.0
WORKDIR /app
COPY --from=build /app/ ./
ENV ASPNETCORE_URLS=http://+:8080
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Library.Readers.Api.dll"]
