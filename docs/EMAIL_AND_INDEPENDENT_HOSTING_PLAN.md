# Email and independent-server foundation

This plan records the agreed email arrangement for SampleMvcApp. It deliberately does not require purchasing a domain now and does not put private mailbox addresses or credentials in source control.

## Current contact inboxes

- Primary administrative contact: the owner's existing Outlook mailbox.
- Secondary/recovery contact: the owner's existing Yandex mailbox.

These are ordinary provider-hosted inboxes. They can receive account verification, recovery messages, and service notifications. They do not establish ownership of a domain, create a hostname, or provide a custom-domain mailbox.

Keep both accounts active. If forwarding from Yandex to Outlook is desired, configure and verify it inside Yandex Mail and retain a copy in Yandex. Do not assume forwarding is active until a test message arrives in Outlook.

## What exists in the application today

- SampleMvcApp stores customer, domain, and mailbox metadata in PostgreSQL.
- The existing mailbox records are not real mail accounts.
- SMTP/IMAP hosting, inbound MX handling, outbound delivery, mailbox provisioning, and provider authentication are not implemented.
- Do not mark a mailbox as operational until a real message-delivery test succeeds.

## Phase 1 — use existing inboxes now

1. Keep Outlook as the primary administrative contact and Yandex as the secondary contact.
2. Use the provider webmail/mobile apps for normal inbox access.
3. Optionally set Yandex forwarding to Outlook and verify it with a test message.
4. Keep account passwords, app passwords, OAuth tokens, and recovery codes out of GitHub, chat, and application logs.
5. Configure application contact addresses only through private deployment configuration when that feature is implemented; never commit the addresses to this public repository.

## Phase 2 — prepare a dedicated mail host

The selected future self-hosted mail platform is Mailcow (Dockerized mail server), subject to a readiness check. It is not deployed by this repository and must not be installed on the Render web service.

Before operating a public mail server, obtain or provision all of the following:

- A domain name under the operator's control. A domain is not needed for Phase 1, but is required for custom-domain email.
- A stable public IPv4 address and a VPS/provider that permits outbound SMTP (TCP 25) and the required inbound mail ports.
- DNS access for MX, A/AAAA, SPF, DKIM, DMARC, and service hostnames.
- Correct reverse DNS/PTR for the mail server IP, aligned with its mail hostname.
- TLS certificates, firewall rules, backups, monitoring, spam/abuse controls, and a documented recovery process.

A free dynamic hostname or an Outlook/Yandex address is not a substitute for domain ownership, MX records, or reverse DNS. Do not point production MX records at an untested server.

## Phase 3 — integrate with SampleMvcApp

Implement provider integration behind a mail-provider abstraction so the application is not coupled to one host:

- Administrative contact configuration (primary and secondary addresses).
- Transactional notification delivery through authenticated SMTP or a provider API.
- Delivery status, retry handling, rate limits, and audit-safe logs (never log message secrets or credentials).
- Mailbox provisioning through a supported provider API, only after a real provider is selected.
- Explicit states such as Planned, Provisioning, Active, Suspended, and Failed; Active must require successful provider confirmation.
- Health checks that distinguish application/database health from mail-provider connectivity.

Secrets belong in Render environment variables or a dedicated secret manager, never in tracked files. OAuth/API credentials should be scoped to the minimum permissions required.

## Phase 4 — migrate to independent infrastructure

Keep the existing Render application online until a replacement host has passed build, database backup/restore, HTTPS, authentication, health, and rollback tests. Migrate the application and mail service as separate workloads. Do not change MX records until the new mail service has passed inbound/outbound tests and the current DNS records have been inspected and backed up.

## Current decision

- Keep the ASP.NET Core application on Render temporarily.
- Use the existing Outlook and Yandex inboxes now.
- Prepare, but do not yet deploy, the independent Mailcow host.
- Do not purchase a domain or change DNS/MX records as part of this phase.
