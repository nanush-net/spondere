# Security Policy

## Reporting a Vulnerability

Do not open a public GitHub issue for security vulnerabilities.

Report vulnerabilities privately to **security@spondere.net**. Include:

- A description of the issue and its potential impact
- Steps to reproduce or a proof of concept
- The version or commit you tested against

We will acknowledge your report within 72 hours and work with you on a timeline for a fix.

## Scope

**In scope:**

- The Spondere server and client processes
- Authentication and authorization mechanisms (onboarding, login, session tokens, auth tokens, pairing flow)
- Cryptographic implementations (key derivation, AES-GCM encryption, certificate generation)
- Transport security (TLS, certificate pinning)
- Secret store encryption at rest

**Out of scope:**

- Vulnerabilities in third-party dependencies (report to the upstream project)
- Issues that require physical access to the machine
- Social engineering attacks
- Self-inflicted issues (e.g., a user exposing their own password)

## Examples of in-scope issues

- Bypassing authentication to access server endpoints without a valid token
- Extracting API keys from the secret store without the encryption key
- Impersonating a server by defeating the pairing flow's certificate validation
- Recovering the password-derived encryption key from the stored hash
- Decrypting secrets without the password (e.g., a flaw in the AES-GCM implementation)
- A non-admin user accessing admin-only endpoints (privilege escalation)
- Error responses that leak internal paths, stack traces, or secret values (information disclosure)
- Forging or replaying a pairing token to enroll an unauthorized client

## Disclosure

We prefer coordinated disclosure. Once a fix is released, we credit the reporter (unless they prefer to remain anonymous) and publish a summary of the vulnerability and the fix.

## Supported Versions

Spondere is in active alpha development. Only the latest release receives security fixes.