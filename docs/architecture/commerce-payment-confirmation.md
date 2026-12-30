# Provider-verified course payment confirmation

## Flow

1. The callback endpoint supplies the configured provider code and an opaque verification request. Callback fields and browser redirects are untrusted hints only.
2. `ConfirmCoursePaymentService` resolves a provider from the application's configured provider registry.
3. The provider adapter performs authenticated server-to-server verification and returns transaction reference, currency, charged amount, gateway fee, and verification timestamp.
4. The application rejects an unverified or incomplete provider response.
5. `CoursePaymentConfirmationRepository` loads the purchase and commits paid state and course entitlement in one serializable database transaction.

## Invariants

- The provider code is resolved from a configured registry; callback data cannot select or load arbitrary implementations.
- Verified currency and charged amount must match the immutable purchase snapshot.
- A repeated confirmation for the same provider transaction is idempotent in the domain model.
- A different transaction cannot replace an already confirmed payment.
- A course entitlement is created only for a paid purchase and in the same transaction as payment confirmation.
- Unique database indexes remain the final guard for duplicate provider transaction references and duplicate entitlements.
- Provider timeouts, malformed responses, and negative verification results never grant access.
- Local checkout expiration is not proof of nonpayment. Provider-confirmed late payments may still be accepted from an Expired attempt.

## Not yet implemented

- No real payment provider has been selected or integrated.
- Provider credentials, callback signature rules, reconciliation worker/provider inquiry contract, refunds, and chargebacks remain separate implementation work.
- A hosted expiry worker already marks due Pending attempts Expired; it does not reconcile or establish that the provider did not charge.
- The API callback route and provider registry implementation must be wired only after a concrete provider adapter is selected and configured.
- Currency and amount unit remain generic; no IRR/rial/toman assumption is made.
