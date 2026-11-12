FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

COPY Directory.Build.props ./
COPY services/Library.Loans/Library.Loans.csproj services/Library.Loans/
COPY services/Library.Common/Library.Common.csproj services/Library.Common/
RUN dotnet restore services/Library.Loans/Library.Loans.csproj

COPY Shared/ Shared/
COPY services/Library.Loans/ services/Library.Loans/
COPY services/Library.Common/ services/Library.Common/
RUN dotnet publish services/Library.Loans/Library.Loans.csproj -c Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:9.0
WORKDIR /app
COPY --from=build /app/ ./
ENV ASPNETCORE_URLS=http://+:8080
RUN mkdir /data && chown "$APP_UID" /data
ENV Data__Directory=/data
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "Library.Loans.dll"]
