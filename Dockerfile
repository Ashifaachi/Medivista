# MediVista Hospital ERP - API server image
# Build:  docker build -t medivista-api .
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY MediVista.sln ./
COPY src/MediVista.Shared/MediVista.Shared.csproj src/MediVista.Shared/
COPY src/MediVista.Core/MediVista.Core.csproj src/MediVista.Core/
COPY src/MediVista.Api/MediVista.Api.csproj src/MediVista.Api/
RUN dotnet restore src/MediVista.Api/MediVista.Api.csproj
COPY src/MediVista.Shared/ src/MediVista.Shared/
COPY src/MediVista.Core/ src/MediVista.Core/
COPY src/MediVista.Api/ src/MediVista.Api/
RUN dotnet publish src/MediVista.Api/MediVista.Api.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app .
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_HTTP_PORTS=8080 \
    TZ=Asia/Kolkata
EXPOSE 8080
USER app
ENTRYPOINT ["dotnet", "MediVista.Api.dll"]
