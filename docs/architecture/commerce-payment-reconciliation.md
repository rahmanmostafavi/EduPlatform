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

1. **Completed:** Provider-neutral inquiry contracts distinguish `Pending`, `Paid`, `DefinitelyNotPaid`, and `Unknown`; paid outcomes require complete provider-verified payment details.
2. **Completed:** Durable inquiry scheduling metadata and SQL migration are present. New `Initiating` attempts are scheduled for their first recovery inquiry one minute after creation; existing ambiguous attempts are backfilled by the accompanying migration.
3. **Completed:** Repository selection and atomic claim include due `Initiating`, `Pending`, and `Expired` attempts; a 10-minute lease prevents parallel workers from claiming the same attempt; each worker claims at most four attempts and bounds each provider inquiry to two minutes, and expired leases recover after a worker crash.
4. **Completed:** The hosted worker performs scoped inquiries, routes verified paid results through the atomic payment-confirmation repository, and records provider outcomes. A verified paid inquiry can now complete an `Initiating` attempt even when the original initiation response (and provider reference) was lost. A definitive `DefinitelyNotPaid` result transitions the attempt to `Failed`; `Pending` and `Unknown` remain retryable.
5. **Partially completed:** Automatic retries stop after at most 12 provider inquiries or 7 days, whichever comes first. The worker checks both limits before making another provider call and marks the attempt `ManualReviewRequired` without changing payment/purchase status to failed; it rechecks the age limit after an inquiry in case the provider call crosses the seven-day boundary. Exponential retry delays include ±20% jitter. SQL Server claim leases atomically reserve due attempts using `UPDLOCK`, `READPAST`, and `ROWLOCK`; expired leases are reclaimable after worker failure, and result persistence verifies lease ownership inside a serializable transaction, preventing a stale worker from overwriting a callback-confirmed terminal payment. Providers without the optional inquiry capability are sent directly to manual review rather than consuming retry attempts or being polled indefinitely. SQL Server integration coverage now includes simultaneous claims from two independent contexts (no overlap or lost due attempts), callback-first ordering (a stale worker cannot overwrite a paid purchase or its entitlement), and worker-first ordering (a committed pending inquiry does not prevent a later verified callback from completing the purchase and granting exactly one entitlement). The SQL Server concurrency integration test, including both callback-first and worker-first ordering, has now completed successfully in CI on commit `9af805d8b29b2f3618ee1b0b539f8d07eff1e9a7`.
6. **Pending provider selection:** Adapter contract tests and staging validation after a real provider is selected. No provider has been activated or validated in staging.

The inquiry contracts and domain metadata are covered by Backend CI. Backend build-and-test, SQL Server migration/security integration (including the concurrency test), and Flutter CI all passed on commit `9af805d8b29b2f3618ee1b0b539f8d07eff1e9a7`. Retry bounds and jitter are implemented in the hosted worker; these controls do not mean the reconciliation worker or provider integration is operational.

## Retry-boundary unit tests (2027-01-01)

- Added domain tests that drive an attempt through 12 recorded provider inquiries and then record `ManualReviewRequired`, asserting the provider inquiry count remains 12 and the payment is not marked failed.
- Added a seven-day-boundary test asserting manual review clears automatic scheduling without changing the payment attempt to `Failed`.
- These tests are committed in `24d1184435482ff19583f2e84f2ea1f81069f16e`. The commit is an ancestor of the current PR head. Backend Build & Test, SQL Server Integration, and Flutter CI all passed on descendant commit `ad3bb55126fe8cc82c954427276680d2641e7074` (2027-01-02), so these tests are included in the verified CI run.

## Open provider-specific details

The initial provider is not selected. Inquiry endpoint, response semantics, retry-after guidance, rate limits, signature/authentication, fee representation, and definitive-negative statuses must be confirmed from the chosen provider's official integration documentation before adapter implementation. Currency unit remains generic.
