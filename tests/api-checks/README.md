# API checks

PowerShell scripts that call the **running API** (LocalDB) and check the business rules end to end. They cover what unit tests can't:
- rules that live in handlers, Identity, or between modules (events through the outbox and inbox)
- concurrency (12 parallel enrollments)

Each script prints a PASS/FAIL table and ends with `N passed, M failed`.

## Run them all

Stop your own API first (port 5277 must be free), then from the repository root:

```powershell
./tests/api-checks/Run-ApiChecks.ps1
```

It builds, starts the API, runs every script, and stops the API. It starts the API twice, because `phase4-billing` needs a 15-second payment window to see invoices expire. Run one group with `-Only`, for example `-Only phase3`.

## Run one script

Start the API yourself, then run the script:

```powershell
dotnet run --project src/Bootstrapper/CourseHub.Api --launch-profile http
./tests/api-checks/phase2-courses.ps1
```

For `phase4-billing.ps1`, start the API with `$env:Billing__PaymentTimeout='00:00:15'; $env:Billing__ExpiryCheckInterval='00:00:02'`.

## Scripts

| Script | Checks |
|---|---|
| `phase1-users.ps1` | register, login, profile, promote to instructor (USR-01 … USR-06) |
| `phase1-login.ps1` | login response shape, wrong email, lockout after 5 wrong passwords |
| `phase1-error-shape.ps1` | every error has `code`, `traceId`, `instance`; 400 has camelCase `errors` |
| `phase2-courses.ps1` | create, publish, edit, ownership, catalog visibility (CRS-01 … CRS-09) |
| `phase3-enrollment.ps1` | enroll, waitlist, cancel and promotion, 12 parallel requests (ENR-01 … ENR-07) |
| `phase3_5-messaging.ps1` | outbox and inbox: same transaction, idempotent delivery, retries of a broken message |
| `phase4-billing.ps1` | the Billing ↔ Enrollment interaction (BIL-01 … BIL-11) |
| `phase5-notifications.ps1` | confirmation and cancellation messages, with their reasons, and the log (NTF-01 … NTF-04) |
| `phase6-http-scenario.ps1` | runs `src/Bootstrapper/CourseHub.Api/CourseHub.Api.http` as written, with `run-http-file.ps1` |

Some scripts read or change rows directly with `sqlcmd`, for example to move a payment date back 15 days.

They only create new data with unique emails, so they can run many times on the same database.
