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
- The purchase entity exposes allocation amounts as calculated values; a durable financial ledger and payout/settlement workflow remain separate required work.

## Deliberate limitations

- No offer persistence or management UI exists yet; no course price or teacher share is invented or seeded.
- No concrete `ICourseOfferRepository` or `ICoursePurchaseRepository` implementation is registered yet.
- No payment initiation endpoint or provider adapter is activated.
- Currency code is generic and does not decide Rial versus Toman.
