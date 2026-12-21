# Independent mail-server foundation

This folder defines a standalone Stalwart mail-server deployment. It is intentionally separate from the SampleMvcApp web container and from the CoreDNS test service.

## What is included

- Stalwart Mail & Collaboration Server, pinned to the supported major-version tag `v1`.
- Persistent Docker volumes for server configuration and mail data.
- SMTP reception (25), secure SMTP submission (465 and 587), IMAP over TLS (993), POP3 over TLS (995), ManageSieve (4190), and HTTPS/JMAP/WebUI (443).
- The initial setup listener (8080) is bound to host loopback only and must not be exposed publicly.

## Start only on a suitable Linux host

This is a deployment definition, not proof that a server is running. Do not start it on Render's web-service container. It requires a separate Linux host with Docker Engine, persistent storage, a static public IP, control of a mail domain's DNS, and inbound/outbound TCP port 25 permitted by the hosting and network providers.

From this directory on that host:

```sh
docker compose up -d
docker compose ps
docker logs samplemvcapp-stalwart
```

On first start, Stalwart enters bootstrap mode and prints a temporary administrator username/password in its logs. Retrieve it locally on the host:

```sh
docker logs samplemvcapp-stalwart 2>&1 | grep -A8 'bootstrap mode'
```

Open the setup wizard through a local browser on the host at `http://127.0.0.1:8080/admin`, or use an SSH tunnel to the host. Do not publish port 8080 to the internet. Complete the wizard with the actual server hostname and a mail domain you control. Enable automatic TLS certificate issuance and DKIM key generation. Then restart the service:

```sh
docker compose restart stalwart
```

After setup, remove the plain-HTTP 8080 listener from Stalwart's configuration and restart again once HTTPS on 443 is working. Keep the persistent volumes; they contain the server identity, configuration, and mail.

## Public mail readiness checklist

A running container is not yet a publicly working mail server. Before calling this live, verify all of the following:

1. The chosen mail domain is under your control and its authoritative DNS is publicly delegated.
2. `mail.<domain>` has an A/AAAA record pointing to the server's stable public IP.
3. The domain's MX record points to the mail hostname.
4. Reverse DNS/PTR for the server IP points back to the mail hostname.
5. TCP 25 works inbound and outbound; TCP 465 and 587 provide SMTP submission; TCP 993 works inbound; HTTPS 443 works.
6. TLS certificate issuance succeeds for the mail hostname.
7. SPF, DKIM, and DMARC records are published and validate.
8. A mailbox can authenticate, receive a message from an external provider, and send a message to an external provider. Inspect message headers for SPF, DKIM, and DMARC results.

A domain ending in `.invalid` is only a placeholder. It cannot receive public email. Do not publish MX records for a domain until the server is fully configured and tested.

## Relationship to SampleMvcApp

The web application can later connect to this server through `STALWART_BASE_URL` and a separately provisioned `STALWART_API_TOKEN`. Keep the management API private and use HTTPS. Do not enable `STALWART_PROVISIONING_ENABLED` until the server has been installed, secured, and its JMAP management API has been tested.

## Current status

This is a version-controlled deployment foundation only. No Stalwart process has been started by this repository change, no public IP or mail domain is configured, and no inbound/outbound mail test has been performed. Render's existing HTTP web service is not the mail host.
