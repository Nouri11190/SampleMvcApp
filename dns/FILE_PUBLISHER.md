# DNS zone file and CoreDNS configuration publisher

The application includes an optional file publisher for a self-hosted DNS deployment. It is disabled unless `DNS_ZONE_PUBLISH_DIRECTORY` is explicitly configured.

## Configuration

Set these values only when the ASP.NET application and the separately managed CoreDNS process share a trusted, dedicated deployment volume:

- `DNS_ZONE_PUBLISH_DIRECTORY`: writable directory for `<domain>.zone` files.
- `DNS_COREFILE_PATH`: writable path to the CoreDNS `Corefile` used by the DNS process.

The application now reconciles the complete approved zone set supplied by PostgreSQL. It writes current approved zone files atomically, generates the CoreDNS `auto` list from exactly those approved names, replaces the Corefile atomically, and then removes stale zone files. The Corefile is switched before withdrawn files are removed, avoiding a period where the active configuration still references a file that has already been deleted. A process-wide lock serializes publisher calls within one application process.

## Approval policy

A domain is included in publication only when all four database conditions are true:

- `OwnershipVerifiedAt` is present.
- `NameserverDelegationVerifiedAt` is present, set only after checking the parent-zone NS delegation.
- `Status == DomainStatus.Active`.
- `DnsStatus == DnsVerificationStatus.Verified`.

The authenticated DNS-record create/delete endpoint reloads the complete approved domain set from PostgreSQL on each change. The periodic reconciliation applies the same four-part gate. The separate `DnsStatus` check is not a substitute for parent-zone delegation verification. Suspended, pending, failed, expired, unverified, or deleted domains are therefore omitted from the next reconciliation and their old zone files are withdrawn.

The application also runs a database-backed reconciliation service at startup and every two minutes whenever a database connection is configured. It rebuilds the approved set from PostgreSQL, so suspension, expiry, verification loss, or deletion is reflected on the next cycle even if no DNS record is edited. Customer DNS-record create/delete operations also trigger an immediate reconciliation. This is periodic withdrawal, not instantaneous revocation; allow up to one reconciliation interval plus deployment/reload time.

## Delegation verification status

`HostedDomain.NameserverDelegationVerifiedAt` and its database migration separate parent-zone NS delegation from the existing application A-record/DNS check. The dedicated `NameserverDelegationVerifier` now checks referrals directly against configured parent-authoritative server IPs and requires an exact match with the expected child nameservers. The background reconciliation refreshes the proof timestamp on success and clears it when verification fails. Both immediate and scheduled publication filters require this timestamp.

Configure exact per-domain profiles with `DNS_DELEGATION_PROFILES_JSON` when domains belong to different parent zones. Parent server IPs must come from the actual parent registry/authoritative infrastructure; the verifier deliberately does not guess them. This code has not yet been validated against a real delegated public domain, and it does not create delegation or glue. The fail-closed gate therefore remains closed until valid profiles and real external delegation are in place.

## Generated CoreDNS configuration

For two approved zones, the generated Corefile resembles:

```text
.:53 {
    errors
    log
    reload 30s
    auto alpha.example.test beta.example.test {
        directory /etc/coredns/zones ^(.*)\.zone$ {1}
        reload 30s
    }
    health :8080
    ready :8181
}
```

The outer `reload` plugin watches the Corefile. The nested `auto` plugin watches zone files. Mount the same zone directory read-only into CoreDNS and mount the Corefile path so the application can atomically replace it. CoreDNS must be configured to read exactly that path.

The publisher generates a fixed Corefile template and validates domain names before inserting them. It does **not** execute Docker, run `coredns -conf`, restart a container, or independently prove that CoreDNS accepted the reload. Confirm the DNS process logs and query each zone over UDP and TCP after deployment. Validate generated Corefiles with the exact deployed CoreDNS image before enabling this in production.

## Current local test environment

`dns/compose.yaml` is a DNS-only test service. It mounts the repository's static `dns/Corefile` read-only and maps port 1053 on the host. The ASP.NET application is not part of that Compose file and does not share its filesystem. Therefore do not set either publisher variable on the current Render service and do not assume this local Compose service receives application updates.

For an integrated self-hosted deployment, define a shared persistent volume and mount its `zones` directory writable into the ASP.NET app and read-only into CoreDNS; mount the `Corefile` file writable into the ASP.NET app and read-only into CoreDNS. Set the two environment variables to the app-container paths. Ensure the CoreDNS container reads the corresponding mounted Corefile. Do not expose the management interface or writable volume to the public internet.

## API publication status

When a DNS record is created or deleted through the authenticated customer API, the application reconciles all currently approved domains. The result includes:

- `disabled`: no zone directory is configured;
- `published`: the approved zone set was written and the Corefile was updated when configured;
- `failed`: database records were saved, but file publication failed.

This is a post-save operation. A failed file write does not pretend the database change was rolled back. The authenticated zone-file export endpoint remains available for recovery.

## Public DNS boundary

This publisher does not create a public domain, register a TLD, delegate a domain, configure glue or PTR records, open network ports, provide redundant nameservers, or enable DNSSEC. Public authoritative service requires control of a registered domain and parent delegation to reachable nameservers on UDP and TCP port 53, with stable addresses and operational redundancy.

The current Render web service is not a public authoritative DNS host and does not share storage with CoreDNS. Do not configure this publisher on Render.

## Remaining production work

1. Add a cross-process lock or single-writer queue if multiple application instances can publish.
2. Validate generated Corefiles and zone files using the exact deployed CoreDNS image before replacing the live configuration.
3. Preserve and restore a last-known-good generation if either write or reload fails; record a publication generation and per-domain status.
4. Add external UDP/TCP authoritative answer tests and monitor the CoreDNS reload/ready endpoints.
5. Add DNSSEC signing, key storage, rollover, DS publication, and validation before claiming DNSSEC support.
