# Durable payment attempts

Checkout attempts are persisted separately from course purchases. An authenticated student can start checkout only for their own purchase in PendingPayment state. The repository persists an Initiating attempt before contacting a configured provider, then stores the provider reference and HTTPS redirect after successful initiation.

The provider receives the purchase snapshot's amount and currency and a stable idempotency key. Repeating the same provider/key returns the existing attempt. A network cancellation or ambiguous provider outcome leaves the attempt Initiating so a retry can reuse the same provider-side idempotency key rather than accidentally creating a second charge.

A new attempt must use a new idempotency key after an attempt is Failed or Expired. The database enforces unique provider/key and provider/payment-reference pairs. The 15-minute local checkout deadline is persisted; a hosted expiry worker marks due Pending attempts Expired. Expiry is not proof that the provider did not collect payment: late provider-confirmed payment remains eligible for confirmation through the existing verified confirmation flow.

Reconciliation policy and implementation sequence are documented in [payment reconciliation](commerce-payment-reconciliation.md). Reconciliation worker, provider inquiry capability, callback route, concrete provider adapter and provider resolver remain future work. No provider or rial/toman unit is assumed.
