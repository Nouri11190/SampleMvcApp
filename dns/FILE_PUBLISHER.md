# DNS zone file publisher (self-hosted preparation)

The application includes an optional file-based publisher for a DNS host that shares a filesystem directory with the application. It is disabled by default.

## Configuration

Set `DNS_ZONE_PUBLISH_DIRECTORY` only when the application is running in a trusted environment with a dedicated directory mounted for DNS zone files. The publisher:

- accepts only syntactically valid DNS domain names;
- writes only a `<domain>.zone` file beneath the configured directory;
- writes to a unique temporary file first, then atomically replaces the target;
- removes temporary files after success or failure;
- does not accept a client-supplied filesystem path.

Do not point this setting at an application directory, repository checkout, or arbitrary shared folder. Use a dedicated zone directory with restrictive filesystem permissions.

## CoreDNS test environment

The Compose setup mounts `dns/zones` read-only at `/etc/coredns/zones`. CoreDNS uses the `auto` plugin for the reserved test zone `lab.test`, scans the directory every 30 seconds, and reloads the zone when its SOA serial changes. The expected filename is `lab.test.zone`.

To test locally, place an updated `lab.test.zone` in that directory with a higher SOA serial, start the Compose service, and query its mapped test port (1053/UDP or TCP). This demonstrates zone-file reload without exposing the standard public DNS port.

This initial CoreDNS configuration serves only `lab.test`. Before serving arbitrary customer-owned domains, the self-hosted deployment must generate and validate an authoritative Corefile zone block for each approved domain (or adopt a DNS backend designed for dynamic multi-tenant zones). The current test configuration does not automatically make every `<domain>.zone` file authoritative.

## Important operational boundary

This component only writes a zone file. It does not open DNS ports, change parent-zone delegation, configure glue records, provide DNSSEC, or make a domain globally resolvable. The DNS host must be configured separately to load the published zone files. The current Render web service does not share a filesystem with the CoreDNS container, so this publisher must remain disabled on Render.

For a future self-hosted deployment, mount the same dedicated directory read-only into CoreDNS and configure each managed zone explicitly. Confirm zone loading and SOA serial changes before relying on automatic updates. The CoreDNS test service maps port 1053 on the host; public authoritative service requires a separately hosted machine reachable on both UDP and TCP port 53, plus parent-zone delegation and glue where required.

## Application integration

When a DNS record is created or deleted through the authenticated customer API, the application renders the updated zone from PostgreSQL and calls the publisher. The API response includes a `publication` status:

- `disabled`: record is saved, but no publishing directory is configured;
- `published`: the zone file was atomically replaced in the configured directory;
- `failed`: the record change was saved, but file publication failed; the server logs the failure.

This is intentionally a post-save operation. A failed file write does not pretend that the database change was rolled back. The authenticated zone-file export endpoint remains available for manual recovery.

The publisher is registered in dependency injection but remains disabled on Render unless `DNS_ZONE_PUBLISH_DIRECTORY` is configured. Do not configure it on the current Render service: its filesystem is not shared with the separate CoreDNS container.
