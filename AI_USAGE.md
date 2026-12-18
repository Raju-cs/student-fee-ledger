# AI usage

## Tools

- **Claude Code** (Anthropic, model Claude Opus 5.5), used in VS Code as a coding agent with
  terminal access.
- A project plan document (an AI-assisted translation of the assignment brief into a technical
  blueprint) was the starting point.

## What the AI helped with

- Scaffolding the .NET solution (Clean Architecture projects, references, packages), EF Core
  configuration and the initial migration.
- Writing the domain model, the fee calculator (rounding plus largest-remainder allocation), the
  payment and reversal transaction logic, the report queries and the API controllers.
- Writing the unit tests, the PostgreSQL integration tests (including the concurrency,
  multi-instance and fake-clock report tests) and the load-test tool.
- Building the React screens, Docker/nginx configuration and documentation drafts.
- Installing PostgreSQL 16 locally (winget) so every financial rule could be checked against
  a real database rather than mocks.

## How the output was verified

Nothing was accepted on the strength of "it compiles". Every financial rule has an automated test
against **real PostgreSQL**:

- `dotnet test`: 48 tests, all passing, including 20 simultaneous payments on one student, 60
  concurrent payments through two separate API hosts, concurrent duplicate idempotency keys,
  concurrent double reversals, and the 17/18 December report example with a controllable clock.
- Manual API smoke test with `curl` for every endpoint, plus a direct `UPDATE payments …` in
  `psql` to confirm the append-only trigger fires.
- A load test against two Release-mode API instances that checks invariants afterwards (no
  overpayment, ledger totals equal accepted payments, gap-free receipts per branch).
- The UI was checked by taking headless-browser screenshots of each screen and reviewing them.

## Mistakes found and how they were corrected

| Mistake | How it was found | Fix |
|---|---|---|
| Report test set the fake clock with a `+06:00` offset; Npgsql only accepts UTC `DateTimeOffset` for `timestamptz`, so every write in that test class failed with 500. | The integration test run failed (2 of 49). | Normalised the test clock to UTC. Production code already uses `TimeProvider.GetUtcNow()` and `Payment` calls `ToUniversalTime()` on client-supplied times. |
| The load test's expected result for the "hot student" burst used the wrong due (40,500 instead of 45,000 for a 50,000 fee at 10% discount). | Caught by re-deriving the arithmetic before the first run. | Corrected the expected value (45 accepted / 55 rejected), which the run then confirmed. |
| An XML `<summary>` doc comment was placed on a positional record parameter, where it is not valid. | Code review during the build step. | Replaced it with a regular comment. |
| The frontend used the MUI v7 `Grid` `size` prop with MUI v6, where that API lives in `Grid2`. | TypeScript build. | Switched imports to `Grid2`. |
| `appsettings.json` binds to `http://localhost:8080`, which would make the API unreachable inside a container. | Review of the Docker setup. | The Dockerfile sets `Urls=http://+:8080`. |
| docker-compose originally published PostgreSQL on host port 5432, which clashes with a locally installed PostgreSQL. | Review against the local setup. | Published on 5433 instead. |
| Link-styled buttons rendered student names in uppercase ("RAHIM"). | Screenshot review. | Disabled uppercase button text in the MUI theme. |

## Simplification pass

After the first version was working, I asked for the UI and code to be simplified to what I would
realistically write and maintain myself. The AI rewrote the frontend into plain MUI pages (top
bar instead of a side drawer, no dashboard, no TanStack Query or icon package, `fetch` +
`useEffect` per page) and trimmed the backend (removed the dashboard endpoint, the `X-Instance`
header, the Redis tuning options, the branch-code retry loop and most XML doc comments). The
financial rules (row lock, gap-free receipts, idempotency, 409/422 responses, Dhaka-day report)
were not changed, and all 49 tests were re-run and passed afterwards.

A second pass removed features the brief does not ask for: the fee preview endpoint
(`/students/quote`) with its stale-preview 409 check, the receipt GET endpoint and print page,
sharing existing courses between programs, the student-list filter and paging UI, and the
backdated "received at" field in the UI (the API still accepts `receivedAt`). The test for the
stale preview was deleted and the preview rounding test was rewritten to check the admitted
student's ledger instead, leaving 48 tests, all passing.

## Known limits of the verification

- Docker was not installed on the development machine, so `docker compose up` itself was not
  run there. The images use standard base images and the same configuration that was tested
  natively, but the compose stack should be smoke-tested once on a machine with Docker.
- Redis was not available locally. The Redis code path is the standard
  `Microsoft.Extensions.Caching.StackExchangeRedis` cache behind a fail-safe wrapper; locally the
  in-memory fallback was exercised. Financial correctness does not depend on Redis.
