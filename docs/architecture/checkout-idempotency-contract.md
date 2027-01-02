# Checkout idempotency contract

Status: approved 24-hour validity; implementation contract for V1.

## Request contract

- The authenticated student client generates a cryptographically random idempotency key for each intentional purchase attempt. It must persist and reuse that key only when retrying the same logical request after a timeout, connection loss, or uncertain response.
- A new intentional attempt uses a new key. A key must not be reused for another course or another account.
- The server derives the student account from the validated access-token principal. The request body continues to accept only the course identifier; client-supplied account, price, discount, teacher, version, or payment values are not trusted.
- The validity window is 24 hours, measured from the server-recorded first accepted request time. Client clocks do not determine expiry.
- A request received after expiry is rejected as an expired-key conflict. It must not create a new purchase under the expired key.

## Persistence and replay

- Persist a cryptographic digest of the key, never the raw key. The digest is globally unique so a key reused against a different account or course can be detected and rejected.
- Persist the authenticated student account ID, course ID, canonical request fingerprint, first-seen time, expiry time, and resulting purchase ID/status needed to replay the original result.
- The canonical fingerprint is computed server-side from the authenticated account ID, course ID, and versioned request contract. It excludes transport-only fields and all client-supplied pricing or ownership fields.
- Same key + same account + same course + same canonical fingerprint, while valid: return the original purchase result. Do not create another purchase, payment attempt, charge, or entitlement.
- Same key with a different account, course, or canonical fingerprint: return conflict; do not disclose the other account's purchase details.
- Same key after expiry: reject; do not replay and do not create a replacement purchase.
- Concurrent first requests with the same key must converge on one persisted idempotency record and one purchase. A database uniqueness constraint and a transaction boundary—not an in-memory lock—are the final arbitration mechanism.
- The idempotency record and purchase creation must commit atomically. A failed transaction must not leave a successful idempotency record pointing to a missing purchase.
- Idempotency does not replace payment-provider transaction-reference uniqueness, payment callback idempotency, or entitlement uniqueness. Those controls remain independent.

## Expiry and retention

- Expiry and retention are separate concepts. The 24-hour validity window is approved; the post-expiry retention/cleanup duration is not yet approved.
- Until a retention policy is approved, expired records must remain as non-reusable tombstones. Deleting an expired digest too early could allow the same key to be treated as a new request and violate the no-replay guarantee.
- Any future cleanup policy must preserve sufficient non-secret tombstone data to reject reuse for its defined retention period, and must be documented and tested before cleanup is enabled.

## Failure and response behavior

- Validation failures that occur before a key is accepted must not create a durable idempotency record.
- Once the key is accepted, retrying the same request must resolve to the same purchase outcome, including a pending-payment purchase. It must never silently start another payment attempt.
- A replay must be authorized against the current authenticated account before returning purchase details.
- Expired-key and payload-mismatch conflicts must use stable machine-readable error codes; error responses must not disclose whether another student's key or purchase exists.

## Implementation status (2027-01-01)

- `POST /api/v1/purchases` requires the `Idempotency-Key` request header. The client key must be 43–128 base64url characters; clients should generate 32 cryptographically random bytes and encode them as unpadded base64url.
- The application hashes the key with SHA-256 and computes a versioned canonical fingerprint from the authenticated student account and course identifier. Raw keys are not persisted.
- SQL Server stores the unique key digest, account/course scope, fingerprint, purchase ID, creation time, and 24-hour expiry in `commerce.CheckoutIdempotencyRecords`.
- The purchase and idempotency row are written in one serializable transaction. SQL Server key-range locking (`UPDLOCK, HOLDLOCK`) and the primary-key constraint arbitrate concurrent first requests.
- Existing valid keys are checked before current-offer lookup, so a retry can retrieve its original purchase even if the offer has subsequently changed or become unavailable.
- Expired records are retained as tombstones; no cleanup worker is enabled because the post-expiry retention period has not been approved.
- EF Core migration and SQL deployment script are both present. SQL Server integration coverage exercises same-key replay, fingerprint mismatch, and expiry rejection.
- Production confidence remains conditional on the matching GitHub Actions run completing successfully; do not treat implementation as validated until that result is visible.
