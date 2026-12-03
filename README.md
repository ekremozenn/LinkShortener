# LinkShortener 🔗

[![CI](https://github.com/ekremozenn/LinkShortener/actions/workflows/ci.yml/badge.svg)](https://github.com/ekremozenn/LinkShortener/actions/workflows/ci.yml)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet)
![EF Core](https://img.shields.io/badge/EF_Core-SQLite-003B57?logo=sqlite)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)

A small, production-minded URL shortener built with **ASP.NET Core 10 Minimal APIs** and **EF Core**.

## Features

- ✂️ Random 7-character codes (no look-alike characters like `0/O`, `1/l`) or **custom aliases**
- ⏳ Optional **expiry** — expired links return `410 Gone`
- 📈 **Click stats** with atomic counters (`ExecuteUpdate`, no read-modify-write races)
- 🛡️ Validation with RFC 7807 `ValidationProblem` responses; only `http`/`https` targets (blocks `javascript:` etc.)
- 🚦 **Rate limiting** on link creation (fixed window per IP, configurable)
- ❤️ **Health checks** (`/health`) including the database
- 📄 **OpenAPI** document in development (`/openapi/v1.json`)
- 🧪 Integration tests with `WebApplicationFactory`, in-memory SQLite and a fake `TimeProvider`
- 🐳 Dockerfile with a non-root user and a volume for the database

## API

| Method | Route | Description |
| --- | --- | --- |
| `POST` | `/api/links` | Create a link → `201` (or `400`, `409` alias taken, `429` rate limited) |
| `GET` | `/{code}` | Redirect → `302` (`404` unknown, `410` expired) |
| `GET` | `/api/links/{code}` | Link details and click stats |
| `DELETE` | `/api/links/{code}` | Delete a link → `204` |
| `GET` | `/health` | Health check |

```http
POST /api/links
Content-Type: application/json

{ "url": "https://github.com/ekremozenn", "alias": "ekrem", "expiresInDays": 30 }
```

```json
{
  "code": "ekrem",
  "shortUrl": "http://localhost:5141/ekrem",
  "targetUrl": "https://github.com/ekremozenn",
  "createdAt": "2026-12-03T12:31:19+00:00",
  "expiresAt": "2027-01-02T12:31:19+00:00",
  "clicks": 0,
  "lastClickedAt": null
}
```

More examples in [`requests.http`](src/LinkShortener.Api/requests.http).

## Run

```bash
dotnet run --project src/LinkShortener.Api
# → http://localhost:5141
```

With Docker:

```bash
docker build -t link-shortener .
docker run -p 8080:8080 -v links-data:/app/data link-shortener
```

### Configuration

| Key | Default | |
| --- | --- | --- |
| `ConnectionStrings:Links` | `Data Source=links.db` | SQLite connection string |
| `RateLimiting:CreatePerMinute` | `20` | Links one IP can create per minute |

## Project structure

```
src/LinkShortener.Api
├── Data/        Link entity, AppDbContext
├── Links/       Endpoints, request/response contracts, validation, code generator
└── Program.cs   Composition root: EF Core, rate limiter, health checks, OpenAPI
tests/LinkShortener.Tests   Integration tests
```

## Test

```bash
dotnet test
```

## License

[MIT](LICENSE)
