## Summary
<!-- Explain what this pull request changes and why. -->

## Related issue
<!-- Fixes #123, Closes #123, or References #123. -->

## Change type
- [ ] Bug fix
- [ ] New feature
- [ ] Ledger, payment, or blockchain correction
- [ ] Security improvement
- [ ] Refactoring
- [ ] Documentation
- [ ] Tests, CI, or Docker/tooling
- [ ] Breaking change

## Affected components
- [ ] `WalletApp.Domain` (entities, enums, domain events, interfaces)
- [ ] `WalletApp.Application` (CQRS commands/queries, validators, services)
- [ ] `WalletApp.Infrastructure` (EF Core, Redis, Security, Blockchain, External providers)
- [ ] `WalletApp.API` (controllers, middlewares, rate limiting, configuration)
- [ ] Authentication, onboarding (`SignupSession`), 2FA, or OTP flows
- [ ] Ledger, cards/NFC tokenization, or fiat gateways (`Stripe`, `PayPal`, `Swapped`, `MonCash`)
- [ ] Blockchain wallets or on-chain transfers (`ETH`, `BTC`, `SOL`, `USDC`, Safetix `RET`)
- [ ] KYC/AML or Admin RBAC
- [ ] Docker, migrations, or documentation
- [ ] Other: <!-- specify -->

## Technical description
<!-- Describe the implementation, Clean Architecture boundaries, and relevant design decisions. -->

## Financial and ledger impact
<!-- Identify affected currencies/networks, decimal precision, fees, idempotency, concurrency locks,
or webhook settlement/refund behavior. If not applicable, write "Not applicable". -->

## Security impact
<!-- Explain changes to authentication, account status/lockouts, JWT/session revocation, encryption,
mnemonic/key handling, webhook signature verification, rate limiting, or logging. If not applicable, say so. -->

## Persistence and API contract impact
<!-- Describe EF Core migrations, PostgreSQL/Redis keys, configuration (.env.example), background workers,
and any /api/v1/* contract impact for mobile clients. If not applicable, say so. -->

## Testing
Commands executed and results:

```text
# Exact commands and output summary (e.g. dotnet test WalletApp.UnitTests / WalletApp.IntegrationTests)
```

- [ ] Regression tests added or updated.
- [ ] New behavior has automated unit or integration tests.
- [ ] Relevant existing tests pass.
- [ ] Failure, replay, concurrency, and boundary cases considered.
- [ ] Testcontainers integration suite run where applicable.
- [ ] Tests were not run (explain why below).

Testing notes:
<!-- Include exact counts, environment limitations (e.g. Docker availability), and sandbox/testnet notes. -->

## Compatibility and migration
- [ ] No breaking changes.
- [ ] Breaking changes documented with migration guidance.
- [ ] Public `/api/v1/*` request/response DTO changes documented and coordinated with mobile client.
- [ ] EF Core migrations and `.env.example` updates included where required.

## Documentation
- [ ] `README.md` or `.env.example` updated where necessary.
- [ ] Examples use synthetic data and repository-relative paths.
- [ ] No documentation update required.

## Pull Request Checklist

### Architecture
- [ ] Clean Architecture inward dependency rules preserved (`API`/`Infrastructure` -> `Application` -> `Domain`).
- [ ] Business, ledger, and security rules are not duplicated in controllers.
- [ ] Changes are focused and avoid unrelated refactoring.
- [ ] No unnecessary dependencies introduced.

### Financial and blockchain correctness
- [ ] Monetary and token calculations use `decimal` or exact integer base units (never binary floating-point).
- [ ] Idempotency and concurrency locking verified on balance-mutating or external payout paths.
- [ ] Webhook handlers verify signatures on bounded raw payloads and fail closed when unconfigured.
- [ ] Partial/full refund, reversal, and confirmation timeout edge cases considered.

### Security
- [ ] No `.env` secrets, PEM keys, mnemonics, private keys, API tokens, or real user/card data committed.
- [ ] Logs, idempotency stores, and production error responses do not expose sensitive secrets.
- [ ] Input validation (`FluentValidation`), resource ownership (anti-IDOR), and account status gates enforced.
- [ ] Authentication, rate-limiting, and signature verification controls were not weakened.

### Final review
- [ ] I reviewed my own diff.
- [ ] Temporary, runtime log, generated, and unrelated files were removed.
- [ ] I followed the Code of Conduct and contribution guidelines.
