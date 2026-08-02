# WalletApp API - A digital wallet and remittance platform

[![.NET 10](https://img.shields.io/badge/.NET-10.0-blueviolet?style=for-the-badge&logo=dotnet)](https://dotnet.microsoft.com/)
[![Clean Architecture](https://img.shields.io/badge/Clean-Architecture-blue?style=for-the-badge)](https://blog.cleancoder.com/uncle-bob/2012/08/13/the-clean-architecture.html)
[![Solana Devnet](https://img.shields.io/badge/Solana-Devnet-green?style=for-the-badge&logo=solana)](https://solana.com/)
[![PayPal Integration](https://img.shields.io/badge/PayPal-Integration-blue?style=for-the-badge&logo=paypal)](https://developer.paypal.com/)
[![MonCash Payouts](https://img.shields.io/badge/MonCash-Payouts-red?style=for-the-badge)](https://www.moncashbutton.digicelgroup.com/)
[![License](https://img.shields.io/badge/license-MIT-green?style=for-the-badge)](LICENSE)

---

**WalletApp API** is a robust, production-ready backend built on **.NET 10** implementing **Clean Architecture**, **Domain-Driven Design (DDD)**, and **CQRS (Command Query Responsibility Segregation)** principles. It powers a comprehensive digital wallet ecosystem, offering secure user authentication, automatic multi-currency HD wallet derivation (Ethereum, Bitcoin, Solana), Solana blockchain integration, remittance payouts to Haiti (via MonCash), PayPal checkout integrations, encrypted credit card storage, and audit logging.

---

## Table of Contents

- [Architecture & Design Principles](#architecture--design-principles)
  - [Clean Architecture Layers](#clean-architecture-layers)
  - [Domain-Driven Design (DDD)](#domain-driven-design-ddd)
  - [CQRS with MediatR](#cqrs-with-mediatr)
  - [Result Pattern & Error Handling](#result-pattern--error-handling)
- [Key Features](#key-features)
- [Project Structure](#project-structure)
- [Detailed Workflows (Step-by-Step)](#detailed-workflows-step-by-step)
  - [1. User Registration & Activation Flow](#1-user-registration--activation-flow)
  - [2. Multi-Currency HD Wallet Derivation](#2-multi-currency-hd-wallet-derivation)
  - [3. Sending Crypto on Solana (Devnet)](#3-sending-crypto-on-solana-devnet)
  - [4. Remittance & MonCash Integration](#4-remittance--moncash-integration)
  - [5. PayPal Checkout Flow](#5-paypal-checkout-flow)
- [API Endpoints Reference](#api-endpoints-reference)
- [Security & Cryptography](#security--cryptography)
  - [Argon2 Password Hashing](#argon2-password-hashing)
  - [AES-GCM Card Encryption](#aes-gcm-card-encryption)
  - [Key Vault Integration](#key-vault-integration)
  - [Domain Event Outbox Pattern](#domain-event-outbox-pattern)
- [Getting Started](#getting-started)
  - [Prerequisites](#prerequisites)
  - [Configuration](#configuration)
  - [Running the Application](#running-the-application)
- [Observability](#observability)
  - [Structured Logging with Serilog](#structured-logging-with-serilog)
  - [OpenTelemetry Traces & Metrics](#opentelemetry-traces--metrics)
  - [Health Checks](#health-checks)
- [Testing Suite](#testing-suite)
  - [Unit Testing](#unit-testing)
  - [Integration Testing with Testcontainers](#integration-testing-with-testcontainers)
- [License](#license)
- [Changelog](#changelog)
- [Contact](#contact)
- [Support](#support)

---

## Architecture & Design Principles

```
                              ┌─────────────────────────────────┐
                              │           Presentation          │
                              │         (WalletApp.API)         │
                              └────────────────┬────────────────┘
                                               │
                                               ▼
                              ┌─────────────────────────────────┐
                              │           Application           │
                              │     (CQRS, Handlers, DTOs)      │
                              └───────┬─────────────────┬───────┘
                                      │                 │
                                      ▼                 ▼
             ┌─────────────────────────────────┐ ┌──────────────┴──────────────────┐
             │              Domain             │ │          Infrastructure         │
             │   (Entities, Value Objects)     │ │   (EF Core, Solana, Key Vault)  │
             └─────────────────────────────────┘ └─────────────────────────────────┘
```

The system is decoupled using Clean Architecture, ensuring that core business rules remain independent of UI, databases, frameworks, or external APIs.

### Clean Architecture Layers

1. **Domain Layer (`WalletApp.Domain`)**: The core entity models (`User`, `Wallet`, `Transaction`, `Card`, `OtpCode`, `UserSession`, `AuditLog`), domain exceptions, custom value objects, and domain events. It declares repository interfaces (`IUserRepository`, `IWalletRepository`, etc.) but has zero external dependencies.
2. **Application Layer (`WalletApp.Application`)**: Core use cases mapped as CQRS command and query models. It leverages **FluentValidation** for input validation pipelines, **MediatR** for event and command handling, and maps transactions and operations into clean DTO structures.
3. **Infrastructure Layer (`WalletApp.Infrastructure`)**: Integrations with databases and external services. Houses the EF Core `ApplicationDbContext` (PostgreSQL), Solana blockchain services (`Solnet`), PayPal/MonCash gateway integrations, MailKit email delivery, Redis (RET registry + token blacklist), and the security services under `WalletApp.Infrastructure/Security` — Argon2id password hashing, AES-GCM encryption, RS256 JWT generation, and OTP.
4. **Shared Layer (`WalletApp.Shared`)**: Contains common types shared across all layers, such as the unified `Result` monad for functional error handling.

### Domain-Driven Design (DDD)

- **Aggregate Roots & Entities**: Core entities derive from a base `Entity` type tracking unique `Guid` keys and domain events.
- **Domain Events**: Handlers trigger domain events like `UserRegisteredDomainEvent`, `WalletCreatedDomainEvent`, and `TransactionCompletedDomainEvent` to defer side-effects asynchronously.
- **Outbox-Lite Pattern**: Domain events are gathered from tracked entities inside `AppDbContext.SaveChangesAsync()` and dispatched to MediatR handlers immediately after database transactions succeed.

### CQRS with MediatR

Reads and writes are separated using CQRS. Operations are isolated into atomic commands (e.g., `RegisterUserCommand`, `SendCryptoCommand`) or queries (e.g., `GetWalletBalanceQuery`). This guarantees high maintainability and avoids bloating service interfaces.

### Result Pattern & Error Handling

To avoid slow and messy exception-throwing flows for expected business validation failures (e.g., *OTP expired*, *insufficient funds*), we return a monadic `Result` or `Result<T>` wrapper.
```csharp
public class Result {
    public bool IsSuccess { get; }
    public bool IsFailure => !IsSuccess;
    public Error Error { get; }
}
```

---

- **Robust User Authentication**: Registration, email activation via OTP codes, secure login with Argon2, RS256 JWT handling (short-lived access tokens, long-lived refresh tokens), **logout that revokes the access token immediately** (jti blacklist), password resets, **Two-Factor Authentication (2FA TOTP)** enrollment/verification/disablement, and **Google Sign-In** with first-time user email verification.
- **Transactional Email (MailKit)**: OTP, activation, password reset, and recovery codes are delivered over SMTP via MailKit when configured, with a log-only fallback for development.
- **BIP39/BIP44 HD Wallets**: Automatic generation of EVM, Bitcoin, and Solana wallet keys derived from a single English mnemonic seed on user registration. The seed is **stored securely encrypted** at rest using Key Vault, and can be exported via a biometric-gated, two-factor authenticated flow (password + emailed OTP code).
- **Solana Blockchain Service**: Live balance checks and secure transaction broadcasts on Solana Devnet, complete with gas/fee calculation and memory clearing.
- **DeFi Yields Feed**: Integration with the **DeFiLlama pools API** to stream real-time top DeFi yields and APYs for curated projects.
- **Haiti Remittances Engine**: Cross-border remittance from USDC wallets directly to Haitian phone numbers using **MonCash** payout API, settling transactions from Pending to Success/Failure via webhooks.
- **PayPal Payment integration**: Multi-currency checkout orders and captures to load the fiat balance, with idempotent crediting, certificate-verified webhooks, and **refund/reversal handling** that debits the ledger. Order lifecycle is recorded in a `payments` table for reconciliation.
- **KYC Verification Pipeline**: Real identity verification tracking via **Sumsub** WebSDK/Mobile SDK session tokens (`GET api/v1/kyc/token`), client-side SDK launching, and signature-verified webhook callbacks (`POST api/v1/kyc/webhook`) to transition status (`PENDING` -> `APPROVED` / `REJECTED`).
- **Encrypted Card Storage**: Sensitive credit card numbers and CVVs are encrypted at rest using AES-256-GCM. Nonces and authentication tags are appended dynamically to secure details.

---

## Project Structure

```
WalletApp.slnx
├── src/
│   ├── WalletApp.API             # ASP.NET Core Web API, controllers, and middlewares
│   ├── WalletApp.Application      # CQRS commands/queries, handlers, validation pipelines, and DTOs
│   ├── WalletApp.Domain           # Entities, enums, value objects, and repository interfaces
│   ├── WalletApp.Infrastructure   # EF Core, Solana/PayPal/MonCash clients, MailKit, Redis, and Security/ (Argon2id, AES-GCM, RS256 JWT, OTP)
│   └── WalletApp.Shared           # Result Pattern primitives
└── tests/
    ├── WalletApp.UnitTests        # Unit tests using xUnit, Moq, and FluentAssertions
    └── WalletApp.IntegrationTests # Integration tests using Testcontainers (PostgreSQL) and WebApplicationFactory
```

---

## Detailed Workflows

### 1. User Registration & Activation Flow

```mermaid
sequenceDiagram
    actor User
    participant API as WalletApp.API
    participant Handler as RegisterUserCommandHandler
    participant DB as PostgreSQL Database
    participant OTP as OtpService

    User->>API: POST /api/auth/register
    API->>Handler: Send RegisterUserCommand
    Handler->>Handler: Validate Email, FullName, Password
    Handler->>Handler: Generate salt & hash password (Argon2id)
    Handler->>DB: Insert new User (IsActive = false)
    Handler->>Handler: Derive HD wallets (EVM, BTC, SOL)
    Handler->>DB: Save derived wallets (Encrypted private keys)
    Handler->>OTP: Generate Activation OTP
    OTP-->>Handler: Return OTP (Console simulated code)
    Handler-->>API: Return RegisterUserResponse
    API-->>User: 200 OK (Activation OTP sent)

    User->>API: POST /api/auth/activate (Email, OTP code)
    API->>DB: Retrieve User and verify OTP code
    DB-->>API: Code verified successfully
    API->>DB: Update User (IsActive = true)
    API->>API: Generate Access Token (JWT) & Refresh Token
    API->>DB: Register UserSession (Refresh token hash)
    API-->>User: Return AuthResponse (Access + Refresh tokens)
```

### 2. Multi-Currency HD Wallet Derivation

On user registration, `IWalletService.CreateHdWalletsForUserAsync` runs:
1. Generates a secure, 12-word BIP39 mnemonic.
2. Derives seed bytes and creates a master key via `NBitcoin`.
3. Derives three independent blockchain wallets:
   - **Ethereum (Sepolia)**: Derivation path `m/44'/60'/0'/0/0`.
   - **Bitcoin (Testnet)**: Derivation path `m/44'/0'/0'/0/0` (Segwit).
   - **Solana (Devnet)**: Derivation path `m/44'/501'/0'/0'` via `Solnet`.
4. Cryptographic private keys are encrypted via the Key Vault abstraction, and stored alongside their public keys in the `Wallets` table.

### 3. Sending Crypto on Solana (Devnet)

When an authorized user executes a crypto send request:
```mermaid
graph TD
    A[User requests SendCrypto] --> B[Verify Transaction OTP code]
    B -- Invalid --> C[Return Error: Invalid OTP]
    B -- Valid --> D[Fetch user's Solana Wallet from DB]
    D --> E[Decrypt Private Key via IKeyVaultService]
    E --> F[Connect to Solana Devnet RPC node]
    F --> G[Fetch recent Blockhash]
    G --> H[Build transfer instruction & sign transaction]
    H --> I[Broadcast signed transaction to Solana network]
    I --> J[Save transaction details with TX Hash to PostgreSQL]
    J --> K[Dispatch TransactionCompletedDomainEvent]
    K --> L[Zero-out decrypted private key memory bytes]
    L --> M[Return Transaction Hash to User]
```

### 4. Remittance & MonCash Integration

Remittances bridge a user's digital balance directly to mobile wallets in Haiti via Digicel's **MonCash** payout API:
1. **Initiation**: User calls `remittance/send` passing the source wallet ID, target Haitian phone number, and USDC amount.
2. **Fee Calculation**: Calculates a standard fee (1.50% of amount + $1.00 flat USD fee) and converts USD to HTG at a static exchange rate (132.45 HTG/USD).
3. **Gateway Registration**: Calls `MonCashClient.CreatePaymentAsync` to initialize a payment request. The client secures a payout token and redirects the payment.
4. **Local Audit**: A transaction is saved in the local DB with a status of `PENDING` along with the MonCash reference token.
5. **Webhook Completion**: Once completed, MonCash hits the public endpoint `/api/remittance/webhook/moncash`. This updates the database, transitioning the transaction status to `SUCCESSFUL` (or `FAILED` if aborted).

### 5. PayPal Checkout Flow

```mermaid
sequenceDiagram
    actor Client
    participant API as WalletApp.API
    participant PP as PayPalService
    participant PP_API as PayPal API (Sandbox/Live)

    Client->>API: POST /api/paypal/create-order
    API->>PP: CreateOrderAsync(Amount, Currency, RedirectUrls)
    PP->>PP_API: POST /v2/checkout/orders (Bearer OAuth Access Token)
    PP_API-->>PP: Order ID & Approve Redirect URL
    PP-->>API: Return OrderId & ApprovalUrl
    API-->>Client: Return 200 OK + Redirect URL
    Note over Client: User logs in and approves transaction on PayPal UI
    Client->>API: POST /api/paypal/capture-order (OrderId)
    API->>PP: CaptureOrderAsync(OrderId)
    PP->>PP_API: POST /v2/checkout/orders/{id}/capture
    PP_API-->>PP: Capture Result (Status = COMPLETED)
    PP-->>API: Return Capture Success
    API-->>Client: 200 OK (Wallet Funded)
```

---

## API Endpoints Reference

All routes are prefixed with `/api/`. Endpoints are protected via JWT authorization headers (`Authorization: Bearer <token>`) unless marked as public.

### Authentication Endpoint (`/api/v1/auth`)

| Method | Route | Description | Authentication |
| :--- | :--- | :--- | :--- |
| **POST** | `auth/register` | Registers a new user and generates HD wallets. | Public |
| **POST** | `auth/activate` | Activates account using the activation OTP code. | Public |
| **POST** | `auth/login` | Validates credentials and returns JWT Access & Refresh tokens (or requests 2FA if enabled). | Public |
| **POST** | `auth/login/verify-2fa` | Completes a password login gated by TOTP 2FA. | Public |
| **POST** | `auth/google` | Validates Google identity token, links user, and issues JWT tokens. | Public |
| **POST** | `auth/forgot-password` | Requests a password reset OTP code. | Public |
| **POST** | `auth/reset-password` | Resets password using the recovery OTP code. | Public |
| **POST** | `auth/refresh` | Refreshes expired access tokens using a valid refresh token. | Public |
| **POST** | `auth/logout` | Revokes the refresh session and blacklists the current access token (by `jti`) so it stops working immediately. | Authorized |
| **POST** | `auth/2fa/enable` | Generates a TOTP secret and returns URI for QR codes. | Authorized |
| **POST** | `auth/2fa/verify` | Confirms enrollment and activates 2FA for the user. | Authorized |
| **POST** | `auth/2fa/disable` | Validates code and deactivates 2FA. | Authorized |

### Wallet Endpoints (`/api/v1/wallet`)

| Method | Route | Description | Authentication |
| :--- | :--- | :--- | :--- |
| **GET** | `wallet` | Retrieves all derived wallets (BTC, EVM, SOL) for the user. | Authorized |
| **GET** | `wallet/balance` | Fetches live network balances + live USD prices (CoinGecko oracle). | Authorized |
| **GET** | `wallet/prices` | Exposes live token price feeds from the CoinGecko price oracle. | Authorized |
| **GET** | `wallet/transactions` | Returns the user's crypto transaction history (paginated, newest-first). | Authorized |
| **POST** | `wallet/send/request-otp` | Issues the one-time code (email/SMS) required to confirm a transfer. | Authorized |
| **POST** | `wallet/send` | Signs and broadcasts a transaction to the network. | Authorized |
| **POST** | `wallet/ret/register` | Receiver publishes its current rotating Entry Token (safetix RET). | Authorized |
| **POST** | `wallet/ret/resolve` | Sender resolves a scanned RET to the recipient's address (single-use). | Authorized |
| **POST** | `wallet/mnemonic/request-otp` | Issues the OTP code required before exporting the recovery mnemonic. | Authorized |
| **POST** | `wallet/mnemonic/export` | Decrypts and exports the user's real BIP39 recovery phrase (gated by password + OTP). | Authorized |

### DeFi Endpoints (`/api/v1/defi`)

| Method | Route | Description | Authentication |
| :--- | :--- | :--- | :--- |
| **GET** | `defi/yields` | Retrieves real-time top pools and APYs from DeFiLlama. | Authorized |

### Remittance Endpoints (`/api/v1/remittance`)

| Method | Route | Description | Authentication |
| :--- | :--- | :--- | :--- |
| **POST** | `remittance/send` | Triggers a MonCash remittance to a Haitian phone number. | Authorized |
| **GET** | `remittance/history` | Fetches user's historical remittance transfers (paginated, newest-first). | Authorized |
| **POST** | `remittance/webhook/moncash` | Public callback to resolve/settle remittance status from MonCash. | Public |

### KYC Endpoints (`/api/v1/kyc`)

| Method | Route | Description | Authentication |
| :--- | :--- | :--- | :--- |
| **GET** | `kyc/status` | Retrieves current KYC verification status. | Authorized |
| **GET** | `kyc/token` | Generates a session token for launching Sumsub SDK. | Authorized |
| **POST** | `kyc/submit` | Submits verification payload. Sets status to PENDING. | Authorized |
| **POST** | `kyc/webhook` | Provider webhook endpoint. Updates user status (APPROVED/REJECTED). | Public |

### Card Endpoints (`/api/v1/cards`)

| Method | Route | Description | Authentication |
| :--- | :--- | :--- | :--- |
| **GET** | `cards` | Lists user's linked cards (CVV and Numbers decrypted in transit). | Authorized |
| **POST** | `cards` | Saves credit card details encrypted at rest using AES-GCM. | Authorized |
| **DELETE** | `cards/{cardId}` | Deletes card from system. | Authorized |

### PayPal Endpoints (`/api/v1/paypal`)

| Method | Route | Description | Authentication |
| :--- | :--- | :--- | :--- |
| **POST** | `paypal/create-order` | Generates a checkout order and returns the approval URL. | Authorized |
| **POST** | `paypal/capture-order` | Captures order funds once approved; credits the balance (idempotent). | Authorized |
| **POST** | `paypal/webhook` | Certificate-verified webhook; credits on completed capture and debits on refund/reversal. | Public |

---

## Security & Cryptography

This platform relies on strong security designs implemented under `WalletApp.Infrastructure/Security`:

### Argon2 Password Hashing

Passwords are never stored in plain text. Hashing is performed using **Argon2id** (via native libraries), generating unique 16-byte random salts. Iteration bounds, memory costs, and parallel lanes are configured to protect credentials from GPU-accelerated brute-force attacks.

### AES-GCM Card Encryption

Credit cards stored in the `Cards` table are protected under 256-bit AES-GCM. 
- Encryption derives a random 12-byte initialization vector (Nonce).
- It produces ciphertext and a 16-byte Authentication Tag to protect against tampered payloads.
- The stored payload is structured as follows:
  ```
  [Nonce (12 Bytes)] + [Auth Tag (16 Bytes)] + [CipherText (Variable)]
  ```
- Stored as a Base64 string in the database and decrypted on-demand in the Application layer before delivery.

### Key Vault Integration

Database encryption keys and master seed secrets are kept safe behind the `IKeyVaultService` wrapper. In production configurations, this interface binds to cloud managers like **Azure Key Vault** or **AWS KMS**. For local testing, a fallback key provider uses encrypted app configurations.

### Domain Event Outbox Pattern

To protect against distributed commit failures, aggregate roots queue events locally. Inside `AppDbContext.SaveChangesAsync`, EF Core:
1. Gathers pending domain events.
2. Persists entities within a local transaction.
3. Dispatches events asynchronously via MediatR publishers. If database commits fail, no events are sent, guaranteeing eventual consistency.

---

## Getting Started

### Quick start (one command)

```bash
git clone <repo-url> && cd WalletApp_API
./setup.sh --team        # Windows: pwsh ./setup.ps1 -Team
```

This checks for Docker, bootstraps `.env` from `.env.example` if missing, runs
`docker compose up -d --build`, and waits for the API to report healthy — then
prints the URLs. Open **Scalar** at `http://localhost:18080/scalar` to explore
the API. Safe to re-run.

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [PostgreSQL](https://www.postgresql.org/) (port `5432` default)
- *Optional*: [Docker Desktop](https://www.docker.com/) (to run containerized integration tests)

### Configuration

Application configuration options live in `src/WalletApp.API/appsettings.json`:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Host=localhost;Database=WalletDb;Username=postgres;Password=yourpassword"
  },
  "JwtSettings": {
    "Issuer": "WalletAppAPI",
    "Audience": "WalletAppClient",
    "AccessTokenExpirationMinutes": 15,
    "RefreshTokenExpirationDays": 7
  },
  "Jwt": {
    "RsaPrivateKey": ""
  },
  "Encryption": {
    "CardKey": "32-byte-hex-string-for-aes-256-gcm-key"
  },
  "MonCash": {
    "ClientId": "sandbox-client-id",
    "ClientSecret": "sandbox-client-secret",
    "Mode": "sandbox"
  },
  "PayPal": {
    "ClientId": "sandbox-paypal-id",
    "ClientSecret": "sandbox-paypal-secret",
    "IsSandbox": "true",
    "WebhookId": "your-paypal-webhook-id"
  },
  "Email": {
    "Host": "smtp.example.com",
    "Port": 587,
    "Username": "apikey-or-user",
    "Password": "smtp-password",
    "FromAddress": "no-reply@walletapp.com",
    "FromName": "WalletApp",
    "UseStartTls": true
  }
}
```

- **Tokens are signed with RS256.** In production, inject the PEM private key via `Jwt:RsaPrivateKey` (env / Key Vault) — `ProductionConfigValidator` requires it. In development the app generates and persists a key automatically.
- **`PayPal:WebhookId`** comes from the PayPal dashboard when you register the `/api/v1/paypal/webhook` endpoint; it is required to verify webhook signatures.
- **`Email:Host`** enables real SMTP delivery of OTP/verification emails (MailKit). Without it, the app logs emails only (development) — and `ProductionConfigValidator` blocks Production startup until it is set.

> [!WARNING]
> The configured secrets and tokens in source control are for local development. Replace these values with secrets fetched from Environment Variables or secure Key Vault vaults in production deployment environments.

### Running the Application

1. **Restore and Build**:
   ```bash
   dotnet restore
   dotnet build
   ```

2. **Execute Database Migrations**:
   Run from the repository root:
   ```bash
   dotnet ef database update --project src/WalletApp.Infrastructure --startup-project src/WalletApp.API
   ```

3. **Start the API Server**:
   ```bash
   dotnet run --project src/WalletApp.API
   ```

The server binds by default to:
- HTTPS: `https://localhost:7210`
- HTTP: `http://localhost:5280`

### Running with Docker Compose

The `docker-compose.yml` brings up the **full stack** — PostgreSQL, Redis and the API — and is
self-contained: EF Core migrations are **applied automatically on startup** (in `Development`), so
there is no manual migration step.

```bash
# PayPal credentials are read from a git-ignored .env file (see .env.example)
cp .env.example .env   # then fill in your PayPal sandbox client id/secret

docker compose up -d --build
```

This starts:
- `db` — PostgreSQL 17 (`localhost:5432`)
- `redis` — Redis 7 (`localhost:6379`, required by the safetix RET registry)
- `api` — the Web API (`localhost:18080` -> container `8080`, plus `8081`), which auto-applies migrations and reads PayPal
  credentials from `.env`.

> **Secrets:** PayPal credentials are **never** committed. Locally with `dotnet run` they come from
> [.NET User Secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets); in Docker they
> come from `.env` (git-ignored). In production, supply them via environment variables / Key Vault.

---

## Observability

The API incorporates standard diagnostic capabilities:

### Structured Logging with Serilog

Standard logs are routed through **Serilog**. In `Program.cs`, the host is configured to inject metadata:
- **Correlation ID**: Traces a single user request across all database transactions, command dispatches, and third-party API queries.
- **Diagnostics enrichment**: Logs contain thread IDs, machine details, and response durations.
- Logs are rendered on the Console and written as daily rolling logs under `src/WalletApp.API/logs/walletapp-*.txt`.

### OpenTelemetry Traces & Metrics

Using **OpenTelemetry**, the application publishes telemetry instrumentation:
- **Traces**: Logs query duration for EF Core operations and ASP.NET Core HTTP requests.
- **Metrics**: Captures request execution counts, failed logs, and resource states.
- Traces and metrics are printed to the console output stream (configured for OpenTelemetry Collectors).

### Health Checks

Three probes are exposed:
- **`GET /health`** — aggregate of all checks.
- **`GET /health/live`** — liveness (process up; no dependency checks).
- **`GET /health/ready`** — readiness; all `ready`-tagged dependencies must be healthy.

| Check | Tags | What it verifies |
| :--- | :--- | :--- |
| `postgres` | `db`, `ready` | PostgreSQL reachable |
| `redis` | `cache`, `ready` | Redis reachable (only when configured) |
| `solana-rpc` | `blockchain`, `ready` | Solana RPC node reachable |
| `key-vault` | `security`, `ready` | Encrypt/decrypt round-trip succeeds |
| `paypal` | `external`, `payments` | PayPal credentials + webhook id configured (informational, **not** gating readiness) |
| `moncash` | `external`, `payments` | MonCash credentials configured (informational) |

The `paypal`/`moncash` checks are deliberately **configuration** checks (Degraded when unconfigured) rather than live API pings, to avoid hitting the payment providers on every probe.

---

## Testing Suite

The project has robust unit and integration testing pipelines located in the `WalletApp.Test/` directory:

```bash
# Execute the entire test suite
dotnet test

# Execute Unit Tests specifically
dotnet test WalletApp.Test/WalletApp.UnitTests

# Execute Integration Tests specifically
dotnet test WalletApp.Test/WalletApp.IntegrationTests
```

### Unit Testing

- **Project**: [WalletApp.UnitTests](file:///c:/Users/Jorge/Desktop/Wallet-App/WalletApp_API/WalletApp.Test/WalletApp.UnitTests)
- **Frameworks**: `xUnit`, `Moq`, `FluentAssertions`
- **Focus**: Validates command handlers, validators (`RegisterUserCommandValidator`), domain entities, and core application services without database constraints.

### Integration Testing with Testcontainers

- **Project**: [WalletApp.IntegrationTests](file:///c:/Users/Jorge/Desktop/Wallet-App/WalletApp_API/WalletApp.Test/WalletApp.IntegrationTests)
- **Frameworks**: `xUnit`, `Microsoft.AspNetCore.Mvc.Testing`, `Testcontainers`
- **Focus**: Exercises full API controller routes (`AuthControllerTests`) using an in-memory `WebApplicationFactory`. Spin-up dependencies inside clean dockerized PostgreSQL instances using **Testcontainers** during execution.

---

## License

Licensed under the **MIT License**. See [LICENSE](LICENSE) for details.

---

## Changelog

### 2026-06-30 — PayPal hardening & refunds, reconciliation, email (MailKit), token revocation, pagination

**Payments — PayPal hardening (Orders v2 compliant)**
- **Real webhook verification**: replaced the HMAC stub with PayPal's certificate-based scheme via `POST /v1/notifications/verify-webhook-signature`. The webhook now reads the real `PAYPAL-TRANSMISSION-*` / `PAYPAL-CERT-URL` / `PAYPAL-AUTH-ALGO` headers, **fails closed**, and requires `PayPal:WebhookId`.
- **Idempotency**: `PayPal-Request-Id` is now sent on create/capture (capture keyed on the order id), so the resilience handler's auto-retry can never create a duplicate order or **double-charge**.
- **OAuth token caching**: the access token is cached (`IMemoryCache`) until shortly before expiry instead of being requested on every call.
- **Refunds & reversals**: the webhook now **debits** the ledger on `PAYMENT.CAPTURE.REFUNDED` / `PAYMENT.CAPTURE.REVERSED` (idempotent on the refund id) in addition to crediting on `PAYMENT.CAPTURE.COMPLETED` — closes a money-loss gap where a refunded top-up kept its balance.
- **Capture error handling**: `INSTRUMENT_DECLINED` / `PAYER_ACTION_REQUIRED` are surfaced so the client can restart the PayPal approval instead of seeing an opaque error.
- **Multi-currency amounts**: `value` is formatted with the correct decimals per currency (whole-number for `JPY`/`HUF`/`TWD`).
- The order's `custom_id` carries the user id so the unauthenticated webhook can attribute the payment.

**Payments — Reconciliation ledger**
- New `Payment` entity + `payments` table (`IPaymentRepository`, `IPaymentService`) recording each order's lifecycle (`CREATED` → `COMPLETED`/`FAILED`) for reconciliation against the provider dashboard, plus the `AddPayments` EF migration.

**Notifications — Email delivery (MailKit)**
- Added `SmtpEmailSender` (MailKit/MimeKit) that sends OTP, account-activation and verification emails over SMTP when `Email:Host` is configured; otherwise falls back to the log-only sender for development. Added the `Email` configuration section + `EmailOptions`.

**Security**
- **Access-token revocation on logout**: `ITokenBlacklist` (Redis-backed, in-memory fallback) keyed by the token `jti`; the JWT middleware (`OnTokenValidated`) now rejects a revoked token immediately instead of letting it live until expiry.
- **RS256 signing key fix**: the dev key is persisted to a writable volume (Dockerfile creates/`chown`s `/app/keys`, compose mounts `jwt_keys`), fixing the container crash on read-only `/app`. `ProductionConfigValidator` now also requires `Jwt:RsaPrivateKey`, `PayPal:WebhookId` and `Email:Host`; the dead `JwtSettings:SecretKey` was removed.
- **Per-endpoint rate limiting**: the `auth` limiter now also guards PayPal create/capture, `wallet/send`, `wallet/send/request-otp`, `wallet/ret/resolve` and `remittance/send`.

**API quality**
- **Pagination**: `GET /wallet/transactions` and `GET /remittance/history` accept `?page=&pageSize=` (default 1/20, max 100) and return a `PagedResult<T>` (items + page/size/total/totalPages), newest-first.
- **KYC webhook handler**: the `kyc/webhook` endpoint now deserializes the payload and applies it via `KycService.ProcessWebhookAsync`, which is **idempotent** (a redelivered event writes no duplicate audit log).
- **Deterministic seed data**: seeded rows use a static `CreatedAt`, fixing the EF Core `PendingModelChangesWarning` that crashed startup; added the `MakeSeedTimestampsDeterministic` migration.

**Operations — Health checks**
- Added `key-vault` (functional encrypt/decrypt round-trip, part of readiness), `paypal` and `moncash` (configuration-readiness, informational, not gating `/health/ready`).

**Testing**
- Added PayPal webhook-parsing, currency-formatting, ledger-debit, token-blacklist + pagination-clamp, KYC-webhook, and wallet-send OTP-guard unit tests.

### 2026-06-30 — PayPal balance ledger, Docker Compose stack & CI

**Payments — Fiat balance ledger**
- Added an append-only `LedgerEntry` ledger (`ILedgerRepository`/`LedgerRepository`, `ILedgerService`/`LedgerService`) with a unique `Reference` index for **idempotent** credits, plus the `AddLedgerEntries` EF migration.
- `POST /api/v1/paypal/capture-order` now **credits the user's USD balance** on a successful capture (idempotent on the PayPal capture id, so a retried capture or the webhook never double-credits).
- `GET /api/v1/wallet/balance` now includes the USD cash balance (PayPal top-ups) in the asset list and total.
- Added the missing `PayPal` configuration section; credentials are loaded from User Secrets (local) / `.env` (Docker) / env vars (prod) — never committed.

**Infrastructure — Docker Compose & startup**
- `docker-compose.yml` now runs **Redis** (required by the safetix RET registry) alongside PostgreSQL and the API, and injects PayPal credentials from a git-ignored `.env`.
- EF Core migrations are **applied automatically on startup** in `Development`, making `docker compose up` self-contained.
- Added `.gitignore` (`.env`, `bin/obj`, logs) and `.env.example`.

**CI/CD**
- The pipeline now spins up the **full Docker Compose stack** and verifies the API boots and applies migrations (replacing the image-only build check).

### 2026-06-29 — Safetix P2P transfers, history, transaction OTP & price oracle

**Wallet — Safetix RET (rotating-token P2P transfers)**
- Added `IRetRegistry` with a Redis-backed implementation (`RedisRetRegistry`, 60s TTL + atomic `GETDEL` for single-use/anti-replay) and a process-local fallback (`InMemoryRetRegistry`) when no Redis connection string is configured. Registered via DI alongside an `IConnectionMultiplexer`.
- Added `POST /api/v1/wallet/ret/register` (`RegisterRetCommand`) — the receiver publishes its current 30s RET; and `POST /api/v1/wallet/ret/resolve` (`ResolveRetCommand`) — the sender resolves a scanned RET to the recipient's primary wallet address for the chosen network. Resolution consumes the RET and rejects self-transfers.

**Wallet — Transaction OTP issuance**
- Added `POST /api/v1/wallet/send/request-otp` (`RequestTransactionOtpCommand`) which generates a `TransactionConfirm` OTP and delivers it via the existing email/SMS notification service (previously `wallet/send` required an OTP that no endpoint issued).

**Wallet — Transaction history**
- Added `GET /api/v1/wallet/transactions` (`GetTransactionsQuery`) exposing `WalletService.GetTransactionHistoryAsync` (the service method existed but was not reachable via any controller).

**Wallet — Live USD price oracle**
- Added `IPriceOracle` + `CoinGeckoPriceOracle` (free CoinGecko simple-price API, no key), registered as a resilient typed `HttpClient` with a 60s process-wide cache and static fallback. `WalletService.GetBalancesAsync` now uses live BTC/ETH/SOL/USDC prices instead of hardcoded values.

**Operations — Health Checks**
- Added Solana RPC readiness probe (`IsHealthyAsync` on `ISolanaBlockchainService`) and a custom `SolanaRpcHealthCheck`.
- Added a custom `RedisHealthCheck` (wired only when `ConnectionStrings:RedisConnection` is configured).
- Exposed `/health/live` (liveness, no dependency checks) and `/health/ready` (all `ready`-tagged dependencies: PostgreSQL, Redis, Solana RPC).

**Blockchain — RPC Resilience**
- Applied the standard resilience pipeline (retry + circuit breaker + timeout) via `Microsoft.Extensions.Http.Resilience` to the PayPal, MonCash and Bitcoin HTTP clients.

**Configuration Security**
- Added `ProductionConfigValidator` that fails fast at startup when running in Production with placeholder/default secrets (card key, webhook secrets, default DB password, placeholder Ethereum RPC key).

**Testing**
- Added `WebhookSignatureValidatorTests` (valid/`sha256=`-prefixed/tampered/missing signatures, fail-closed when secret missing).
- Added `OtpServiceTests` (no active OTP, correct code marks used, wrong code increments attempts, brute-force limit rejects even the correct code).


**Blockchain — Transaction Reliability**
- Added on-chain transaction confirmation checking method `GetTransactionConfirmationsAsync(txHash)` in Solana, Ethereum, and Bitcoin blockchain services.
- Created `TransactionConfirmationProcessor` background service to periodically check on-chain confirmations of pending transactions, transition their status to Confirmed or Failed, update confirmation counts, and set their confirmation timestamps.
- Updated `WalletService` to save transaction outputs with Status = `Pending` and Confirmations = `0` initially to let the background processor check them on-chain.
- Added comprehensive unit tests for `TransactionConfirmationProcessor` covering all success, failure, and timeout scenarios.

### Blockchain layer 

**Blockchain — Network Management**
- Added multi-network abstraction supporting Devnet, Testnet and Mainnet.
- Added startup validation that blocks the app from running in Production when the network is not set to `mainnet`.

**Blockchain — Ethereum Support**
- Integrated Nethereum for EVM interactions.
- Implemented `GET /api/wallet/eth/balance` and `POST /api/wallet/eth/send` endpoints.
- Configured RPC provider (Infura/Alchemy) via `appsettings`.

**Blockchain — Bitcoin Support**
- Integrated NBitcoin for BTC interactions.
- Implemented `GET /api/wallet/btc/balance` and `POST /api/wallet/btc/send` endpoints.
- Configured blockchain provider via `appsettings`.


---

## Contact

Author: **Jorge Gaspar Beltre Rivera**  
Project: **WalletApp API - Digital Wallet & Remittance Platform**

<p align="center">
  <a href="https://www.linkedin.com/in/jorge-gaspar-beltre-rivera/" target="_blank"><img src="https://user-images.githubusercontent.com/74038190/235294012-0a55e343-37ad-4b0f-924f-c8431d9d2483.gif" alt="LinkedIn" width="100"></a>
  <a href="https://github.com/JorgeGBeltre" target="_blank"><img src="https://user-images.githubusercontent.com/74038190/212257468-1e9a91f1-b626-4baa-b15d-5c385dfa7ed2.gif" alt="GitHub" width="100"></a>
  <a href="mailto:Jorgegaspar3021@gmail.com"><img src="https://user-images.githubusercontent.com/74038190/216122065-2f028bae-25d6-4a3c-bc9f-175394ed5011.png" alt="E-Mail" width="100"></a>
</p>

---

## Support

This project is developed independently.

Even a small contribution helps me dedicate more time to development, testing, and releasing new features.

<p align="center">
  <a href="https://www.paypal.com/donate/?hosted_button_id=2VLA8BWT967LU">
    <img src="https://www.paypalobjects.com/webstatic/icon/pp258.png"
         alt="Donate with PayPal"
         height="60">
  </a>
</p>
