# Course Entitlements

## Purpose

A course entitlement is the durable record authorizing one student account to access one purchased course version. It is separate from the purchase snapshot so access checks do not need to infer ownership from payment history.

## Grant conditions

An entitlement may be created only from a CoursePurchase whose domain state grants entitlement:
- Paid, after server-to-server payment verification has been accepted by the application.
- CompletedWithoutPayment, only for a fully discounted purchase whose amount due is zero.

Pending, cancelled, and incomplete purchases cannot produce an entitlement.

## Ownership and uniqueness

Each entitlement stores its originating purchase, student account, course, course version, and grant timestamp. The database enforces one entitlement per purchase and one entitlement per student account and course version. This supports independent student accounts and version-specific ownership. Access policy for superseded versions remains a separate product rule.

All ownership foreign keys use restricted deletes so purchase and learning history cannot be silently removed.

## Transaction boundary

The payment-confirmation workflow must persist the paid purchase state and entitlement in the same database transaction. The free-purchase workflow must likewise persist its completed purchase and entitlement atomically. Unique database indexes are the final race-safety guard; application pre-checks alone are insufficient.

This change adds the durable model and schema only. It does not claim paid-payment orchestration or entitlement issuance is wired end-to-end.
