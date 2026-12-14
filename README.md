# WebhookPro

A learning project for building a reliable webhook delivery system using ASP.NET Core / .NET 11. The project currently contains an employee event publisher, a webhook receiver, and a small HMAC-SHA256 demonstration.

Project status: Work in progress. This repository is a learning/demo project and is not production-ready yet.

## Repository

GitHub – WebHookDemoProject

## Current project structure

WebhookDemo/
├── EmployeeManagement.API/       # Publishes employee-created events
│   ├── Controllers/
│   ├── Models/
│   ├── Security/                 # Webhook signature helper
│   └── Services/                 # Webhook delivery service
├── Notification.API/             # Receives employee webhook events
│   ├── Controllers/
│   ├── Models/
│   └── Services/                 # Replay protection
└── HmacDemo/                     # Standalone HMAC-SHA256 learning demo

## How the current demo works

1. A client sends an employee creation request to EmployeeManagement.API.
2. The sender creates an EmployeeCreated event containing employee details and an event ID.
3. The sender signs the payload using HMAC-SHA256 and sends it to Notification.API.
4. The receiver validates the signature and timestamp.
5. The receiver prevents duplicate event processing using in-memory replay protection.

## Technologies

- C#
- .NET 11 / ASP.NET Core Web API
- HTTP and JSON
- HMAC-SHA256
- Git and GitHub

## Prerequisites

- .NET 11 SDK
- PowerShell or a terminal
- Git
- Postman (optional, for API testing)

Check your installed SDK:

dotnet --version

## Run locally

Open three terminal windows from the repository root.

1. Start the webhook receiver

cd Notification.API
dotnet run --urls http://localhost:5002

2. Start the event publisher

cd EmployeeManagement.API
dotnet run --urls http://localhost:5001

3. Send an employee creation request using Postman:

Method: POST
URL: http://localhost:5001/api/employees
Header: Content-Type: application/json

Body (raw JSON):

{
  "name": "Rahul Sharma",
  "department": "IT"
}

The publisher should return a response indicating that the employee was created and the webhook was sent. Check the Notification.API terminal for the received event details.

The current demo does not persist employees to a database.

## HMAC-SHA256 demonstration

The HmacDemo console application demonstrates basic HMAC-SHA256 signature generation.

Run it with:

cd HmacDemo
dotnet run

HMAC provides message authentication and integrity; it does not encrypt the payload.

## Configuration and secrets

The sender and receiver use the same development webhook secret through .NET User Secrets.

Initialize User Secrets for each API project (if not already initialized):

dotnet user-secrets init --project .\EmployeeManagement.API
dotnet user-secrets init --project .\Notification.API

Set the same securely generated Base64-encoded secret for both projects under the configuration key Webhook:Secret.

Do not commit secret values, API keys, passwords, or production credentials to Git.

## Roadmap

Planned development includes:

- Automated unit and integration tests
- Improved error handling
- Postman collection and manual testing documentation
- README and project documentation improvements

These are planned improvements and should not be considered implemented until they are added and tested.

## Contributing / Development

This is currently a personal learning project. Issues and suggestions are welcome.

## License

No license has been added yet. Unless a license is added, standard copyright applies and reuse is not automatically granted.
