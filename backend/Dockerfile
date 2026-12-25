FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

COPY TexasApplicatorPortal.sln ./
COPY src/TexasApplicatorPortal.Domain/TexasApplicatorPortal.Domain.csproj src/TexasApplicatorPortal.Domain/
COPY src/TexasApplicatorPortal.Contracts/TexasApplicatorPortal.Contracts.csproj src/TexasApplicatorPortal.Contracts/
COPY src/TexasApplicatorPortal.Application/TexasApplicatorPortal.Application.csproj src/TexasApplicatorPortal.Application/
COPY src/TexasApplicatorPortal.Infrastructure/TexasApplicatorPortal.Infrastructure.csproj src/TexasApplicatorPortal.Infrastructure/
COPY src/TexasApplicatorPortal.Api/TexasApplicatorPortal.Api.csproj src/TexasApplicatorPortal.Api/
RUN dotnet restore src/TexasApplicatorPortal.Api/TexasApplicatorPortal.Api.csproj

COPY . .
RUN dotnet publish src/TexasApplicatorPortal.Api/TexasApplicatorPortal.Api.csproj -c Release -o /app/publish /p:UseAppHost=false

# Playwright runtime with Chromium pre-installed
FROM mcr.microsoft.com/playwright/dotnet:v1.52.0-noble AS runtime
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "TexasApplicatorPortal.Api.dll"]
