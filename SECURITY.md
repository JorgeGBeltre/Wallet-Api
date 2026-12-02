# Security Policy

## Supported Versions
Security fixes are prioritized for the latest maintained release on the primary branch. Support for older commits or unmaintained tags is not guaranteed; deploy the latest maintained version unless maintainers explicitly announce otherwise.

| Version | Security support |
|---|---|
| Latest maintained release | Security fixes prioritized |
| Older releases | Not guaranteed |

Repository release notes and announcements are the source of truth for current maintenance status.

## Reporting a Vulnerability
**Do not report vulnerabilities through public issues, discussions, pull requests, or comments.**

Use GitHub **Private Vulnerability Reporting** for this repository (`https://github.com/JorgeGBeltre/Wallet-Api/security/advisories/new`), if enabled, or create a private GitHub Security Advisory and request maintainer collaboration. If private reporting is unavailable, contact a maintainer through a private channel listed by the repository. Do not send sensitive details through public channels.

Include, where safely possible:
- Vulnerability description and affected commit, endpoint, or layer (`WalletApp.API`, `WalletApp.Application`, `WalletApp.Infrastructure`, `WalletApp.Domain`).
- Preconditions, account state, and relevant configuration flags (with secrets redacted).
- Reproduction steps or a minimal proof of concept using synthetic accounts and testnet/sandbox configurations.
- Expected and actual security or financial impact.
- Relevant logs or HTTP traces with tokens, keys, and personal data removed.
- Any known workaround or mitigation.

Allow maintainers a reasonable opportunity to investigate and prepare a fix before public disclosure. Do not access, modify, or retain third-party data or funds during research.

## Sensitive Data: Never Publish
Never attach or commit `.env` files, RSA/PEM JWT signing keys, Azure Key Vault credentials, `Security:LocalDevKek` or `Encryption:CardKey` values, BIP-39 mnemonic phrases, private keys, Stripe/PayPal/Swapped/MonCash/Sumsub/Twilio API secrets or webhook signing keys, live bearer/refresh tokens, raw PAN/CVV card data, real KYC documents, database dumps, or unredacted runtime logs. Use synthetic test data, sandbox/testnet endpoints, and redacted logs.

## Security-Critical Areas
Reports are especially relevant to:
- Multi-step authentication, `SignupSession` state transitions, account suspension/lockout enforcement, TOTP 2FA, OAuth/Firebase token validation, and single-use OTP verification.
- JWT issuance (`RS256`), refresh-token rotation, session revocation, and Redis/in-memory token blacklisting (`jti` and user-level cutoffs).
- Envelope encryption (`AES-256-GCM`), Key Vault / KEK lifecycle, TOTP secret protection, and multi-factor mnemonic seed export.
- Multi-chain wallet derivation and transaction signing/broadcasting (`Ethereum`, `Bitcoin`, `Solana`, `USDC`) and private-key memory hygiene.
- Ledger double-spend prevention, PostgreSQL advisory locking, idempotency (`IdempotencyMiddleware` and provider reference deduplication), and Safetix rotating `RET` transfers.
- Webhook authenticity, signature verification, replay/refund handling, and bounded request payload parsing (`Stripe`, `PayPal`, `Swapped`, `MonCash`, `KYC`).
- Insecure Direct Object Reference (IDOR) boundaries across wallets, transactions, cards, payment methods, remittances, and admin RBAC endpoints.
- Sensitive data exposure through structured logs, idempotency caches, exception responses, or container images.
- Rate limiting, forwarded-header trust (`X-Forwarded-For`), open-redirect validation, and dependency vulnerabilities.

This list is not exhaustive and does not assert that every control is present in every release. Report observed behavior and affected versions.

## What to Expect
Maintainers will make reasonable efforts to acknowledge reports privately, assess severity and reproducibility, coordinate investigation, prepare and test a fix or mitigation, and publish an advisory and corrected release when appropriate. Response times depend on severity, complexity, dependencies, and maintainer availability. This policy makes no fixed response-time guarantee.

## Coordinated Disclosure
Do not publicly disclose an unpatched vulnerability or exploit details before coordinating with maintainers. Once a fix or mitigation is available, maintainers may publish an advisory describing impact, affected versions, remediation, and upgrade steps.

## Scope and Good-Faith Research
This policy covers `Wallet-Api` and its maintained container/source artifacts. Vulnerabilities in .NET, PostgreSQL, Redis, blockchain networks/RPC providers, or third-party payment/KYC gateways should be reported to their respective maintainers; privately explain any project-specific impact to this project's maintainers.

Testing must be authorized, non-destructive, confined to local/sandbox/testnet environments, and limited to systems, accounts, and assets you own or are explicitly permitted to test.
