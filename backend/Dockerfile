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

# .NET 9 ASP.NET Core runtime + Playwright Chromium + curl for Coolify healthcheck
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS runtime
WORKDIR /app

ENV PLAYWRIGHT_BROWSERS_PATH=/ms-playwright
COPY --from=build /app/publish .
RUN apt-get update && apt-get install -y --no-install-recommends curl \
    && dotnet exec --runtimeconfig /app/TexasApplicatorPortal.Api.runtimeconfig.json --depsfile /app/TexasApplicatorPortal.Api.deps.json /app/Microsoft.Playwright.dll install chromium --with-deps \
    && rm -rf /var/lib/apt/lists/*

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=5s --start-period=20s --retries=3 \
  CMD curl -fsS http://localhost:8080/health || exit 1

ENTRYPOINT ["dotnet", "TexasApplicatorPortal.Api.dll"]
