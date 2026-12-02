# Contributing to WalletApp API

Thank you for considering a contribution. WalletApp API (`Wallet-Api`) is a .NET 10 digital wallet, multi-chain crypto, payment, and remittance backend built with Clean Architecture, Domain-Driven Design (DDD), and MediatR CQRS. Contributions must preserve ledger accuracy, cryptographic and authentication security, idempotency, API compatibility, and strict separation across architectural layers.

Please read the [Code of Conduct](CODE_OF_CONDUCT.md). For vulnerabilities, do not open a public issue; follow [SECURITY.md](SECURITY.md).

## 1. Ways to Contribute
You can report reproducible defects, propose enhancements, improve documentation, add unit or integration tests, fix defects, or review pull requests.

## 2. Before Contributing
1. Search existing issues and pull requests.
2. Check current documentation, configuration (`.env.example`), and behavior.
3. Discuss substantial architectural or API contract changes before implementation.
4. Describe the problem and expected behavior clearly.
5. Never include production credentials, BIP-39 mnemonics, private keys, JWT signing keys, webhook secrets, raw PAN/CVV card numbers, or identifiable user/KYC data.

## 3. Architecture and Boundaries
The solution (`WalletApp.slnx`) is organized into strict Clean Architecture layers:
- **`WalletApp.Domain`:** Entities, enums, value objects, domain events, and repository contracts with zero external infrastructure dependencies.
- **`WalletApp.Application`:** Use cases modeled as MediatR commands and queries, FluentValidation validators, pipeline behaviors, DTOs, and application service interfaces.
- **`WalletApp.Infrastructure`:** EF Core (`ApplicationDbContext` on PostgreSQL), Redis (`ITokenBlacklist`, `IRetRegistry`, caching), blockchain clients (`Nethereum`, `NBitcoin`, `Solnet`), external providers (`Stripe`, `PayPal`, `Swapped`, `MonCash`, `Sumsub`, SMTP/SMS), and security implementations (`Argon2id`, `AES-GCM`, `KeyVaultService`, `RS256` JWTs, `OtpService`).
- **`WalletApp.API`:** ASP.NET Core controllers, middlewares (`IdempotencyMiddleware`, `GlobalExceptionMiddleware`), rate limiting, health checks, and host startup validation.
- **`WalletApp.Shared`:** Shared functional primitives such as `Result` and `Error`.

Rules:
- Keep dependency direction strictly inward (`API` / `Infrastructure` -> `Application` -> `Domain` -> `Shared`).
- Do not reference EF Core, HTTP clients, blockchain SDKs, or ASP.NET Core types inside `WalletApp.Domain`.
- Validate untrusted input at the API and `FluentValidation` command boundaries.
- Reuse existing domain and application services (`ILedgerService`, `IOtpService`, `IAccountActivationService`, `IKeyVaultService`) instead of duplicating security or accounting rules in controllers.
- Avoid circular dependencies and speculative abstractions.
- Explain any new NuGet dependency and verify that it introduces no known security advisories.
- Preserve public `/api/v1/*` contracts consumed by mobile clients unless a breaking change is justified and documented.

Follow the source layout currently in the repository; do not create parallel structures without a clear reason.

## 4. Development Environment
Inspect `WalletApp.slnx`, `docker-compose.yml`, and `.env.example` for supported SDKs and services (.NET 10 SDK, PostgreSQL 17, Redis 7). Copy `.env.example` to `.env` with local synthetic development values only. Never commit `.env`, PEM keys, runtime logs, or database volumes.

## 5. Coding Standards
- Follow C# and nullable reference conventions in the affected project.
- Prefer explicit names, `sealed` handlers/validators where appropriate, and `Result<T>` for expected domain/validation failures.
- Pass `CancellationToken` through async repository, HTTP, and database operations where supported.
- Never log passwords, OTP codes, TOTP secrets, mnemonic phrases, private keys, raw card data, or bearer/refresh tokens (including inside pipeline behaviors or exception handlers).
- Avoid unrelated formatting changes.
- Do not commit `bin/`, `obj/`, `logs/`, `.env`, local key files, or editor-specific artifacts.

## 6. Financial, Ledger, and Cryptographic Correctness
Changes involving ledger balances, remittances, fiat checkouts, refunds/reversals, HD wallet derivation, or on-chain transactions require particular care:
- Identify the affected currency/network (`USD`, `HTG`, `ETH`, `BTC`, `SOL`, `USDC`), provider, and state transitions.
- Preserve idempotency across retries and duplicate webhook deliveries (`IdempotencyMiddleware`, unique `TransactionReference` / provider capture IDs).
- Acquire appropriate concurrency locks (such as per-account/currency advisory locks or atomic Redis operations) on balance-mutating operations.
- Fail closed when webhook secrets, provider keys, or encryption keys are missing or invalid outside explicit test environments.
- Add positive, negative, replay, and boundary tests.
- Use synthetic addresses, testnets/sandboxes, and fictional user data only.

### Decimal and currency handling
- Always use `decimal` (or exact integer base units such as wei, lamports, satoshis, and token decimals) for monetary and token amounts; never use `float` or `double`.
- Normalize currency codes consistently (`Trim().ToUpperInvariant()`).
- Verify fee deduction, refund/reversal amounts (including partial refunds), and exchange-rate conversions explicitly.
- Do not change token decimal scales (e.g., 6 decimals for `USDC`, 18 for `ETH`, 9 for `SOL`, 8 for `BTC`) or ledger rounding behavior without protocol verification.

### Cryptography, authentication, and webhooks
- Keep password hashing (`Argon2id`), envelope/vault encryption (`AES-256-GCM` via `IKeyVaultService`), and JWT signing (`RS256`) strictly inside dedicated security services.
- Enforce account status (`ACTIVE` vs `PENDING_VERIFICATION`, `SUSPENDED`, `DELETED`), lockouts, session binding (`SignupSession`), and single-use OTP semantics across all authentication and recovery endpoints.
- Verify webhook signatures (HMAC-SHA256 / provider certificate verification) against bounded raw request bodies before processing state changes.
- Do not weaken signature checks, rate limits, token blacklisting, or KYC/AML gates to make a test pass.

## 7. Persistence and External Integrations
- Use parameterized EF Core LINQ queries; never concatenate untrusted input into SQL.
- Ensure new schema changes include clean EF Core migrations in `WalletApp.Infrastructure` and remain compatible with `Database.MigrateAsync()`.
- Bound external HTTP/RPC timeouts and sanitize upstream error details returned in `Production`.
- Keep health checks lightweight or appropriately cached so probes cannot amplify load against paid upstream RPCs.

## 8. Tests and Quality Checks
Run tests relevant to the change and, where practical, the full unit and integration suites:

```bash
dotnet build WalletApp.slnx --configuration Release
dotnet test WalletApp.Test/WalletApp.UnitTests/WalletApp.UnitTests.csproj --configuration Release --no-build
dotnet test WalletApp.Test/WalletApp.IntegrationTests/WalletApp.IntegrationTests.csproj --configuration Release
```

Note that `WalletApp.IntegrationTests` uses `Testcontainers.PostgreSql` and requires a running Docker daemon. Add regression tests for bug fixes, unit tests for new handlers/validators, and security/boundary tests for auth, webhook, or ledger changes. In the pull request, list exact commands and actual results. Never claim tests passed if they were not executed.

## 9. Pull Request Process
1. Create a focused branch from the expected base branch (`develop`).
2. Make the smallest coherent change that solves the problem completely.
3. Add or update unit/integration tests and documentation.
4. Review the diff for secrets, `.env` values, runtime logs, unrelated edits, and accidental API contract changes.
5. Open a pull request using the repository template.
6. Respond to review feedback with technical explanations and focused follow-up commits.

Explain the problem, implementation, affected layers/endpoints, executed tests, and financial/security/migration impact as applicable.

## 10. Commit Messages
Clear descriptive messages are encouraged. A conventional format is:

```text
type(scope): concise description
```

Examples: `fix(auth): enforce signup session on onboarding verification`, `fix(paypal): resolve refund user via parent capture id`, `test(ledger): cover concurrent debit serialization`.

Do not add co-author trailers or attribution for people or tools that did not author the commit. Respect the repository's configured identity and contribution policy.

## 11. Breaking Changes and Releases
Do not introduce breaking API, database, or configuration changes silently. Document affected `/api/v1/*` routes, DTOs, EF Core migrations, and `.env.example` variables; provide migration guidance; update tests and docs; and flag the change in the pull request. Release decisions are made by maintainers.

## 12. Documentation
Update `README.md` and `.env.example` incrementally when setup steps, environment variables, endpoints, authentication flows, blockchain networks, or security controls change. Use repository-relative paths and synthetic examples only.

## 13. Questions
Use Discussions if enabled, or open an issue with sufficient technical context. For vulnerabilities, follow [SECURITY.md](SECURITY.md).
