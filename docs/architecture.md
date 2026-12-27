# Architecture

The portfolio site is a static Angular application. This API is the only stateful thing behind it:
it serves the content the site renders, receives the contact form, and owns accounts.

```
                ┌──────────────────────┐
   visitor ───▶ │  ahmedali.is-a.dev   │  static site (Angular, Vercel)
                └──────────┬───────────┘
                           │  fetch, CORS from the origins in CORS_ORIGINS
                           ▼
                ┌──────────────────────┐        ┌──────────────────────┐
                │  portfolio-api       │───────▶│  PostgreSQL (Neon)   │
                │  ASP.NET Core 11     │  EF    │  content + accounts  │
                │  Render, Docker      │        └──────────────────────┘
                └──────┬───────────────┘
                       │ SMTP
                       ▼
                  the person's inbox (six-digit codes)
```

## Layers

| Layer | Where | What it owns |
| --- | --- | --- |
| Endpoints | `Endpoints/` | HTTP shape: routes, status codes, problem documents. No business rules. |
| Auth | `Auth/` | Password hashing, token issuance and rotation, emailed codes, Google verification. |
| Data | `Data/`, `Models/` | EF Core context, table configuration, migrations. |
| Infrastructure | `Infrastructure/` | Logging setup and the request-id middleware. |

There is no service layer between endpoints and the context, and that is deliberate: every rule in
this API is a rule about one row or one token, and a layer that only forwards calls would add a file
to open without adding a place to look. The rules that are not about one row live in `Auth/` where
they can be tested without HTTP.

## Request pipeline

The order is a decision, not an accident:

```
RequestIdMiddleware            every line of the request carries one id
UseSerilogRequestLogging       one line per request, with the status and the duration
UseForwardedHeaders            Render and Cloudflare terminate TLS in front of the process
HEAD → GET rewrite             a HEAD answers like a GET with no body instead of 405
security headers               on every response, including errors
UseExceptionHandler            an unhandled failure is a problem document, not a stack trace
UseStatusCodePages             a bare status code still gets a body
UseRouting / UseCors           routing first: CORS runs on a matched endpoint
UseAuthentication/Authorization
UseRateLimiter                 the limiter partitions on the caller, after auth where it matters
endpoints
```

`UseRouting` is called explicitly because the HEAD rewrite has to happen before routing matches a
method: the framework would otherwise insert routing earlier and the rewrite would arrive too late.

## Data model

```
contact_messages            projects                    services            skills
─────────────────           ─────────────               ────────            ──────
id            uuid          id            int           id      int         id       int
name          text          slug          text UQ       slug    text UQ     name     text
email         text          title         text          title   text        category text
subject       text null     summary       text          description text    sort_order int
message       text          description   text          icon    text
contact_kind  text null     category      text          bullets text[]
source        text null     tech_stack    text[]        sort_order int
client_hash   text null     image_url     text null
is_read       bool          live_url      text null
created_at    timestamptz   repo_url      text null
                            summary_ar    text null
                            alt_text      text null        (Arabic mirrors and feature arrays
                            preview_url   text null         omitted above for width)
                            featured      bool
                            year          int null
                            sort_order    int

user_accounts                         refresh_tokens                    email_codes
─────────────                         ──────────────                    ───────────
id                uuid  PK            id            uuid  PK            id          uuid PK
email             text  UQ            user_id       uuid  FK → users    user_id     uuid FK
display_name      text                token_hash    text  UQ            purpose     text
password_hash     text null           family_id     uuid  IX            code_hash   text
email_confirmed_at timestamptz null   created_at    timestamptz         created_at  timestamptz
google_subject    text  UQ null       expires_at    timestamptz         expires_at  timestamptz
created_at        timestamptz         revoked_at    timestamptz null    consumed_at timestamptz null
access_failed_count int               revoked_reason text null           attempts    int
lockout_end       timestamptz null    replaced_by_token_hash text null
role              text                created_by_ip text null
```

Two things in that schema carry the security design:

- `refresh_tokens.token_hash` is a hash, never the token. The plaintext exists only in the response
  that hands it to the client, so a database copy cannot be replayed.
- `refresh_tokens.family_id` groups every token descended from one sign-in. Presenting a token that
  was already spent revokes the whole family in a single update, which is what turns a stolen token
  into a dead session instead of a silent second identity.

## Sequences

**Register and confirm**

```
client                        api                                 database        smtp
  │  POST /api/v1/auth/register │                                      │             │
  ├────────────────────────────▶│ validate, hash the password          │             │
  │                             ├─────────────────────────────────────▶│ user (unconfirmed)
  │                             │ issue a six-digit code, store its hash│             │
  │                             ├─────────────────────────────────────▶│ email_codes │
  │                             ├─────────────────────────────────────────────────────▶ code
  │  202 verification_sent      │                                      │             │
  │◀────────────────────────────┤                                      │             │
  │  POST /verify-email {code}  │                                      │             │
  ├────────────────────────────▶│ compare hashes, spend the code       │             │
  │                             ├─────────────────────────────────────▶│ confirmed_at│
  │  200 {access, refresh}      │                                      │             │
  │◀────────────────────────────┤                                      │             │
```

**Refresh, and what happens when a spent token comes back**

```
client                              api                          database
  │ POST /refresh {token}            │                              │
  ├─────────────────────────────────▶│ hash it, look it up          │
  │                                  ├─────────────────────────────▶│ row, still live
  │                                  │ revoke it, issue its child   │
  │                                  ├─────────────────────────────▶│ revoked + new row
  │ 200 {access, refresh}            │                              │
  │◀─────────────────────────────────┤                              │
  │                                  │                              │
  │ POST /refresh {same token}       │  (a thief, or a replayed client)
  ├─────────────────────────────────▶│ row is already revoked       │
  │                                  │ revoke the whole family      │
  │                                  ├─────────────────────────────▶│ every child dead
  │ 401 invalid_refresh_token        │                              │
  │◀─────────────────────────────────┤                              │
```

**Password reset**

```
client ── POST /password/forgot ──▶ always 202, one code mailed if the address has an account
client ── POST /password/reset  ──▶ code checked, hash replaced, every refresh token revoked
```

The reset revoking every token is the part that matters: a stolen refresh token dies with the
password it was issued under.
