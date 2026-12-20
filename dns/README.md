# Authoritative DNS foundation

This is the first runnable DNS infrastructure component for SampleMvcApp. It uses CoreDNS as an authoritative DNS server for the reserved test zone `lab.test`.

## What this proves

- The project can operate an authoritative DNS service.
- The service can publish SOA, NS, A, MX and TXT records for a zone.
- DNS can be queried over both UDP and TCP.
- The zone is separate from the ASP.NET customer portal and can later be hosted independently.

## Run locally

Requires Docker Engine with Docker Compose:

```sh
cd dns
docker compose up -d
```

Query the authoritative zone from the host:

```sh
dig @127.0.0.1 -p 1053 lab.test SOA
dig @127.0.0.1 -p 1053 lab.test NS
dig @127.0.0.1 -p 1053 www.lab.test A
dig @127.0.0.1 -p 1053 lab.test MX
dig @127.0.0.1 -p 1053 lab.test TXT
```

The service exposes DNS on host port 1053 so it can be tested without claiming the machine's standard DNS port 53. Health endpoints are available inside the container on ports 8080 and 8181.

## Important boundary

`lab.test` is a reserved testing name. It is not a purchasable public domain and will not resolve through the public Internet. The example IP addresses in the zone are documentation-only addresses, not real mail or web hosts.

This is a working authoritative DNS zone for local testing, not a globally delegated top-level domain, public registrar, or production email service. Public names become globally resolvable only after a parent registry/zone delegates them to reachable authoritative nameservers. Operating public DNS also requires stable network reachability, UDP and TCP port 53, persistent hosting, monitoring, and a controlled domain delegation.

## Next engineering stages

1. Add persistent zone and DNS-record models to PostgreSQL with validation and audit history.
2. Generate and validate CoreDNS zone files from approved records, then reload safely.
3. Add authenticated owner/customer DNS zone management to SampleMvcApp.
4. Add DNSSEC signing and automated zone publication before any public production delegation.
5. Integrate domain registration/delegation only through an authorised registry or registrar relationship.

Do not point real MX records at this test service. No existing Render service, database setting, or production DNS record is changed by this component.
