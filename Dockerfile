FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src
COPY . .
RUN dotnet restore Library.sln
ARG PROJECT_PATH
RUN dotnet publish "$PROJECT_PATH" -c Release --no-restore -o /app
FROM mcr.microsoft.com/dotnet/aspnet:9.0
WORKDIR /app
COPY --from=build /app .
ARG ASSEMBLY
ENV SERVICE_ASSEMBLY=$ASSEMBLY
ENV ASPNETCORE_URLS=http://+:8080
RUN mkdir /data && chown $APP_UID /data
ENV Data__Directory=/data
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["/bin/sh","-c","exec dotnet \"$SERVICE_ASSEMBLY\""]

