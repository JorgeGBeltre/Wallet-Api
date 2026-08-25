# WalletApp API - A digital wallet and remittance platform

[![.NET 10](https://img.shields.io/badge/.NET-10.0-blueviolet?style=for-the-badge&logo=dotnet)](https://dotnet.microsoft.com/)
[![Clean Architecture](https://img.shields.io/badge/Clean-Architecture-blue?style=for-the-badge)](https://blog.cleancoder.com/uncle-bob/2012/08/13/the-clean-architecture.html)
[![Solana Devnet](https://img.shields.io/badge/Solana-Devnet-green?style=for-the-badge&logo=solana)](https://solana.com/)
[![PayPal Integration](https://img.shields.io/badge/PayPal-Integration-blue?style=for-the-badge&logo=paypal)](https://developer.paypal.com/)
[![MonCash Payouts](https://img.shields.io/badge/MonCash-Payouts-red?style=for-the-badge)](https://www.moncashbutton.digicelgroup.com/)
[![NFC EMV Contactless](https://img.shields.io/badge/NFC-EMV%20Contactless-orange?style=for-the-badge)](https://www.emvco.com/)
[![License](https://img.shields.io/badge/license-MIT-green?style=for-the-badge)](LICENSE)

---

**WalletApp API** is a robust, enterprise-ready backend built on **.NET 10** implementing **Clean Architecture**, **Domain-Driven Design (DDD)**, and **CQRS (Command Query Responsibility Segregation)** principles. It powers a comprehensive digital wallet ecosystem, offering secure multi-channel user authentication, staged onboarding with deferred wallet activation, automatic multi-currency HD wallet derivation (Ethereum, Bitcoin, Solana), Solana blockchain integration, remittance payouts to Haiti (via MonCash), PayPal checkout integrations, contactless NFC/EMV card tokenization, Dominican Republic Tax/NCF fiscal support, encrypted credit card storage, and audit logging.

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
  - [1. User Onboarding, Verification & Deferred Wallet Activation Flow](#1-user-onboarding-verification--deferred-wallet-activation-flow)
  - [2. Multi-Currency HD Wallet Derivation](#2-multi-currency-hd-wallet-derivation)
  - [3. Sending Crypto on Solana (Devnet)](#3-sending-crypto-on-solana-devnet)
  - [4. NFC / EMV Contactless Card Tokenization](#4-nfc--emv-contactless-card-tokenization)
  - [5. Remittance & MonCash Integration](#5-remittance--moncash-integration)
  - [6. PayPal Checkout Flow](#6-paypal-checkout-flow)
- [API Endpoints Reference](#api-endpoints-reference)
  - [Authentication & Onboarding Endpoints (`/api/v1/auth`)](#authentication--onboarding-endpoints-apiv1auth)
  - [Wallet Endpoints (`/api/v1/wallet`)](#wallet-endpoints-apiv1wallet)
  - [Card & NFC Endpoints (`/api/v1/cards`)](#card--nfc-endpoints-apiv1cards)
  - [DeFi Endpoints (`/api/v1/defi`)](#defi-endpoints-apiv1defi)
  - [Remittance Endpoints (`/api/v1/remittance`)](#remittance-endpoints-apiv1remittance)
  - [KYC Endpoints (`/api/v1/kyc`)](#kyc-endpoints-apiv1kyc)
  - [PayPal Endpoints (`/api/v1/paypal`)](#paypal-endpoints-apiv1paypal)
- [Security & Cryptography](#security--cryptography)
  - [Argon2 Password Hashing](#argon2-password-hashing)
  - [AES-GCM Card Encryption](#aes-gcm-card-encryption)
  - [Key Vault Integration](#key-vault-integration)
  - [Domain Event Outbox Pattern](#domain-event-outbox-pattern)
- [Getting Started](#getting-started)
  - [Quick start (one command)](#quick-start-one-command)
  - [Prerequisites](#prerequisites)
  - [Configuration](#configuration)
  - [Running the Application](#running-the-application)
  - [Running with Docker Compose](#running-with-docker-compose)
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

1. **Domain Layer (`WalletApp.Domain`)**: Core entity models (`User`, `SignupSession`, `Wallet`, `Transaction`, `Card`, `OtpCode`, `UserSession`, `AuditLog`), domain exceptions, custom value objects, and domain events. Declares repository interfaces (`IUserRepository`, `ISignupSessionRepository`, `IWalletRepository`, `IAccountActivationService`) with zero external dependencies.
2. **Application Layer (`WalletApp.Application`)**: Core use cases mapped as CQRS command and query models. Leverages **FluentValidation** for input validation pipelines, **MediatR** for event and command handling, and maps transactions and operations into clean DTO structures.
3. **Infrastructure Layer (`WalletApp.Infrastructure`)**: Integrations with databases and external services. Houses the EF Core `ApplicationDbContext` (PostgreSQL), Solana blockchain services (`Solnet`), PayPal/MonCash gateway integrations, MailKit email delivery, Redis (RET registry + token blacklist), and security services under `WalletApp.Infrastructure/Security` — Argon2id password hashing, AES-GCM encryption, RS256 JWT generation, and OTP management.
4. **Shared Layer (`WalletApp.Shared`)**: Common types shared across all layers, such as the unified `Result` monad for functional error handling.

### Domain-Driven Design (DDD)

- **Aggregate Roots & Entities**: Core entities derive from a base `Entity` type tracking unique `Guid` keys and domain events.
- **Domain Events**: Handlers trigger domain events like `UserRegisteredDomainEvent`, `WalletCreatedDomainEvent`, and `TransactionCompletedDomainEvent` to defer side-effects asynchronously.
- **Outbox-Lite Pattern**: Domain events are gathered from tracked entities inside `AppDbContext.SaveChangesAsync()` and dispatched to MediatR handlers immediately after database transactions succeed.

### CQRS with MediatR

Reads and writes are separated using CQRS. Operations are isolated into atomic commands (e.g., `SignupEmailCommand`, `CompleteSignupCommand`, `SendCryptoCommand`) or queries (e.g., `GetSignupStatusQuery`, `GetWalletBalanceQuery`). This guarantees high maintainability and avoids bloating service interfaces.

### Result Pattern & Error Handling

To avoid exception-throwing flows for expected business validation failures (e.g., *OTP expired*, *insufficient funds*, *requirements pending*), handlers return a monadic `Result` or `Result<T>` wrapper.
```csharp
public class Result {
    public bool IsSuccess { get; }
    public bool IsFailure => !IsSuccess;
    public Error Error { get; }
}
```

---

## Key Features

- **Deferred Wallet Activation Architecture**: Strict separation between user authentication and wallet activation (*"Successful Authentication ≠ Activated Wallet"*). New accounts start in `PENDING_VERIFICATION` without HD wallets or private keys. HD wallets are derived only once all required onboarding steps (Email OTP, Phone OTP, Terms & Privacy Acceptance, KYC) are confirmed.
- **Multi-Method Signup & Onboarding Flow**: Dedicated, stateful onboarding machine (`SignupSession`) supporting Email/Password, E.164 formatted Phone numbers, and Google Sign-In with configurable verification prerequisites (`SignupOptions`).
- **Cryptographic Single-Use OTP Engine**: Purpose-bound OTPs (`EmailVerification`, `PhoneVerification`, `TransactionConfirm`, `AccountActivation`) with 60-second TTL, BCrypt hashing, brute-force rate-limiting, and automatic single-use invalidation upon resend.
- **NFC & EMV Contactless Card Tokenization**: Ingestion and APDU parsing of ISO/IEC 7816-4 EMV contactless payment cards (Visa, Mastercard, Amex, Discover), tokenizing PAN and expiration dates securely into AES-256-GCM encrypted records.
- **Dominican Republic Tax & Fiscal Compliance (NCF)**: RNC/Cedula tax identifier validations (9/11 digits with Luhn algorithm) and NCF fiscal sequence management (B01, B02, B14, B15, E-CF).
- **Two-Factor Authentication (2FA TOTP)**: Authenticator-app linked TOTP enrollment (enable/verify/disable) with encrypted secrets and login challenge gates.
- **BIP39/BIP44 Multi-Chain HD Wallets**: Derivation of EVM (Ethereum/Sepolia), Bitcoin (Testnet SegWit), and Solana (Devnet) wallets derived from a single English mnemonic seed, encrypted at rest via Key Vault and exportable only via multi-factor authentication.
- **Solana Blockchain Service**: Live balance checks, fee estimation, and transaction broadcasting on Solana Devnet with automatic memory clearing of private key buffers.
- **DeFi Yields Feed**: Integration with DeFiLlama pools API to stream real-time top DeFi yields and APYs.
- **Haiti Remittances Engine**: Cross-border remittances from digital balances directly to Haitian mobile numbers via MonCash payout API, complete with webhook-driven settlement.
- **PayPal Payment Integration**: Multi-currency checkout orders and captures to fund fiat balance, with idempotent crediting, certificate-verified webhooks, and automatic ledger debiting on refund/reversal.
- **Sumsub KYC Verification**: Real identity verification tracking via Sumsub SDK access tokens and signature-verified webhook callbacks.
- **Access-Token Revocation**: Immediate token blacklisting on logout via Redis-backed `ITokenBlacklist` inspecting token `jti` claims.

---

## Project Structure

```
WalletApp.slnx
├── src/
│   ├── WalletApp.API             # ASP.NET Core Web API, controllers, and middlewares
│   ├── WalletApp.Application      # CQRS commands/queries, handlers, validation pipelines, and DTOs
│   ├── WalletApp.Domain           # Entities, enums, value objects, and repository interfaces
│   ├── WalletApp.Infrastructure   # EF Core, Solana/PayPal/MonCash clients, MailKit, Redis, and Security/
│   └── WalletApp.Shared           # Result Pattern primitives
└── tests/
    ├── WalletApp.UnitTests        # Unit tests (xUnit, Moq, FluentAssertions) - 210+ test suite
    └── WalletApp.IntegrationTests # Integration tests (Testcontainers PostgreSQL, WebApplicationFactory)
```

---

## Detailed Workflows

### 1. User Onboarding, Verification & Deferred Wallet Activation Flow

```mermaid
sequenceDiagram
    actor User
    participant API as WalletApp.API
    participant Handler as SignupEmailCommandHandler
    participant DB as PostgreSQL Database
    participant OTP as OtpService
    participant Activation as AccountActivationService
    participant Wallet as WalletService

    User->>API: POST /api/v1/auth/signup/email
    API->>Handler: Validate & hash password (Argon2id)
    Handler->>DB: Save User (AccountStatus = "PENDING_VERIFICATION", IsActive = false, WalletActivated = false)
    Handler->>OTP: Generate 6-digit OTP (Purpose = EmailVerification, TTL = 60s)
    Handler->>DB: Save SignupSession (Step = "EmailVerification")
    Handler-->>User: 200 OK (SessionToken, NextStep = "EmailVerification")

    User->>API: POST /api/v1/auth/verification/email/verify (SessionToken, Code)
    API->>OTP: Verify OTP via BCrypt
    API->>DB: Set EmailVerified = true
    API-->>User: 200 OK (NextStep = "PhoneVerification" or "TermsAcceptance")

    User->>API: POST /api/v1/auth/signup/accept-terms (SessionToken, TermsVersion = "2.0")
    API->>DB: Set TermsAccepted = true, PrivacyPolicyAccepted = true
    API-->>User: 200 OK (NextStep = "Completed")

    User->>API: POST /api/v1/auth/signup/complete (SessionToken)
    API->>Activation: CanActivateWallet(User) -> Returns true
    API->>Wallet: CreateHdWalletsForUserAsync (Derive EVM, BTC, SOL)
    Wallet->>DB: Save encrypted HD Wallets
    API->>DB: Set AccountStatus = "ACTIVE", IsActive = true, WalletActivated = true
    API->>DB: Create UserSession (Refresh Token Hash)
    API-->>User: 200 OK (Access Token, Refresh Token, WalletActivated = true)
```

### 2. Multi-Currency HD Wallet Derivation

On wallet activation, `IWalletService.CreateHdWalletsForUserAsync` runs:
1. Generates a secure, 12-word BIP39 mnemonic.
2. Derives seed bytes and creates a master key via `NBitcoin`.
3. Derives three independent blockchain wallets:
   - **Ethereum (Sepolia)**: Derivation path `m/44'/60'/0'/0/0`.
   - **Bitcoin (Testnet)**: Derivation path `m/44'/0'/0'/0/0` (Segwit).
   - **Solana (Devnet)**: Derivation path `m/44'/501'/0'/0'` via `Solnet`.
4. Cryptographic private keys are encrypted via Key Vault and stored in the `Wallets` table.

### 3. Sending Crypto on Solana (Devnet)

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

### 4. NFC / EMV Contactless Card Tokenization

1. **APDU Ingestion**: The client scans an EMV contactless card via NFC and transmits the parsed Application Identifier (`AID`), Track 2 Equivalent Data, PAN, and Expiry to `POST /api/v1/cards/tokenize-nfc`.
2. **Card Scheme Identification**: Determines card brand (Visa, Mastercard, Amex, Discover).
3. **AES-256-GCM Encryption**: Encrypts the PAN with a random 12-byte Nonce and generates a 16-byte authentication tag.
4. **Tokenized Persistence**: Card details are persisted with cardholder name, last 4 digits, expiration date, and token reference.

### 5. Remittance & MonCash Integration

1. **Initiation**: User calls `POST /api/v1/remittance/send` with source wallet ID, recipient Haitian phone number, and USDC amount.
2. **Fee Calculation**: Calculates fee (1.50% + $1.00 USD) and converts USD to HTG at the current exchange rate.
3. **Gateway Registration**: Calls `MonCashClient.CreatePaymentAsync` to initialize a payment request.
4. **Local Audit**: Saves transaction with status `PENDING` and MonCash reference token.
5. **Webhook Completion**: MonCash triggers `/api/v1/remittance/webhook/moncash`, updating the transaction status to `SUCCESSFUL` or `FAILED`.

### 6. PayPal Checkout Flow

```mermaid
sequenceDiagram
    actor Client
    participant API as WalletApp.API
    participant PP as PayPalService
    participant PP_API as PayPal API (Sandbox/Live)

    Client->>API: POST /api/v1/paypal/create-order
    API->>PP: CreateOrderAsync(Amount, Currency, RedirectUrls)
    PP->>PP_API: POST /v2/checkout/orders (Bearer OAuth Access Token)
    PP_API-->>PP: Order ID & Approve Redirect URL
    PP-->>API: Return OrderId & ApprovalUrl
    API-->>Client: Return 200 OK + Redirect URL
    Note over Client: User approves transaction on PayPal UI
    Client->>API: POST /api/v1/paypal/capture-order (OrderId)
    API->>PP: CaptureOrderAsync(OrderId)
    PP->>PP_API: POST /v2/checkout/orders/{id}/capture
    PP_API-->>PP: Capture Result (Status = COMPLETED)
    PP-->>API: Return Capture Success (Credits USD Balance Idempotently)
    API-->>Client: 200 OK (Wallet Funded)
```

---

## API Endpoints Reference

All routes are prefixed with `/api/v1/`. Endpoints are protected via JWT authorization headers (`Authorization: Bearer <token>`) unless marked as public.

### Authentication & Onboarding Endpoints (`/api/v1/auth`)

| Method | Route | Description | Authentication |
| :--- | :--- | :--- | :--- |
| **POST** | `auth/signup/email` | Registers pending account via Email & Password; sends email OTP. | Public |
| **POST** | `auth/signup/phone` | Registers pending account via E.164 Phone number; sends SMS OTP. | Public |
| **POST** | `auth/signup/google` | Validates Firebase Google ID Token and starts onboarding. | Public |
| **POST** | `auth/verification/email/send` | Sends or resends email verification OTP. | Public |
| **POST** | `auth/verification/email/verify` | Verifies email OTP code and updates status. | Public |
| **POST** | `auth/verification/phone/send` | Sends or resends phone verification OTP. | Public |
| **POST** | `auth/verification/phone/verify` | Verifies phone OTP code and updates status. | Public |
| **POST** | `auth/verification/resend` | Invalidates active OTP and sends a new one. | Public |
| **GET**  | `auth/signup/status` | Queries onboarding progress and required next step. | Public |
| **POST** | `auth/signup/accept-terms` | Records user acceptance of Terms of Service & Privacy Policy. | Public |
| **POST** | `auth/signup/complete` | Validates prerequisites, derives HD wallets, and issues JWT tokens. | Public |
| **POST** | `auth/login` | Validates credentials; returns tokens or prompts for 2FA / Onboarding. | Public |
| **POST** | `auth/login/verify-2fa` | Completes a password login gated by TOTP 2FA. | Public |
| **POST** | `auth/google` | Legacy Google login and account linking endpoint. | Public |
| **POST** | `auth/activate` | Confirms activation OTP and activates account. | Public |
| **POST** | `auth/forgot-password` | Requests a password reset OTP code. | Public |
| **POST** | `auth/reset-password` | Resets password using recovery OTP code. | Public |
| **POST** | `auth/refresh` | Refreshes expired access tokens using a valid refresh token. | Public |
| **POST** | `auth/logout` | Revokes refresh session and blacklists the current access token (`jti`). | Authorized |
| **POST** | `auth/2fa/enable` | Generates a TOTP secret and returns URI for QR codes. | Authorized |
| **POST** | `auth/2fa/verify` | Confirms enrollment and activates 2FA for the user. | Authorized |
| **POST** | `auth/2fa/disable` | Validates code and deactivates 2FA. | Authorized |

### Wallet Endpoints (`/api/v1/wallet`)

| Method | Route | Description | Authentication |
| :--- | :--- | :--- | :--- |
| **GET** | `wallet` | Retrieves all derived wallets (BTC, EVM, SOL) for the user. | Authorized |
| **GET** | `wallet/balance` | Fetches live network balances + live USD prices (CoinGecko oracle). | Authorized |
| **GET** | `wallet/prices` | Exposes live token price feeds from the CoinGecko price oracle. | Authorized |
| **GET** | `wallet/transactions` | Returns the user's crypto transaction history (paginated). | Authorized |
| **POST** | `wallet/send/request-otp` | Issues one-time confirmation code required for a transfer. | Authorized |
| **POST** | `wallet/send` | Signs and broadcasts a transaction to the network. | Authorized |
| **POST** | `wallet/ret/register` | Receiver publishes its current rotating Entry Token (safetix RET). | Authorized |
| **POST** | `wallet/ret/resolve` | Sender resolves a scanned RET to the recipient's address (single-use). | Authorized |
| **POST** | `wallet/mnemonic/request-otp` | Issues OTP code required before exporting recovery phrase. | Authorized |
| **POST** | `wallet/mnemonic/export` | Decrypts and exports BIP39 recovery phrase (gated by password + OTP). | Authorized |

### Card & NFC Endpoints (`/api/v1/cards`)

| Method | Route | Description | Authentication |
| :--- | :--- | :--- | :--- |
| **GET** | `cards` | Lists user's linked cards (PAN masked). | Authorized |
| **POST** | `cards` | Saves credit card details encrypted at rest using AES-GCM. | Authorized |
| **POST** | `cards/tokenize-nfc` | Ingests contactless NFC/EMV APDU reads and tokenizes card. | Authorized |
| **DELETE** | `cards/{cardId}` | Removes card from user profile. | Authorized |

### DeFi Endpoints (`/api/v1/defi`)

| Method | Route | Description | Authentication |
| :--- | :--- | :--- | :--- |
| **GET** | `defi/yields` | Retrieves real-time top pools and APYs from DeFiLlama. | Authorized |

### Remittance Endpoints (`/api/v1/remittance`)

| Method | Route | Description | Authentication |
| :--- | :--- | :--- | :--- |
| **POST** | `remittance/send` | Triggers a MonCash remittance to a Haitian phone number. | Authorized |
| **GET** | `remittance/history` | Fetches historical remittance transfers (paginated). | Authorized |
| **POST** | `remittance/webhook/moncash` | Public webhook callback to settle remittance status. | Public |

### KYC Endpoints (`/api/v1/kyc`)

| Method | Route | Description | Authentication |
| :--- | :--- | :--- | :--- |
| **GET** | `kyc/status` | Retrieves current KYC verification status. | Authorized |
| **GET** | `kyc/token` | Generates a session token for launching Sumsub SDK. | Authorized |
| **POST** | `kyc/submit` | Submits verification payload. Sets status to PENDING. | Authorized |
| **POST** | `kyc/webhook` | Provider webhook endpoint (updates APPROVED/REJECTED). | Public |

### PayPal Endpoints (`/api/v1/paypal`)

| Method | Route | Description | Authentication |
| :--- | :--- | :--- | :--- |
| **POST** | `paypal/create-order` | Generates a checkout order and returns approval URL. | Authorized |
| **POST** | `paypal/capture-order` | Captures order funds once approved; credits balance idempotently. | Authorized |
| **POST** | `paypal/webhook` | Certificate-verified webhook; credits on capture, debits on refund. | Public |

---

## Security & Cryptography

### Argon2 Password Hashing
Passwords are never stored in plain text. Hashing is performed using **Argon2id**, generating unique 16-byte random salts. Iteration bounds, memory costs, and parallel lanes protect credentials against GPU brute-force attacks.

### AES-GCM Card Encryption
Credit cards and NFC-tokenized cards are protected under 256-bit AES-GCM:
- Derives a random 12-byte initialization vector (Nonce).
- Produces ciphertext and a 16-byte Authentication Tag.
- The stored payload format: `[Nonce (12 Bytes)] + [Auth Tag (16 Bytes)] + [CipherText]`.

### Key Vault Integration
Master encryption keys and seed secrets are accessed via the `IKeyVaultService` abstraction, backed by Azure Key Vault, AWS KMS, or encrypted environment stores.

### Domain Event Outbox Pattern
Domain events are collected from aggregate roots during `SaveChangesAsync`, written inside database transactions, and dispatched asynchronously through MediatR after commit.

---

## Getting Started

### Quick start (one command)

```bash
git clone <repo-url> && cd WalletApp_API
./setup.sh --team        # Windows: pwsh ./setup.ps1 -Team
```

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [PostgreSQL 17+](https://www.postgresql.org/)
- [Redis 7+](https://redis.io/)
- [Docker Desktop](https://www.docker.com/)

### Configuration

Application configuration options live in `src/WalletApp.API/appsettings.json`:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Host=localhost;Database=WalletDb;Username=postgres;Password=yourpassword",
    "RedisConnection": "localhost:6379"
  },
  "Signup": {
    "RequireEmailVerification": true,
    "RequirePhoneVerification": true,
    "RequireGoogleVerification": true,
    "RequireEmailVerificationForGoogle": false,
    "RequireTermsAcceptance": true,
    "RequireKyc": false,
    "OtpExpirationSeconds": 60
  },
  "JwtSettings": {
    "Issuer": "WalletAppAPI",
    "Audience": "WalletAppClient",
    "AccessTokenExpirationMinutes": 15,
    "RefreshTokenExpirationDays": 7
  }
}
```

### Running the Application

```bash
dotnet restore
dotnet build
dotnet ef database update --project src/WalletApp.Infrastructure --startup-project src/WalletApp.API
dotnet run --project src/WalletApp.API
```

### Running with Docker Compose

```bash
cp .env.example .env
docker compose up -d --build
```

Scalar API explorer is available at `http://localhost:18080/scalar`.

---

## Observability

- **Serilog**: Structured logging with Correlation IDs, request durations, and daily rolling files under `logs/walletapp-*.txt`.
- **OpenTelemetry**: HTTP request durations and EF Core database query traces and metrics.
- **Health Checks**: `/health`, `/health/live`, `/health/ready` (PostgreSQL, Redis, Solana RPC, Key Vault).

---

## Testing Suite

```bash
# Run all unit tests (210 tests passed)
dotnet test WalletApp.Test/WalletApp.UnitTests

# Run full integration tests with Testcontainers
dotnet test WalletApp.Test/WalletApp.IntegrationTests
```

---

## License

Licensed under the **MIT License**. See [LICENSE](LICENSE) for details.

---

## Changelog

### 2026-08-25 — Staged Onboarding, Deferred Wallet Activation, Contactless NFC/EMV & NCF Support

**Authentication & Onboarding Architecture**
- Implemented the *"Successful Authentication ≠ Activated Wallet"* principle: accounts created via Email, Phone, or Google Sign-In start as `PENDING_VERIFICATION` without HD wallets or private keys.
- Added `SignupSession` state entity and `ISignupSessionRepository` for tracking onboarding progress.
- Implemented `SignupEmailCommand`, `SignupPhoneCommand` (enforcing E.164 phone formatting), and `SignupGoogleCommand`.
- Added single-use OTP verification pipeline (`VerifyVerificationOtpCommand`, `ResendVerificationOtpCommand`) with 60s TTL and BCrypt hashing.
- Added `AcceptTermsCommand` with legal version tracking and `CompleteSignupCommand` to trigger wallet derivation and token issuance.
- Updated `LoginCommandHandler` to return `OnboardingRequired = true` and `NextStep` for unverified accounts.

**Cards — Contactless NFC / EMV Tokenization**
- Added `TokenizeNfcCardCommand` and `POST /api/v1/cards/tokenize-nfc` to ingest contactless EMV APDU reads and tokenize PAN/expirations under AES-256-GCM.

**Fiscal Compliance — Dominican Republic NCF Engine**
- Added Cedula / RNC validation algorithms and NCF fiscal receipt generation (B01, B02, B14, B15, E-CF).

**Database & Migrations**
- Added `AddSignupSessionsAndVerification` EF Core migration for PostgreSQL.
- Expanded `WalletApp.UnitTests` suite to 210 passing tests.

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

This project is developed independently. Contributions help maintain and expand the ecosystem.

<p align="center">
  <a href="https://www.paypal.com/donate/?hosted_button_id=2VLA8BWT967LU">
    <img src="https://www.paypalobjects.com/webstatic/icon/pp258.png" alt="Donate with PayPal" height="60">
  </a>
</p>
