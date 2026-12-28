# Identity Rate-Limit HMAC Key Rotation

The distributed identity limiter supports an overlap period with two HMAC keys. During overlap, every logical bucket is digested with both keys and submitted in the same atomic SQL operation. This keeps the new-key counters synchronized before the old key is retired.

## Configuration

- `IdentityRateLimiting:HmacKey`: current HMAC key; required; base64-encoded and at least 32 bytes after decoding.
- `IdentityRateLimiting:PreviousHmacKey`: optional previous key used only during a controlled rotation; it must differ from the current key.
- Never reuse the authentication signing key, TOTP-protection key, or any unrelated secret.

Example environment variables:

```text
IdentityRateLimiting__HmacKey=<base64-current-key>
IdentityRateLimiting__PreviousHmacKey=<base64-previous-key>
```

At most two keys are active, keeping the maximum request size within the SQL procedure's eight-bucket bound (four logical buckets multiplied by two keys).

## Rotation procedure

1. Generate a new independent random key with at least 32 bytes of entropy. Store it in the deployment secret manager; do not commit it to source control or place it in logs.
2. Roll out the new key as `HmacKey` and the existing key as `PreviousHmacKey`. During a rolling deployment, old-only instances continue writing the old digest while dual-key instances write both digests. Both generations therefore share the old counter.
3. Confirm that every API instance is running the dual-key configuration.
4. Keep both keys active for at least 24 hours after the last old-only instance is removed. This covers the maximum supported rate-limit window of 86,400 seconds. Do not remove the previous key while any old-only instance may still serve requests.
5. Remove `PreviousHmacKey` and retain the new key as `HmacKey`. The new digest has been receiving every allowed request during the overlap, so active counters remain effective.

If either configured key is malformed, too short, or equal to the other key, the limiter fails closed. Do not rotate by replacing the current key on all instances without the overlap period; doing so creates a fresh counter namespace and can reset active limits.

## Validation

The SQL Server integration suite verifies that a counter created under the old key remains enforced while both keys are active and after the old key is retired. Run the full backend CI suite after each rotation-related code or deployment change.
