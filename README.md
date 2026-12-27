# portfolio-api

![.NET 11](https://img.shields.io/badge/.NET-11.0-512BD4)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-19-336791)
![Docker](https://img.shields.io/badge/docker-compose-2496ED)
![Tests](https://img.shields.io/badge/tests-63%20passing-2ea44f)
![License](https://img.shields.io/badge/license-MIT-lightgrey)

The API behind my portfolio site: it serves the content the site renders, receives the contact form,
and owns the accounts people sign in with.

## The problem it solves

The site used to carry its projects, skills and services inside the Angular bundle. Every content
change meant a rebuild and a redeploy of the front end, the contact form had nowhere to send
anything, and there was no way for a visitor to have an account at all.

This API moved that content into PostgreSQL, gave the contact form a real destination with
validation, rate limiting and an admin inbox, and added the account lifecycle a portfolio project
needs to be worth reading: registration with an emailed code, sign-in, refresh rotation, password
recovery and Google sign-in.

## Live

- **v1, deployed:** https://portfolio-api-s0v7.onrender.com — `GET /health` reports the runtime and
  whether Postgres answers. This is what the site calls today.
- **v2 (accounts, versioning, OpenAPI)** lives on the `v2-auth` branch and is not deployed. Nothing
  in this branch changes what the live service answers; the unversioned routes the site uses keep
  their original shape.

## Run it

Three commands, no manual setup:

```bash
cp .env.example .env          # then put any 32+ character string in JWT_SIGNING_KEY
docker compose up --build     # API on :8080, PostgreSQL on :5432
open http://localhost:8080/swagger
```

The API applies its migrations and seeds the site content on first boot.

**Getting an account without an SMTP server:** email delivery is switched off when
`EMAIL_SMTP_HOST` is empty, so the six-digit code is written to the API log instead of being sent.
That is a development convenience and a deployment warning: a public instance should set the SMTP
variables, because until it does the codes are readable in its own log.
Register, then read it back:

```bash
curl -s -X POST localhost:8080/api/v1/auth/register \
  -H 'content-type: application/json' \
  -d '{"email":"you@example.com","password":"Correct1horse","displayName":"You"}'

docker compose logs api | grep 'code is' | tail -1     # the six digits
```

An address listed in `ADMIN_EMAILS` becomes an administrator when it registers, which is what the
inbox routes require.

## Endpoints

| Method | Path | Auth | What it does |
| --- | --- | --- | --- |
| GET | `/` | – | Names the service and points at health. |
| GET | `/health` | – | Summary: runtime, version, database up/down. Always 200 while the process is up. |
| GET | `/health/live` | – | Liveness. Answers without touching the database. |
| GET | `/health/ready` | – | Readiness. 503 when a dependency it checks is unhealthy. |
| GET | `/api/v1/version` | – | The commit and version this deployment is running. |
| POST | `/api/v1/auth/register` | – | Creates an unconfirmed account and mails a code. Always 202. |
| POST | `/api/v1/auth/verify-email` | – | Spends the code, confirms the address, returns a session. |
| POST | `/api/v1/auth/sign-in` | – | Password sign-in. |
| POST | `/api/v1/auth/refresh` | – | Rotates the refresh token. |
| POST | `/api/v1/auth/sign-out` | – | Revokes the refresh token. |
| POST | `/api/v1/auth/password/forgot` | – | Mails a reset code. Always 202. |
| POST | `/api/v1/auth/password/reset` | – | Spends the code, replaces the password, ends every session. |
| POST | `/api/v1/auth/google` | – | Verifies a Google ID token and signs the person in. |
| GET | `/api/v1/auth/me` | Bearer | The signed-in account. |
| GET | `/api/v1/accounts/{id}` | Bearer | One account: your own, or any if you are an administrator (403 otherwise). |
| GET | `/api/v1/projects` | – | Paginated, filtered, sorted project list. |
| GET | `/api/v1/projects/{slug}` | – | One project, or a 404 problem document. |
| GET | `/api/v1/content` | – | Everything the site needs in one payload. |
| GET | `/api/v1/skills`, `/api/v1/services` | – | The other two content collections. |
| POST | `/api/contact` | – | The contact form. Validated, rate limited, stored. |
| GET | `/api/contact/messages` | `X-Admin-Key` | The inbox (the unversioned route the site's tooling uses). |

`/api/v1/projects` takes `page`, `pageSize` (max 50), `category`, `featured`, `q` and
`sort` (`sortOrder`, `title`, `-title`, `year`, `-year`), and answers with
`{items, page, pageSize, total, totalPages, hasNext, hasPrevious}` plus an `X-Total-Count` header.

The unversioned `/api/content`, `/api/projects`, `/api/skills`, `/api/services` and `/api/contact`
routes are the contract the deployed site already calls. They are kept as they are.

### Signing in, end to end

```bash
# 1. register (202, one email)
curl -s -X POST localhost:8080/api/v1/auth/register -H 'content-type: application/json' \
  -d '{"email":"you@example.com","password":"Correct1horse"}'

# 2. confirm with the code from the log
curl -s -X POST localhost:8080/api/v1/auth/verify-email -H 'content-type: application/json' \
  -d '{"email":"you@example.com","code":"123456"}'
# → {"accessToken":"…","refreshToken":"…","expiresIn":600,"refreshExpiresIn":1209600,"tokenType":"Bearer"}

# 3. use it
curl -s localhost:8080/api/v1/auth/me -H "authorization: Bearer $ACCESS"

# 4. rotate
curl -s -X POST localhost:8080/api/v1/auth/refresh -H 'content-type: application/json' \
  -d '{"refreshToken":"…"}'
```

The OpenAPI document is at `/openapi/v1.json` and the UI is at `/swagger`.

## Configuration

Every value is an environment variable. Nothing secret is in the repository, and `.env` is not
tracked.

| Variable | Required | Purpose |
| --- | --- | --- |
| `DATABASE_URL` | yes | `postgres://user:pass@host/db?sslmode=…` or an Npgsql connection string. |
| `JWT_SIGNING_KEY` | yes | HMAC key for access tokens, 32 bytes or more. The API refuses to boot without it. |
| `ADMIN_EMAILS` | no | Comma separated addresses that become administrators when they register. |
| `GOOGLE_CLIENT_IDS` | no | Comma separated OAuth client ids. Empty disables Google sign-in. |
| `EMAIL_SMTP_HOST` / `_PORT` / `_USER` / `_PASSWORD` / `EMAIL_FROM` | strongly recommended | SMTP delivery. Without a host the API still boots, warns at every start, and writes the codes to the service log instead of sending them. |
| `CORS_ORIGINS` | no | Comma separated browser origins. |
| `CONTACT_ADMIN_KEY` | yes for the inbox | The key the unversioned inbox route wants. |
| `PORT` | no | Bind port injected by Render. |
| `LOG_LEVEL` | no | Minimum Serilog level, `Information` by default. |

## Tests

```bash
dotnet test api.Tests/PortfolioApi.Tests.csproj      # 63 tests
```

The test project hosts the real API in process with `WebApplicationFactory`, one in-memory database
per test, a captured outbox instead of SMTP, and a stand-in for Google's token verifier. Registration
is exercised the way a person walks it: register, read the code out of the captured email, confirm.

**Every test here can fail, and that was checked rather than assumed.** Each of these mutations was
applied to the implementation, the named test was run and went red, and the mutation was reverted:

| Mutation | Test that caught it |
| --- | --- |
| Remove family revocation on reuse | `Reusing_a_spent_refresh_token_kills_the_replacement_too` |
| Remove the revoked-token check | `A_refresh_token_works_once` |
| Remove the lockout check | `Five_wrong_passwords_lock_the_account_against_the_right_one` |
| Remove the ownership check | `Another_persons_account_is_forbidden_not_hidden` |
| Remove the code burn after five guesses | `The_emailed_code_dies_after_five_wrong_guesses` |
| Stop revoking sessions on reset | `A_password_reset_ends_every_session_the_old_password_started` |
| Remove rate limiting from the auth routes | `The_sign_in_routes_are_rate_limited` |

What these tests do not cover, so nobody reads more into them than is there:

- **No PostgreSQL in the test run.** The suite uses the in-memory provider, which enforces no unique
  index and no column length. The migrations are therefore not exercised by the tests; they were
  applied against a real PostgreSQL 19 instance separately, and the schema it produced was inspected.
- **Google's own verification is stubbed.** The endpoint's logic is covered; the call to Google is
  not.
- **Email delivery is captured, not sent.** The SMTP transport is untested here.
- **`?category=` on the unversioned route** filters with `EF.Functions.ILike`, which only Npgsql
  translates, so the in-memory provider cannot exercise it. The versioned route does the same filter
  portably and is covered.

## Deployment

Render builds the `Dockerfile` and runs the container; `render.yaml` describes the service, with
`DATABASE_URL` set in the dashboard so the credential stays out of the repository. The database is a
free Neon PostgreSQL project.

The Dockerfile is multi-stage: the SDK image builds and publishes, the ASP.NET runtime image runs the
published output as a non-root user, and the container's health check reads `/health/live`.

`GET /api/v1/version` returns the commit the deployment is running (from `RENDER_GIT_COMMIT`, or the
SDK's stamped value), so "is the new build up" has an answer that does not depend on guesswork.

## Decisions and trade-offs

**Refresh tokens rotate, and a reused one kills the family.** A refresh token is a long-lived
credential, so it is stored as a SHA-256 hash, spent on every use, and replaced. If a token that was
already spent comes back, both the thief and the client hold it, so the whole family is revoked and
the person signs in again. The cost is that a client which loses a response has to re-authenticate;
the alternative is a stolen token that keeps working forever.

**PBKDF2 with a self-describing hash.** The stored string is `pbkdf2-sha256$iterations$salt$key`, so
raising the cost later verifies old hashes and upgrades them on the next sign-in instead of locking
everyone out. 210,000 iterations, SHA-256, 16-byte salt. Argon2 would resist GPU attacks better and
is the swap I would make if password hashing were the product; PBKDF2 is in the framework, needs no
native dependency, and is the right default here.

**Nothing tells a stranger whether an address has an account.** Registering an address that already
exists answers exactly like a new one. Sign-in answers a wrong password and an unknown address with
the same status, title and detail, and the unknown-address path still pays for one PBKDF2 hash so
the timing does not answer the question either. The trade-off is a worse error message for a real
person who mistyped; that is what password recovery is for.

**A lockout, not a delay.** Five failed passwords lock the account for fifteen minutes and the
answer is 423 with `Retry-After`. This is a deliberate choice against a per-request delay: a delay
slows one connection, a lockout stops a script, and the lockout expiry is short enough that a person
who forgot which password they used is not stranded.

**Six digits, five guesses, ten minutes.** An emailed code is small enough to type and small enough
to guess, so it is stored hashed, single-use, and burnt after five wrong attempts. Issuing a new code
closes the previous one, so an old code cannot be used later.

**Versioning, with the old routes left alone.** The versioned surface is where the contract may
change; the unversioned routes are what the deployed site calls, so they keep their original shapes.
That means two mappings over one set of handlers, which is duplication — the cheaper alternative was
to break the live site on deploy, which is not a trade I am willing to make.

**Problem documents everywhere.** Including the 401 and 403 the JWT handler would otherwise write
empty. Every refusal carries a `traceId`, which is also on the request's log line, so a report of "it
failed" can be joined to the one line that says why.

**Serilog with JSON in production.** A structured line per request with the method, path, status,
duration and request id. The request id is echoed in the `X-Request-Id` header and only trusted from
the caller when it is short and made of characters that cannot forge a log line.

**Rate limiting by caller, with the attempt budget separate from the accept budget.** The contact
form allows 30 attempts per ten minutes but only five stored messages: a visitor who mistypes their
address must not lose the ability to send. Sign-in, registration and the code endpoints get ten
attempts a minute.

**SmtpClient rather than MailKit.** One fewer dependency for a transport that sends a six-digit code.
MailKit is the swap if delivery needs retries, bounces or attachments.

**No service layer.** The rules that are about one row live in the endpoint; the rules that are not
(tokens, codes, hashing) live in `Auth/` where they are tested without HTTP. A layer that only
forwards calls adds a file to open without adding a place to look.

## Layout

```
Auth/            password hashing, tokens, emailed codes, email transport, Google verification
Data/            EF Core context, connection resolution, design-time factory
Endpoints/       HTTP surface: auth, accounts, content, contact, health, version
Infrastructure/  Serilog setup and the request-id middleware
Migrations/      EF Core migrations
Models/          entities
Seed/            starting content and the boot-time migrate/seed step
api.Tests/       xUnit + WebApplicationFactory integration tests
docs/            architecture, data model and the sequences that matter
```
