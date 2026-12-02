# Build phases

Arabic version: `../../Phases.txt`.

## Rules

- Work on **one phase at a time**. Do not start the next phase without the user's explicit approval.
- Each phase ends with: a successful `dotnet build`, its verification steps passed, and a short report to the user (what was done, what was verified, any open questions).
- Update the **Status** column below at the end of each phase.

| # | Phase | Status |
|---|---|---|
| 0 | Skeleton | Done (2026-11-27) |
| 1 | Users | Done (2026-11-27) |
| 2 | Courses | Done (2026-11-28) |
| 3 | Enrollment | Done (2026-11-28) |
| 3.5 | Reliable messaging (Outbox + Inbox) | Done (2026-11-29) |
| 4A | Billing on its own (no interaction) | Done (2026-11-30) |
| 4B | Billing ↔ other modules (interaction) | Done (2026-12-01) |
| 5 | Notifications | Done (2026-12-02) |
| 6 | Tests and finishing | Done (2026-12-02) |

## Phase 0 — Skeleton

**Goal:** a solution that builds and runs, with no business logic.

- Create `ModularMonolith_VerticalSliceArchitecture.slnx`, `Directory.Build.props`, `Directory.Packages.props`, `.gitignore`, `.editorconfig`.
- Create `CourseHub.Api` with OpenAPI + Scalar, and `appsettings.Development.json` with the LocalDB connection string.
- Create `CourseHub.Shared`, containing:
  - `Entity`, `AggregateRoot`, `Result`, `Error`.
  - `IEndpoint` with assembly scanning.
  - `IEventBus` (in-memory) and `IIntegrationEventHandler<T>`.
  - `ProblemDetails` mapping for `Result`.
- Create empty module and Contracts projects for all five modules, each with an `Add<X>Module` extension.
- Create an empty `CourseHub.ArchitectureTests` project with the dependency rules from `Architecture.md` §3.

**Verify:** `dotnet build` passes, `dotnet test` passes (architecture tests), the API runs, and `/scalar` opens.

**Result:**
- Build: 0 warnings, 0 errors.
- Tests: 21 architecture tests pass. A deliberate violation was confirmed to fail, then removed.
- Runtime: `/health` returns 200, `/openapi/v1.json` returns 200, and `/scalar` opens. Swagger UI was replaced by Scalar after review.
- Notes for later phases:
  - Route groups: `/users`, `/courses`, `/enrollments`, `/billing`, `/notifications`.
  - The built-in Minimal API validation (`AddValidation()`) was not registered in Phase 0. It was added in Phase 1.
  - Empty `Domain/`, `Features/` and `Infrastructure/` folders are not created until they hold code.

## Phase 1 — Users

- Identity with `ApplicationUser : IdentityUser<Guid>` and a `UsersDbContext` (schema `users`).
- Identity **services and bearer tokens**, but **not** `MapIdentityApi`: its `/register` can't take the full name and phone number or assign a role (decided with the user).
- Custom slices:
  - `Register` (USR-01…03, 05)
  - `Login`
  - `RefreshToken`
  - `GetMyProfile`
  - `UpdateMyProfile` (USR-05)
  - `PromoteToInstructor` (USR-06)
- Roles `Student` / `Instructor`, seeded by the migration. New users get `Student` (USR-03).
- Seed a development instructor (USR-04).
- Add `IUsersApi` in Contracts.
- Policies `StudentOnly` and `InstructorOnly`.
- First migration.

**Verify:** register, log in and get a token; log in as the seeded instructor; a student gets 403 on an instructor endpoint.

**Result:**
- Build: 0 warnings, 0 errors. Tests: 21 architecture tests pass.
- Database: 7 Identity tables plus `__EFMigrationsHistory` in schema `users`, with the `Student` and `Instructor` roles.
- 19 of 19 HTTP checks pass:
  - register returns 201; a duplicate email returns 409; invalid input returns 400 with field errors
  - login returns 200; a wrong password returns 401
  - `/users/me` returns 200 with a token and 401 without one
  - a profile update returns 204 and is persisted
  - a student calling the promote endpoint gets 403
  - the seeded instructor can log in
  - promote returns 204; promoting again returns 409; an unknown user returns 404
  - after a refresh, the promoted user's token carries the `Instructor` role
  - an invalid refresh token returns 401
- Scalar shows the 6 Users endpoints and a Bearer token field.
- Added to Shared:
  - `Auth/Roles`, `Auth/Policies`, `Auth/ClaimsPrincipalExtensions.GetUserId()`
  - `Handlers/IHandler` with `AddHandlersFrom(assembly)`
- Tooling: `dotnet-ef` 11.0.0 is installed as a local tool (`dotnet-tools.json`). Run `dotnet tool restore` after cloning.
- Development only: on startup the API applies the Users migrations and seeds `instructor@coursehub.local` (password in `appsettings.Development.json`).
- Each module calls `services.AddValidation()` in its own `Add<X>Module`, so the validation source generator sees that module's `Request` records.
- The architecture visibility test ignores the `*.Infrastructure.Migrations` namespace, because EF generates public migration classes.

**After review: unified error contract** (2026-11-28)
- One error shape for all non-2xx responses: `code` + `traceId` + `instance`, plus camelCase `errors` on 400. Framework errors are included.
- Identity password and email errors now appear as field errors.
- `/users/refresh` returns `Users.InvalidRefreshToken` instead of an empty 401.
- Every endpoint documents all its responses: `ProducesErrors(...)` per slice, and `WithStandardResponses()` adds 400/401/403/500.
- Verified:
  - 9 of 9 error-shape checks pass: validation, weak password, domain field error, 409, 401 wrong password, 401 no token, 403, 404 unknown route, 401 bad refresh token.
  - The 19 Phase 1 checks still pass.
  - OpenAPI lists, for example, 204/400/401/403/404/409/500 for promote, with codes in the descriptions.

## Phase 2 — Courses

- `Course` aggregate (CRS-01…CRS-04) and `CoursesDbContext` (schema `courses`).
- Slices: `CreateCourse`, `UpdateCourse` (price, capacity), `PublishCourse`, `GetMyCourses`, `GetPublishedCourses`, `GetCourse`.
- Ownership check (CRS-05) and published-only browsing (CRS-06).
- `ICoursesApi` in Contracts (used by Enrollment).

**Verify:** publishing without a price returns 409; publishing with a price succeeds; another instructor gets 403.

**Result:**
- `Course` aggregate holds every rule:
  - `Create`, `Update` and `Publish` with owner checks (CRS-05)
  - a price is required to publish, and a published course can't lose its price (CRS-03)
  - capacity is between 1 and 10,000 (CRS-04)
  - price is between 0.01 and 1,000,000, rounded to 2 decimals
  - `IsVisibleTo` (CRS-06)
  - `rowversion` for optimistic concurrency, which returns 409 `Courses.ConcurrencyConflict`
- Slices:
  - `POST /courses` (instructor)
  - `PUT /courses/{id}` (owner)
  - `POST /courses/{id}/publish` (owner)
  - `GET /courses/mine` (instructor)
  - `GET /courses` (public, paged, published only)
  - `GET /courses/{id}` (public; a draft returns 404 to everyone except its owner)
- First cross-module query: the catalog and course details show the instructor's name through `IUsersApi` (`Courses` → `Users.Contracts`).
- `ICoursesApi.GetCourseAsync` in Contracts returns id, title, instructor, price, capacity and published flag, for Enrollment and Billing.
- Added `ClaimsPrincipal.TryGetUserId()` to Shared, for anonymous-friendly endpoints.
- Database: `courses.Courses` plus its own `__EFMigrationsHistory`. Migrations are applied on startup in Development.
- Verified:
  - build has 0 warnings; 21 architecture tests pass
  - 23 of 23 Phase 2 HTTP checks pass: CRS-01…06, 401/403/404/409, the catalog, visibility, instructor names, and the OpenAPI responses for publish
  - regressions all pass: Phase 1 19 of 19, error shape 9 of 9, login 4 of 4
- Not verified over HTTP: the concurrency conflict (409 `Courses.ConcurrencyConflict`). It needs two simultaneous writes; it will be covered by tests in Phase 6.
- Decisions confirmed by the user and recorded as CRS-07, CRS-08 and CRS-09 in `Requirements.md`:
  - price greater than 0 (no free courses)
  - a published course can still be edited
  - the catalog is public

## Phase 3 — Enrollment

- `CourseSeats` aggregate per course, holding capacity, enrollments and the waitlist (ENR-01…ENR-06).
- Concurrency control with `rowversion` (ENR-02).
- Slices: `EnrollInCourse`, `CancelEnrollment`, `GetMyEnrollments`, `GetCourseStudents` (instructor only, ENR-07).
- Publish `EnrollmentCreated`, `EnrollmentConfirmed`, `EnrollmentCancelled`.

**Verify:**
- Fill the course; the next student is waitlisted.
- Cancel an enrollment; the first waitlisted student gets the seat.
- Parallel enroll requests never exceed capacity.

**Result:**
- `CourseSeats` aggregate (id = course id) holds the active `StudentEnrollment`s, the `WaitlistEntry` FIFO and the capacity. It enforces ENR-01 to ENR-05:
  - `Enroll` gives a seat or a waitlist position.
  - `Cancel` promotes from the waitlist.
  - `Confirm` is ready for Phase 4.
  - `LeaveWaitlist` and `ChangeCapacity`.
- The entity is named `StudentEnrollment`, because a class called `Enrollment` would clash with the `CourseHub.Enrollment` namespace.
- Concurrency (ENR-02):
  - every change updates the `CourseSeats` row (`SeatsTaken`, `Version`), so its `rowversion` detects parallel writes
  - `SeatsWriter` reloads and retries up to 8 times with jittered backoff
  - filtered unique indexes back up ENR-05 in the database
- Domain events (the first real use of `AggregateRoot.DomainEvents`) become integration events `EnrollmentCreated`, `EnrollmentConfirmed` and `EnrollmentCancelled`. They are published only after a successful save. Nobody consumes them yet; Billing will in Phase 4.
- First integration event between modules: Courses publishes `CourseCapacityChanged` when capacity changes, and Enrollment syncs its seats and promotes the waitlist.
- Slices:
  - `POST /enrollments` (student)
  - `POST /enrollments/{id}/cancel` (student)
  - `DELETE /enrollments/waitlist/{courseId}` (student; added so a waitlisted student can leave)
  - `GET /enrollments/mine` (student)
  - `GET /enrollments/courses/{courseId}/students` (owning instructor, ENR-07; names and contacts through `IUsersApi`)
- `ICoursesApi.GetCoursesAsync` (batch) was added.
- Database: `enrollment.CourseSeats`, `enrollment.Enrollments` and `enrollment.WaitlistEntries`.
- Verified:
  - build has 0 warnings; 21 architecture tests pass
  - 26 of 26 Phase 3 checks pass, **3 runs in a row**. They cover ENR-01…07, waitlist positions, promotion on cancel, promotion through `CourseCapacityChanged`, leaving the waitlist, and a **race of 12 parallel enrollments into capacity 3**: exactly 3 enrolled, 9 waitlisted, positions 1…9, SQL count 3, and no errors
  - regressions pass: Phase 1 19, error shape 9, login 4, Phase 2 23
- Found and fixed during verification: with only 3 retries, 4 of 12 racing requests failed with 409. Capacity was never exceeded, but those requests should have been waitlisted. With 8 retries and jitter, all 12 succeed.
- Known limitation: when capacity is lowered below the seats already taken, existing seats are kept (nobody is removed), and new enrollments go to the waitlist.

## Phase 3.5 — Reliable messaging (Outbox + Inbox)

**Why:** the in-memory event bus published after `SaveChanges`. If the process stopped, or a consumer failed, the event was lost (e.g. an enrollment without an invoice), and a consumer's failure failed the publisher's request. Billing (Phase 4) depends on events being reliable, so this phase comes first. Decided with the user on 2026-11-29.

**Flow:**
```
Module A: SaveChanges ─ one transaction ─ business rows + OutboxMessages (written by OutboxInterceptor from domain events)
OutboxProcessor<A> (background) ─ reads unprocessed OutboxMessages ─ copies each into the Inbox of every module that subscribes
InboxProcessor<B> (background) ─ reads unprocessed InboxMessages ─ runs B's IIntegrationEventHandler<T> ─ marks processed / retries
```

**Adds:**
- A new project `src/Shared/CourseHub.Shared.Infrastructure`, so `CourseHub.Shared` and the Contracts stay free of EF Core. It contains:
  - `OutboxMessage` / `InboxMessage` entities and `modelBuilder.AddOutboxAndInbox()` (tables live in each module's own schema)
  - `IDomainEventMapper<TContext>`: each module maps its domain events to its integration events
  - `OutboxInterceptor<TContext>` (EF `SaveChangesInterceptor`): turns domain events into outbox rows **in the same transaction**
  - `OutboxProcessor<TContext>` and `InboxProcessor<TContext>` (`BackgroundService`s), with retries, an attempts counter and a stored last error
  - `InboxWriter<TContext>`: delivery is idempotent (the inbox id is the outbox id, so a duplicate delivery is ignored)
  - `AddOutbox<TContext, TMapper>()` / `AddInbox<TContext>(assembly)` registration and `MessagingOptions` (polling interval, batch size, max attempts)
- `IHasDomainEvents` in Shared; `AggregateRoot` implements it.
- `Course` raises `CourseCapacityChangedDomainEvent`, and Courses maps it to `CourseCapacityChanged`.
- An Enrollment domain-event mapper.
- Tables `OutboxMessages` and `InboxMessages` in the `courses` and `enrollment` schemas (new migrations).
- An architecture test: every DbContext with an outbox has the `OutboxInterceptor` registered.

**Removes:**
- `IEventBus` and `InMemoryEventBus`, so modules can no longer publish directly and bypass the outbox. Their dispatch logic moves into `InboxProcessor`.
- `EnrollmentEventPublisher`. Its mapping moves into the Enrollment mapper, and publishing is done by the outbox.
- The direct `eventBus.PublishAsync(...)` call in `UpdateCourse`, replaced by a domain event raised inside `Course.Update`.
- The `IEventBus` registration in `AddSharedServices()`.
- The "no outbox" limitation in `Architecture.md` §4.

**Unchanged:** `IIntegrationEvent`, `IIntegrationEventHandler<T>`, the Contracts events, the handlers, `SeatsWriter`'s retry loop (it only stops publishing), and all endpoints.

**Trade-off:** consumers are now **eventually consistent**. For example, waitlist promotion after a capacity change happens about 1 second later, not inside the request.

**Verify:**
- build, and the architecture tests (including the new interceptor test)
- capacity change: the outbox row is processed, the Enrollment inbox row is processed, and the waitlist is promoted (after polling)
- duplicate delivery is ignored
- a failing handler is retried, and the error and attempts are stored
- all earlier checks still pass, including the 12-request race

**Result:**
- Build has 0 warnings. **23 architecture tests** pass (2 new):
  - `SharedInfrastructure_DependsOnlyOnShared`
  - `EveryDbContextWithAnOutbox_HasTheOutboxInterceptor`. To confirm it works, I removed the interceptor from Courses on purpose: the test failed with a clear message, and I restored it.
- 9 of 9 messaging checks pass:
  - `EnrollmentCreated` is written to `enrollment.OutboxMessages` and processed
  - a capacity change writes `CourseCapacityChanged` to `courses.OutboxMessages` in the same transaction, delivers it to `enrollment.InboxMessages` with the same id, the handler applies it, and both rows are marked processed
  - an outbox message re-sent on purpose still leaves only one inbox row (idempotent)
  - an injected broken message is retried exactly 5 times, stays unprocessed with its error stored, and gets no more attempts
- Regressions pass: Phase 1 19/19, error shape 9/9, login 4/4, Phase 2 23/23, and Phase 3 26/26 (twice, including the 12-request race). The Phase 3 script now polls for the waitlist promotion after a capacity change.
- Log note: EF Core logs the handled `PK_CourseSeats` conflicts from the race at Error level. They are expected and retried by `SeatsWriter`.

## Phase 4 — Billing (split in two, at the user's request)

Phase 4 is split so that **all the code that connects Billing to other modules is added in one separate step (4B)**. Comparing 4A with 4B then shows exactly what "interaction between modules" adds, and nothing else.

### Phase 4A — Billing on its own (no interaction)

**Goal:** a complete Billing module that knows **no other module**. It doesn't reference any other Contracts, publishes no integration events and handles none.

- `BillingDbContext` (schema `billing`) and its own migration.
- `Invoice` aggregate, with its own rules inside:
  - statuses: `Unpaid` → `Paid` → `Refunded`, or `Unpaid` → `Cancelled` / `Expired`
  - BIL-02: the amount is set once at creation; no operation changes it
  - `Pay`: success or failure (BIL-03), and every attempt is recorded
  - `Expire`: an invoice still unpaid after 30 minutes expires (BIL-04)
  - `Refund`: allowed within 14 days of payment only (BIL-05)
- `FakePaymentGateway` (BIL-07): the request chooses success or failure (`simulateFailure`).
- `PaymentTimeoutWorker` (a `BackgroundService`): every few seconds it expires overdue invoices. The timeout is configurable (`Billing:PaymentTimeout`, default 30 minutes).
- Slices:
  - `GET /billing/invoices/mine`
  - `GET /billing/invoices/{id}`
  - `POST /billing/invoices/{id}/pay`
  - `POST /billing/invoices/{id}/refund`
- **Temporary, development only:** `POST /billing/invoices` creates an invoice by hand (enrollment id, student id, amount), because nothing creates invoices yet. **It is removed in 4B**, where invoices come from enrollments.

**Verify:**
- create an invoice by hand, then pay it: success, and a failure
- paying twice, or paying someone else's invoice, is rejected
- a refund within 14 days works; after 14 days it returns 409 (BIL-05, tested by moving `PaidAt` back in SQL)
- with a short timeout setting, an unpaid invoice expires on its own (BIL-04)
- an architecture test confirms that Billing references no other module's Contracts

**Result:**
- Domain:
  - `Invoice` aggregate (`Domain/Invoice.cs`), with statuses `Unpaid`, `Paid`, `Failed`, `Expired`, `Cancelled` and `Refunded`
  - no operation changes the amount (BIL-02), `EnsurePayable` and `RecordPayment` (BIL-03), `Expire` (BIL-04), `Refund` with a 14-day window (BIL-05)
  - `PaymentAttempt` records every gateway call
  - `rowversion` guards against pay, expire and refund happening at the same moment
- Infrastructure:
  - `BillingDbContext` (schema `billing`): tables `Invoices` (unique `EnrollmentId`) and `PaymentAttempts`
  - `FakePaymentGateway` (BIL-07): `simulateFailure`, or `Billing:FakeGatewayDeclinesAll`
  - `PaymentTimeoutWorker` (`BackgroundService`, BIL-04)
  - `BillingOptions`: `PaymentTimeout` (30 min) and `ExpiryCheckInterval` (10 s)
- Slices:
  - `GET /billing/invoices/mine`
  - `GET /billing/invoices/{id}` (with its attempts)
  - `POST /billing/invoices/{id}/pay`: a declined payment returns 200 with `outcome: "Failed"`, because it is a normal result, not an error
  - `POST /billing/invoices/{id}/refund`
  - **temporary** `POST /billing/invoices` (Development only)
- Billing has no outbox, no inbox and no other module's Contracts. The new architecture test `Billing_IsStandalone_Phase4A` checks this; 4B removes it.
- Verified:
  - build has 0 warnings; 24 architecture tests pass
  - 18 of 18 Phase 4A checks pass, run with a 15-second payment window (2026-12-01, after the amount-change slice was removed at the user's request):
    - create, duplicate enrollment 409, validation 400, a student can't create
    - pay succeeds with a FAKE reference; paying twice 409; another student 404
    - refund 204, refund twice 409, refund after 15 days (moved in SQL) 409
    - a declined payment is recorded with the invoice amount; a failed invoice can't be paid
    - the worker expires an unpaid invoice; paying after the due time is refused, and the invoice expires
  - regressions pass: Phase 1 19, error shape 9, login 4, Phase 2 23, Phase 3 26, messaging 9
- Known limitation (fake gateway): the gateway is charged before the invoice is saved. If that save fails on a concurrency conflict, a real gateway would have charged once without a record; a real gateway would use the idempotency key passed to `ChargeAsync`.

### Phase 4B — Billing ↔ other modules (interaction)

**Goal:** connect Billing to Courses and Enrollment. **Every change in this phase is an interaction point**, listed here so it can be found in the code:

```
Enrollment ──EnrollmentCreated──▶ Billing    create the invoice (price from ICoursesApi) (BIL-01, BIL-11)
Enrollment ──EnrollmentCancelled▶ Billing    cancel the invoice if unpaid (BIL-10)
Billing ──PaymentSucceeded──────▶ Enrollment confirm the enrollment (BIL-06)
Billing ──PaymentFailed─────────▶ Enrollment cancel + give the seat to the waitlist (BIL-08)
Billing ──PaymentExpired────────▶ Enrollment cancel + give the seat to the waitlist (BIL-08)
Billing ──RefundCompleted───────▶ Enrollment cancel + give the seat to the waitlist (BIL-09)
Billing ──ICoursesApi (query)───▶ Courses    the course price for a new invoice
```

- **Billing publishes:** `Billing.Contracts/Events` (`PaymentSucceeded`, `PaymentFailed`, `PaymentExpired`, `RefundCompleted`), the `BillingDomainEventMapper`, and the outbox.
- **Billing consumes:**
  - `IntegrationEventHandlers/EnrollmentCreatedHandler` and `EnrollmentCancelledHandler`
  - its inbox
- **Billing queries:** `ICoursesApi`, for the price.
- **Enrollment consumes:**
  - `IntegrationEventHandlers/PaymentSucceededHandler`, `PaymentFailedOrExpiredHandler` (one class for both events, same rule) and `RefundCompletedHandler`
  - new `CourseSeats` methods for cancellations made by the system
- **Removed:** the temporary `POST /billing/invoices` endpoint.

**Verify (end to end):**
- enroll → an invoice appears → pay → the enrollment is Confirmed
- a failed payment → the enrollment is cancelled → the first waitlisted student gets the seat and their own invoice with a 30-minute deadline
- an expired payment → the same as a failed payment
- a refund → the enrollment is cancelled, and the first waitlisted student gets the seat
- a student cancels an unpaid enrollment → the invoice is cancelled
- all earlier checks still pass

**Result:**
- Where each interaction lives in the code:

  | Arrow | Sender side | Receiver side |
  |---|---|---|
  | EnrollmentCreated → Billing | (already published since Phase 3) | `Billing/IntegrationEventHandlers/EnrollmentCreatedHandler.cs` + `ICoursesApi` for the price |
  | EnrollmentCancelled → Billing | (already published since Phase 3) | `Billing/IntegrationEventHandlers/EnrollmentCancelledHandler.cs` → `Invoice.CancelIfUnpaid` |
  | PaymentSucceeded → Enrollment | `Invoice.RecordPayment` raises it | `Enrollment/IntegrationEventHandlers/PaymentSucceededHandler.cs` → `CourseSeats.Confirm` |
  | PaymentFailed / PaymentExpired → Enrollment | `Invoice.RecordPayment` / `Invoice.Expire` | `PaymentFailedOrExpiredHandler.cs` → `CourseSeats.CancelUnpaid` (+ waitlist promotion) |
  | RefundCompleted → Enrollment | `Invoice.Refund` | `RefundCompletedHandler.cs` → `CourseSeats.CancelRefunded` (+ waitlist promotion) |

- Billing wiring:
  - `Billing.Contracts/Events/BillingEvents.cs`
  - `Domain/InvoiceDomainEvents.cs`
  - `Infrastructure/BillingDomainEventMapper.cs`
  - `BillingModule`: `AddOutboxInterceptor`, `AddOutbox`, `AddInbox`
  - `BillingDbContext`: `AddOutboxAndInbox`
  - migration `AddOutboxInbox`
  - project references to Shared.Infrastructure, Enrollment.Contracts and Courses.Contracts
- Enrollment:
  - `CourseSeats.CancelUnpaid` (Pending only) and `CancelRefunded` (Pending or Confirmed); both promote the waitlist
  - `Confirm` is idempotent
  - no database change
- Change on 2026-12-01 (user's decision): a refunded seat now goes to the waitlist. The first version kept it empty with a `ForfeitedSeats` counter; that counter and its migration were removed.
- Removed:
  - the temporary `POST /billing/invoices` slice
  - the `Billing.DuplicateEnrollment` error
  - the `Billing_IsStandalone_Phase4A` architecture test
- Handlers are idempotent, because the inbox may run a message twice:
  - an existing invoice is kept
  - an already confirmed or cancelled enrollment is left as it is
- `EnrollmentCancelledHandler` throws when the invoice doesn't exist yet, so the inbox retries it after `EnrollmentCreated`.
- Verified:
  - build has 0 warnings; 23 architecture tests pass (24 minus the removed 4A test)
  - 28 of 28 Phase 4B end-to-end checks pass, run with a 15-second payment window:
    - invoice at the course price
    - pay → Confirmed
    - declined → Cancelled, waitlisted student promoted with their own 15 s invoice
    - expired → Cancelled, next waitlisted student promoted
    - refund → Cancelled, the waitlisted student gets the seat and their own invoice
    - student cancel → invoice Cancelled, paying it 409
    - all outbox and inbox rows processed with no errors
  - regressions pass: Phase 1 19, error shape 9, login 4, Phase 2 23, Phase 3 26 (including the 12-request race), messaging 9
- Known limitation: if a student cancels a Pending enrollment and pays the invoice in the same second (before `EnrollmentCancelled` reaches Billing), the payment succeeds for a cancelled enrollment. `PaymentSucceededHandler` logs a warning; a real system would refund automatically.

## Phase 5 — Notifications

- Handle `EnrollmentConfirmed`, send through `FakeMessageSender`, and store a `MessageLog` (NTF-01…NTF-03).
- Slice: `GetMyMessages`.

**Verify:** a confirmed enrollment produces a log entry.

**Result:**
- Module `CourseHub.Notifications` (schema `notifications`):
  - `Domain/SentMessage`: one row of the message log, with recipient id and email, subject, body, sent time and enrollment id (NTF-02). `EnrollmentId` is unique, so there is one message per enrollment.
  - `Infrastructure/NotificationsDbContext`: tables `MessageLog` and `InboxMessages`, with **no outbox**, because the module publishes nothing.
    - New helper `modelBuilder.AddInbox()` in Shared.Infrastructure.
    - `AddOutboxAndInbox()` now calls it.
  - `Infrastructure/Sending/FakeMessageSender` (NTF-03): writes the message to the application log only.
  - migration `InitialNotifications`, and `NotificationsDevelopmentMigrator`
- Interaction:
  - `IntegrationEventHandlers/EnrollmentConfirmedHandler` receives `EnrollmentConfirmed` through the inbox (NTF-01).
  - It asks `IUsersApi` for the email and name, and `ICoursesApi` for the course title.
  - It sends the message, then logs it.
  - It is idempotent: an already logged enrollment is skipped.
- Slice: `GET /notifications/mine`, for any signed-in user, newest first.
- Verified:
  - build has 0 warnings; 23 architecture tests pass
  - 11 of 11 Phase 5 checks pass:
    - no message while Pending
    - pay → Confirmed → exactly one message, with the course title, the student's email and the enrollment id
    - a declined payment sends no message
    - another student sees nothing; no token → 401
    - the same inbox message processed again still leaves one logged message
    - the notifications schema has no outbox table, and its inbox is fully processed
  - regressions pass: Phase 1 19, error shape 9, login 4, Phase 2 23, Phase 3 26, messaging 9, Phase 4B 28
- Known limitation: the message is sent before it is logged. If saving the log fails, the inbox retries and the student may get the message twice. With the fake sender this only means a duplicate log line.
- Enrollments confirmed before Phase 5 get no message: their `EnrollmentConfirmed` was delivered when no module subscribed to it.

## Phase 6 — Tests and finishing

- Domain unit tests for every rule ID.
- An `.http` file with the full scenario: register → publish course → enroll → pay → confirmed → message logged → refund.
- A README with how to run the project.

**Verify:** `dotnet test` is all green, and the `.http` scenario passes end to end.

**Result:**
- `tests/CourseHub.UnitTests`: 77 domain unit tests (xUnit + Shouldly). Each module has `InternalsVisibleTo("CourseHub.UnitTests")` so the tests can reach the internal domain; nothing became public.
  - Users: `ApplicationUserTests`
  - Courses: `CourseTests`
  - Enrollment: `CourseSeatsTests`
  - Billing: `InvoiceTests`, `BillingInfrastructureTests` (fake gateway and event mapper)
  - Notifications: `SentMessageTests`
- `src/Bootstrapper/CourseHub.Api/CourseHub.Api.http`: the full scenario in 15 steps, from instructor login through publish, enroll, invoice, pay, Confirmed and message, to refund.
- `README.md`: what the project is, how to run it, the scenario, the tests.
- `tests/api-checks`: the API check scripts from every phase, moved into the repository:
  - `phase4a-check` is left out, because it used the temporary 4A endpoint.
  - `Run-ApiChecks.ps1` builds, starts the API (twice: normal, then with a 15-second payment window for Billing), runs them all and stops the API.
  - Result: 9 scripts, 144 checks, all passed.
- Rule coverage. Some rules live in handlers, Identity or the interaction between modules, not in a domain class. Those are covered by the API check scripts, not by unit tests:

  | Rules | Domain unit tests | API checks |
  |---|---|---|
  | USR-02, USR-05 | ✔ | ✔ |
  | USR-01, USR-03, USR-04, USR-06 | USR-01 (password errors) | ✔ |
  | CRS-01 … CRS-08 | ✔ | ✔ |
  | CRS-09 | | ✔ |
  | ENR-01 … ENR-05 | ✔ (ENR-02 sequentially) | ✔ (ENR-02 with 12 parallel requests) |
  | ENR-06, ENR-07 | | ✔ |
  | BIL-01 … BIL-11 | ✔ (domain side, plus events and mapper) | ✔ (end to end between modules) |
  | NTF-02, NTF-03 | ✔ | ✔ |
  | NTF-01 | | ✔ |

- Verified:
  - `dotnet build` has 0 warnings; `dotnet test` passes 100 tests (77 unit + 23 architecture)
  - the `.http` file was run as written (a small runner reads it, resolves its variables and response references, and sends the requests in order): 15 of 15 steps passed

## Change after Phase 6 — cancellation messages (NTF-04, 2026-12-02)

The user's decisions:
- every cancellation sends a message, with its reason
- a refund sends **one** message
- a failed or expired payment also sends a message

What changed:
- Enrollment:
  - new `Domain/CancellationReason`: `StudentCancelled`, `PaymentFailed`, `PaymentExpired`, `Refunded`
  - `EnrollmentCancelledDomainEvent` carries it
  - `CourseSeats.CancelUnpaid` takes the reason (failed or expired)
- Contract: `EnrollmentCancelled` has a new `Reason` (string), and `CancellationReasons` lists its values.
  - Events written before this change have no reason, so `Reason` is null. Notifications treats null as a plain cancellation.
- Notifications:
  - `SentMessage.Kind` (`EnrollmentConfirmed` / `EnrollmentCancelled`)
  - unique index on (`EnrollmentId`, `Kind`)
  - migration `AddMessageKind`: old rows get `EnrollmentConfirmed`
- Notifications handlers:
  - new `IntegrationEventHandlers/EnrollmentCancelledHandler`, which writes the text for each reason
  - `Infrastructure/Sending/StudentMessenger` holds what both handlers share: the idempotency check, the recipient lookup, and send + log
- `GET /notifications/mine` returns `kind`.
- The `.http` scenario has a 16th step: 2 messages after the refund.
- Verified:
  - 82 unit + 23 architecture tests pass
  - every API check script passes, among them:
    - `phase5-notifications`: 14 checks, covering student cancel, refund and declined payment messages
    - `phase4-billing`: 29 checks, including the "time to pay ran out" message
    - `phase6-http-scenario`: 16 steps
