# ClaimsDesk: Architecture

## 1. Summary

One ASP.NET Core application serves a JSON API and the built React app. One PostgreSQL database. Two containers in total.

## 2. Tech stack

| Area | Choice | Why |
|---|---|---|
| Backend | C# on .NET 10, ASP.NET Core minimal APIs | Long-term support release, supported until November 2028 |
| Data | PostgreSQL 17, EF Core 10 | Exact decimals, strong constraints, runs natively on Mac and Linux |
| Sign-in | ASP.NET Core Identity with cookies | Built in and well tested |
| Frontend | React, TypeScript in strict mode, Vite | Widely used and quick to build |
| Server data | TanStack Query | Caching, loading and error states |
| Routing | React Router | Filters in the URL |
| API types | openapi-typescript, openapi-fetch | Frontend types and calls come from the backend, so they can't drift |
| Styles | CSS Modules with the DESIGN.md tokens | No component library needed |
| Column names | EFCore.NamingConventions | snake_case in PostgreSQL without naming each column |
| Tests | xUnit, Testcontainers, Vitest, Playwright, axe | Real database in tests |

Exact versions are pinned when the project is set up.

## 3. Structure and data flow

```mermaid
flowchart LR
  U[Browser: React] -->|JSON, cookie| E[Endpoints]
  E --> S[Feature services]
  S --> M[Domain rules]
  S --> D[(PostgreSQL)]
```

- **Endpoints** bind input, check the policy and return results.
- **Services** own transactions, ownership checks and history events.
- **Domain** holds the status and payment rules with no database or web code.

## 4. Folder structure

```text
src/
  ClaimsDesk.Api/
    Domain/            Claim, Payment, rules
    Features/          Auth, Claims, Payments, Policies, Overview, Users
    Data/              DbContext, configuration, migrations, seed
    Infrastructure/    errors, security headers, health
  web/
    src/api/           client and generated types
    src/components/    shared components
    src/features/      one folder per screen area
    src/styles/        tokens
tests/
  ClaimsDesk.UnitTests/
  ClaimsDesk.ApiTests/
  e2e/
```

One backend project is enough. Folders keep the layers apart; more projects would add ceremony.

## 5. Database interaction

- EF Core with explicit configuration. No repository layer on top of it.
- Reads use projections without change tracking.
- Claims use PostgreSQL's row version for edit conflicts.
- A payment request locks its claim row, checks coverage, then saves, all in one transaction. This prevents two requests from both passing the check. Settle, deny and payment decisions lock the same row.

## 6. Authentication and authorization

- A `Secure`, `HttpOnly`, `SameSite=Strict` cookie. It lasts 30 minutes from last use and 8 hours at most.
- Account locks for 15 minutes after 5 failed attempts.
- The account and its security stamp are checked on every request, so deactivation, a new role or a new password takes effect at once.
- Signing out also ends the session on the server, so a copied cookie stops working.
- Each endpoint names a policy. The default is to deny.
- Ownership (assigned adjuster, not the requester) is checked in services.
- The frontend hides unavailable actions for convenience only.

## 7. API

JSON under `/api/v1`, described by OpenAPI. Details are in API.md.

## 8. External services

None.

## 9. Configuration

| Variable | Required | Purpose |
|---|---|---|
| `ConnectionStrings__Default` | Yes | Database connection |
| `Seed__DemoData` | No | Default false; loads demo data into an empty database |
| `Seed__DemoPassword` | With demo data | Password for demo users |
| `Cookies__AllowInsecure` | No | Default false; true only for local HTTP |
| `DataProtection__KeysPath` | No | Folder for the keys that protect cookies. Without it, a restart signs everyone out. Keep it private: the keys are not encrypted |
| `RateLimits__SignInPerMinute`, `RateLimits__RequestsPerMinute` | No | Default 10 per address and 300 per user |
| `ASPNETCORE_ENVIRONMENT` | No | Standard setting |

The demo password has no default, and the app refuses to seed without one. The frontend has no secrets.

## 10. Error handling

Expected failures are typed results mapped to Problem Details responses. One handler catches the rest, logs a trace ID and returns a plain 500. The frontend maps error codes to messages in one place.

## 11. Security boundaries

| Boundary | Control |
|---|---|
| Browser to API | Cookie, antiforgery header, input validation, security headers |
| API to database | Parameterised queries, an app account that cannot change the schema |
| Roles | Server-side policies and ownership checks |
| Logs | No passwords, cookies, notes or payee names |

The API and frontend share one origin, so CORS stays off.

## 12. Testing

- Unit: every allowed and refused status change, limits and coverage.
- API: against real PostgreSQL, including the permission table and simultaneous payments.
- Frontend: forms, formatters and error mapping.
- Browser: the four journeys.
- A deeper external suite lives in the separate `claimsdesk-test-automation` project.

## 13. Deployment

A multi-stage Dockerfile builds the frontend and API into one image that runs as a non-root user. Migrations run as a separate step with their own database account before the app starts. CI builds, tests, scans dependencies and publishes a versioned image.

## 14. Later, not now

File storage, email, single sign-on, background jobs and hosting choices.
