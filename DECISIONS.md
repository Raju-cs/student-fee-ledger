# Design decisions and assumptions

Priority order throughout: **financial correctness → clarity for cashiers → performance.**

## 1. Assumptions for unspecified details

| Topic | Decision |
|---|---|
| Student vs enrollment | One student record is one admission into one program (the API is keyed by `studentId`: `/students/{id}/payments`). Enrollment data (branch, program, discount, totals) lives on `students`. Course snapshots live in `student_courses` (the plan's *EnrollmentCourses*). A person who enrolls again gets a new admission record. |
| Mobile numbers | Bangladeshi mobiles only, normalised to `01XXXXXXXXX` (`+880…` and `880…` accepted). Not unique: siblings or re-admissions may share a number. |
| Course fees | Whole taka, 1 to 10,000,000. Zero-fee courses are not allowed. |
| Courses | `POST /programs` creates the program together with its courses. The schema (`program_courses`) would allow sharing a course between programs, but the API does not expose it. |
| Admission branch | Chosen on the admission form and recorded as the admitting branch. Payments can be taken at any branch; the collecting branch is chosen on the payment form. |
| Backdated payments | `receivedAt` is optional and may be in the past (cash received earlier and entered later). It may not be in the future. A backdated payment does appear in that earlier day's report, because that is when the money was received. |
| Reversal branch | The reversal is reported under the **original payment's branch**. The API also accepts an optional `branchId` for where the reversal was performed (`performed_at_branch_id`, audit only); the UI does not send it. |
| Deletion / editing | Branches, programs, courses and students are never deleted. Payments and reversals are never edited. |
| Auth | None, per the brief. The branch dropdowns on the forms are a convenience, not a security boundary. |

## 2. Money and rounding

- Money is stored as `bigint` whole taka (`long` in C#). This avoids floating point entirely.
- `discount_percent` is `numeric(5,2)` and validated to 0..100 with at most two decimals.
- **Total discount** = `round(totalFee × pct / 100)` using `decimal` arithmetic and
  `MidpointRounding.AwayFromZero`. Example: 1,001 × 50% = 500.5 → 501.
- **Course-wise discounts** (needed for the course breakdown screen) are allocated from the
  already-rounded total using the *largest remainder* method. Per-course values therefore always
  sum exactly to the total, so the course table never disagrees with the total by 1 taka. A
  property test checks this over 2,000 random cases.
- **Due** = `net_payable − Σ(payments without a reversal)`. Due is always computed from
  PostgreSQL inside the payment transaction, never from a cache.
- **Admission-time snapshot**: `students` stores total fee, discount and net payable, and
  `student_courses` stores course name, fee, discount and net per course. Current course fees
  are never used for existing students. CHECK constraints enforce `net = fee − discount`.
- All fee calculation happens in the backend (`FeeCalculator`). The admission screen only shows
  the sum of the selected course fees; the discounted amounts appear on the student page after
  saving, so the rounding rule lives in one place.

## 3. Receipt numbers

Format: **10 digits = 2-digit branch code + 8-digit per-branch sequence**, e.g. `0100000001`.

- Capacity: 99 branches (01–99) × 99,999,999 receipts each. Branch code `00` is invalid. Codes
  are auto-assigned (lowest free) unless given, and are immutable. Creating a 100th branch is
  rejected with a clear message. If the institute ever needs more branches, the format would
  have to change (for example a 3-digit code).
- **Gap-free and sequential**: `branch_receipt_counters` holds one row per branch. The payment
  transaction runs
  `UPDATE branch_receipt_counters SET last_sequence = last_sequence + 1 WHERE branch_id = $1 RETURNING last_sequence`.
  The row lock serialises receipt issuance per branch across all API instances. If the
  transaction rolls back, the increment rolls back too, so no number is lost. A PostgreSQL
  `SEQUENCE` was rejected because sequence increments are not transactional and would leave
  gaps.
- Business-rule failures (overpayment, no due) are checked *before* the counter is touched. A
  rollback would undo it anyway, but this keeps the lock window short.
- The database also enforces uniqueness (`ux_payments_receipt_number`) and format (CHECK `^[0-9]{10}$`).

## 4. Concurrency and multiple instances

All coordination happens in PostgreSQL; nothing relies on in-process locks.

**Receive payment** (one READ COMMITTED transaction):

1. `SELECT … FROM students WHERE id = $1 FOR UPDATE`: the per-student financial lock.
2. Idempotency check (see below).
3. Compute due from `students.net_payable` and the student's non-reversed payments.
4. Reject with 422 if `amount > due`.
5. Increment the branch receipt counter (row lock).
6. Insert the payment, then commit.

Concurrent payments for the same student queue on step 1 and each sees the previous one's
committed result, so overpayment is impossible. Lock order is always *student → branch counter*,
and reversals take only the student lock, so there is no deadlock cycle. A test runs 20
simultaneous payments against one student, and another sends concurrent payments through two
independent API hosts sharing one database.

**Reverse payment**: takes the same student lock, checks for an existing reversal (409), then
inserts. A unique index on `payment_reversals.payment_id` is the final backstop; a
unique-violation race is also mapped to 409.

**Why not SERIALIZABLE?** It would also be correct, but it needs retry loops for serialization
failures. Explicit row locks give deterministic behaviour, simple code and clear error messages.

**Scaling trade-off**: gap-free per-branch numbering means one branch can only issue receipts one
at a time (the counter row lock is held until commit). The load test shows this: past roughly
the number of branches, extra concurrency adds latency rather than throughput. For a training
institute (a handful of cashiers per branch) this is far beyond real demand. If needed:
`synchronous_commit` tuning, keeping the transaction minimal (already done), or relaxing
gap-free numbering, which is a business decision.

**Migrations at startup** run under `pg_advisory_lock`, so several instances can boot
simultaneously.

## 5. Duplicate clicks and idempotency

- UI: the submit button is disabled while a request is pending.
- API: `POST /students/{id}/payments` and `POST /payments/{id}/reversal` accept an optional
  `Idempotency-Key` header (GUID), stored with a unique index.
  - Same key + same payload ⇒ `200 OK` with the **original** receipt and header
    `Idempotent-Replayed: true`. No second payment.
  - Same key + different payload ⇒ `409 idempotency_key_reused`.
- The React client generates one key per *intended* payment. A retry after a network error
  reuses it; changing the amount, branch or time makes a new one.
- The key check happens after taking the student lock, so concurrent duplicates are
  serialised: one creates the payment and the rest replay it (covered by a test).
- nginx is configured not to retry a failed upstream request on the other instance
  (`proxy_next_upstream_tries 1`), so the proxy never sends a payment twice.

## 6. Immutability

- Domain entities expose no setters for financial data. `AppDbContext.SaveChanges` throws if a
  `Payment`, `PaymentReversal` or `StudentCourse` is ever marked Modified or Deleted.
- The initial migration installs `BEFORE UPDATE OR DELETE` triggers on `payments`,
  `payment_reversals` and `student_courses` that raise an error. Not even a manual SQL session
  can edit history (tested).
- Each payment stores `due_after_payment` as an immutable snapshot for the receipt.

## 7. Time and the daily report

- All timestamps are `timestamptz`, written in UTC. The server clock comes from an injected
  `TimeProvider`, which tests replace with a controllable clock.
- Business dates use **Asia/Dhaka** (UTC+06:00, no DST since 2009). The zone is resolved by IANA
  or Windows id, with a fixed +06:00 fallback if tz data is missing. Results do not depend on the
  server's or the browser's timezone; the container even runs with `TZ=UTC`.
- The report can be for one branch or for all branches together (`GET /collections`); the
  all-branches view uses exactly the same rules and shows each row's branch.
- A report for date *D* covers the half-open UTC range `[D 00:00 +06, D+1 00:00 +06)`.
- **Payments** count on their `received_at` date at the collecting branch. **Reversals** count on
  their `reversed_at` date under the original payment's branch. The two are queried
  independently, so a reversal on 18 Dec never changes the 17 Dec report. The report lists a
  payment reversed later as "reversed on …" for information only; its amount still counts on the
  day received.
- The frontend formats every time with `timeZone: 'Asia/Dhaka'` and interprets the backdating
  input as Dhaka wall-clock time (`…+06:00`).

## 8. Redis usage

| Data | Where |
|---|---|
| Branch list, program/course list | Redis cache-aside, TTL 10 min, invalidated on create / fee update |
| Due, payments, reversals | PostgreSQL only |
| Receipt counter | PostgreSQL only (transactional) |

- Redis failures are logged and treated as cache misses (`AbortOnConnectFail=false`, short
  timeouts). A Redis outage degrades speed, never correctness.
- Without a Redis connection string the API uses an in-memory distributed cache. That is fine for
  one instance; multi-instance deployments (docker-compose) use Redis so invalidations are shared.
- Known staleness window: an instance can repopulate the cache with a just-superseded value
  right after another instance invalidates it, until the TTL expires. This only affects the
  *displayed* reference list. Admission always reads fees from PostgreSQL.

## 9. Architecture

- **Domain**: entities with invariants and factory methods, `FeeCalculator`, `ReceiptNumber`,
  `BusinessCalendar`. No dependencies.
- **Application**: use-case services, DTOs, validation, and ports (`IAppDbContext`,
  `ICacheService`). It references EF Core *abstractions* for LINQ/`DbSet` but no provider. The
  locking primitives are explicit port methods (`LockStudentForUpdateAsync`,
  `NextReceiptSequenceAsync`) so the transaction boundaries stay visible in the use case
  without SQL leaking in. Trade-off: this is less pure than full repositories, but much less
  code, and the financial flow reads top to bottom in one method.
- **Infrastructure**: EF Core/Npgsql, snake_case schema, CHECK constraints, triggers, the raw
  SQL locks, Redis.
- **API**: thin controllers; a single `IExceptionHandler` maps exceptions to problem details
  (400 / 404 / 409 / 422).
- **Frontend**: kept deliberately plain. One file per screen, data loaded with `fetch` in
  `useEffect`, a small API helper that shows the server's error message, a shared branch
  list (each form has its own branch dropdown). No state library: the screens are
  simple forms and tables, and reloading after each change is enough.

## 10. What I would add for production

- Authentication and authorisation (cashier, accountant and admin roles), with the cashier's
  branch taken from their identity instead of a dropdown, and the user recorded on every
  payment and reversal.
- An audit log for setup changes (fee history table) and a fee-effective-date concept.
- Outbox/event stream for accounting integrations; end-of-day branch closing (lock a day's
  report once cash is handed over).
- `pg_trgm` index for name search at large scale; keyset pagination.
- Observability: OpenTelemetry traces and metrics (lock wait time, 422 and 409 rates), structured
  logs, alerting.
- Rate limiting, request size limits, HTTPS termination, secrets from a vault rather than env
  files.
- Database: PgBouncer, backups and PITR, read replica for reports.
- Contract tests generated from the OpenAPI document; Playwright end-to-end tests for the UI.
