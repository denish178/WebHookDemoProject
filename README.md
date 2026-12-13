WebhookPro
A learning project for building a reliable webhook delivery system using ASP.NET Core / .NET 11. The project currently contains an employee event publisher, a webhook receiver, and a small HMAC-SHA256 demonstration. It will be evolved incrementally toward a production-oriented webhook platform.
Project status: Work in progress. This repository is a learning/demo project and is not production-ready yet.

Repository
GitHub – WebHookDemoProject
Current project structure
WebhookDemo/
├── EmployeeManagement.API/       # Publishes employee-created events
│   ├── Controllers/
│   ├── Models/
│   ├── Security/                 # Webhook signature helper
│   └── Services/                 # Webhook delivery service
├── Notification.API/             # Receives employee webhook events
│   ├── Controllers/
│   └── Models/
└── HmacDemo/                     # Standalone HMAC-SHA256 learning demo
How the current demo works
1. A client sends an employee creation request to EmployeeManagement.API.
2. The sender creates an EmployeeCreated event containing employee details and an event ID.
3. The sender sends the event as an HTTP POST request to Notification.API.
4. The receiver accepts the webhook request and displays the received event information.
5. HmacDemo demonstrates how an HMAC-SHA256 signature is generated from a shared secret and a payload.
High-level flow
Client
  |
  | POST /api/employees
  v
EmployeeManagement.API
  |
  | EmployeeCreated event (HTTP POST)
  v
Notification.API
  |
  v
Webhook received
Technologies
- C#
- .NET 11 / ASP.NET Core Web API
- HTTP and JSON
- HMAC-SHA256 concepts
- Git and GitHub
Prerequisites
- .NET 11 SDK
- PowerShell or a terminal
- Git
- Postman or another HTTP client (optional, for API testing)
Check your installed SDK:
dotnet --version
Run locally
Open three terminal windows from the repository root.
1. Start the webhook receiver
cd Notification.API
dotnet run --urls http://localhost:5002
2. Start the event publisher
cd EmployeeManagement.API
dotnet run --urls http://localhost:5001
3. Send an employee creation request
Send this request using Postman:

Method: POST
URL: http://localhost:5001/api/employees
Header: Content-Type: application/json

Body (raw JSON):
{
  "name": "Rahul Sharma",
  "department": "IT"
}
The publisher should return a response indicating that the employee was created and the webhook was sent. Check the Notification.API terminal for the received event details.
The current demo uses an in-memory/hardcoded employee ID and does not yet persist employees to a database.

HMAC-SHA256 demonstration
The HmacDemo console application demonstrates the basic HMAC-SHA256 process:
- Convert a shared secret and payload into bytes.
- Generate an HMAC-SHA256 hash.
- Encode the result as a hexadecimal signature.
- Change the payload or secret and observe that the signature changes.
Run it with:
cd HmacDemo
dotnet run
Security note: HMAC provides message authentication and integrity; it does not encrypt the payload. A real webhook receiver must verify the signature against the exact request-body bytes using a constant-time comparison. Timestamp validation and replay protection are also needed.
Configuration and secrets
The sender and receiver use the same development webhook secret through .NET User Secrets. User Secrets are intended for local development and are not encrypted storage.

Initialize User Secrets for each API project (if not already initialized):
dotnet user-secrets init --project .\EmployeeManagement.API
dotnet user-secrets init --project .\Notification.API
Set the same securely generated Base64-encoded secret for both projects under the configuration key Webhook:Secret. Do not commit secret values, API keys, passwords, or production credentials to Git.

For production, use a managed secret store such as Azure Key Vault and enforce HTTPS.
Roadmap
Planned development includes:
- HMAC-SHA256 signature generation and receiver-side verification
- Timestamp validation and replay-attack protection
- SQL Server and Entity Framework Core persistence
- Webhook subscriptions and event filtering
- Transactional Outbox pattern
- RabbitMQ and background delivery workers
- Retry policies, delivery history, and dead-letter handling
- Idempotency and manual event replay
- Rate limiting, observability, and automated tests
- Docker-based local setup and CI/CD
- Redis and cloud deployment
These are planned improvements and should not be considered implemented until they are added and tested in the repository.
Contributing / Development
This is currently a personal learning project. Issues and suggestions are welcome.
License
No license has been added yet. Unless a license is added, standard copyright applies and reuse is not automatically granted.
