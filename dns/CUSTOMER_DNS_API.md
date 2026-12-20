# Customer DNS zone records

The portal now has a persistent DNS-record API backed by PostgreSQL.

## Endpoints

All routes require an authenticated customer session and are scoped to domains owned by the signed-in account.

- `GET /api/dns/zones/{domainId}/records` — list the zone's records.
- `POST /api/dns/zones/{domainId}/records` — add a record.
- `DELETE /api/dns/zones/{domainId}/records/{recordId}` — remove a record.\n- `GET /api/dns/zones/{domainId}/records/zone-file` — download a BIND-format zone-file template for the owned domain.

POST and DELETE require the ASP.NET antiforgery token. Send JSON for POST:

```json
{
  "name": "www",
  "type": "A",
  "value": "192.0.2.10",
  "ttlSeconds": 3600
}
```

Record names are relative to the domain; use `@` for the zone apex. Supported types are A, AAAA, CNAME, MX, TXT, NS and CAA. TTL is limited to 60–86400 seconds. A CNAME cannot coexist with other record types at the same owner name. Duplicate type/name pairs are rejected.

## Database

Migration `20261220030000_AddDomainDnsRecords` creates the `DomainDnsRecords` table and a unique index on (HostedDomainId, Name, Type). The app's existing explicit migration mechanism applies it when `APPLY_DATABASE_MIGRATIONS=true` at startup.

## Current limitation

The zone-file endpoint renders the stored records as a BIND-format template with SOA and NS scaffolding. It is an authenticated export only: it does not write to, reload, or publish a CoreDNS server. The generated `ns1.<domain>` nameserver is a placeholder and requires real nameserver hosting, address/glue records, reachable UDP/TCP port 53, and parent-zone delegation before public DNS can work. The local `lab.test` zone remains a fixed isolated demonstration. The next stage is a separately secured publisher/reload mechanism and automated zone validation.
