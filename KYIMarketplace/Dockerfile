# See https://aka.ms/customizecontainer to learn how to customize your debug container and how Visual Studio uses this Dockerfile to build your images for faster debugging.

# This stage is used when running from VS in fast mode (Default for Debug configuration)
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS base
USER $APP_UID
WORKDIR /app
EXPOSE 8080
EXPOSE 8081


# This stage is used to build the service project
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
# спочатку лише файли проєктів - шар restore кешується, поки не змінюються залежності
COPY ["KYIMarketplace/KYIMarketplace.csproj", "KYIMarketplace/"]
COPY ["KYIMarketplace.Application/KYIMarketplace.Application.csproj", "KYIMarketplace.Application/"]
COPY ["KYIMarketplace.Domain/KYIMarketplace.Domain.csproj", "KYIMarketplace.Domain/"]
COPY ["KYIMarketplace.Infrastructure/KYIMarketplace.Infrastructure.csproj", "KYIMarketplace.Infrastructure/"]
RUN dotnet restore "./KYIMarketplace/KYIMarketplace.csproj"
COPY . .
WORKDIR "/src/KYIMarketplace"
RUN dotnet build "./KYIMarketplace.csproj" -c $BUILD_CONFIGURATION -o /app/build

# This stage is used to publish the service project to be copied to the final stage
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./KYIMarketplace.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

# This stage is used in production or when running from VS in regular mode (Default when not using the Debug configuration)
FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
# тека для фото (локальне сховище) - доступна на запис користувачу застосунку; у compose монтується як том
USER root
RUN mkdir -p /app/uploads && chown -R $APP_UID /app/uploads
USER $APP_UID
ENTRYPOINT ["dotnet", "KYIMarketplace.dll"]