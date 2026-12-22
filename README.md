# Portfolio API

ASP.NET Core 8 minimal API with PostgreSQL (EF Core) behind Ahmed Ali's portfolio site.
It stores contact-form messages and serves the content the site shows (projects, skills, services)
so that content lives in a database instead of hard-coded templates.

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
