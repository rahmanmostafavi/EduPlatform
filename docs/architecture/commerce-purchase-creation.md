# Purchase creation and revenue allocation

## Purchase creation boundary

- The Application layer resolves a published offer through `ICourseOfferRepository`.
- The offer supplies course/version/teacher snapshots, currency, list price, discount, teacher revenue share, and availability.
- The student client supplies only the course identifier. The authenticated API boundary supplies the student account ID from its validated principal.
- The service rejects unavailable offers and duplicate ownership/open purchases.
- A fully discounted offer is completed without contacting a payment gateway.
- A positive amount creates a `PendingPayment` purchase. It does not grant entitlement.
- The repository contract documents a required database-level uniqueness guarantee to close concurrent-request races.

## Teacher/platform allocation

- The server-owned offer carries the teacher share as basis points (100 = 1%, 10,000 = 100%).
- The purchase snapshots that rate. Later contract changes must not rewrite historical purchases.
- Allocation is calculated only after verified payment, from amount paid after discount and gateway fee.
- Teacher allocation is rounded down to the smallest currency unit; the platform receives the exact remainder, so allocations always sum to net revenue.
- A NULL share on a legacy purchase means the historic rate is unknown. It is deliberately not inferred or backfilled.
- Verified payment confirmation now posts an immutable double-entry revenue-allocation transaction in the same SQL transaction as purchase payment status, payment-attempt success, and entitlement creation.
- Each allocation has one debit to `course-revenue-clearing` and credits to `teacher-payable` and `platform-revenue`; the three lines balance exactly in integer minor units.
- Gross charge, gateway fee, and net proceeds are retained on the ledger transaction for reconciliation. This is a course-revenue allocation subledger, not a complete cash/bank/general ledger.
- A unique purchase reference and unique source reference prevent duplicate allocations. SQL Server triggers reject UPDATE and DELETE on ledger headers and lines; corrections must be represented by future compensating entries.
- Historical purchases with unknown share rates remain unallocated rather than guessed.
- Refund reversals, payout/settlement, reconciliation reporting, and compensating-entry workflows remain outstanding.

## Deliberate limitations

- No offer persistence or management UI exists yet; no course price or teacher share is invented or seeded.
- No concrete `ICourseOfferRepository` or `ICoursePurchaseRepository` implementation is registered yet.
- No payment initiation endpoint or provider adapter is activated.
- Currency code is generic and does not decide Rial versus Toman.
