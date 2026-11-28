# MediSense AI — Backend API

ASP.NET Core Web API for MediSense AI: a patient app for an early, AI-assisted check (skin photo, voice symptoms, vital signs) that sends results to the patient's own doctor.

- **.NET 10**, ASP.NET Core controllers
- **SQL Server** with Entity Framework Core migrations
- **JWT** sign-in with three roles (Patient, Doctor, Admin) and an `ApprovedDoctor` policy checked against the database
- Email verification and password reset with 6-digit codes (stored hashed, 10-minute lifetime, locked after 5 wrong tries)
- Talks to the Python AI service over HTTP + JSON (a built-in fake service is used until the real one is ready)
- **Scalar** API reference at `/scalar` in Development
- **xUnit** integration tests on a temporary database with a fake AI service

## Projects

| Folder | What it is |
|---|---|
| `MediSenseAPIa/` | The API (open `MediSenseAPIa/MediSenseAPIa.slnx` in Visual Studio) |
| `MediSenseAPIa.Tests/` | Integration tests (xUnit + `WebApplicationFactory`) |

Inside the API: `Models/` (the 9 tables), `Data/` (DbContext, seeding), `Migrations/`, `Controllers/`, `Dtos/`, `Services/` (tokens, OTP, email, files, notifications), `Services/Ai/` (the AI contract, the HTTP client and the fake), `Authorization/` (the ApprovedDoctor policy).

## Run it on your machine

You need the **.NET 10 SDK** and **SQL Server** (Express, Developer or LocalDB). Visual Studio 2026 is optional.

1. **Connection string** — `MediSenseAPIa/appsettings.Development.json` points at `Server=.` (a local default SQL Server instance). With LocalDB use `Server=(localdb)\MSSQLLocalDB;Database=MediSenseDb;Trusted_Connection=True;TrustServerCertificate=True`.

2. **Secrets** — they are never stored in the repository. Set them with user-secrets (run in a normal terminal, from the repository root):

   ```
   dotnet user-secrets set "Jwt:Key" "<at least 32 random characters>" --project MediSenseAPIa
   dotnet user-secrets set "Admin:Email" "admin@medisense.local" --project MediSenseAPIa
   dotnet user-secrets set "Admin:Password" "<an admin password>" --project MediSenseAPIa
   ```

   Without `Jwt:Key` the API still starts in Development with a temporary key (tokens stop working after a restart). Without the admin settings no admin account is created.

3. **Run** — press F5 in Visual Studio, or:

   ```
   dotnet run --project MediSenseAPIa
   ```

   In Development the database is created and migrated automatically. The browser opens the Scalar page at `http://localhost:5296/scalar`.

4. **Verification codes** — while SMTP is not configured, emails (including the 6-digit codes) are written to the console instead of being sent.

## Tests

```
dotnet test MediSenseAPIa.Tests
```

The tests start the whole API on a temporary SQLite database with a controllable fake AI service, so they do not need SQL Server.

## Configuration

Every setting can come from `appsettings.json`, user-secrets (Development) or environment variables on the server (use `__` instead of `:`).

| Setting | What it is |
|---|---|
| `ConnectionStrings__DefaultConnection` | SQL Server connection string |
| `Jwt__Key` | JWT signing key, at least 32 characters (**required outside Development**) |
| `Jwt__Issuer`, `Jwt__Audience`, `Jwt__ExpiryDays` | Token settings (defaults: MediSenseAPI, MediSenseApp, 7) |
| `Smtp__Host`, `Smtp__Port`, `Smtp__Username`, `Smtp__Password`, `Smtp__FromEmail` | Email for verification and password-reset codes |
| `Ai__BaseUrl`, `Ai__UseFake`, `Ai__TimeoutSeconds` | The Python AI service, or the built-in fake |
| `Storage__RootPath` | Where uploaded images and audio are kept (default `App_Data/uploads`, outside `wwwroot`) |
| `Admin__Email`, `Admin__Password` | First admin account, created on startup if missing |

## AI service contract

The JSON the backend sends to and expects from the Python service (snake_case) is defined in `MediSenseAPIa/Services/Ai/AiContracts.cs` and checked by `MediSenseAPIa.Tests/AiContractTests.cs`:

- `POST /skin/analyze` — multipart `image` → condition, Arabic name, confidence, risk level, top predictions, recommendation, optional Grad-CAM image
- `POST /vitals/assess` — reading + last 10 readings + patient context → assessment, risk level, unusual-for-patient flag, trend alert
- `POST /assistant/voice` — multipart `audio` + `context` → transcript, symptoms, risk level, advice, report
- `POST /assistant/chat` — conversation → reply, and when final: symptoms, risk level, advice, report

If the service is down or answers with an error, the API returns **503** with a clear Arabic message and the rest of the app keeps working.

## Deploying

- Set the configuration above as environment variables on the host (at least the connection string, `Jwt__Key`, SMTP and the admin account).
- Migrations are applied automatically only in Development. On the server, apply them with `dotnet ef database update` against the server's connection string, or generate a script with `dotnet ef migrations script --idempotent` and run it in the host's SQL panel.
- The uploads folder must be writable and must survive redeploys.
