# KKChatAPI

.NET Web API & SignalR backend for **KKChat** — a WhatsApp-style real-time messaging app.

## Tech Stack
- ASP.NET Core (`net5.0`)
- SignalR (`/hubs/chatHub`)
- SQL Server (Dapper & Entity Framework Core)
- JWT Authentication & Swagger UI

## Configuration
Update `KKChat_API/appsettings.json` with your local/target SQL Server connection string and JWT secret before running.

## Build & Run
```bash
dotnet build KKChat_API.sln
dotnet run --project KKChat_API/KKChat_API.csproj
```

## Status
Initial setup completed. Feature planning and implementation in progress.
