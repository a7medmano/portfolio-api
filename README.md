# Portfolio API

ASP.NET Core 11 minimal API with PostgreSQL (EF Core) behind Ahmed Ali's portfolio site.
It stores contact-form messages and serves the content the site shows (projects, skills, services)
so that content lives in a database instead of hard-coded templates.

## Live

- Base URL: https://portfolio-api-s0v7.onrender.com
- `GET /health` reports the runtime and whether Postgres answers

## Endpoints

| Method | Path | Description |
| --- | --- | --- |
| GET | `/health` | Liveness. Always `200` while the process is up; reports `database: up/down`. |
| GET | `/health/ready` | Readiness. `200` when Postgres answers, `503` otherwise. |
| GET | `/api/content` | Everything the site needs in one payload (projects, services, grouped skills). |
| GET | `/api/projects` | List projects. Optional `?featured=true`, `?category=Dashboard`. |
| GET | `/api/projects/{slug}` | One project. |
| GET | `/api/skills` | Flat skill list; `?grouped=true` groups by category. |
| GET | `/api/services` | Services with their bullet points. |
| POST | `/api/contact` | Contact form. Validates, stores, returns `201`. |
| GET | `/api/contact/messages` | Admin only (`X-Admin-Key`). Optional `?unreadOnly=true&limit=50`. |
| POST | `/api/contact/messages/{id}/read` | Admin only. Marks a message read. |

### POST /api/contact

```json
{
  "name": "Sara Ahmed",
  "email": "sara@example.com",
  "subject": "New Angular dashboard",
  "message": "Hi Ahmed, we need a dashboard for our sales team...",
  "source": "portfolio"
}
```

Validation: `name` 2-100 chars, `email` valid and <= 180 chars, `subject` <= 150 chars,
`message` 10-2000 chars. Invalid input returns `400` with a per-field error map.
The endpoint is rate limited to 5 submissions per IP per 10 minutes and ignores
submissions that fill the hidden `website` honeypot field.

## Configuration

| Variable | Required | Purpose |
| --- | --- | --- |
| `DATABASE_URL` | yes (prod) | `postgres://user:pass@host:port/db` (Render/Heroku form) or an Npgsql connection string. |
| `CONTACT_ADMIN_KEY` | yes (prod) | Shared secret for the admin endpoints, sent as the `X-Admin-Key` header. |
| `CORS_ORIGINS` | no | Comma-separated allowed origins. Defaults to the portfolio domains plus local dev ports. |
| `PORT` | no | Bind port, injected by Render. |

Migrations run automatically at startup (with retries), and the initial content is seeded
once when the content tables are empty.

## Tests

`api.Tests` hosts the API in process (`WebApplicationFactory`) and runs it against an in-memory
database, one per test, so a row one test wrote can never be the reason another test passes. The
rows a test needs are seeded by the test, which keeps the expectation readable next to the assertion.

```bash
dotnet test api.Tests/PortfolioApi.Tests.csproj
```

31 tests, each naming the failure it would catch:

- **Health and root** (`HealthTests`): the root's contract; HEAD answering 200 with no body instead
  of 405; `/health` reporting the database rather than a blind "ok"; `/health/ready` answering 200.
- **Database unreachable** (`UnreachableDatabaseTests`): the same API with a Postgres connection
  string pointing at a closed port, through the real provider. `/health` stays 200 and says "down"
  so the platform does not kill the container, `/health/ready` answers 503 "degraded", and a content
  request answers instead of hanging.
- **Content** (`ContentTests`): the whole-page payload; the Arabic fields and the array fields
  surviving the round trip; sort order; the featured filter; an unknown slug answering 404 with the
  slug it was given; grouped and flat skills; service bullets; CORS allowing the site's origin and
  refusing a stranger's.
- **Contact** (`ContactTests`): the message landing with the fields that were sent; a local mobile
  stored as `+201113098718`; four contacts that could never be answered refused with a field error
  and no row; short messages refused; the honeypot answering 202 and storing nothing; the sixth
  accepted message in the window refused with `Retry-After` and the table still holding five rows;
  the thirty-first attempt refused by the route limiter; the messages route refusing without the
  admin key; listing, the unread filter, marking read, and an unknown id answering 404.

What these tests do not cover, so nobody reads more into them than is there:

- **No Postgres.** The startup tasks run migrations, and there is no database here to migrate, so the
  host skips them when the environment is `Testing` (the one place the tests change how the app runs;
  production never uses that name). Migrations themselves are therefore untested by CI.
- **`?category=` is untested.** It filters with `EF.Functions.ILike`, which only Npgsql translates, so
  the in-memory provider cannot exercise it. The endpoint's other filters are covered.
- **The in-memory provider enforces nothing.** The unique index on `projects.slug` and the column
  length limits are Postgres's job; a value too long for a column passes here.

## Run locally

```bash
export DATABASE_URL="postgres://postgres:postgres@localhost:5432/portfolio_api?sslmode=disable"
export CONTACT_ADMIN_KEY="dev-key"
dotnet run
```

## Docker

```bash
docker build -t portfolio-api .
docker run -p 8080:8080 -e DATABASE_URL=... -e CONTACT_ADMIN_KEY=... portfolio-api
```

## Deploy on Render

`render.yaml` describes the web service (Docker). `DATABASE_URL` is set in the
Render dashboard rather than the file, so the credential stays out of the repository.

The Postgres database lives on Neon (free tier, project `portfolio-api`, region
`eu-central-1`), because a Render workspace can only hold one active free-tier database.
