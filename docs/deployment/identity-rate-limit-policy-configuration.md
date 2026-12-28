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
