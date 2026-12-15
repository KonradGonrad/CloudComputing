FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY CloudBox/ .
RUN dotnet publish -c Release -o /release
FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build /release /app/CloudBox
COPY scripts/local.sh /app/scripts/local.sh
ENTRYPOINT ["bash","/app/scripts/local.sh"]
