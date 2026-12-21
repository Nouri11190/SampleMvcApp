# Authoritative DNS: production readiness and next implementation phase

## Current implementation boundary

The repository renders BIND-format zones, publishes approved zone files to a shared directory, and runs one CoreDNS authoritative service in the self-hosted Compose stack. The runtime publisher stages the complete proposed zone set and starts the pinned CoreDNS executable on temporary loopback ports before replacing active files. CI tests the generated zone syntax and the runtime validation path.

The application also verifies parent delegation by querying configured parent-authoritative server IPs directly and comparing the returned NS set with the exact configured nameserver set.

These are meaningful safety foundations, but they are not a production authoritative DNS service. The current Compose file has one DNS instance on one host. It does not provide redundant nameservers, DNSSEC signing, registrar/glue automation, or independent-network reachability verification. A parent delegation match does not prove that the delegated servers answer correctly.

## Architecture required before public DNS

A public hosted DNS service must use at least two independently reachable authoritative nameserver endpoints. They should be placed in separate failure domains (ideally separate providers/networks and locations), with distinct public IP addresses. Two containers or two IP aliases on the same physical host do not provide meaningful host-level redundancy.

For each customer zone, the control plane must maintain an explicit nameserver set and publish identical zone content to every serving node. Zone changes need a controlled distribution/acknowledgement process; a zone must not be marked published until every required node has loaded and serves the same serial and records. Node loss must not silently remove a customer zone from the remaining node.

If nameservers are in-bailiwick (for example, ns1.customer-domain), the registrar/registry must also have the required glue. The platform cannot create glue or parent delegation merely by writing a zone file. Out-of-bailiwick nameserver hostnames avoid some glue requirements but still require registrar delegation.

## Required independent verification

Before a zone can be marked publicly ready, verification must establish all of the following:

1. The parent zone delegates the exact expected NS set.
2. Every expected nameserver hostname resolves to its configured public address.
3. Every configured nameserver IP is reachable over both UDP/53 and TCP/53 from an independent network.
4. Each nameserver returns an authoritative (AA) answer for SOA and representative customer records, with the expected zone and consistent serial/content.
5. TCP fallback works for responses that are truncated over UDP.
6. The delegation and authoritative answers agree across all configured nameservers.
7. Glue is present and correct where required.
8. DNSSEC is either correctly signed and validated end-to-end or explicitly not advertised as enabled. DNSSEC signing and key rollover are not implemented by the current stack.

A local CoreDNS readiness endpoint or a successful query from inside the Compose network is not independent public reachability proof.

## Safe rollout sequence

- Keep customer-zone publication disabled until the required nameserver topology is deployed and configured.
- Implement a nameserver inventory with hostname, public IPv4/IPv6 addresses, node identity, and health status. Validate that production nodes do not share the same failure-domain identity.
- Implement a distribution/acknowledgement protocol so each node confirms loading a zone before the control plane reports it published.
- Add external probes for UDP/TCP authoritative SOA and record checks from outside the serving network.
- Add DNSSEC signing, DS publication instructions, rollover procedures, and negative tests before enabling DNSSEC for customers.
- Add registrar delegation/glue workflows only after the platform has an authorized registrar integration. Until then, provide accurate instructions and manual verification.
- Test node loss, stale-zone withdrawal, partial distribution failure, rollback, and recovery before public onboarding.

## Operational test commands

Run these only against a domain and nameserver that the operator is authorized to test. Replace the example names; the reserved example domain below is not a live target.

```sh
# Query each authoritative endpoint directly; +norecurse avoids recursive-cache proof.
dig @<NAMESERVER_IP> <ZONE> SOA +norecurse
dig @<NAMESERVER_IP> <ZONE> NS +norecurse
dig @<NAMESERVER_IP> <MAIL_HOST> A +norecurse

# Repeat over TCP to verify the TCP/53 service.
dig +tcp @<NAMESERVER_IP> <ZONE> SOA +norecurse

# Inspect the parent delegation separately.
dig +trace <ZONE> NS
```

For each direct authoritative answer, inspect the AA flag, response code, owner name, SOA serial, and answer data. Run probes from a network outside the DNS host/provider. A recursive lookup alone is not sufficient.

## Current go/no-go

**No-go for public authoritative DNS.** The current repository has one CoreDNS service and no verified public domain, nameserver delegation, public IP topology, or external probe results. Continue implementation and local tests, but do not claim public DNS hosting is live or open customer zones to the internet.

This gate is independent of domain purchasing for development: software, fixtures, local containers, and tests can continue using reserved example names without registering a domain.
