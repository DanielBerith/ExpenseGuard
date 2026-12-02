# ExpenseGuard

Expense claims with policy checks. Employees raise claims made of expense lines, each line
belongs to a category with spending rules, and submitting a claim checks every line against
those rules and returns the list of violations. Claims are then approved or rejected and finally
paid, and a report gives monthly totals per employee and category.

Backend only: a TypeScript HTTP API on Node.js with Fastify, Drizzle ORM and SQLite
(better-sqlite3), split into domain, application, infrastructure and api layers, with Vitest
unit and integration tests.

## What is built

- **Employees**: create, update, deactivate and activate. Employee numbers and email addresses
  are unique. Inactive employees cannot raise or submit claims.
- **Expense categories with policy settings**: each category has a kind (`Standard` or `Mileage`)
  and a policy with an optional maximum per line, an optional daily limit, an optional
  "receipt required above" amount and, for mileage categories, a rate per km. The policy is
  checked when it is saved: limits must be positive, the maximum per line cannot exceed the
  daily limit, mileage categories need a rate and standard categories cannot have one.
- **Claims with lines**: a claim belongs to one employee and holds up to 200 lines. Standard
  lines take an amount; mileage lines take a distance and the amount is distance × rate,
  rounded to cents, with the rate stored on the line. Lines can be added, changed and removed
  while the claim is a draft; the claim total is kept up to date.
- **Policy check on submission**: `POST /api/claims/{id}/submit` checks every line and either
  submits the claim or answers `422` with the full list of violations. The same check is
  available without side effects at `GET /api/claims/{id}/policy-check`. Rules:
  - `empty_claim`: the claim has no lines
  - `employee_inactive`: the employee has been deactivated
  - `category_inactive`: a line uses a category that has since been deactivated
  - `future_date`: a line is dated after today
  - `max_per_line_exceeded`: a line is above the category maximum
  - `receipt_missing`: a line is above the receipt threshold and has no receipt
  - `daily_limit_exceeded`: lines of one category on one day add up to more than the daily
    limit, counting the employee's other submitted, approved and paid claims for that day
- **Statuses**: `Draft → Submitted → Approved → Paid`, and `Submitted → Rejected`. Any other
  change is rejected with `409 Conflict`. Rejecting needs a reason; approving takes an optional
  comment; paying takes an optional payment reference. Each decision is stored with the
  approver, time and an approval level.
- **Monthly totals**: totals per employee and category for a month (by expense date), with
  subtotals per employee and per category and a grand total. Approved and paid claims are
  counted; submitted claims can be included with `includeSubmitted=true`.
- **Audit trail**: every insert, update and delete of every record is written to an audit table
  in the same transaction, with the changed values, the actor (from the `X-Actor` header) and
  the time. Status changes are summarised as "Status changed from X to Y".
- **Domain events**: `ClaimSubmitted`, `ClaimApproved` and `ClaimRejected` are raised by the
  claim and published after the transaction commits to any handler registered on the event
  dispatcher. No handlers are registered yet; they are the hook for the features below.
- **Lists**: every list endpoint supports filters plus `page` and `pageSize` (max 100) and
  returns `items`, `page`, `pageSize`, `totalCount`, `totalPages`, `hasPreviousPage` and
  `hasNextPage`.
- **Concurrency**: every write runs in one SQLite transaction that takes the write lock before
  it reads, and every record has a version number that is checked on update, so a stale copy is
  never saved over a newer one.
- **Seed data** covering each case above: four employees (one inactive), six categories (one
  mileage, one inactive), and claims that are paid, approved, rejected, submitted, a clean draft,
  a draft that breaks the per-line maximum, receipt, daily limit and date rules, and a draft
  that breaks the daily limit together with another claim and uses the inactive category.

## Not built yet

These are deliberately left for later. The domain events above and the design (decisions carry
an approval level, lines carry a receipt flag) leave room for them.

- Multi-level approval
- Receipt upload
- Multi-currency
- Payroll export
- Card statement import

Authentication is also outside the current scope: the `X-Actor` header only labels audit
entries and decisions.

## Requirements

- Node.js 22 or later, with npm

## Build, run and test

From the repository root:

```bash
npm install
npm run build
npm test
npm start
```

`npm test` runs the unit and integration tests; `npm run test:unit` and
`npm run test:integration` run one group, and `npm run typecheck` checks the types of the
source and the tests. `npm run dev` starts the API from the TypeScript sources without a build.

The API listens on `http://localhost:5080`. On start-up it applies the migrations in `drizzle/`
to a SQLite file named `expenseguard.db` in the current folder and, if the database is empty,
loads the seed data. Delete the file to start over.

Settings are read from environment variables:

| Variable | Default | Meaning |
| --- | --- | --- |
| `PORT` | `5080` | Port to listen on |
| `HOST` | `127.0.0.1` | Address to listen on |
| `DATABASE_PATH` | `expenseguard.db` | SQLite database file |
| `SEED_SAMPLE_DATA` | `true` | Load sample data into an empty database |
| `LOG_LEVEL` | `info` | Log level (`fatal`, `error`, `warn`, `info`, `debug`) |

To add a migration after changing `src/infrastructure/persistence/schema.ts`:

```bash
npm run db:generate
```

## Example requests

```bash
# Claims waiting for a decision
curl "http://localhost:5080/api/claims?status=Submitted"

# Check a draft against policy without submitting it
curl "http://localhost:5080/api/claims/6/policy-check"

# Submit, then approve as a named approver
curl -X POST http://localhost:5080/api/claims/5/submit
curl -X POST http://localhost:5080/api/claims/5/approve -H "X-Actor: approver1" \
     -H "Content-Type: application/json" -d '{"comment":"Within policy"}'

# Reject with a reason
curl -X POST http://localhost:5080/api/claims/4/reject -H "X-Actor: approver1" \
     -H "Content-Type: application/json" -d '{"reason":"Duplicate claim"}'

# Monthly totals for the current month, or for a given month
curl "http://localhost:5080/api/reports/monthly-totals"
curl "http://localhost:5080/api/reports/monthly-totals?year=2026&month=11&includeSubmitted=true"

# Audit history of one claim
curl "http://localhost:5080/api/audit?entityType=ExpenseClaim&entityId=5"
```

## Endpoints

| Method | Path | Purpose |
| --- | --- | --- |
| GET | `/api/employees` | List (`search`, `department`, `isActive`, paging) |
| GET | `/api/employees/{id}` | Get one |
| POST | `/api/employees` | Create |
| PUT | `/api/employees/{id}` | Update name, email, department |
| POST | `/api/employees/{id}/deactivate`, `/activate` | Change the active flag |
| GET | `/api/categories` | List (`search`, `kind`, `isActive`, paging) |
| GET | `/api/categories/{id}` | Get one |
| POST | `/api/categories` | Create with policy |
| PUT | `/api/categories/{id}` | Rename and change policy |
| POST | `/api/categories/{id}/deactivate`, `/activate` | Change the active flag |
| GET | `/api/claims` | List (`employeeId`, `status`, `search`, `submittedFrom`, `submittedTo`, `minTotal`, `maxTotal`, paging) |
| GET | `/api/claims/{id}` | Claim with lines, decisions and allowed next statuses |
| POST | `/api/claims` | Create a draft |
| PUT | `/api/claims/{id}` | Change the title of a draft |
| DELETE | `/api/claims/{id}` | Delete a draft |
| POST | `/api/claims/{id}/lines` | Add a line |
| PUT | `/api/claims/{id}/lines/{lineId}` | Change a line |
| DELETE | `/api/claims/{id}/lines/{lineId}` | Remove a line |
| GET | `/api/claims/{id}/policy-check` | Run the policy check only |
| POST | `/api/claims/{id}/submit` | Submit (422 with violations if the check fails) |
| POST | `/api/claims/{id}/approve` | Approve (optional `comment`) |
| POST | `/api/claims/{id}/reject` | Reject (`reason` required) |
| POST | `/api/claims/{id}/pay` | Mark as paid (optional `paymentReference`) |
| GET | `/api/reports/monthly-totals` | Totals per employee and category (`year`, `month`, `employeeId`, `categoryId`, `includeSubmitted`, paging) |
| GET | `/api/audit` | Audit entries (`entityType`, `entityId`, `action`, `actor`, `from`, `to`, paging) |

Errors use problem details (`application/problem+json`): `400` for invalid input (with field
errors), `404` for unknown records and routes, `409` for invalid status changes, duplicates and
stale updates, and `422` for broken business rules (with a `code`, and a `violations` list for
policy failures).

## Project layout

```
src/
  domain/          Entities, status rules, policy evaluator, monthly totals calculator
  application/     Use cases, request validation, paging, DTOs, repository ports
  infrastructure/  Drizzle schema and repositories, change tracking with audit, events, seed data
  api/             Fastify routes, error mapping, settings, server start-up
drizzle/           Generated SQL migrations
test/
  unit/            Domain and validation rules, no database
  integration/     The HTTP API against an in-memory SQLite database
```

Calculation and rule logic (`ExpensePolicyEvaluator`, `MonthlyTotalsCalculator`, `ExpensePolicy`,
the status transition table) lives in plain classes without database access. Routes only read
the request and call an application service. Times come from a `Clock`, so tests use a manual
clock.

## License

Released under the MIT License. See [LICENSE](LICENSE).
