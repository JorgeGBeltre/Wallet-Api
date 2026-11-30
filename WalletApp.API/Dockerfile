# ─── Stage 1: Build ──────────────────────────────────────────────────────────
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy project files for layer caching
COPY WalletApp.Shared/WalletApp.Shared.csproj WalletApp.Shared/
COPY WalletApp.Domain/WalletApp.Domain.csproj WalletApp.Domain/
COPY WalletApp.Application/WalletApp.Application.csproj WalletApp.Application/
COPY WalletApp.Infrastructure/WalletApp.Infrastructure.csproj WalletApp.Infrastructure/
COPY WalletApp.API/WalletApp.API.csproj WalletApp.API/

# Restore dependencies
RUN dotnet restore WalletApp.API/WalletApp.API.csproj

# Copy everything and build
COPY . .
RUN dotnet publish WalletApp.API/WalletApp.API.csproj \
    -c Release \
    -o /app/publish \
    --no-restore

# ─── Stage 2: Runtime ────────────────────────────────────────────────────────
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# Create non-root user for security
RUN groupadd -r walletapp && useradd -r -g walletapp walletapp

# Copy published output (owned by root) then carve out a writable directory
# for the dev JWT signing key. /app itself stays root-owned/read-only.
COPY --from=build /app/publish .
RUN mkdir -p /app/keys /app/logs && chown -R walletapp:walletapp /app/keys /app/logs && chmod 700 /app/keys /app/logs

USER walletapp

EXPOSE 8080
EXPOSE 8081

ENTRYPOINT ["dotnet", "WalletApp.API.dll"]
