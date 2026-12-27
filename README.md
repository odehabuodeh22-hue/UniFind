# UniFind

[العربية بالأسفل](#بالعربي)

A lost-and-found web app for university campuses. Students report lost or found items, the system suggests matches, and ownership is verified with a secret question before a private chat opens. The interface is in Arabic (RTL).

## Features

- Sign-up restricted to university email, confirmed with a one-time code
- Automatic matching between lost and found reports
- Secret-question ownership verification with attempt lockout
- Real-time chat (SignalR) with delivery and read status
- Admin dashboard with moderation and an audit log
- Data export and account deletion

## Security

Argon2 password hashing, anti-forgery tokens on all form posts, rate limiting, strict cookies, and server-side image re-encoding (which strips metadata).

## Tech stack

ASP.NET Core MVC (.NET 11), Entity Framework Core, SQL Server, SignalR, Redis (optional in development), Tailwind CSS, xUnit.

## Getting started

Requirements: .NET 11 SDK and SQL Server (LocalDB on Windows).

```bash
dotnet dev-certs https --trust
dotnet run --project UniFind --launch-profile https
```

Open https://localhost:7180. In Development the database is created and seeded on first run.

On macOS or Linux, point the app at your own SQL Server:

```bash
export ConnectionStrings__UniFindDb="Server=localhost;Database=UniFind;User Id=sa;Password=<your password>;TrustServerCertificate=True"
```

Without SMTP settings, verification codes are printed to the console in Development.

### Demo accounts (Development only)

| Role | Email | Password |
|---|---|---|
| Admin | admin@zu.edu.jo | Admin@12345 |
| Student | 202210450@zu.edu.jo | Student@123 |
| Student | 202210777@zu.edu.jo | Student@123 |

## Tests

```bash
dotnet test
```

Tests use in-memory SQLite, so SQL Server locking behaviour is not covered.

To rebuild the styles: `cd UniFind && npm ci && npm run build:css`

Deployment notes: [UniFind/PRODUCTION_READINESS.md](UniFind/PRODUCTION_READINESS.md)

## بالعربي

منصة للمفقودات داخل الحرم الجامعي: يبلّغ الطالب عن غرض مفقود أو موجود، ويقترح النظام التطابقات، ثم يتحقق من الملكية بسؤال سري قبل فتح محادثة خاصة.
