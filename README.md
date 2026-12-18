# Student Fee & Due Ledger

A multi-branch student fee management system for a training institute: admissions with
admission-time fee snapshots and percentage discounts, installment payments at any branch with
sequential, gap-free branch receipts, immutable payment history with controlled reversals, and
daily branch collection reports in Bangladesh time.

- **Backend:** ASP.NET Core Web API (.NET 9), Clean Architecture, EF Core 9, PostgreSQL 16, Redis
- **Frontend:** React + TypeScript (Vite), Material UI
- **Tests:** xUnit unit tests + integration tests against a real PostgreSQL (50 tests)
- **Ops:** Docker Compose (PostgreSQL, Redis, **two API instances** behind nginx), load-test tool

Design notes and assumptions are in [DECISIONS.md](DECISIONS.md); how AI was used is in
[AI_USAGE.md](AI_USAGE.md).

---

## 1. Quick start with Docker (recommended)

Prerequisites: Docker Desktop (or Docker Engine + Compose v2).

```bash
docker compose up --build
```

| URL | What |
|---|---|
| http://localhost:3000 | React app (nginx load-balances `/api` across both API instances) |
| http://localhost:8080/swagger | API instance 1 (Swagger UI) |
| http://localhost:8081/swagger | API instance 2 |
| localhost:5433 | PostgreSQL (`ledger` / `ledger`, db `student_fee_ledger`) |
| localhost:6379 | Redis |

Migrations run automatically at API startup (under a PostgreSQL advisory lock, so both
instances can start together). Demo data is seeded once: branches **01 Dhanmondi, 02 Mirpur,
03 Uttara** and two programs (*Full Stack Web Development*: Frontend 10,000 / Backend 15,000 /
Database 5,000, and *Data Science*). No students are seeded.

Reset everything: `docker compose down -v`.

## 2. Running locally without Docker

Prerequisites:

- .NET SDK 9.0+
- Node.js 20+ (22 recommended)
- PostgreSQL 14+ running on `localhost:5432`
- Redis (optional — without it the API falls back to an in-memory cache, which is fine for a
  single instance)

### Backend

```bash
cd backend
# Uses ConnectionStrings:Postgres from appsettings.json by default:
#   Host=localhost;Port=5432;Database=student_fee_ledger;Username=postgres;Password=postgres
# Override with an environment variable if needed (PowerShell: $env:ConnectionStrings__Postgres="...")
export ConnectionStrings__Postgres="Host=localhost;Port=5432;Database=student_fee_ledger;Username=postgres;Password=postgres"
export ConnectionStrings__Redis="localhost:6379"   # optional
dotnet run --project StudentFeeLedger.API
```

The API listens on **http://localhost:8080** (Swagger at `/swagger`). The database is created and
migrated on startup.

### Frontend

```bash
cd frontend
npm install
npm run dev
```

Open **http://localhost:5173**. The Vite dev server proxies `/api/*` to `http://localhost:8080`
(override with `VITE_PROXY_TARGET`).

### Environment variables

| Variable | Default | Purpose |
|---|---|---|
| `ConnectionStrings__Postgres` | local `postgres/postgres` | PostgreSQL connection (required) |
| `ConnectionStrings__Redis` | empty | Redis connection, e.g. `localhost:6379`. Empty ⇒ in-memory cache |
| `Database__ApplyMigrations` | `true` | Apply EF Core migrations at startup |
| `Database__SeedDemoData` | `true` (appsettings) | Seed demo branches/programs when the DB has no branches |
| `Urls` | `http://localhost:8080` | Listening address |
| `VITE_API_BASE_URL` (frontend build) | `/api` | API base URL used by the browser |
| `TEST_POSTGRES` (tests) | `Host=localhost;Port=5432;Username=postgres;Password=postgres` | Server used by integration tests |

### Migrations

Migrations live in `backend/StudentFeeLedger.Infrastructure/Persistence/Migrations`. The initial
migration also installs append-only triggers on `payments`, `payment_reversals` and
`student_courses`. To apply or create migrations manually:

```bash
cd backend
dotnet tool restore
dotnet ef database update -p StudentFeeLedger.Infrastructure -s StudentFeeLedger.API
dotnet ef migrations add <Name> -p StudentFeeLedger.Infrastructure -s StudentFeeLedger.API -o Persistence/Migrations
```

## 3. Tests

```bash
cd backend
dotnet test
```

Integration tests start the real API in-process (`WebApplicationFactory`) against a **real
PostgreSQL**. Each test class creates a throwaway database (`sfl_test_<guid>`) and drops it
afterwards. Set `TEST_POSTGRES` if your server is not `localhost:5432` with `postgres/postgres`.
(With the Docker stack running: `TEST_POSTGRES="Host=localhost;Port=5433;Username=ledger;Password=ledger"`.)

What is covered:

| Area | Tests |
|---|---|
| Fee math | 30,000 × 15% example; midpoint-away-from-zero rounding; course-wise discount allocation always sums to the total (2,000 random cases); discount validation (0–100, ≤ 2 decimals) |
| Snapshots | Changing a course fee does not change existing students; new admissions use the new fee |
| Student list | Branch filter returns only students admitted at that branch; no filter returns all branches |
| Payments | Partial/full payments; overpayment ⇒ 422; zero/negative ⇒ 400; future `receivedAt` ⇒ 422 |
| Concurrency | 20 simultaneous payments for one student ⇒ exactly 5 accepted, no overpayment |
| Multiple instances | 60 concurrent payments split across **two separate API hosts** sharing one database ⇒ receipts 1..60, unique and contiguous |
| Receipts | Per-branch sequences; a failed (422) payment does not consume a number |
| Idempotency | 5 concurrent submissions with one `Idempotency-Key` ⇒ one payment, 4 replays; same key, different amount ⇒ 409 |
| Reversals | Reason required; original payment stays visible; due restored; 5 concurrent reversals ⇒ 1 success + 4 × 409; later attempt ⇒ 409 |
| Immutability | Direct SQL `UPDATE`/`DELETE` on `payments` is rejected by the database |
| Reports | The assignment's 17/18 December example (controllable clock); Dhaka day boundaries (00:30 Dhaka = previous UTC day); reversal attributed to the original branch; all-branches report combines every branch; bad date ⇒ 400; unknown branch ⇒ 404 |

Last local run: **50 passed, 0 failed**.

## 4. Load test

`loadtest/` is a small .NET console tool. It spreads traffic round-robin across any number of
API instances, mixes payments with ledger and list reads, fires a 100-request burst at one
student, and then **verifies the financial invariants through the API**: nobody is overpaid,
the ledgers match the payments the client saw accepted, and every branch's receipt numbers are
contiguous from 1.

```bash
# Start two instances against the same database (or use docker compose: ports 8080 and 8081)
cd loadtest
dotnet run -c Release -- --targets http://localhost:8080,http://localhost:8081 \
    --branches 5 --students 300 --payments 5000 --concurrency 64
```

Use a fresh database for repeated runs, because each run creates new branches and there are
only 99 branch codes.

### Results (local)

Environment: one 4-core laptop (Intel i5-3230M, 2012), Windows 10. **Everything ran on the same
machine**: two Release API instances, PostgreSQL 16 and the load generator. Redis was not used
in this run. The absolute numbers are therefore conservative.

| Concurrency | Payments | Throughput | p50 | p95 | p99 | Errors | Invariants |
|---|---|---|---|---|---|---|---|
| 16 | 3,000 | 208 payments/s | 64 ms | 106 ms | 128 ms | 0 | all passed |
| 64 | 5,000 | 163 payments/s | 252 ms | 860 ms | 2,430 ms | 0 (3 expected 422s when a student's due ran out) | all passed |

In both runs the hot-student burst accepted exactly 45 × 1,000 against a due of 45,000 and
rejected 55 with 422. 5,042 receipts across 5 branches were verified gap-free.

Interpretation: payments at the same branch are serialised by the branch receipt-counter row
lock, which is what guarantees gap-free numbering. Raising client concurrency beyond the number
of branches mostly adds queueing (latency), not throughput. DECISIONS.md covers the trade-off
and how to scale it.

## 5. API summary

Full documentation is in Swagger. Money values are whole taka. Errors use RFC 7807 problem
details with a machine-readable `code`.

| Method | Endpoint | Purpose |
|---|---|---|
| POST | `/branches` | Create a branch (`code` 01–99 optional, auto-assigned) |
| GET | `/branches` | List branches (cached) |
| POST | `/programs` | Create a program with courses |
| GET | `/programs` | Programs, courses and current fees (cached) |
| PATCH | `/courses/{courseId}` | Update a course fee (`{ "fee": 12000 }`) |
| POST | `/students` | Admit a student (fees snapshotted) |
| GET | `/students?search=&branchId=&hasDue=&page=&pageSize=` | List students with branch, payable / paid / due. `branchId` filters by admission branch |
| GET | `/students/{studentId}` | Full ledger: snapshot, payments, reversals, due |
| POST | `/students/{studentId}/payments` | Receive a payment. Optional `Idempotency-Key` header |
| POST | `/payments/{paymentId}/reversal` | Reverse a payment (reason required). Optional `Idempotency-Key` |
| GET | `/branches/{branchId}/collections?date=YYYY-MM-DD` | Daily branch collection (Asia/Dhaka day) |
| GET | `/collections?date=YYYY-MM-DD` | Daily collection for all branches together, each row with its branch |
| GET | `/health` | Health check |

Status codes: `400` invalid input · `404` not found · `409` conflict (second reversal, duplicate
name, reused idempotency key) · `422` business rule (overpayment, no
due, future `receivedAt`).

Example:

```bash
curl -X POST localhost:8080/students/1/payments \
  -H "Content-Type: application/json" \
  -H "Idempotency-Key: 6f1c1f7e-3d0b-4c39-9a51-2f0d6a1d9b10" \
  -d '{"branchId":1,"amount":15000}'
```

## 6. Using the app

There is no login. Each form has its own branch dropdown.

1. **Setup:** add branches and programs with courses; edit course fees.
2. **New admission:** choose the admission branch, enter name and mobile, choose a program,
   courses and discount. The backend calculates the discount and payable amount when the
   student is saved.
3. **Students:** search by name or mobile and filter by branch (or show all branches).
4. **Student page:** see the locked-in course fees, receive a payment at the branch you choose
   (the receipt number is shown after saving), or reverse a payment with a reason.
5. **Daily collection:** choose All Branches or one branch, and a date, to see payments, reversals
   and net movement.

## 7. Repository layout

```
backend/
  StudentFeeLedger.API/            Controllers, error mapping, Swagger, startup
  StudentFeeLedger.Application/    Use cases, DTOs, validation, ports (IAppDbContext, ICacheService)
  StudentFeeLedger.Domain/         Entities, FeeCalculator, ReceiptNumber, BusinessCalendar
  StudentFeeLedger.Infrastructure/ EF Core + PostgreSQL, locks, migrations, Redis cache
  StudentFeeLedger.Tests/          Unit + PostgreSQL integration tests
frontend/
  src/pages (one file per screen), api.ts, types.ts, utils.ts, BranchContext.tsx, Layout.tsx
loadtest/                          Multi-instance load test with invariant checks
docker-compose.yml
README.md  DECISIONS.md  AI_USAGE.md
```

## 8. Development progress

The project was built in small, feature-scoped steps; `git log` shows each one.

1. Scaffold the .NET 9 Clean Architecture solution
2. Domain model: fee calculator, receipt number format, Dhaka business calendar
3. EF Core persistence: constraints, row locks, receipt counter, append-only triggers, Redis cache
4. Use cases: setup, admission fee snapshots, payments, reversals, reports
5. Thin REST controllers with problem-details error mapping
6. Unit tests and PostgreSQL integration tests (money rules, concurrency, receipts, reversals, reports)
7. React + TypeScript + MUI frontend
8. Docker Compose stack with two API instances behind nginx
9. Multi-instance load test with financial invariant checks
10. Documentation: README, DECISIONS, AI_USAGE
11. Scope cleanup: removed endpoints and UI the brief does not ask for, flattened the frontend
12. Student list: branch filter (all branches or one branch) and a Branch column
13. Branch chosen on the admission and payment forms instead of a global header dropdown
14. Daily collection: All Branches option with a Branch column
