FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

COPY Directory.Build.props ./
COPY services/Library.Notifications/Library.Notifications.csproj services/Library.Notifications/
COPY services/Library.Common/Library.Common.csproj services/Library.Common/
RUN dotnet restore services/Library.Notifications/Library.Notifications.csproj

COPY Shared/ Shared/
COPY services/Library.Notifications/ services/Library.Notifications/
COPY services/Library.Common/ services/Library.Common/
RUN dotnet publish services/Library.Notifications/Library.Notifications.csproj -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:9.0
WORKDIR /app
COPY --from=build /app/ ./
ENV ASPNETCORE_URLS=http://+:8080
RUN mkdir /data && chown "$APP_UID" /data
ENV Data__Directory=/data
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Library.Notifications.dll"]
