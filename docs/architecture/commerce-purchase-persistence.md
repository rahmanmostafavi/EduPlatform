# Course Purchase Persistence

## Repository behavior

The EF Core purchase repository checks both durable entitlements and open purchases for the same student account and published course version. It persists purchases through a database transaction.

For a fully discounted purchase, the application domain service transitions the purchase to CompletedWithoutPayment before persistence. The repository creates the corresponding CourseEntitlement and commits both records in the same transaction. A failure to persist either record rolls back the entire operation.

For paid purchases, the repository stores the PendingPayment purchase only. Payment confirmation and entitlement issuance must be implemented by a separate workflow after server-to-server verification; an untrusted redirect or client callback must never grant access.

## Concurrency protection

A filtered unique SQL Server index allows at most one open purchase (PendingPayment or PendingCompletion) per student and course version. A second filtered uniqueness guard already protects entitlement ownership. These database constraints close the race between the application pre-check and concurrent purchase requests.

## Remaining integration

The repository is registered in dependency injection. The published-offer repository and public purchase endpoint remain unimplemented until server-side offer persistence and the authenticated API boundary are ready.
