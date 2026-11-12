FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

COPY Directory.Build.props ./
COPY Library.Recommendations.Api/Library.Recommendations.Api.csproj Library.Recommendations.Api/
RUN dotnet restore Library.Recommendations.Api/Library.Recommendations.Api.csproj

COPY Shared/ Shared/
COPY Library.Recommendations.Api/ Library.Recommendations.Api/
RUN dotnet publish Library.Recommendations.Api/Library.Recommendations.Api.csproj -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:9.0
WORKDIR /app
COPY --from=build /app/ ./
ENV ASPNETCORE_URLS=http://+:8080
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Library.Recommendations.Api.dll"]
