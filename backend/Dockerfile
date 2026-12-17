# Build
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src
COPY StudentFeeLedger.API/StudentFeeLedger.API.csproj StudentFeeLedger.API/
COPY StudentFeeLedger.Application/StudentFeeLedger.Application.csproj StudentFeeLedger.Application/
COPY StudentFeeLedger.Domain/StudentFeeLedger.Domain.csproj StudentFeeLedger.Domain/
COPY StudentFeeLedger.Infrastructure/StudentFeeLedger.Infrastructure.csproj StudentFeeLedger.Infrastructure/
RUN dotnet restore StudentFeeLedger.API/StudentFeeLedger.API.csproj
COPY . .
RUN dotnet publish StudentFeeLedger.API/StudentFeeLedger.API.csproj -c Release -o /app --no-restore

# Runtime
FROM mcr.microsoft.com/dotnet/aspnet:9.0
WORKDIR /app
# tzdata is included in the Debian-based image; Asia/Dhaka also has a fixed +06:00 fallback in code.
ENV Urls=http://+:8080 \
    ASPNETCORE_ENVIRONMENT=Production \
    TZ=UTC
EXPOSE 8080
COPY --from=build /app .
ENTRYPOINT ["dotnet", "StudentFeeLedger.API.dll"]
