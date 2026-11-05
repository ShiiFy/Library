FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY Directory.Build.props Library.sln ./
COPY services/Library.Common/Library.Common.csproj services/Library.Common/
COPY services/Library.Readers/Library.Readers.csproj services/Library.Readers/
COPY services/Library.Loans/Library.Loans.csproj services/Library.Loans/
COPY services/Library.Reservations/Library.Reservations.csproj services/Library.Reservations/
COPY services/Library.Fines/Library.Fines.csproj services/Library.Fines/
COPY services/Library.Payments/Library.Payments.csproj services/Library.Payments/
COPY services/Library.Notifications/Library.Notifications.csproj services/Library.Notifications/
RUN dotnet restore Library.sln
COPY services/ services/
ARG PROJECT
RUN dotnet publish "services/Library.${PROJECT}/Library.${PROJECT}.csproj" --configuration Release --no-restore -o /app

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
RUN mkdir /data && chown "$APP_UID" /data
COPY --from=build /app ./
ARG PROJECT
ENV SERVICE_ASSEMBLY=Library.${PROJECT}.dll
ENV URLS=http://+:8080 Data__Directory=/data
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["/bin/sh", "-c", "exec dotnet \"$SERVICE_ASSEMBLY\""]
