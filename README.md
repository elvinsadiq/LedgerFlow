# LedgerFlow

Double-entry ledger service built with .NET 10 and PostgreSQL 17, separating transactional EF Core writes from Dapper read-model SQL queries over a shared `NpgsqlDataSource` connection pool.

## Overview

Ledger systems require strict ACID invariants on balance mutations alongside predictable, index-backed reads for account statements and financial aggregations. LedgerFlow isolates both sides behind narrow interfaces in `LedgerFlow.Core`:

- **Write side (`EF Core + Npgsql`):** Creates accounts and posts balanced multi-leg journal entries inside `READ COMMITTED` transactions with deterministic row-level locks, `xmin` optimistic concurrency tokens, and SHA-256 idempotency verification.
- **Read side (`Dapper + Npgsql`):** Executes raw parameterized PostgreSQL queries directly against `NpgsqlDataSource` without EF change-tracking overhead, using tuple keyset pagination and partial SQL filters (`SUM(...) FILTER (WHERE ...)`).

## Architecture

```
src/
├── LedgerFlow.Core             Domain entities, invariants, and consumer-defined ports (no external dependencies)
├── LedgerFlow.Infrastructure   EF Core DbContext + migrations (writes) and Dapper query adapters (reads)
└── LedgerFlow.Api              Minimal API endpoints, ProblemDetails error mapping, and SemaphoreSlim write gate

tests/
└── LedgerFlow.Tests            Domain invariant unit tests and PostgreSQL 17 HTTP concurrency integration tests
```

Key boundaries:

- `IAccountCommandStore`, `IJournalCommandStore`, and `IUnitOfWork` govern write transactions without exposing `DbContext` to domain handlers.
- `IAccountStatementQueries` and `ILedgerReportQueries` are backed by Dapper against the same `NpgsqlDataSource` singleton so connections remain under one bounded pool (`MaxPoolSize`).

## Concurrency and Correctness Guarantees

- **Deadlock prevention on multi-account transfers:** `EfAccountCommandStore.LockByIdsAsync` sorts distinct account UUIDs (`AccountLockOrder.SortDistinct`) and locks rows with `SELECT ... FROM accounts WHERE id = ANY(...) ORDER BY id FOR UPDATE`. Concurrent opposite-direction transfers (`A -> B` and `B -> A`) always acquire row locks in identical order.
- **Idempotent write deduplication:** Every `POST /api/v1/entries` requires an `Idempotency-Key` header. `JournalEntry.Create` hashes `(currency, reference, description, lines)` with SHA-256; matching replays return `200 OK` with `Idempotent-Replayed: true`, concurrent duplicates hit `ix_journal_entries_idempotency_key` and resolve cleanly, and payload mismatches return `409 Conflict`.
- **Integer minor units with overflow checks:** Monetary amounts and account balances use 64-bit integer minor units (`long`), validated strictly positive per leg (`ck_ledger_lines_amount_positive`), balanced (`SUM(debits) == SUM(credits)` across at least 2 distinct accounts), and added inside `checked` arithmetic blocks.
- **Deterministic keyset pagination:** Account statements paginate with Base64Url cursors encoding `(posted_at_utc_ticks, line_id)` via `WHERE l.account_id = @AccountId AND (l.posted_at, l.id) < (@PostedAt, @LineId) ORDER BY l.posted_at DESC, l.id DESC`, aligning with the `ix_ledger_lines_account_posted_id` index even when multiple lines share identical timestamps.
- **Bounded write concurrency:** Write endpoints pass through `WriteConcurrencyEndpointFilter`, backed by a `SemaphoreSlim` (`MaxConcurrentWrites` / `WriteAcquireTimeoutMs`), shedding excess write load with `429 Too Many Requests` and a `Retry-After: 1` header before exhausting database connections.

## Trade-Offs and Non-Goals

- **Explicit sorted `FOR UPDATE` under `READ COMMITTED` vs `SERIALIZABLE`:** `SERIALIZABLE` triggers `40001` serialization failures under heavy contention on shared hot accounts, forcing client/middleware retries. Deterministic UUID lock ordering under `READ COMMITTED` eliminates deadlocks cleanly and keeps write throughput predictable on targeted rows, at the cost of requiring all balance-mutating paths to go through `LockByIdsAsync`.
- **Materialized `accounts.balance_minor` alongside append-only `ledger_lines`:** Storing the current balance directly on `accounts` makes account summaries `O(1)` point lookups and lets each appended `ledger_line` record an exact `balance_after_minor` audit snapshot during the same transaction, at the cost of serializing concurrent writes targeting the same account.
- **Non-goals:** Multi-currency FX conversion within a single journal entry (all legs in one entry must match the entry's currency), overdraft/credit-limit policy engines, and external payment processor orchestration are intentionally out of scope.

## HTTP API

| Method | Path | Engine | Purpose |
| :--- | :--- | :--- | :--- |
| `GET` | `/health/live` | — | Process liveness probe |
| `GET` | `/health/ready` | `Npgsql` | Database `SELECT 1` readiness probe (3s timeout) |
| `POST` | `/api/v1/accounts` | EF Core | Create an active asset, liability, equity, revenue, or expense account |
| `GET` | `/api/v1/accounts/{id}` | Dapper | Fetch single account summary and current minor-unit balance |
| `POST` | `/api/v1/entries` | EF Core | Post a balanced multi-leg journal entry (`Idempotency-Key` required) |
| `GET` | `/api/v1/accounts/{id}/statement` | Dapper | Keyset-paginated account statement (`cursor`, `limit` 1..200) |
| `GET` | `/api/v1/reports/trial-balance` | Dapper | Per-account debits/credits and per-currency balance reconciliation (`currency`) |
| `GET` | `/api/v1/reports/daily-volume` | Dapper | UTC daily entry count and debit volume (`from`, `to`, `currency`) |

## Quickstart

Start PostgreSQL 17 and the API with automatic schema migration:

```bash
docker compose up --build -d
```

Verify readiness, create two accounts, post an idempotent journal entry, and inspect both the keyset statement and trial balance:

```bash
curl -sSf http://localhost:8080/health/ready

CASH_ID=$(curl -sS -X POST http://localhost:8080/api/v1/accounts \
  -H "Content-Type: application/json" \
  -d '{"code":"CASH-USD","name":"Operating Cash","category":"asset","currency":"USD"}' | jq -r '.id')

REV_ID=$(curl -sS -X POST http://localhost:8080/api/v1/accounts \
  -H "Content-Type: application/json" \
  -d '{"code":"REV-USD","name":"Sales Revenue","category":"revenue","currency":"USD"}' | jq -r '.id')

curl -sS -X POST http://localhost:8080/api/v1/entries \
  -H "Content-Type: application/json" \
  -H "Idempotency-Key: inv-2026-0001" \
  -d "{\"reference\":\"INV-0001\",\"currency\":\"USD\",\"lines\":[{\"accountId\":\"$CASH_ID\",\"direction\":\"debit\",\"amountMinor\":25000},{\"accountId\":\"$REV_ID\",\"direction\":\"credit\",\"amountMinor\":25000}]}"

curl -sS "http://localhost:8080/api/v1/accounts/$CASH_ID/statement?limit=20"
curl -sS "http://localhost:8080/api/v1/reports/trial-balance?currency=USD"
```

## Configuration

See [`.env.example`](.env.example) for defaults. Settings bind from `Postgres:*` (`Postgres__*` environment variables) and fail startup validation if missing or out of bounds:

| Variable | Default | Bounds | Notes |
| :--- | :--- | :--- | :--- |
| `Postgres__ConnectionString` | `""` | Non-empty with `Host` and `Database` | PostgreSQL connection string |
| `Postgres__CommandTimeoutSeconds` | `15` | `1..120` | Applied to both Npgsql commands and EF operations |
| `Postgres__MaxPoolSize` | `64` | `1..512` | Shared `NpgsqlDataSource` pool size |
| `Postgres__MaxConcurrentWrites` | `32` | `1..256` | `SemaphoreSlim` permit cap across write endpoints |
| `Postgres__WriteAcquireTimeoutMs` | `2000` | `50..30000` | Wait timeout before rejecting writes with HTTP `429` |
| `Postgres__AutoMigrateOnStartup` | `false` (`true` in Dev/Compose) | `bool` | Applies pending EF Core migrations at boot |

## Development and Testing

Requires `.NET 10 SDK` and Docker (for Testcontainers PostgreSQL 17 integration tests):

```bash
make restore
make lint
make build
make test
```

To run the integration suite against an existing PostgreSQL 17 instance instead of Testcontainers:

```bash
LEDGERFLOW_TEST_POSTGRES="Host=127.0.0.1;Port=5432;Database=postgres;Username=ledgerflow;Password=ledgerflow_dev" \
  dotnet test LedgerFlow.sln -c Release
```
