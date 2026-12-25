# Payment reconciliation design

## Purpose

Recover checkout attempts whose initiation result is ambiguous (for example, a network timeout after the provider may have created a checkout). Reconciliation must prevent duplicate charges and must not infer that a payment failed merely because a local checkout deadline elapsed.

## State handling

- `Initiating`: the provider initiation call may have succeeded even though EduPlatform did not receive its response. Reconcile using the persisted provider code and the original idempotency key. Never generate a new key for this recovery path.
- `Pending`: checkout reference is known. Query the configured provider using its server-side inquiry API.
- `Expired`: local checkout deadline passed; this is not evidence that the provider did not charge. Late provider-confirmed payment remains eligible for the existing confirmation transaction.
- `Succeeded`: terminal for reconciliation.
- `Failed`: only explicit, provider-defined definitive rejection can mark an attempt failed. An inquiry timeout, outage, indeterminate status, or missing record is not definitive failure.

## Provider inquiry contract

Each configured adapter should expose an authenticated server-to-server inquiry operation. Its input must be composed from persisted attempt context (provider code, attempt ID, purchase ID, provider reference when available, and idempotency key); callback/client payloads are not authoritative.

The result must express one of:
- **Paid/verified**: return provider-authenticated transaction reference, charged amount, currency, fee, and verification timestamp. Reuse the existing confirmation application service and serializable repository transaction to set purchase paid and grant entitlement atomically.
- **Definitely not paid**: only when the provider contract defines an authoritative final negative state. Mark the attempt failed through a conditional state transition.
- **Pending**: provider checkout remains open; leave local state unchanged.
- **Unknown**: provider cannot determine the outcome; leave local state unchanged and retry later or route to operational review.

Never create a course entitlement from an inquiry result unless it passes the same validation and transaction path as callback confirmation.

## Retry and operations policy

- Use bounded exponential backoff with jitter and a configured maximum attempt count/age.
- Persist retry scheduling, last inquiry time, attempt count, and sanitized failure classification; do not log callback payloads, credentials, or card data.
- Keep transient transport errors separate from definitive provider outcomes.
- After retry limits, mark the case for manual review without rewriting payment or purchase status to failed.
- Protect inquiry endpoints with provider-specific rate limits and use only allowlisted/configured adapters.
- Ensure concurrent reconciliation and callback processing are safe via conditional updates, unique provider transaction references, and the existing serializable payment-confirmation transaction.
- The expiry worker remains a checkout UX lifecycle mechanism only; it is not the reconciliation worker and cannot establish non-payment.

## Implementation sequence and status

1. **Completed:** Add provider-neutral inquiry request/result contracts and the optional `IPaymentGatewayInquiry` adapter capability. Contracts distinguish `Pending`, `Paid`, `DefinitelyNotPaid`, and `Unknown`; paid outcomes require a complete verified provider result.
2. **Completed:** Add durable inquiry scheduling/audit metadata (`NextInquiryAt`, `LastInquiryAt`, `InquiryCount`, `LastInquiryOutcome`, `LastInquiryErrorCode`) and migration `202612250008_AddPaymentInquiryMetadata.sql`. Pending checkout attempts schedule their first inquiry at local checkout expiry.
3. **In progress:** Implement repository selection and conditional state updates for due reconciliation items. The repository interface does not yet expose a due-inquiry query or state-safe outcome update.
4. **Not implemented:** Hosted inquiry worker with scoped dependencies, bounded retries, jitter, cancellation, and structured logs.
5. **Not implemented:** Route verified paid outcomes through `ConfirmCoursePaymentService`; route definitive negative outcomes through conditional failure handling.
6. **Not implemented:** Relational integration tests for callback/reconciliation races, uniqueness, retry metadata, and late paid outcomes.
7. **Pending provider selection:** Adapter contract tests and staging validation after the first provider is selected.

The inquiry contracts and domain metadata currently compile and pass the repository's Backend CI. This does not mean the reconciliation worker or provider integration is operational.

## Open provider-specific details

The initial provider is not selected. Inquiry endpoint, response semantics, retry-after guidance, rate limits, signature/authentication, fee representation, and definitive-negative statuses must be confirmed from the chosen provider's official integration documentation before adapter implementation. Currency unit remains generic.
