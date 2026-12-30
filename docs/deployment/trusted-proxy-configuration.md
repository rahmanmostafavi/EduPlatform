# Trusted Proxy Configuration

EduPlatform accepts `X-Forwarded-For` only when the immediate TCP peer is an explicitly configured trusted proxy.

## Configuration

Set the IP address or CIDR network for each reverse-proxy peer that connects directly to the API:

```text
Network__TrustedProxies__0=10.20.0.10
Network__TrustedProxies__1=10.20.1.0/24
Network__ForwardLimit=1
```

- `Network:TrustedProxies` accepts IPv4/IPv6 addresses and CIDR networks. Each entry is validated at startup; invalid entries fail startup.
- `Network:ForwardLimit` is an integer from 1 through 5. Use the number of trusted forwarding hops that the deployment actually requires.
- The edge proxy must remove client-supplied forwarding headers and write its own canonical `X-Forwarded-For` value.
- Never add arbitrary client networks, public internet ranges, or addresses that are not controlled reverse proxies to the allowlist.

## Fail-safe behavior

When the allowlist is empty, forwarded-header middleware is not enabled. The API uses the immediate TCP peer address for rate-limit partitioning. When the allowlist contains an invalid address or the forward limit is outside the permitted range, startup fails rather than weakening proxy validation.

When a proxy is configured, forwarded headers are processed before routing and endpoint filters. Requests from peers outside the allowlist cannot override their source address with `X-Forwarded-For`.

Until the actual production proxy topology and addresses are configured and validated, the API must not claim that its source-network bucket identifies the end user behind a reverse proxy. In that case, the bucket identifies the immediate peer.

## Deployment verification

Before production rollout:

1. Record the actual proxy-to-API network path and exact proxy addresses.
2. Configure only those proxy addresses/networks and the required bounded forward limit.
3. Verify that a trusted proxy's forwarded client address is accepted.
4. Verify that a direct or untrusted peer cannot spoof its address.
5. Confirm that the edge proxy overwrites, rather than appends to untrusted client-provided forwarding headers.
6. Re-run the API and SQL Server integration suites after deployment configuration changes.
