# Commerce & Course Purchase Acceptance Criteria

Status: engineering decomposition of approved COM-000001.
Scope: student-owned course purchases, server-verified payment, and entitlement issuance. Provider-specific integration is intentionally separate from the domain model.

## Purchase creation and ownership

- **COM-AC-001**: A purchase is created for exactly one authenticated student account, one course, and one published course version.
- **COM-AC-002**: The student identity is derived from the authenticated principal; client-supplied student/account identifiers are never trusted for ownership.
- **COM-AC-003**: The purchase stores immutable snapshots of course, version, teacher, list price, discount, currency, and payable amount. Later course edits or price changes do not rewrite historical purchases.
- **COM-AC-004**: The purchase amount is calculated server-side from the published offer and an eligible discount; client-submitted totals are ignored.
- **COM-AC-005**: A course version must be published and purchasable when the purchase is created. An archived or unpublished course cannot be newly purchased.
- **COM-AC-006**: Duplicate purchase requests are handled idempotently using a client-generated, cryptographically random checkout idempotency key with a 24-hour validity window. The key is scoped to the authenticated student account and course, and the server stores a fingerprint of the canonical request. Replaying the same key with the same request returns the original purchase result without creating another purchase, charge attempt, or entitlement. Reusing the key with a different account, course, or request payload is rejected as a conflict. A new purchase attempt requires a new key. Expired keys cannot be used to create or replay a purchase.

## Payment verification

- **COM-AC-007**: A purchase with a positive payable amount remains pending and grants no course entitlement until payment is verified server-to-server with the configured payment provider.
- **COM-AC-008**: Browser/app redirects, client success screens, and unverified callbacks are not proof of payment.
- **COM-AC-009**: Verified amount and currency must match the purchase snapshot exactly; underpayment, overpayment, currency mismatch, unknown transaction, or invalid provider signature must not grant entitlement.
- **COM-AC-010**: Provider transaction references are persisted and uniquely constrained within the provider namespace to prevent reuse across purchases.
- **COM-AC-011**: Repeated delivery of the same verified payment result is idempotent; a different transaction cannot be attached to an already-paid purchase.
- **COM-AC-012**: Provider timeouts and unavailable verification services leave the purchase pending; the system must support safe verification retry/reconciliation without creating a second charge.
- **COM-AC-013**: Payment secrets and raw sensitive provider credentials are stored outside source control and are never logged.

## Entitlements and student access

- **COM-AC-014**: Course entitlement is granted only after verified payment or an explicitly recorded zero-payable completion.
- **COM-AC-015**: Every entitlement belongs to the same authenticated student account as the purchase and references the purchased course/version.
- **COM-AC-016**: A student cannot access another student's purchase or entitlement by substituting a purchase, account, or course identifier.
- **COM-AC-017**: Reinstalling the app and signing into the same account restores server-held purchases and entitlements.
- **COM-AC-018**: Historical purchases and entitlements remain associated with the original course version and grade context after course revisions or student grade progression.

## Teacher revenue basis

- **COM-AC-019**: The teacher revenue calculation basis is the amount actually paid after discount, minus the verified payment gateway fee.
- **COM-AC-020**: The applicable teacher revenue-share rate and settlement schedule must be explicitly configured and snapshotted before settlement; no default percentage may be inferred.
- **COM-AC-021**: Refunds, chargebacks, and settlement reversals must be auditable and must not silently rewrite the original purchase or payment record.

## Verification and operations

- **COM-AC-022**: Database constraints prevent duplicate provider transaction references and duplicate active entitlement for the same student/course/version purchase.
- **COM-AC-023**: Purchase, payment verification, entitlement grant, refund, and settlement transitions are audit-recorded without storing card data or secrets.
- **COM-AC-024**: Automated tests cover ownership isolation, price/discount calculation, exact payment matching, idempotent callbacks, replayed provider references, failed verification, and entitlement gating.
- **COM-AC-025**: Provider-backed staging tests verify callback authenticity, server-to-server verification, timeout recovery, and reconciliation before production activation.

## Decisions intentionally left open

- The initial payment provider and its API contract.
- Retention and cleanup policy for expired checkout idempotency-key records (the 24-hour validity window is approved; post-expiry record retention remains open).
- The teacher revenue-share percentage and settlement schedule.
- Refund and chargeback policy details.
- Retention and cleanup policy for expired checkout idempotency-key records (the 24-hour validity window is approved; post-expiry record retention remains open).
