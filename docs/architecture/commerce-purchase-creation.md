# Purchase creation boundary

## Current implementation

- The Application layer resolves a published offer through `ICourseOfferRepository`.
- The offer supplies course/version/teacher snapshots, currency, list price, discount, and availability.
- The student client supplies only the course identifier. The authenticated API boundary supplies the student account ID from its validated principal.
- The service rejects unavailable offers and duplicate ownership/open purchases.
- A fully discounted offer is completed without contacting a payment gateway.
- A positive amount creates a `PendingPayment` purchase. It does not grant entitlement.
- The repository contract documents a required database-level uniqueness guarantee to close concurrent-request races.

## Deliberate limitations

- No offer persistence or management UI exists yet; no course price is invented or seeded.
- No concrete `ICourseOfferRepository` or `ICoursePurchaseRepository` implementation is registered yet.
- No payment initiation endpoint or provider adapter is activated.
- No entitlement table exists yet. `GrantsCourseEntitlement` remains a domain decision and must be projected to durable entitlement storage in a later slice.
- Currency code is generic and does not decide Rial versus Toman.
