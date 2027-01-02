# EduPlatform documentation

This index is the entry point for the documentation currently maintained in this repository. It distinguishes implemented behavior from proposals and records gaps rather than treating missing source material as approved requirements.

## Start here

- [Repository overview and developer setup](../README.md)
- [Requirement register](requirements/requirement-register.md)
- [Identity and authentication acceptance criteria](requirements/identity-auth-acceptance.md)
- [Content management acceptance criteria](requirements/content-management-acceptance.md)
- [Learner profile acceptance criteria](requirements/learner-profile-acceptance.md)
- [Commerce and purchase acceptance criteria](requirements/commerce-purchase-acceptance.md)

## Architecture and technical decisions

- [ADR-001: Modular monolith](architecture/ADR-001-modular-monolith.md)
- [ADR-002: Technology stack](architecture/ADR-002-technology-stack.md)
- [ADR-003: Authentication and session security](architecture/ADR-003-auth-session-security.md)
- [ADR-004: Administrator MFA replacement and recovery](architecture/ADR-004-admin-mfa-recovery.md) — response-loss recovery is partially implemented; anonymous retrieval remains gated.
- [ADR-005: Administrator RBAC delegation governance](architecture/ADR-005-admin-rbac-delegation-governance.md)
- [ADR-006: EF Core migrations without a model snapshot](architecture/ADR-006-efcore-migration-authoring-without-snapshot.md)
- [ADR-007: Distributed identity rate limiting and trusted-proxy boundaries](architecture/ADR-007-distributed-identity-rate-limiting-and-trusted-proxy-boundaries.md)
- [ADR-0007: Payment-provider abstraction](architecture/ADR-0007-payment-provider-abstraction.md)

## Commerce and persistence design

- [Purchase creation](architecture/commerce-purchase-creation.md)
- [Purchase persistence](architecture/commerce-purchase-persistence.md)
- [Course entitlements](architecture/commerce-course-entitlements.md)
- [Payment attempts](architecture/commerce-payment-attempts.md)
- [Payment confirmation](architecture/commerce-payment-confirmation.md)
- [Payment reconciliation](architecture/commerce-payment-reconciliation.md)

## Security and operations

- [OTP abuse prevention and SMS cost controls](security/otp-abuse-and-sms-cost-controls.md) — layered per-phone, per-account, per-network, and global quotas.

- [Student phone change and privacy-preserving account recovery](security/student-phone-change-and-account-recovery-contract.md) — approved five-year evidence-retention policy; in-app notification and exceptional recovery implementation remain outstanding.

- [Administrator bootstrap and first-time setup](operations/admin-bootstrap.md)
- [Administrator permission authorization](security/admin-permission-authorization.md)
- [Administrator session refresh client contract](security/admin-session-refresh-client-contract.md)
- [Administrator MFA result-recovery API and persistence contract](security/admin-mfa-result-recovery-contract.md) — partially implemented; retrieval route remains disabled pending distributed throttling.

## Documentation status and known gaps

- This index lists the documentation files that currently exist in the repository; it is not a claim that every product requirement or subsystem is fully specified.
- The complete historical AC-001..AC-995 source text was not available during reconstruction. Newly reconstructed acceptance criteria must not be represented as verbatim recovery of that source.
- A consolidated product PRD, full API reference, deployment/runbook guide, data dictionary, backup/restore procedure, observability guide, and end-to-end release/test strategy still need to be authored or expanded.
- ADR status governs implementation claims. In particular, proposed or deferred controls must not be described as production-ready.
