# WebhookDemo — Secure Asynchronous Employee Processing

A distributed .NET 11 project demonstrating secure asynchronous employee processing using ASP.NET Core, Ocelot API Gateway, JWT authentication, AES-256-GCM encryption, HMAC-SHA256 signatures, SQLite persistence, background workers and authenticated callbacks.

## Architecture

The solution consists of three ASP.NET Core applications and supporting projects:

| Project | Responsibility | Port |
|---|---|---:|
| ApiGateway | Ocelot API Gateway and JWT validation | 7000 |
| Notification.API | Consumer: accepts employee batches and callbacks | 5123 |
| EmployeeManagement.API | Provider: accepts and processes employee jobs | 5086 |
| Webhook.Shared | Shared security, encryption and contracts | — |
| WebhookDemo.Tools | Local secrets setup and Postman token generation | — |
| WebhookDemo.Tests | Automated integration and security tests | — |

## Key Features

- Ocelot API Gateway with explicit upstream and downstream routes.
- JWT authentication with separate audiences for clients, providers and callbacks.
- AES-256-GCM encrypted webhook payloads.
- HMAC-SHA256 request and callback integrity verification.
- Asynchronous employee processing using a hosted background worker.
- Immediate HTTP 202 Accepted responses.
- Persistent SQLite databases using EF Core.
- Authenticated and encrypted callback delivery.
- Automatic callback retries with exponential backoff.
- Duplicate callback handling and atomic final status updates.
- Correlation using unique submission and request GUIDs.
- Postman collection for end-to-end API verification.
- Automated integration and security tests.

## Architecture Flow

1. Postman submits an employee batch to the API Gateway.
2. The Gateway validates the client JWT and forwards the request to Notification.API.
3. The Consumer validates the batch and reserves a submission ID for each employee.
4. Employee data is encrypted using AES-256-GCM and signed using HMAC-SHA256.
5. The Consumer sends each encrypted request through the Gateway to EmployeeManagement.API.
6. The Provider validates authentication, signature, timestamp and encrypted payload.
7. The Provider persists the job and immediately returns HTTP 202 Accepted with a unique request ID.
8. A background worker processes the queued employee jobs.
9. The Provider encrypts the final result and sends an authenticated callback through the Gateway.
10. The Consumer verifies and decrypts the callback and updates the persisted employee status.
11. Postman can retrieve the final processing result.

## Technology Stack

- C# and .NET 11
- ASP.NET Core Web API
- Ocelot API Gateway
- Entity Framework Core
- SQLite
- JWT Bearer Authentication
- AES-256-GCM
- HMAC-SHA256
- Background Services / Hosted Workers
- xUnit
- Postman

## Prerequisites

- .NET 11 SDK
- Git
- Postman (recommended)

No external database server is required. Both APIs use SQLite.

## Getting Started

Clone the repository:

```bash
git clone https://github.com/denish178/WebHookDemoProject.git
cd WebHookDemoProject
```

Restore dependencies:

```bash
dotnet restore WebhookDemo.slnx
```

### Configure local security secrets

Run:

```bash
dotnet run --project WebhookDemo.Tools -- setup
```

The setup tool generates independent random 32-byte encryption, HMAC and JWT keys and stores them in local .NET User Secrets.

The Gateway receives only the JWT signing key and issuer. It does not receive payload encryption or HMAC keys.

Stop all three applications before rerunning setup.

### Start the applications

Open three separate terminals from the repository root.

**Terminal 1 — API Gateway**

```bash
dotnet run --project ApiGateway --launch-profile http
```

**Terminal 2 — Notification API (Consumer)**

```bash
dotnet run --project Notification.API --launch-profile http
```

**Terminal 3 — Employee Management API (Provider)**

```bash
dotnet run --project EmployeeManagement.API --launch-profile http
```

### Local URLs

| Service | URL |
|---|---|
| API Gateway | http://localhost:7000 |
| Notification API | http://localhost:5123 |
| Employee Management API | http://localhost:5086 |

Postman uses the Gateway as its entry point.

## Gateway Routes

| Method | Gateway Route | Required JWT Audience |
|---|---|---|
| GET, POST | `/consumer/api/employees` | notification-client |
| GET | `/consumer/api/employees/{requestId}` | notification-client |
| GET | `/consumer/api/employees/submissions/{submissionId}` | notification-client |
| POST | `/consumer/api/webhooks/employee` | notification-callback |
| POST | `/provider/api/employees` | employee-provider |
| GET | `/provider/api/employees/requests/{requestId}` | employee-provider |

## Postman Testing

Generate the Postman environment:

```bash
dotnet run --project WebhookDemo.Tools -- postman
```

Import these files into Postman:

1. `postman/WebhookDemo.postman_collection.json`
2. `postman/local.environment.json`

Select the **WebhookDemo Local** environment.

Run the collection in order using Collection Runner, with a 250 ms request delay and one iteration.

Expected final outcome:

- Two employees processed successfully.
- One employee receives a simulated business failure using the `Rejected` department.

Tokens expire after 15 minutes. Run the Postman setup command again to generate fresh tokens.

The generated environment file contains bearer tokens and is Git-ignored. Never commit or share it.

### Optional Newman execution

With all three applications running:

```bash
npx --yes newman run postman/WebhookDemo.postman_collection.json --environment postman/local.environment.json --delay-request 250 --bail
```

## Security Implementation

### AES-256-GCM Encryption

- Uses a 32-byte encryption key.
- Generates a fresh 12-byte nonce.
- Uses a 16-byte authentication tag.
- Encrypted envelopes contain Base64-encoded nonce, ciphertext and tag.

### HMAC-SHA256

The signature covers the timestamp, audience and exact encrypted HTTP body bytes.

Headers:

```http
X-Webhook-Timestamp: <unix-seconds>
X-Webhook-Signature: sha256=<signature>
```

The receiver validates the timestamp within a five-minute window and uses constant-time signature comparison.

### JWT Authentication

JWT validation checks:

- Signature
- HS256 algorithm
- Issuer
- Audience
- Expiration

Separate audiences isolate client requests, provider submissions and callback requests.

### Secret Management

Secrets are stored using local .NET User Secrets rather than hardcoded application credentials.

Environment variables can override local secret configuration.

For production, use HTTPS, an established identity provider, managed secret storage, appropriate access controls and production-grade service identities.

## Reliability and Error Handling

- Provider jobs and final results are persisted in SQLite.
- Callback delivery retries use delays of 2, 4, 8, 16, 32 and then 60 seconds.
- Duplicate callbacks do not overwrite existing final results.
- Conflicting callback results return HTTP 409.
- Unknown callback submissions return HTTP 404.
- Provider acknowledgements use HTTP 202 Accepted.
- Invalid JWTs and signatures are rejected.
- Unavailable downstream services return HTTP 502 from the Gateway.

A transport timeout does not necessarily mean an employee was rejected. Inspect persisted submission records before resubmitting.

## Automated Tests

Build the solution:

```bash
dotnet build WebhookDemo.slnx
```

Run tests:

```bash
dotnet test WebhookDemo.slnx
```

### Verified Test Results

| Metric | Result |
|---|---:|
| Total tests | 63 |
| Passed | 63 |
| Failed | 0 |
| Skipped | 0 |

Tests cover Gateway routing, encryption, authentication, HMAC validation, callbacks, duplicate deliveries, concurrent submissions, persistence, retries and failure scenarios.

## Known Limitations

- The Provider runs one background worker instance and processes jobs sequentially.
- Multiple production replicas would require distributed job leasing or a message broker.
- Permanently failing callbacks need production monitoring and dead-letter handling.
- Consumer dispatch recovery after an interrupted batch requires operator reconciliation.
- SQLite stores employee data and decrypted final results without application-level at-rest encryption.

This is a learning and demonstration project, not a production-ready employee data platform.

## Repository Structure

```text
WebhookDemo/
├── ApiGateway/
├── EmployeeManagement.API/
├── Notification.API/
├── Webhook.Shared/
├── WebhookDemo.Tools/
├── WebhookDemo.Tests/
├── postman/
├── WebhookDemo.slnx
├── README.md
└── .gitignore
```

## Future Improvements

- Introduce RabbitMQ or Azure Service Bus.
- Add distributed job processing and worker scaling.
- Implement dead-letter queues and operational monitoring.
- Add centralized logging and distributed tracing.
- Introduce production identity-provider integration.
- Add deployment automation and CI/CD pipelines.
- Improve database migration and backup strategies.

## Author

**Denish Murawala**

GitHub: https://github.com/denish178

Repository: https://github.com/denish178/WebHookDemoProject

---

**Project:** Secure Asynchronous Employee Webhook Processing  
**Framework:** .NET 11  
**Testing:** 63 automated tests passed  
**Status:** Merged into main branch
