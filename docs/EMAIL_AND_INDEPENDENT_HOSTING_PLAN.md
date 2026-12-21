# Email and independent-server foundation

This plan records the current architecture for SampleMvcApp. It does not require purchasing a domain to continue building the software, and it does not put private mailbox addresses or credentials in source control.

## Current administrative inboxes

Existing provider-hosted inboxes may be used for account recovery and service notifications. They do not establish ownership of a domain, create a hostname, or provide a custom-domain mailbox.

Keep account passwords, app passwords, OAuth tokens, and recovery codes out of GitHub, chat, and application logs.

## What exists in the application today

- SampleMvcApp stores customer, domain, and mailbox metadata in PostgreSQL.
- The existing mailbox records are metadata, not real mail accounts.
- The repository includes a Stalwart deployment definition and a feature-gated provisioning integration.
- SMTP/IMAP hosting, inbound MX handling, outbound delivery, and real mailbox provisioning have not been proven operational.
- Do not mark a mailbox as active until the provider confirms provisioning and real send/receive tests succeed.

## Mail-server architecture decision

Stalwart is the current mail transport and mailbox engine selected for the self-hosted stack. SampleMvcApp remains the independently developed management/control plane: customer accounts, domain ownership, DNS records, mailbox lifecycle, billing integration, monitoring, and provider orchestration.

Stalwart is not a substitute for the product being built. It supplies the complex standards-compliant mail protocols and storage engine while the project builds its own hosting platform around it. Keep the provider integration behind an interface so the engine can be replaced later without redesigning customer-facing workflows.

Do not install the mail engine on the Render web service. The self-hosted Compose definition is deployment groundwork only and has not been launched or externally tested.

## Build phases

1. **Software development (can proceed without a purchased domain or VPS):** finish the control-plane APIs, tenant isolation, mailbox lifecycle, DNS management, authentication, audit logs, quotas, abuse controls, and automated tests using reserved example domains and local containers.
2. **Local integration testing:** run PostgreSQL, CoreDNS, Stalwart, and the portal together on a machine with Docker. Use test-only domains and local networking. Do not advertise local test mail as public email.
3. **Public infrastructure readiness:** before accepting public mail, provision a domain under the operator's control, a stable public IP, a host/provider that permits inbound and outbound TCP 25, correct reverse DNS/PTR, DNS delegation, TLS, firewall rules, monitoring, backups, and abuse-response procedures.
4. **Public DNS and mail verification:** validate authoritative DNS from independent networks, then test external inbound and outbound mail, SPF, DKIM, DMARC, TLS, queue handling, and bounces. Only after these checks may the service be presented as operational.
5. **Production cutover:** keep the existing Render application online until the replacement host has passed build, database backup/restore, HTTPS, authentication, health, and rollback tests. Migrate the application and mail service as separate workloads. Do not change MX records until the new mail service has passed end-to-end tests and current DNS records have been inspected and backed up.

A domain is not needed to write or locally test the platform. A domain under the operator's control is required to offer globally routable custom-domain email. A free dynamic hostname or an Outlook/Yandex address is not a substitute for domain ownership, MX records, or reverse DNS.

## Security and operational requirements

- Keep secrets in deployment environment variables or a dedicated secret manager, never in tracked files.
- Scope OAuth/API credentials to the minimum permissions required.
- Enforce tenant isolation, mailbox quotas, authentication throttles, outbound rate limits, abuse reporting, and suspension workflows before accepting customers.
- Back up both database metadata and mail data; regularly test restoration.
- Keep application/database health separate from DNS and mail-provider health.
- A container being healthy is not proof of email delivery. External send/receive and authentication checks are required.

## Current status

- The portal and DNS/mail deployment foundations are in the GitHub draft PR.
- The Stalwart integration remains feature-gated.
- No public domain, public IP, nameserver delegation, public mail delivery, or production deployment has been verified.
- Continue software development and local testing without waiting for domain registration or a VPS.
