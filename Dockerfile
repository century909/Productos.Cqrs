FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["Directory.Build.props", "."]
COPY ["Directory.Packages.props", "."]
COPY ["src/Productos.Cqrs.Api/Productos.Cqrs.Api.csproj", "src/Productos.Cqrs.Api/"]
COPY ["src/Productos.Cqrs.Application/Productos.Cqrs.Application.csproj", "src/Productos.Cqrs.Application/"]
COPY ["src/Productos.Cqrs.Domain/Productos.Cqrs.Domain.csproj", "src/Productos.Cqrs.Domain/"]
COPY ["src/Productos.Cqrs.Infrastructure/Productos.Cqrs.Infrastructure.csproj", "src/Productos.Cqrs.Infrastructure/"]

RUN dotnet restore "./src/Productos.Cqrs.Api/Productos.Cqrs.Api.csproj"

COPY . .
RUN dotnet publish "./src/Productos.Cqrs.Api/Productos.Cqrs.Api.csproj" \
    --configuration Release \
    --output /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080


COPY --from=build /app/publish .

USER $APP_UID

ENTRYPOINT ["dotnet", "Productos.Cqrs.Api.dll"]