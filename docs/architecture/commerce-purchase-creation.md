# Purchase creation and revenue allocation

## Purchase creation boundary

- Checkout idempotency requirements are defined in [the checkout idempotency contract](checkout-idempotency-contract.md). The 24-hour validity window is approved; durable idempotency persistence and atomic replay handling are implementation work and must not be considered complete until database and concurrency tests pass.

- The Application layer resolves a published offer through `ICourseOfferRepository`.
- The offer supplies course/version/teacher snapshots, currency, list price, discount, teacher revenue share, and availability.
- The student client supplies only the course identifier. The authenticated API boundary supplies the student account ID from its validated principal.
- The service rejects unavailable offers and duplicate ownership/open purchases.
- A fully discounted offer is completed without contacting a payment gateway.
- A positive amount creates a `PendingPayment` purchase. It does not grant entitlement.
- `CoursePurchaseRepository` is implemented and registered in infrastructure. It persists purchases and zero-payable entitlements transactionally, with database uniqueness constraints protecting concurrent requests.
- `CourseOffer` persistence now stores one server-owned offer per course, tied to a specific course version; `CourseOfferRepository` resolves only the current published version of a non-archived course and is registered in infrastructure.
- Offer database constraints validate positive Toman list price, discount bounds, teacher share basis points, and the IRR currency identifier.
- `CreateCoursePurchaseService` is registered with the repository dependencies. `POST /api/v1/purchases` is restricted to authenticated student sessions and accepts only `courseId`; student identity and session are derived from validated JWT claims. Price, discount, teacher share, teacher identity, course title, and published version are resolved server-side. The response labels whole-integer amounts as Toman.
- A fully discounted purchase is completed without payment and its entitlement is created atomically with the purchase. A payable purchase remains `PendingPayment` and grants no entitlement until provider verification. Concurrent duplicate requests are arbitrated by filtered unique indexes and returned as conflicts.
- `PUT /api/v1/admin/courses/{courseId}/offer` is available only to an active administrator session holding `admin.commerce.manage` (the initial SuperAdmin wildcard grant satisfies this). It accepts whole-Toman price, discount, teacher-share basis points, and availability; it binds the offer to the course's current published version and writes a security audit event in the same EF save operation.
- Offer updates never accept course title, teacher ID, currency, course version ID, or student/account identifiers from the request body. The server derives the course version and actor identity from trusted persisted state and validated claims.

## Teacher/platform allocation

- The server-owned offer carries the teacher share as basis points (100 = 1%, 10,000 = 100%).
- The purchase snapshots that rate. Later contract changes must not rewrite historical purchases.
- Allocation is calculated only after verified payment, from amount paid after discount and gateway fee.
- **V1 canonical amount unit is Toman.** All `long` amount fields in offers, purchases, payment attempts, and revenue-allocation ledger represent whole Toman; fractional Toman values are not accepted.
- `CurrencyCode` remains `IRR` to identify the underlying Iranian currency; it does not mean amount fields are Rial-denominated. API responses and student/admin displays must label amounts as Toman.
- A future gateway adapter must explicitly convert Toman to Rial at the provider boundary (1 Toman = 10 Rial), and normalize verified provider amounts and fees back to Toman before calling application/domain services. No implicit conversion is permitted in domain logic or persistence.
- Teacher allocation is rounded down to one whole Toman; the platform receives the exact remainder, so allocations always sum to net revenue.
- A NULL share on a legacy purchase means the historic rate is unknown. It is deliberately not inferred or backfilled.
- Verified payment confirmation posts an immutable double-entry revenue-allocation transaction in the same SQL transaction as purchase payment status, payment-attempt success, and entitlement creation.
- Each allocation has one debit to `course-revenue-clearing` and credits to `teacher-payable` and `platform-revenue`; the three lines balance exactly in integer Toman.
- Gross charge, gateway fee, and net proceeds are retained on the ledger transaction for reconciliation. This is a course-revenue allocation subledger, not a complete cash/bank/general ledger.
- A unique purchase reference and unique source reference prevent duplicate allocations. SQL Server triggers reject UPDATE and DELETE on ledger headers and lines; corrections must be represented by future compensating entries.
- Historical purchases with unknown share rates remain unallocated rather than guessed.

## Deliberate limitations

- No offer-management UI exists yet; offers are not seeded with invented prices or teacher shares. The administrator API must create/update the persisted offer before a course can be purchased.
- A persisted offer is required before the purchase service can resolve a purchasable course. No gateway adapter is active, so payable purchases cannot yet complete checkout until a real provider is selected and configured.
- No payment initiation endpoint or provider adapter is activated.
- The V1 unit is fixed to Toman as described above. Any future multi-currency or Rial-denominated integration requires an explicit amount-unit contract and tests; changing the unit in-place is not allowed.
- Refund reversals, payout/settlement, reconciliation reporting, and compensating-entry workflows remain outstanding.
