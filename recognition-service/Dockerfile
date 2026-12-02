# Build the Recognition API and its referenced projects.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/recognition.Api/recognition.Api.csproj src/recognition.Api/
COPY src/recognition.Application/recognition.Application.csproj src/recognition.Application/
COPY src/recognition.Domain/recognition.Domain.csproj src/recognition.Domain/
COPY src/recognition.Infrastructure/recognition.Infrastructure.csproj src/recognition.Infrastructure/
COPY src/recognition.Persistence/recognition.Persistence.csproj src/recognition.Persistence/
RUN dotnet restore src/recognition.Api/recognition.Api.csproj

COPY . .
RUN dotnet publish src/recognition.Api/recognition.Api.csproj \
    --configuration Release \
    --output /app/publish \
    --no-restore

# Run the published API on Railway's assigned port, or 8080 locally.
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:${PORT:-8080}
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "recognition.Api.dll"]
