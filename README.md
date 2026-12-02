# CourseHub — Modular Monolith + Vertical Slice Architecture

A course-platform backend (.NET 11, ASP.NET Core Minimal APIs) built as a **modular monolith**.
Each module is organised in **vertical slices**, and modules talk to each other only through their `*.Contracts`:
- **queries**, such as `ICoursesApi`
- **integration events**, delivered reliably with an **outbox + inbox**

## Modules

| Module | What it owns | Talks to others |
|---|---|---|
| Users | Registration, login (Identity bearer tokens), profiles, roles | `IUsersApi` for others to query |
| Courses | Courses: draft → published, price, capacity | `ICoursesApi`; publishes `CourseCapacityChanged` |
| Enrollment | Seats, enrollments, FIFO waitlist | Publishes `EnrollmentCreated/Confirmed/Cancelled`; consumes Courses and Billing events |
| Billing | Invoices, fake payments, 30-min expiry, 14-day refunds | Publishes `PaymentSucceeded/Failed/Expired`, `RefundCompleted`; consumes Enrollment events |
| Notifications | Confirmation and cancellation messages (fake sender) and their log | Consumes `EnrollmentConfirmed`, `EnrollmentCancelled` |

Event flow:

```
Courses     ──CourseCapacityChanged──▶ Enrollment     sync seats + promote waitlist
Enrollment  ──EnrollmentCreated──────▶ Billing        create the invoice (price from ICoursesApi)
Enrollment  ──EnrollmentCancelled────▶ Billing        cancel the invoice if unpaid
Billing     ──PaymentSucceeded───────▶ Enrollment     confirm
Billing     ──PaymentFailed/Expired──▶ Enrollment     cancel + promote waitlist
Billing     ──RefundCompleted────────▶ Enrollment     cancel + promote waitlist
Enrollment  ──EnrollmentConfirmed────▶ Notifications  send + log a message
Enrollment  ──EnrollmentCancelled────▶ Notifications  send + log a message with the reason (cancelled / refunded / payment failed / expired)
```

## Requirements

- .NET SDK 11.0.100
- SQL Server LocalDB `(localdb)\MSSQLLocalDB`, with Windows authentication. Each module creates its own schema in the `CourseHub` database.

## Run

From this folder:

```powershell
dotnet tool restore
dotnet run --project src/Bootstrapper/CourseHub.Api --launch-profile http
```

- **Migrations:** in Development every module applies its own migrations on startup.
- **API reference (Scalar):** http://localhost:5277/scalar
- **Seeded instructor:** `instructor@coursehub.local` / `Instructor#2026`. This is a Development-only account (`appsettings.Development.json`).

**Shorter payment window for testing** (by default an invoice expires after 30 minutes):

```powershell
$env:Billing__PaymentTimeout = '00:00:30'; $env:Billing__ExpiryCheckInterval = '00:00:02'
dotnet run --project src/Bootstrapper/CourseHub.Api --launch-profile http
```

## Try the whole scenario

Open `src/Bootstrapper/CourseHub.Api/CourseHub.Api.http` in Visual Studio (or VS Code with REST Client) and send the requests in order:

1. Register, then publish a course.
2. Enroll. An invoice is created.
3. Pay. The enrollment becomes Confirmed and a message is logged.
4. Refund.

Change `@run` before each full run. The steps marked "wait ~2 s" depend on events between modules, which are delivered in the background.

## Tests

```powershell
dotnet test
```

- `tests/CourseHub.UnitTests`: domain unit tests. Each test names its rule ID from `docs/Requirements.md` (for example `// ENR-04`).
- `tests/CourseHub.ArchitectureTests`: module boundaries and messaging rules:
  - modules reference only each other's Contracts
  - only the registration class is public
  - every outbox has its interceptor
- `tests/api-checks`: PowerShell scripts that run against the real API and database. They cover events between modules, concurrency and the `.http` scenario. Run them all, with your own API stopped:

  ```powershell
  ./tests/api-checks/Run-ApiChecks.ps1
  ```

## Documentation

- `docs/Requirements.md`: business rules with IDs
- `docs/Architecture.md`: solution layout, dependency rules, messaging
- `docs/Conventions.md`: slice shape, errors, API and test rules
- `docs/Phases.md`: how the project was built, phase by phase, with what was verified
