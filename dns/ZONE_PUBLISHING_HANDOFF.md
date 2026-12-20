# Moving an exported zone into CoreDNS

This is a manual, isolated handoff guide. The customer web application does not currently push files to CoreDNS, and the Render web service is not a public DNS server.

## 1. Export a customer zone

Sign in as the owner of the hosted domain and download:

`GET /api/dns/zones/{domainId}/records/zone-file`

The endpoint verifies that the signed-in account owns the domain. Keep the downloaded file private until you have checked every record.

## 2. Validate the zone before serving it

On a machine with the CoreDNS container image available, put the file in a dedicated zones directory and configure a CoreDNS `file` plugin block for the exact zone. For example, for a test-only zone:

```text
example.test:53 {
    errors
    log
    file /zones/example.test.zone example.test
}
```

Use a reserved test name such as `example.test` for local experiments. Do not substitute a real customer domain until that domain is registered and its nameserver delegation is in place.

Start CoreDNS with the updated Corefile and inspect its logs. Query the server directly for SOA, NS, A, MX and TXT records before allowing any external traffic. Replace zone files atomically and restart or reload CoreDNS after each update so it never reads a partially written file.

## 3. Production requirements

The renderer currently creates placeholder authority records using `ns1.<domain>` and `hostmaster.<domain>`. These are scaffolding, not working nameservers. Before a real domain can use this service, the operator must:

- Run at least two appropriately hosted authoritative DNS nameservers for resilience.
- Give the nameservers stable public addresses and configure glue where required.
- Permit inbound DNS over both UDP and TCP port 53.
- Register the nameservers with the domain's registrar/registry and publish parent-zone delegation.
- Add DNSSEC signing and key-rollover operations before treating the service as production-ready.
- Implement an authenticated, auditable publisher that transfers validated zone files from the application to the DNS host and performs atomic replacement/reload.

Do not expose a file-write endpoint on the public web application. The future publisher should use a narrowly scoped machine identity, strict zone ownership checks, and an allow-listed destination path.

## Current boundary

The exported file can be inspected and used in a separately operated CoreDNS test environment. It is not automatically deployed, publicly delegated, or reachable from the internet by this repository's current Render service.
