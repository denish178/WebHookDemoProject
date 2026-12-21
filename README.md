# WebhookDemo: Ocelot Gateway and secure asynchronous employee processing

Three ASP.NET Core **.NET 11** applications demonstrate Ocelot routing, encrypted requests, immediate acceptance, background processing and authenticated callbacks. `ApiGateway` is the Postman entry point. `Notification.API` is the **Consumer**, and `EmployeeManagement.API` is the **Provider**.

## Quick start

Prerequisites: .NET 11 SDK, Git, and optionally Postman. No external database server is needed; both APIs use EF Core with SQLite.

Run these commands from the repository root:

```sh
dotnet restore WebhookDemo.slnx
dotnet run --project WebhookDemo.Tools -- setup
dotnet run --project WebhookDemo.Tools -- postman
```

`setup` generates three independent random 32-byte keys and saves matching values in both APIs' local **.NET user-secrets** stores. The Gateway receives only the JWT key and issuer; it does not receive payload encryption or HMAC keys. Running it again preserves the Consumer's valid keys and synchronizes the Provider and Gateway. Stop all three applications before running setup. No secret keys are written into the repository. Environment variables override user-secrets.

Start the Gateway and each API in a separate terminal:

```sh
# Terminal 1: Gateway, the shared entry point for Postman and service traffic.
dotnet run --project ApiGateway --launch-profile http
```

```sh
# Terminal 2: Consumer, accepts employee batches and Provider callbacks.
dotnet run --project Notification.API --launch-profile http
```

```sh
# Terminal 3: Provider, accepts encrypted requests and processes its persistent queue.
dotnet run --project EmployeeManagement.API --launch-profile http
```

The local URLs are `http://localhost:7000` (Gateway), `http://localhost:5123` (Consumer) and `http://localhost:5086` (Provider). Postman uses `http://localhost:7000/consumer`; Provider diagnostics use `http://localhost:7000/provider`.

## Ocelot Gateway routing

```mermaid
sequenceDiagram
    participant P as Postman
    participant G as Ocelot Gateway :7000
    participant C as Notification.API :5123
    participant E as EmployeeManagement.API :5086
    P->>G: Employee batch + client JWT
    G->>C: Forward authorized client request
    loop Each employee
        C->>G: Encrypted submission + HMAC + Provider JWT
        G->>E: Forward encrypted bytes and headers
        E-->>G: 202 Accepted + unique GUID
        G-->>C: Provider acknowledgement
    end
    C-->>G: Batch GUIDs and statuses
    G-->>P: 202 Accepted
    loop Background processing of each employee
        E->>G: Encrypted result + HMAC + callback JWT
        G->>C: Forward authenticated callback
        C-->>G: Persist final result; 200 OK
        G-->>E: Delivery acknowledgement
    end
    P->>G: GET persisted employee status
    G->>C: Forward status lookup
    C-->>G: Success or Failed with final JSON
    G-->>P: Persisted result
```

`ApiGateway/ocelot.json` defines explicit routes. The Gateway validates the JWT and the audience required by the selected route. The downstream API independently validates authentication, and continues to own HMAC verification, decryption, JSON validation and persistence. Ocelot forwards the encrypted body and `Authorization`, `X-Webhook-Timestamp`, and `X-Webhook-Signature` headers without transforming them.

| Upstream route on port 7000 | Method | Downstream API route | Required JWT audience |
|---|---|---|---|
| `/consumer/api/employees` | GET, POST | Consumer `/api/employees` | `notification-client` |
| `/consumer/api/employees/{requestId}` | GET | Consumer employee lookup | `notification-client` |
| `/consumer/api/employees/submissions/{submissionId}` | GET | Consumer submission lookup | `notification-client` |
| `/consumer/api/webhooks/employee` | POST | Consumer callback | `notification-callback` |
| `/provider/api/employees` | POST | Provider `/api/employees` | `employee-provider` |
| `/provider/api/employees/requests/{requestId}` | GET | Provider request diagnostics | `employee-provider` |

Query strings, downstream status codes and response bodies are forwarded. The Provider's 202 `Location` header is rewritten to its Gateway `/provider/...` route so clients can follow it. An unconfigured route returns 404. Missing/invalid JWTs return 401; the wrong route audience returns 403. An unavailable downstream service returns 502. Gateway timeouts use a 30-second default; the employee-batch route allows 1020 seconds to cover up to 100 sequential ten-second Provider acknowledgement timeouts. The APIs retain their ten-second service HTTP timeouts. A Gateway 502/503 or timeout does not prove that an employee was rejected; inspect persisted records before resubmitting.

The Gateway does not automatically retry POSTs or follow redirects. Its route configuration is included in build/publish output. After changing routing settings, restart the Gateway.

To override downstream addresses, edit the deployment copy of `ocelot.json` or use environment variables. Routes 0–3 target the Consumer and routes 4–5 target the Provider. For example, change each applicable `Routes__<index>__DownstreamHostAndPorts__0__Host` and `Routes__<index>__DownstreamHostAndPorts__0__Port`. `GlobalConfiguration__BaseUrl` sets the public Gateway URL. When changing its port, also update `Provider__BaseUrl`, `Processing__CallbackUrl`, and the Postman environment.

For local deployment, bind services to loopback as shown. In deployment, keep downstream ports private and expose the Gateway over HTTPS. The Gateway shares a symmetric JWT signing key for this demo; production should validate tokens using the public keys published by an established identity provider.

## Postman verification

1. Import `postman/WebhookDemo.postman_collection.json`.
2. Import the generated, Git-ignored `postman/local.environment.json` and select **WebhookDemo Local**.
3. Run the collection **in order** in Collection Runner, with **250 ms request delay**. Use one iteration.
4. The collection submits three employees, checks GUIDs and stored details, polls for callbacks, checks final JSON and Provider delivery, then verifies authentication, validation, Gateway pagination and unmapped-route handling.
5. Expected final outcome: two `Success` records and one `Failed` record. Department `Rejected` deliberately triggers the configurable simulated business failure.

Tokens expire after **15 minutes**. To refresh them, run the `postman` command again and re-import the environment. This local environment contains bearer tokens; do not commit or share it.

The callback polling loop runs only in Collection Runner/Newman. For individual **Send** requests, repeat the GET until final statuses appear. With the default single worker and two-second delay, three employees take roughly six seconds, plus callback delivery time.

Optional headless verification, with the Gateway and both APIs running:

```sh
npx --yes newman run postman/WebhookDemo.postman_collection.json \
  --environment postman/local.environment.json --delay-request 250 --bail
```

The `.http` files in each API provide commented manual examples. Generate a token for manual use with:

```sh
dotnet run --project WebhookDemo.Tools -- token
# For the Provider diagnostic GET:
dotnet run --project WebhookDemo.Tools -- token employee-provider
```

## Final project flow

1. Postman sends an array of 1–100 employee records to Gateway `POST /consumer/api/employees`, using a client JWT. Ocelot authenticates and forwards the request to the Consumer.
2. The Consumer validates the entire batch, reserves a durable `submissionId` per employee, serializes each employee, encrypts the JSON, signs the encrypted HTTP body with HMAC-SHA256, and attaches a service JWT.
3. The Consumer sends each encrypted submission through Gateway `/provider/api/employees`; Ocelot checks the Provider JWT audience and forwards to the Provider.
4. JWT middleware authenticates the request. The endpoint verifies timestamp/HMAC, decrypts the envelope, and validates the JSON and employee fields.
5. The Provider persists the job and immediately returns **HTTP 202 Accepted**, with its unique `requestId` GUID. It does not wait for simulated processing or callback delivery.
6. The Consumer stores that GUID against the employee in EF Core and changes `Submitting` to `Pending`.
7. A hosted background worker reads the Provider's durable queue and applies a simulated delay.
8. The Provider persists a final JSON result, encrypts it and generates a fresh timestamp, HMAC signature and callback JWT.
9. The Provider posts the result through Gateway `/consumer/api/webhooks/employee`; Ocelot checks the callback JWT audience and forwards to the Consumer callback endpoint.
10. The Consumer authenticates the callback, verifies its signature, decrypts it, and validates its JSON schema.
11. The Consumer matches `requestId`, `submissionId` and employee details with the original database record.
12. One atomic database update records the final JSON and `Success` or `Failed`. Identical redeliveries return 200; contradictory final results return 409.
13. The Postman collection and automated tests verify submissions, callbacks, correlations and persisted database records.

**Why reserve a submission first?** A callback can arrive before the original acceptance response is read. Its pre-existing `submissionId` allows safe correlation, and a later acknowledgement cannot overwrite a final status with `Pending`.

## Request and response examples

Postman `POST http://localhost:7000/consumer/api/employees`:

```http
Authorization: Bearer <client JWT>
Content-Type: application/json
```

```json
[
  { "name": "Amit Gupta", "department": "IT" },
  { "name": "Neha Sharma", "department": "HR" },
  { "name": "Raj Patel", "department": "Rejected" }
]
```

A 202 response contains `requests`, one database record per employee, including `submissionId`, `requestId`, `name`, `department`, `status`, timestamps and `finalResponseJson`. The status is normally `Pending`; an extremely fast callback may already have finalized it.

The Provider's individual 202 acknowledgement is:

```json
{
  "requestId": "f989c05f-403c-4f1b-a792-dc4ca408ed86",
  "submissionId": "2ac3c6ed-0ccb-4707-8896-f7d5e44195bd"
}
```

The decrypted final callback has this shape:

```json
{
  "requestId": "f989c05f-403c-4f1b-a792-dc4ca408ed86",
  "submissionId": "2ac3c6ed-0ccb-4707-8896-f7d5e44195bd",
  "employee": { "name": "Amit Gupta", "department": "IT" },
  "status": "Success",
  "message": "Employee processed successfully.",
  "processedAt": "2026-12-21T10:00:00Z"
}
```

The callback travels as an encrypted envelope. The Consumer stores its verified plaintext JSON in `finalResponseJson` for inspection; the SQLite files therefore contain employee data.

## Endpoints and outcomes

| API | Method and route | Authentication / purpose |
|---|---|---|
| Consumer | `POST /api/employees` | Client JWT; submit a batch |
| Consumer | `GET /api/employees?skip=0&take=100` | Client JWT; read persisted records, maximum 100 per page |
| Consumer | `GET /api/employees/{requestId}` | Client JWT; inspect one Provider GUID |
| Consumer | `GET /api/employees/submissions/{submissionId}` | Client JWT; inspect a submission even if its acknowledgement was lost |
| Consumer | `POST /api/webhooks/employee` | Callback JWT plus HMAC; receive encrypted final results |
| Provider | `POST /api/employees` | Provider JWT plus HMAC; accept an encrypted employee submission |
| Provider | `GET /api/employees/requests/{requestId}` | Provider JWT; inspect processing, callback attempts and delivery |

| Outcome | HTTP status / behavior |
|---|---|
| All employees acknowledged | Consumer 202, with an independent GUID for each employee |
| Provider unreachable, acknowledgement lost or invalid | Consumer 207; each affected record has `SubmissionUnknown` and an error |
| Missing/invalid/expired JWT or signature/timestamp | 401 |
| Valid JWT with insufficient endpoint permission | 403 |
| Invalid JSON, encryption envelope or employee fields | 400 |
| Encrypted payload over 64 KiB | 413 |
| Unknown callback submission or lookup GUID | 404 |
| Conflicting callback GUID, employee or final result | 409 |
| Identical callback redelivery | 200, without changing the saved final result |

A transport timeout does **not** prove business failure. `SubmissionUnknown` can still become `Success` or `Failed` if a later callback arrives. One failed submission does not prevent dispatching the remaining batch. Refreshing or resending the same Postman batch creates new submissions; it is not a client idempotency mechanism.

## Security and configuration

Both APIs read `Security:EncryptionKey`, `Security:HmacKey`, `Security:JwtKey` and `Security:Issuer`. The Gateway reads only `Security:JwtKey` and `Security:Issuer`. The API keys must be distinct Base64-encoded 32-byte values. Missing or malformed keys fail startup. Use `setup` for local development, or configure the corresponding environment variables:

```text
Security__EncryptionKey=<Base64 32-byte key>
Security__HmacKey=<different Base64 32-byte key>
Security__JwtKey=<different Base64 32-byte key>
Security__Issuer=WebhookDemo
```

- Encryption uses platform **AES-256-GCM**, a fresh 12-byte nonce, and a 16-byte authentication tag. Envelopes have Base64 `nonce`, `ciphertext` and `tag` properties.
- HMAC-SHA256 covers UTF-8 `timestamp + "." + audience + "."`, followed by the **exact encrypted HTTP body bytes**. The header is `X-Webhook-Signature: sha256=<lowercase hex>`. Do not reformat the body after signing it.
- `X-Webhook-Timestamp` contains Unix seconds. Timestamps must be within five minutes of the receiver's clock.
- JWT validation checks signature, HS256 algorithm, issuer, audience and expiry. Separate audience policies isolate client operations (`notification-client`), Provider submissions (`employee-provider`) and callbacks (`notification-callback`).
- Signature comparison uses `CryptographicOperations.FixedTimeEquals`. Authentication and HMAC validation precede decryption. Durable submission IDs and terminal database updates make replayed deliveries idempotent.
- Callback and Provider URLs come from operator configuration, and service HTTP clients do not follow redirects.
- The token helper is a **local demo issuer**. For deployment, use an established identity provider, appropriate service identities, HTTPS, access controls and a managed secret store. Local HTTP profiles are intended for loopback development.

Configuration defaults:

| Setting | Default |
|---|---|
| Consumer `ConnectionStrings:Notification` | `Data Source=notification.db` |
| Consumer `Provider:BaseUrl` | `http://localhost:7000/provider/` |
| Provider `ConnectionStrings:Provider` | `Data Source=provider.db` |
| Provider `Processing:CallbackUrl` | `http://localhost:7000/consumer/api/webhooks/employee` |
| Provider `Processing:DelayMilliseconds` | `2000`, configurable from 0 to 60000 |
| Provider `Processing:RejectedDepartment` | `Rejected` |

SQLite paths are relative to the API process's working directory. With the documented `dotnet run --project ...` commands, each database is created in its API directory. Files are Git-ignored. The initial schema is created automatically with `EnsureCreated`; schema changes require EF migrations or resetting the demo databases **after stopping the Gateway and both APIs**.

## Reliability and limits

- Provider jobs and final results survive restarts. Callback HTTP/network failures retry after 2, 4, 8, 16, 32 and then 60 seconds, with a fresh encrypted envelope and token each time.
- Retrying the **same service submissionId and same employee** returns its existing Provider GUID. Reusing that submissionId for a different employee returns 409.
- Final callback updates are atomic. Concurrent, duplicate and early callbacks are covered by tests.
- This demo runs **one Provider worker instance** and processes jobs sequentially. Multiple replicas require job leasing or a message broker. Permanently failing callbacks continue retrying; a production system needs monitoring and a dead-letter policy.
- The Consumer durably reserves submissions but dispatches them in its HTTP handler. If it stops before sending all reserved records, those `Submitting` records need operator reconciliation; there is no Consumer dispatch recovery worker. Postman disconnects do not cancel normal dispatch.
- Employee data and decrypted final results are stored in SQLite without application-level at-rest encryption. Protect the files and add retention controls for real employee data.

## Automated verification

```sh
dotnet build WebhookDemo.slnx --configuration Release
dotnet test WebhookDemo.Tests/WebhookDemo.Tests.csproj --configuration Release
```

Tests host **the real Ocelot Gateway and both API pipelines**, route their HTTP calls through ASP.NET Core TestServer, and use isolated real SQLite databases. They cover:

- Gateway routing of the complete batch/submission/callback flow, query-string preservation, audience isolation, unmapped routes and downstream service failure.
- Multiple employees, unique Provider GUIDs, initial Pending states and persisted Success/Failed results.
- Concurrent submissions and correct employee correlation.
- Missing/expired/wrong-issuer/wrong-audience JWTs and endpoint permissions.
- Missing/invalid signatures and timestamps, malformed envelopes/JSON, invalid schemas and oversized bodies.
- Unknown or mismatched callback GUIDs and employee details.
- Duplicate and concurrent contradictory callbacks; callbacks arriving before the acceptance response.
- Provider outage, lost acknowledgements, callback retries and recovery after Provider restart.

Implementation comments explain the numbered flow, cryptographic ordering, reservation race, atomic updates and durable retry behavior.

Framework references: [Ocelot setup](https://ocelot.readthedocs.io/en/latest/introduction/gettingstarted.html), [Ocelot authentication](https://ocelot.readthedocs.io/en/latest/features/authentication.html), [JWT bearer validation](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/configure-jwt-bearer-authentication), [hosted background services](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/host/hosted-services), and [EF Core SQLite](https://learn.microsoft.com/en-us/ef/core/providers/sqlite/).
