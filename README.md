# WebhookPro

A learning project demonstrating a secure and reliable webhook delivery system using **ASP.NET Core and .NET 11**.

The project consists of an Employee Management API that publishes employee-created events and a Notification API that receives and validates webhook events.

## Repository

GitHub: [WebHookDemoProject](https://github.com/denish178/WebHookDemoProject)

## Architecture

The project contains two independent APIs:

- **EmployeeManagement.API** – Creates employee events and sends webhooks.
- **Notification.API** – Receives webhook events, validates their authenticity, and prevents duplicate event processing.

### Project Structure

```text
WebhookDemo/
├── EmployeeManagement.API/
│   ├── Controllers/
│   ├── Models/
│   ├── Security/
│   │   └── WebhookSignatureGenerator.cs
│   ├── Services/
│   │   └── WebhookService.cs
│   └── Program.cs
│
├── Notification.API/
│   ├── Controllers/
│   ├── Models/
│   ├── Services/
│   │   └── ProcessedEventStore.cs
│   └── Program.cs
│
└── WebhookDemo.Tests/
    ├── UnitTests/
    ├── IntegrationTests/
    └── Program.cs
```

## How It Works

1. A client sends an employee creation request to `EmployeeManagement.API`.
2. The sender creates an `EmployeeCreated` event containing employee details and a unique event ID.
3. The sender serializes the payload and generates an HMAC-SHA256 signature.
4. The webhook is sent to `Notification.API` with timestamp and signature headers.
5. The receiver validates the timestamp and webhook signature.
6. The receiver checks whether the event has already been processed.
7. Valid events are accepted, while invalid or duplicate events are rejected.

## Technologies

- C#
- .NET 11
- ASP.NET Core Web API
- HTTP and JSON
- HMAC-SHA256
- xUnit
- ASP.NET Core Integration Testing
- RichardSzalay.MockHttp
- Git and GitHub

## Security Features

### HMAC-SHA256 Authentication

- Generates an HMAC-SHA256 signature for webhook payloads.
- Uses a shared secret between sender and receiver.
- Sends the signature through the `X-Webhook-Signature` header.
- Uses the `X-Webhook-Timestamp` header to validate request freshness.
- Uses constant-time signature comparison.

### Timestamp Validation

The receiver rejects requests with invalid or expired timestamps.

The current implementation accepts timestamps within a 5-minute window.

### Duplicate Event Protection

- Uses a unique event ID to identify webhook events.
- Maintains an in-memory collection of processed event IDs.
- Rejects duplicate events with HTTP 409 Conflict.

## Error Handling

Both APIs include error handling for common webhook delivery and validation failures.

| Scenario | HTTP Status |
|---|---:|
| Missing or invalid signature | 401 Unauthorized |
| Invalid or empty payload | 400 Bad Request |
| Duplicate event | 409 Conflict |
| Webhook delivery failure | 503 Service Unavailable |
| Webhook request timeout | 504 Gateway Timeout |
| Unexpected receiver error | 500 Internal Server Error |

The sender also logs network errors, HTTP failures, and timeout exceptions.

## Prerequisites

- .NET 11 SDK
- PowerShell or terminal
- Git
- Postman (optional)

Check your installed SDK:

```powershell
dotnet --version
```

## Configuration and Secrets

Both APIs use the same Base64-encoded webhook secret.

Initialize User Secrets for both projects:

```powershell
dotnet user-secrets init --project .\EmployeeManagement.API
dotnet user-secrets init --project .\Notification.API
```

Set the same securely generated Base64-encoded secret for both projects:

```powershell
dotnet user-secrets set "Webhook:Secret" "<YOUR_BASE64_SECRET>" --project .\EmployeeManagement.API

dotnet user-secrets set "Webhook:Secret" "<YOUR_BASE64_SECRET>" --project .\Notification.API
```

Never commit secret values, passwords, API keys, or production credentials to Git.

## Run Locally

Open two separate terminal windows from the repository root.

### 1. Start Notification API

```powershell
cd Notification.API
dotnet run --urls http://localhost:5123
```

The receiver will be available at:

`http://localhost:5123`

### 2. Start Employee Management API

```powershell
cd EmployeeManagement.API
dotnet run --urls http://localhost:5086
```

The sender will be available at:

`http://localhost:5086`

### 3. Send an Employee Creation Request

Use Postman or another HTTP client.

**Method:** POST

**URL:**

`http://localhost:5086/api/employees`

**Header:**

`Content-Type: application/json`

**Request Body:**

```json
{
  "name": "Rahul Sharma",
  "department": "IT"
}
```

On successful delivery, the sender returns a response indicating that the employee was created and the webhook was sent.

Check the Notification API terminal to see the received event details.

**Note:** This is a learning/demo project. Employee data and processed event IDs are not persisted in a database.

## Automated Testing

The project includes unit tests and integration tests using xUnit.

### Test Coverage

| Test Area | Tests |
|---|---:|
| ProcessedEventStore | 3 |
| WebhookSignatureGenerator | 4 |
| Notification API Integration | 8 |
| Employee Management API Integration | 4 |
| **Total** | **19** |

The tests cover:

- Event duplicate detection.
- HMAC signature generation.
- Invalid signatures and timestamps.
- Empty and invalid JSON payloads.
- Successful webhook reception.
- Duplicate webhook requests.
- Sender delivery failures.
- Timeout handling.
- Signature and timestamp header presence.

### Run Automated Tests

From the repository root:

```powershell
dotnet test .\WebhookDemo.Tests\WebhookDemo.Tests.csproj
```

### Build the Projects

```powershell
dotnet build .\WebhookDemo.Tests\WebhookDemo.Tests.csproj
```

The test project references both API projects, so this command builds all three projects.

## Current Limitations

- No database or persistent storage.
- Processed event IDs are stored in memory and are lost when the receiver restarts.
- No automatic retry mechanism or persistent webhook queue.
- The project is intended for learning and demonstration, not production deployment.

## Future Improvements

- Implement webhook retry policies with exponential backoff.
- Add persistent event storage.
- Introduce structured logging.
- Add a Postman collection.
- Explore background webhook processing.

## Contributing

This is a personal learning project. Suggestions and improvements are welcome.

## License

No license has been added yet. Standard copyright applies, and reuse is not automatically granted.