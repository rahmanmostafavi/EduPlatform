# OTP Abuse Prevention and SMS Cost Controls

## Enforcement model

All OTP-issuing student and teacher endpoints consume the existing distributed identity limits plus four OTP-specific buckets in one atomic SQL Server operation. The rate-limit store uses HMAC-SHA256 partition digests; raw phone numbers and account identifiers are not persisted in rate-limit counter rows.

| Dimension | Default | Purpose |
|---|---:|---|
| Network | 60 requests / 60 seconds | Existing identity API network protection |
| Identifier | 5 requests / 300 seconds | Existing phone/account protection |
| Endpoint action | 10 requests / 60 seconds | Existing endpoint protection |
| Global identity API | 300 requests / 60 seconds | Existing service-wide burst protection |
| Destination phone | 5 OTP issuance operations / 3,600 seconds | Limits repeated sends to one phone |
| Destination phone | 10 OTP issuance operations / 86,400 seconds | Daily per-phone SMS abuse control |
| Account/identifier | 10 OTP issuance operations / 86,400 seconds | Prevents authenticated phone-change requests from evading limits by changing destination numbers |
| Whole service | 500 OTP issuance operations / 86,400 seconds | Daily spend ceiling across all API instances |

The OTP challenge store independently enforces a 60-second per-phone-and-purpose cooldown. The additional phone quotas use fixed UTC-aligned windows through the shared SQL counter store.

A phone-change request sends a code to the current and proposed phone numbers. The global ceiling counts issuance operations, not individual messages; therefore, even if every permitted operation were a phone-change request, the default ceiling would allow at most 1,000 OTP SMS messages per UTC day. Actual provider pricing and operational capacity must be used to tune this limit before Production.

## Configuration

The API binds limits from `IdentityRateLimiting:Limits`. The additional configurable properties and defaults are:

```json
{
  "IdentityRateLimiting": {
    "Limits": {
      "OtpPhoneHourPermitLimit": 5,
      "OtpPhoneDayPermitLimit": 10,
      "OtpGlobalDayRequestLimit": 500
    }
  }
}
```

The account/day quota currently follows `OtpPhoneDayPermitLimit`, so both are 10 by default. Values are validated at startup and must remain between 1 and 1,000,000. Existing network, identifier, action, and global identity limits remain separately configurable.

## Failure behavior

- Any rejected bucket returns HTTP 429 and the endpoint is not invoked.
- SQL counter increments for all buckets are atomic. If any bucket is exhausted, increments attempted for the same request are rolled back.
- A missing rate-limit store, invalid options, missing source IP, missing HMAC key, or SQL counter-store failure returns HTTP 503. The system must never fall back to unthrottled OTP delivery.
- Limits apply before OTP issuance and delivery for student and teacher OTP request endpoints. For phone-change operations, the per-account and global quotas apply to the whole two-recipient operation, the destination-phone quotas apply to the proposed number, and the existing OTP challenge cooldown continues to protect the current number.
- Never log OTP values, phone numbers, raw account identifiers, or raw rate-limit partition keys. Operational monitoring should use aggregate counts for allowed, rejected, and unavailable outcomes.

## Operational notes

- SQL Server must be shared by every API instance; process-local memory counters are not sufficient.
- Configure the rate-limit HMAC key as a secret with at least 32 random bytes, Base64 encoded. Rotate it using the existing current/previous-key overlap mechanism.
- Review provider unit price, daily spend tolerance, expected peak registration/sign-in traffic, and legitimate shared-network behavior before changing defaults.
- The global quota is a protective ceiling, not a guaranteed spending amount. Provider-side spending alerts or hard limits should also be configured where supported.

## Atomic student sign-in

Student sign-in uses one SQL Server serializable transaction for the registered account/phone re-check, active-device limit, purpose-bound OTP verification, session insert, and `session.created` audit event. The two-device limit is checked before OTP consumption. The SQL OTP service participates in the ambient EF Core transaction: invalid-code attempt counters are committed without a session, while a later session/audit persistence failure rolls back a successful OTP consumption. This requires the SQL-backed OTP service and session repository to share the request-scoped `EduPlatformDbContext`; Production remains fail-closed if required OTP configuration/provider readiness is absent.
