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

## Important operational boundary

This component only writes a zone file. It does not open DNS ports, change parent-zone delegation, configure glue records, reload CoreDNS, provide DNSSEC, or make a domain globally resolvable. The DNS host must be configured separately to load the published zone files. The current Render web service does not share a filesystem with the CoreDNS container, so this publisher must remain disabled on Render.

For a future self-hosted deployment, mount the same dedicated directory read-only into CoreDNS and configure a zone stanza for each managed zone (or generate the Corefile through a separately reviewed deployment process). Confirm the CoreDNS file plugin reload behavior for the chosen version before relying on automatic updates.

## Application integration

When a DNS record is created or deleted through the authenticated customer API, the application now renders the updated zone from PostgreSQL and calls the publisher. The API response includes a `publication` status:

- `disabled`: record is saved, but no publishing directory is configured;
- `published`: the zone file was atomically replaced in the configured directory;
- `failed`: the record change was saved, but file publication failed; the server logs the failure.

This is intentionally a post-save operation. A failed file write does not pretend that the database change was rolled back. The authenticated zone-file export endpoint remains available for manual recovery.

The publisher is registered in dependency injection but remains disabled on Render unless `DNS_ZONE_PUBLISH_DIRECTORY` is configured. Do not configure it on the current Render service: its filesystem is not shared with the separate CoreDNS container.
