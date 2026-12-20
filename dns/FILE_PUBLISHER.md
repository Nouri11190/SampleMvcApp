# DNS zone file and CoreDNS configuration publisher

The application includes an optional file publisher for a self-hosted DNS deployment. It is disabled unless `DNS_ZONE_PUBLISH_DIRECTORY` is explicitly configured.

## Configuration

Set these values only when the ASP.NET application and the separately managed CoreDNS process share a trusted, dedicated deployment volume:

- `DNS_ZONE_PUBLISH_DIRECTORY`: writable directory for `<domain>.zone` files.
- `DNS_COREFILE_PATH`: writable path to the CoreDNS `Corefile` used by the DNS process.

The application writes only normalized DNS domain filenames beneath the configured zone directory. It writes a temporary file first and atomically replaces the target. When `DNS_COREFILE_PATH` is configured, it enumerates the `*.zone` files in that dedicated directory, validates their filenames, and regenerates the CoreDNS `auto` zone list. The Corefile is also replaced through a temporary file in its own directory. A process-wide lock serializes publisher calls within one application process.

**Every `.zone` file in the configured directory is treated as an approved zone.** Keep this directory dedicated to zones that have passed ownership and activation checks. Do not place example, backup, or unapproved zone files in it. This implementation does not query PostgreSQL for approval state and does not remove a zone file when a domain is deactivated or deleted; zone withdrawal needs its own explicit lifecycle operation before production use.

## CoreDNS configuration behavior

The generated Corefile uses the exact sorted zone filenames as the `auto` plugin's authoritative zone list, for example:

```text
.:53 {
    errors
    log
    reload 30s
    auto alpha.example.test beta.example.test {
        directory /etc/coredns/zones ^(.*)\\.zone$ {1}
        reload 30s
    }
}

health :8080
ready :8181
```

The outer `reload` plugin watches the Corefile. The nested `auto` plugin reload watches zone files. They are separate. Mount the same zone directory read-only into CoreDNS and mount the Corefile path so the application can atomically replace it. CoreDNS must be configured to read exactly that path.

The publisher generates a fixed Corefile template and validates domain names before inserting them. It does **not** execute Docker, run `coredns -conf`, restart a container, or independently prove that CoreDNS accepted the reload. Confirm the DNS process logs and query each zone over UDP and TCP after deployment. If CoreDNS rejects a new Corefile, the previous running configuration should remain in service; inspect logs and restore the last known-good file if necessary.

## Current local test environment

`dns/compose.yaml` is a DNS-only test service. It mounts the repository's static `dns/Corefile` read-only and maps port 1053 on the host. The ASP.NET application is not part of that Compose file and does not share its filesystem. Therefore do not set either publisher variable on the current Render service and do not assume this local Compose service receives application updates.

For an integrated self-hosted deployment, define a shared persistent volume and mount its `zones` directory writable into the ASP.NET app and read-only into CoreDNS; mount the `Corefile` file writable into the ASP.NET app and read-only into CoreDNS. Set the two environment variables to the app-container paths. Ensure the CoreDNS container reads the corresponding mounted Corefile. Do not expose the management interface or writable volume to the public internet.

## API publication status

When a DNS record is created or deleted through the authenticated customer API, the application renders the updated zone and calls the publisher. The result includes:
- `disabled`: no zone directory is configured;
- `published` with `corefileStatus: not_configured`: zone file written, but no Corefile update was requested;
- `published` with `corefileStatus: published`: zone file and generated Corefile were written;
- `failed`: record changes were saved, but file publication failed.

This is a post-save operation. A failed file write does not pretend the database change was rolled back. The authenticated zone-file export endpoint remains available for recovery.

## Public DNS boundary

This publisher does not create a public domain, register a TLD, delegate a domain, configure glue or PTR records, open network ports, provide redundant nameservers, or enable DNSSEC. Public authoritative service requires control of a registered domain and parent delegation to reachable nameservers on UDP and TCP port 53, with stable addresses and operational redundancy.

The current Render web service is not a public authoritative DNS host and does not share storage with CoreDNS. Do not configure this publisher on Render.

## Production work still required

Before treating this as a production DNS control plane:
1. Connect the publisher to an explicit database query for verified, active domains rather than trusting every file in a directory.
2. Add a safe withdraw operation for deactivated/deleted domains and remove them from the generated Corefile only after policy checks.
3. Add a cross-process lock or single-writer queue if multiple application instances can publish.
4. Validate generated Corefiles and zone files using the exact deployed CoreDNS image before replacing the live configuration.
5. Preserve and restore a last-known-good generation if either write or reload fails.
6. Record publication generation, SOA serial, and per-domain status.
7. Test authoritative SOA/NS/record answers and negative responses over both UDP and TCP from an external network.
