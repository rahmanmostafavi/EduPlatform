# Identity Rate-Limit Policy Configuration

The identity endpoint filter applies four independent buckets to every protected request. Policy names and the action identifier are selected by application code; request payloads cannot select a policy or change its limits.

## Defaults

| Bucket | Window | Permits |
|---|---:|---:|
| Source network | 60 seconds | 60 |
| Account / credential identifier | 300 seconds | 5 |
| Endpoint action | 60 seconds | 10 |
| Global safety | 60 seconds | 300 |

## Configuration

Values are deployment-configurable under `IdentityRateLimiting:Limits`:

```text
IdentityRateLimiting__Limits__NetworkWindowSeconds=60
IdentityRateLimiting__Limits__NetworkPermitLimit=60
IdentityRateLimiting__Limits__IdentifierWindowSeconds=300
IdentityRateLimiting__Limits__IdentifierPermitLimit=5
IdentityRateLimiting__Limits__ActionWindowSeconds=60
IdentityRateLimiting__Limits__ActionPermitLimit=10
IdentityRateLimiting__Limits__GlobalWindowSeconds=60
IdentityRateLimiting__Limits__GlobalPermitLimit=300
```

Every window must be between 1 and 86,400 seconds. Every permit limit must be between 1 and 1,000,000. Invalid values prevent API startup. Missing values use the documented defaults.

The four dimensions are submitted to SQL Server as one atomic batch. If any bucket is exhausted, no bucket in that request consumes a permit. Configuration is trusted deployment input; it is not derived from endpoint request data.

## Payment callback policy

Anonymous payment callbacks use the same atomic network, attempt-identifier, and global safety buckets, but their endpoint-action bucket has dedicated settings. This prevents callback volume from sharing the interactive identity action quota and allows gateway traffic to be tuned independently.

```text
IdentityRateLimiting__Limits__PaymentCallbackWindowSeconds=60
IdentityRateLimiting__Limits__PaymentCallbackPermitLimit=10
```

The defaults preserve the previous effective callback action limit (10 per 60 seconds); they are compatibility defaults, **not a validated production capacity recommendation**. Before enabling a real gateway, set these values using the provider's documented callback retry behavior, expected peak transaction volume, measured traffic, and load-test results. Do not increase the network or global buckets solely to compensate for callback bursts without reviewing their impact on all protected endpoints.

The callback action bucket is still combined atomically with the network, attempt-ID, and global buckets. The callback remains anonymous by design, and payment success is never inferred from the callback payload: the server verifies the persisted provider reference with the configured provider adapter.
