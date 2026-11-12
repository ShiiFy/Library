FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

COPY Directory.Build.props ./
COPY Library.Fines.Api/Library.Fines.Api.csproj Library.Fines.Api/
RUN dotnet restore Library.Fines.Api/Library.Fines.Api.csproj

COPY Shared/ Shared/
COPY Library.Fines.Api/ Library.Fines.Api/
RUN dotnet publish Library.Fines.Api/Library.Fines.Api.csproj -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:9.0
WORKDIR /app
COPY --from=build /app/ ./
ENV ASPNETCORE_URLS=http://+:8080
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Library.Fines.Api.dll"]
