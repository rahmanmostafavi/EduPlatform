# ADR-0007: Provider-neutral payment integration

- **Status:** Accepted
- **Date:** 2026-12-25
- **Scope:** EduPlatform V1 commerce and course purchases

## Context

EduPlatform must accept online payments without coupling purchase, pricing, entitlement, or teacher-revenue rules to one payment company's API. The initial provider has not been selected. Provider fees, settlement terms, onboarding requirements, technical support, and production credentials must be evaluated before activation.

## Decision

1. Use established payment service providers; do not build or operate a proprietary banking/payment gateway.
2. Keep purchase and payment orchestration provider-neutral in the Application layer through the `IPaymentGateway` contract.
3. Implement one adapter per selected provider. Provider-specific SDKs, signatures, API payloads, credentials, and callback formats remain inside that adapter.
4. Allow multiple registered adapters, while activating only providers that have passed staging verification and operational review.
5. Initiation uses the persisted server-calculated purchase amount and currency. Client-submitted amounts are never authoritative.
6. Browser redirects and callback payloads are untrusted. An adapter must verify transactions server-to-server and return the confirmed transaction reference, amount, currency, fee, and verification time.
7. A timeout, malformed response, signature failure, or provider outage must not grant entitlement. The purchase remains pending until safe verification/reconciliation.
8. Use an idempotency key for checkout initiation and enforce provider-scoped uniqueness for verified transaction references.
9. Keep provider credentials outside source control and logs. Do not store or process card PAN/CVV data in EduPlatform.
10. Do not choose the initial provider, assume its fee, or encode a currency unit until a separate decision is approved.

## Consequences

- A provider can be added or replaced without changing the domain purchase state machine or entitlement rules.
- V1 can start with one provider while retaining a multi-provider architecture.
- Provider-specific staging tests are mandatory before enabling a provider in production.
- The contract is an integration boundary only; it does not itself initiate payments, verify a transaction, persist payment state, or grant entitlements. Those application and infrastructure workflows remain to be implemented.

## Acceptance checks

- Every adapter has contract tests for initiation idempotency, valid verification, invalid signature, amount/currency mismatch, duplicate callbacks, timeout, and reconciliation.
- Only provider-confirmed transaction values can reach `CoursePurchase.ConfirmVerifiedPayment`.
- No entitlement is issued from an initiation result, redirect, or unverified callback.
