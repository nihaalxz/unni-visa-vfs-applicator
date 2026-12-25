# Embedded Browser Architecture Audit & Cloudflare Turnstile Failure Investigation

**Project:** `external_applicator_portal` (Texas External Applicator Portal)  
**Audit Mode:** Read-only code, configuration, and log inspection (no application behavior modified)  
**Date:** 2026-12-24  

---

## A. Executive Summary

The Texas External Applicator Portal is a standalone, human-monitored visa/appointment preparation workspace built on an **ASP.NET Core (.NET 9.0)** backend and a **SvelteKit (Svelte 5)** static SPA frontend, backed by **SQL Server** via Entity Framework Core 9.0.

Its live portal interaction feature ("Option A") embeds a server-side **Playwright Chromium** browser (`Microsoft.Playwright` v1.52.0, running headless by default) inside the backend API process (`ApplicatorBrowserSessionService`). The backend captures JPEG frames using Chrome DevTools Protocol (`Page.startScreencast`), streams binary JPEG frames to the frontend over a raw ASP.NET Core **WebSocket** (`/ws/sessions/{draftId}`), and forwards operator mouse, keyboard, scroll, navigation, and `<select>` dropdown actions back to the remote Playwright `IPage`.

When operators access Cloudflare-protected targets (specifically Saudi VFS / Tasheer at `https://connect.tasheer.com/appointment-services/booking-steps`), **Cloudflare Turnstile fails with `"Verification failed. Please try again."`** even when a human operator clicks the widget manually through the live stream.

### Key Architectural Findings
1. **Verified root environment:** All remote pages run inside a singleton headless Playwright Chromium instance (`Headless = true`) on the API server host/container (`mcr.microsoft.com/playwright/dotnet:v1.52.0-noble` in Docker, `chromium_headless_shell` locally on Windows), not on the operator's local desktop browser.
2. **Telemetry gap (critical):** `ApplicatorBrowserSessionService.cs` does **not** attach listeners to `page.Console`, `page.PageError`, `page.RequestFailed`, or `page.Response`. Consequently, no Turnstile error code (e.g., `110200`, `300010`, `600010`), console error, or failed network request is recorded in server logs. That headless Playwright automation signals are causing Turnstile rejection is **strongly suspected** from the verified runtime architecture and failure screenshot, **not yet confirmed** via Turnstile widget telemetry.
3. **Additional streaming & state limitations:**
   - All active browser sessions share a single `IBrowser` process and ephemeral in-memory `IBrowserContext` instances (`ConcurrentDictionary<long, ActiveBrowserSession>`). An API restart destroys all live sessions while leaving `Stage = "BrowserRunning"` in SQL Server.
   - No `X11`, `Xvfb`, `VNC`, or `noVNC` stack exists in `backend/Dockerfile` or `docker-compose.yml`.
   - No portal file-upload/download bridge or popup/new-tab (`target="_blank"`) handler exists inside the embedded browser.
4. **Recommended direction:** Move external portal execution out of server-side headless Playwright and into an **operator-controlled local browser** (either **Option G: Hybrid Web Portal + Chrome/Edge Extension** as primary recommendation, or **Option E: Remote Interactive Desktop with standard headed Chrome + noVNC** only if strict server-side IP/session centralization is required).

---

## B. Technology Stack

### 1. Backend Framework & Packages
- **Runtime / SDK:** .NET 9.0 (`net9.0`, local SDK `9.0.308` verified)
- **Web Framework:** ASP.NET Core 9.0 Web API + Raw WebSockets (`UseWebSockets`)
- **Database:** SQL Server (`mcr.microsoft.com/mssql/server:2022-latest` in Docker; `(localdb)\MSSQLLocalDB` in dev), EF Core `9.0.0`
- **Authentication:** JWT Bearer (`HS256` symmetric key) + BCrypt password hashing

**NuGet Packages (from `.csproj` files):**

| Project | Package | Version | File |
| :--- | :--- | :--- | :--- |
| `TexasApplicatorPortal.Api` | `BCrypt.Net-Next` | `4.0.3` | `backend/src/TexasApplicatorPortal.Api/TexasApplicatorPortal.Api.csproj:9` |
| `TexasApplicatorPortal.Api` | `Microsoft.AspNetCore.Authentication.JwtBearer` | `9.0.0` | `backend/src/TexasApplicatorPortal.Api/TexasApplicatorPortal.Api.csproj:10` |
| `TexasApplicatorPortal.Api` | `Microsoft.EntityFrameworkCore.Design` | `9.0.0` | `backend/src/TexasApplicatorPortal.Api/TexasApplicatorPortal.Api.csproj:11` |
| `TexasApplicatorPortal.Api` | `Swashbuckle.AspNetCore` | `6.6.2` | `backend/src/TexasApplicatorPortal.Api/TexasApplicatorPortal.Api.csproj:15` |
| `TexasApplicatorPortal.Application` | `Microsoft.EntityFrameworkCore` | `9.0.0` | `backend/src/TexasApplicatorPortal.Application/TexasApplicatorPortal.Application.csproj:9` |
| `TexasApplicatorPortal.Application` | `Microsoft.Extensions.Configuration.Abstractions` | `10.0.9` | `backend/src/TexasApplicatorPortal.Application/TexasApplicatorPortal.Application.csproj:10` |
| `TexasApplicatorPortal.Infrastructure` | `BCrypt.Net-Next` | `4.0.3` | `backend/src/TexasApplicatorPortal.Infrastructure/TexasApplicatorPortal.Infrastructure.csproj:13` |
| `TexasApplicatorPortal.Infrastructure` | `Microsoft.EntityFrameworkCore.Design` | `9.0.0` | `backend/src/TexasApplicatorPortal.Infrastructure/TexasApplicatorPortal.Infrastructure.csproj:14` |
| `TexasApplicatorPortal.Infrastructure` | `Microsoft.EntityFrameworkCore.SqlServer` | `9.0.0` | `backend/src/TexasApplicatorPortal.Infrastructure/TexasApplicatorPortal.Infrastructure.csproj:18` |
| `TexasApplicatorPortal.Infrastructure` | `Microsoft.Playwright` | `1.52.0` | `backend/src/TexasApplicatorPortal.Infrastructure/TexasApplicatorPortal.Infrastructure.csproj:19` |
| `TexasApplicatorPortal.Infrastructure` | `System.IdentityModel.Tokens.Jwt` | `8.19.1` | `backend/src/TexasApplicatorPortal.Infrastructure/TexasApplicatorPortal.Infrastructure.csproj:20` |
| `TexasApplicatorPortal.UnitTests` | `Microsoft.EntityFrameworkCore.InMemory` | `9.0.0` | `backend/tests/TexasApplicatorPortal.UnitTests/TexasApplicatorPortal.UnitTests.csproj:10` |
| `TexasApplicatorPortal.UnitTests` | `Microsoft.Extensions.Configuration` | `10.0.9` | `backend/tests/TexasApplicatorPortal.UnitTests/TexasApplicatorPortal.UnitTests.csproj:11` |
| `TexasApplicatorPortal.UnitTests` | `Microsoft.NET.Test.Sdk` | `17.12.0` | `backend/tests/TexasApplicatorPortal.UnitTests/TexasApplicatorPortal.UnitTests.csproj:12` |
| `TexasApplicatorPortal.UnitTests` | `xunit` | `2.9.2` | `backend/tests/TexasApplicatorPortal.UnitTests/TexasApplicatorPortal.UnitTests.csproj:13` |
| `TexasApplicatorPortal.UnitTests` | `xunit.runner.visualstudio` | `2.8.2` | `backend/tests/TexasApplicatorPortal.UnitTests/TexasApplicatorPortal.UnitTests.csproj:14` |

### 2. Frontend Framework & Packages
- **UI Framework:** Svelte `5.63.0` (`^5.56.1` in `package.json`), runes mode enabled (`frontend/svelte.config.js:8`)
- **App Framework:** SvelteKit `2.70.4` (`^2.63.0`), static SPA build via `@sveltejs/adapter-static` `^3.0.10` (`fallback: 'index.html'`)
- **Build Tool / Dev Server:** Vite `8.4.6` (`^8.0.16`), port `5180` (`frontend/vite.config.ts:8-11`)
- **Styling:** Tailwind CSS `4.3.5` (`^4.3.2`) via `@tailwindcss/vite` `^4.3.2`
- **Icons / TypeScript:** `lucide-svelte` `1.0.1`, TypeScript `6.0.3`, `svelte-check` `^4.6.0`
- **Production Static Host:** `nginx:alpine` serving `/app/build` (`frontend/Dockerfile:10-13`)

### 3. Database & Authentication Architecture
- **DbContext:** `ApplicatorDbContext` (`backend/src/TexasApplicatorPortal.Infrastructure/Persistence/ApplicatorDbContext.cs`)
  - Tables: `applicator_users`, `applicator_drafts`, `applicator_applicants`, `applicator_step_logs`, `applicator_ocr_usage_logs`.
  - Migrations auto-run on API startup via `await db.Database.MigrateAsync();` (`Program.cs:123`), followed by default local user seeding (`Program.cs:124, 129-153`).
- **Authentication:**
  - `POST /api/auth/login` verifies BCrypt hash against `applicator_users` and returns a signed JWT (`JwtTokenService.cs:29-58`, expiry clamped 15–4320 min, default 720 min).
  - Frontend stores JWT and user object in browser `localStorage` under keys `tx_applicator_token` and `tx_applicator_user` (`frontend/src/lib/api.ts:111-133`).
  - REST requests send `Authorization: Bearer <token>` (`frontend/src/lib/api.ts:138`).
  - WebSocket `/ws/sessions/{draftId}` authenticates via `?access_token=<jwt>` query parameter intercepted in `JwtBearerEvents.OnMessageReceived` (`Program.cs:40-53`).
- **Frontend–Backend Communication:**
  - Direct cross-origin calls from `http://localhost:5180` (or `PUBLIC_API_URL`) to `http://localhost:5155` (or container-exposed port), enabled by ASP.NET Core CORS (`Cors:AllowedOrigins`, `AllowCredentials()`).
  - REST JSON + `multipart/form-data` (passport uploads) over HTTP/HTTPS.
  - Full-duplex WebSocket (`/ws/sessions/{draftId}`) carrying binary JPEG frames (server -> client) and JSON control/input messages (bidirectional). No SignalR is used.

---

## C. Relevant Project File Tree

```text
external_applicator_portal/
├── .env.example
├── docker-compose.yml
├── README.md
├── backend/
│   ├── Dockerfile
│   ├── TexasApplicatorPortal.sln
│   ├── src/
│   │   ├── TexasApplicatorPortal.Api/
│   │   │   ├── Program.cs                              # Auth, CORS, WebSockets, /ws/sessions/{draftId}
│   │   │   ├── TexasApplicatorPortal.Api.csproj
│   │   │   ├── appsettings.json
│   │   │   ├── appsettings.Development.json
│   │   │   ├── Properties/launchSettings.json
│   │   │   └── Controllers/
│   │   │       ├── AuthController.cs                   # /api/auth/login, /api/auth/me
│   │   │       ├── DraftsController.cs                 # /api/drafts/* & /session/{status,start,step,close}
│   │   │       └── OcrController.cs                    # /api/ocr/{status,extract}
│   │   ├── TexasApplicatorPortal.Application/
│   │   │   ├── TexasApplicatorPortal.Application.csproj
│   │   │   ├── Common/Interfaces/IApplicatorDbContext.cs
│   │   │   ├── Common/Options/ApplicatorOptions.cs     # BrowserSessionOptions & DedicatedOcrOptions
│   │   │   └── Features/Applicator/
│   │   │       ├── DraftService.cs                     # Draft CRUD, passport upload, applicant edits
│   │   │       └── IApplicatorServices.cs              # IApplicatorBrowserSessionService, IDraftService
│   │   ├── TexasApplicatorPortal.Contracts/
│   │   │   ├── TexasApplicatorPortal.Contracts.csproj
│   │   │   └── Applicator/ApplicatorContracts.cs       # DTOs and request records
│   │   ├── TexasApplicatorPortal.Domain/
│   │   │   ├── TexasApplicatorPortal.Domain.csproj
│   │   │   └── Entities/
│   │   │       ├── ApplicatorApplicant.cs
│   │   │       ├── ApplicatorAudit.cs                  # ApplicatorStepLog, ApplicatorOcrUsageLog
│   │   │       ├── ApplicatorDraft.cs
│   │   │       └── ApplicatorUser.cs                   # ApplicatorTargets & ApplicatorStages constants
│   │   └── TexasApplicatorPortal.Infrastructure/
│   │       ├── DependencyInjection.cs                  # Singleton browser service & target adapters
│   │       ├── TexasApplicatorPortal.Infrastructure.csproj
│   │       ├── Migrations/
│   │       │   ├── 20261224095551_InitialCreate.cs
│   │       │   └── 20261224132640_AddApplicantIssueDate.cs
│   │       ├── Persistence/ApplicatorDbContext.cs
│   │       ├── Services/Auth/JwtTokenService.cs
│   │       ├── Services/Browser/
│   │       │   ├── ApplicatorBrowserSessionService.cs  # Playwright + CDP screencast + WS input bridge
│   │       │   ├── BahrainVisaApplicatorAdapter.cs     # GuidedFormDomHelpers + Bahrain A0S adapter
│   │       │   ├── BahrainVisaCheckApplicatorAdapter.cs# Bahrain E01 status-check adapter
│   │       │   ├── IGuidedTargetAdapter.cs
│   │       │   └── SaudiVfsApplicatorAdapter.cs        # Saudi VFS / Tasheer adapter
│   │       └── Services/Ocr/
│   │           ├── DedicatedGeminiPassportOcrService.cs
│   │           └── IcaoPassportMrzParser.cs
│   └── tests/TexasApplicatorPortal.UnitTests/
│       ├── ApplicatorUnitTests.cs
│       └── TexasApplicatorPortal.UnitTests.csproj
└── frontend/
    ├── Dockerfile
    ├── package.json
    ├── package-lock.json
    ├── svelte.config.js
    ├── tsconfig.json
    ├── vite.config.ts
    └── src/
        ├── app.css
        ├── app.html
        ├── lib/api.ts                                  # API client, TARGET_OPTIONS, WS_BASE_URL
        └── routes/
            ├── +layout.svelte                          # Auth guard & top header
            ├── +page.svelte                            # Draft dashboard & Create Draft modal
            ├── login/+page.svelte                      # JWT login screen
            └── applications/[id]/+page.svelte          # Studio UI, OCR review & live browser canvas
```

---

## D. Current Architecture Diagram

```mermaid
flowchart TD
    Operator["Operator Browser (Chrome/Edge at localhost:5180)"]
    SPA["SvelteKit SPA (Static Build / Vite Dev)"]
    ApiHttp["ASP.NET Core 9.0 REST Controllers (DraftsController / OcrController / AuthController)"]
    ApiWs["ASP.NET Core WebSocket Endpoint (/ws/sessions/draftId)"]
    DraftSvc["DraftService + DedicatedGeminiPassportOcrService"]
    Db["SQL Server (TexasApplicatorPortalDb)"]
    BrowserSvc["ApplicatorBrowserSessionService (Singleton)"]
    Chromium["Headless Playwright Chromium Process (v1.52.0)"]
    Ctx["Per-Draft Ephemeral IBrowserContext + IPage + CDP Session"]
    Adapters["IGuidedTargetAdapter (Bahrain A0S / Bahrain E01 / Saudi VFS)"]
    Gemini["Dedicated Gemini Vision API"]
    ExtSites["External Portals (connect.tasheer.com / www.evisa.gov.bh)"]
    Turnstile["Cloudflare Turnstile (Verification Failed)"]

    Operator --> SPA
    SPA -->|"HTTPS/HTTP REST + JWT Bearer"| ApiHttp
    SPA -->|"WebSocket Binary JPEG + JSON Input + ?access_token"| ApiWs
    ApiHttp --> DraftSvc
    DraftSvc --> Db
    DraftSvc --> Gemini
    ApiHttp -->|"start / step / close / status"| BrowserSvc
    ApiWs --> BrowserSvc
    BrowserSvc --> Adapters
    BrowserSvc -->|"Owns singleton IBrowser"| Chromium
    Chromium --> Ctx
    Ctx -->|"CDP Page.screencastFrame JPEG"| BrowserSvc
    BrowserSvc -->|"Mouse / Keyboard / Select / Nav"| Ctx
    Ctx -->|"Automated Headless Session"| ExtSites
    ExtSites --> Turnstile
```

---

## E. Complete Business Workflow

### 1. Purpose of the Applicator Module
The portal is an isolated operator workbench for preparing visa and appointment applications using dedicated passport OCR (`APPLICATOR_OCR_GEMINI_API_KEY`), human-verifying extracted applicant data, and assisting form entry on third-party government/appointment portals while keeping CAPTCHAs, OTPs, final review, and payment strictly under human control.

### 2. External Websites Accessed
Defined in `ApplicatorTargets` (`ApplicatorUser.cs:5-10`), `BrowserSessionOptions` (`ApplicatorOptions.cs:29-31`), and `appsettings.json:36-38`:
- **`SaudiVfs` (Saudi VFS Appointment):** `https://connect.tasheer.com/appointment-services/booking-steps` (`SaudiVfsApplicatorAdapter.cs:28`)
- **`BahrainVisa` (Bahrain VISA Applicator):** `https://www.evisa.gov.bh/VISA/visaInput?nav=A0S&A0S=a` (`BahrainVisaApplicatorAdapter.cs:302`)
- **`BahrainVisaCheck` (Bahrain VISA Check):** `https://www.evisa.gov.bh/VISA/visaInput?nav=E01&E01=e` (`BahrainVisaCheckApplicatorAdapter.cs:27`)

### 3. End-to-End Steps, Automation vs. Human Control
1. **Login (`/login`):** Operator signs in via `POST /api/auth/login` (`AuthController.cs:24`); JWT stored in `localStorage`.
2. **Draft Creation (`/`):** Operator clicks **New Application**, selects destination portal (`SaudiVfs`, `BahrainVisa`, or `BahrainVisaCheck`), enters optional visa category, VFS center (only if `SaudiVfs`), customer email/phone, and notes -> `POST /api/drafts` (`DraftsController.cs:61`). Stage starts at `DraftCreated`.
3. **Passport Upload & OCR (`/applications/[id]`):**
   - **Automated:** Operator uploads JPG/PNG/WebP/PDF -> `POST /api/drafts/{draftId}/applicants/passport` (`DraftsController.cs:71`). `DedicatedGeminiPassportOcrService` extracts `firstName`, `lastName`, `passportNumber`, `dateOfBirth`, `issueDate`, `expiryDate`, `nationalityCode`, `issuingCountryCode`, `gender`, `mrzLine1`, `mrzLine2` (`DedicatedGeminiPassportOcrService.cs:229-249`). `IcaoPassportMrzParser` validates ICAO TD3 check digits and reconciles visual OCR against MRZ (`DedicatedGeminiPassportOcrService.cs:307-425`). Original passport file is saved on the API host under `<AppContext.BaseDirectory>/storage/passports/{ReferenceCode}/{guid}{ext}` (`DraftService.cs:178-184`).
4. **Human Verification of Applicant & Contact Details:**
   - **Human:** Operator reviews/edits fields (including `IssueDate`) and clicks **Confirm & Save** / **Update Details** -> `PUT /api/drafts/{draftId}/applicants/{applicantId}`. When all applicants have `IsHumanVerified = true`, draft stage transitions from `DraftCreated` to `OcrVerified` (`DraftService.cs:271-274`).
5. **Start Live Browser:**
   - **Automated:** Operator clicks **Start Live Browser** -> `POST /api/drafts/{draftId}/session/start`. Backend launches/reuses singleton headless Chromium, creates an isolated `IBrowserContext` + `IPage` + `ICDPSession`, starts `Page.startScreencast`, navigates to the target entry URL (`WaitUntilState.DOMContentLoaded`, 45s timeout), runs `DetectCaptchaOrSecurityBarrierAsync`, and sets stage to `WaitingForHumanAction` or `BrowserRunning` (`ApplicatorBrowserSessionService.cs:89-174`). Frontend connects WebSocket to `/ws/sessions/{draftId}`.
6. **Human Navigation & Cloudflare / CAPTCHA / OTP Interaction:**
   - **Human:** Operator clicks, scrolls, types, navigates URLs, and uses the floating `<select>` overlay inside the live viewport to pass entry gates, pick VFS centers/appointment slots, or solve image CAPTCHAs/OTPs.
   - **Where Cloudflare appears:** On `connect.tasheer.com/appointment-services/booking-steps` (and historically `visa.vfsglobal.com`), Cloudflare Turnstile renders inside a cross-origin challenge iframe (`challenges.cloudflare.com`) on the entry/booking flow. `GuidedFormDomHelpers.DetectBarrierAsync` scans DOM text/title/iframe `src` for `turnstile`, `cloudflare`/`captcha`, etc. (`BahrainVisaApplicatorAdapter.cs:18-47`).
   - **Before & After Verification:** Before verification, the portal refuses to issue clearance or advance past the booking/login gate. After verification succeeds in a normal session, Cloudflare sets clearance cookies (e.g., `cf_clearance`) and/or a single-use Turnstile token (`cf-turnstile-response`) bound to the form submission and browser TLS/session context.
   - **Same Browser Session Requirement:** **Yes.** Both Cloudflare clearance cookies/Turnstile tokens and downstream portal state (JSF `ViewState`/session cookies on `evisa.gov.bh`, booking session/CSRF tokens on `connect.tasheer.com`) require the exact same browser session/cookie jar to continue through form fill, slot lock, and payment.
7. **Guided Auto-Fill (`Fill Visible Fields`):**
   - **Automated (Operator-Triggered):** Clicking **Fill Visible Fields** posts `POST /api/drafts/{draftId}/session/step` with `Action = "AutoFill"` (`DraftsController.cs:148`).
   - **Field Mapping:**
     - `BahrainVisaApplicatorAdapter` (`BahrainVisaApplicatorAdapter.cs:335-398`) runs `FillMatchingInputsAsync` (by `name`/`id`/`placeholder` substring) + `FillByVisibleLabelsAsync` (DOM row text matching for text inputs, `<select>` dropdowns for `Sex`/`Nationality`, and 3-select `Day`/`Month`/`Year` split date rows for `Date of Birth`, `Passport Issue Date`, and `Passport Expiry Date`).
     - `SaudiVfsApplicatorAdapter` (`SaudiVfsApplicatorAdapter.cs:68-81`) runs `FillMatchingInputsAsync` for `first`/`given`, `last`/`surname`, `passport`/`traveldoc`, `dob`/`birth` (`dd/MM/yyyy`), `issuedate`/`dateofissue`/`issue` (`dd/MM/yyyy`), `expiry`/`validuntil` (`dd/MM/yyyy`), `email`/`mail`, `phone`/`mobile`/`contact`, `center`/`centre`, `category`/`visatype`.
   - **Safety Guards:** Both adapters detect security barriers (`WaitingForHumanAction`), payment screens (`WaitingForPayment`), and final submit buttons (`WaitingForFinalReview`), and **never** click Submit or Pay (`BahrainVisaApplicatorAdapter.cs:309-329, 396-404`; `SaudiVfsApplicatorAdapter.cs:36-56, 83-92`).
8. **Document Uploads & Downloads on External Portals:**
   - **Not implemented in embedded browser:** Passport files are stored on the backend solely for OCR (`DraftService.cs:178-184`). There is **no** file-upload handler (`page.FileChooser`) or download handler (`page.Download`) in `ApplicatorBrowserSessionService.cs` or `+page.svelte` to transfer files to/from external visa portals.
9. **Manual Final Submission, Payment & Reference Recording:**
   - **Human:** Operator manually completes payment (**Payment Step** -> `MarkPayment`) and final submit in the portal, then clicks **Mark Submitted**, optionally enters the external government/VFS reference number (`ExternalReferenceNo`), and clicks **Confirm Completed** (`Action = "Complete"` -> sets `Stage = "Completed"`, `CompletedAtUtc`, and logs to `applicator_step_logs` at `ApplicatorBrowserSessionService.cs:233-242`).

---

## F. Browser Implementation Details

### 1. Component Inventory
| Component | Role | File & Lines |
| :--- | :--- | :--- |
| `BrowserSessionOptions` | Viewport, scale, quality, idle timeout, URLs | `backend/src/TexasApplicatorPortal.Application/Common/Options/ApplicatorOptions.cs:20-32` |
| `IApplicatorBrowserSessionService` | Service contract | `backend/src/TexasApplicatorPortal.Application/Features/Applicator/IApplicatorServices.cs:45-58` |
| `ApplicatorBrowserSessionService` | Singleton Playwright/CDP manager & WS bridge | `backend/src/TexasApplicatorPortal.Infrastructure/Services/Browser/ApplicatorBrowserSessionService.cs:27-903` |
| `IGuidedTargetAdapter` | Target portal adapter contract | `backend/src/TexasApplicatorPortal.Infrastructure/Services/Browser/IGuidedTargetAdapter.cs:8-22` |
| `GuidedFormDomHelpers` | Barrier/payment/submit detection & DOM fill | `backend/src/TexasApplicatorPortal.Infrastructure/Services/Browser/BahrainVisaApplicatorAdapter.cs:16-289` |
| `BahrainVisaApplicatorAdapter` | Bahrain Apply (`A0S`) adapter | `backend/src/TexasApplicatorPortal.Infrastructure/Services/Browser/BahrainVisaApplicatorAdapter.cs:291-416` |
| `BahrainVisaCheckApplicatorAdapter` | Bahrain Status Check (`E01`) adapter | `backend/src/TexasApplicatorPortal.Infrastructure/Services/Browser/BahrainVisaCheckApplicatorAdapter.cs:1-37` |
| `SaudiVfsApplicatorAdapter` | Saudi VFS / Tasheer adapter | `backend/src/TexasApplicatorPortal.Infrastructure/Services/Browser/SaudiVfsApplicatorAdapter.cs:1-104` |
| `DraftsController` | REST session lifecycle endpoints | `backend/src/TexasApplicatorPortal.Api/Controllers/DraftsController.cs:114-188` |
| `Program.cs` WebSocket Map | `/ws/sessions/{draftId:long}` endpoint | `backend/src/TexasApplicatorPortal.Api/Program.cs:96-119` |
| `DependencyInjection` | Registers adapters & singleton session service | `backend/src/TexasApplicatorPortal.Infrastructure/DependencyInjection.cs:38-40` |
| `applications/[id]/+page.svelte` | Screencast viewer, input forwarder, select overlay | `frontend/src/routes/applications/[id]/+page.svelte:65-233, 818-1006` |

### 2. Browser Engine, Initialization & Isolation
- **Engine & Playwright Version:** `Microsoft.Playwright` NuGet `1.52.0`. Local cache (`C:\Users\nihaa\AppData\Local\ms-playwright`) has `chromium-1169` / `chromium_headless_shell-1169` (plus `1208`, `1228`); Docker image uses `mcr.microsoft.com/playwright/dotnet:v1.52.0-noble`.
- **Execution Location:** Runs **on the API backend host/container**, not on the operator's local machine.
- **Initialization & Lifecycle:**
  - `ApplicatorBrowserSessionService` is registered as a **Singleton** (`DependencyInjection.cs:40`).
  - `_browser` (`IBrowser`) is lazily initialized inside `EnsureBrowserAsync` guarded by `_browserInitLock` (`ApplicatorBrowserSessionService.cs:288-319`), and reused across **all** drafts and operators until API shutdown (`DisposeAsync`) or disconnect.
  - Launch args (`ApplicatorBrowserSessionService.cs:299-310`): `Headless = _options.Headless` (`true`), `--no-sandbox`, `--disable-dev-shm-usage`, `--high-dpi-support=1`, `--window-size=1600,1000`, optional `ExecutablePath`.
  - Per-draft session (`StartSessionAsync`, lines `120-135`) creates a fresh `IBrowserContext` (`ViewportSize = 1600x1000`, `DeviceScaleFactor = 2.0`, `Locale = "en-US"`, `TimezoneId = "Asia/Bahrain"`), a single `IPage`, and an `ICDPSession`.
- **Operator Isolation:** Each draft gets its own `IBrowserContext` (separate cookie/storage jar) and is authorization-checked against `draft.OperatorUserId == userId || role == "Admin"` (`QueryAuthorizedDraft`, lines `344-352`). However, all contexts run inside the **same Chromium browser process** (`_browser`).

### 3. Streaming Architecture & Performance Limitations
- **CDP Screencasting (`StartScreencastAsync`, lines `408-448`):** Calls `Page.enable` and `Page.startScreencast` with `format: "jpeg"`, `quality: 92` (clamped 35–95), `maxWidth: 3200`, `maxHeight: 2000`, `everyNthFrame: 1`. Every `Page.screencastFrame` callback immediately acknowledges (`Page.screencastFrameAck`), decodes base64 to `byte[]`, caches `_lastFrame`, and broadcasts binary WebSocket frames to all sockets attached to that `draftId`.
- **Frontend Rendering (`+page.svelte:144-184`):** WebSocket (`binaryType = 'arraybuffer'`) wraps each frame in `new Blob([event.data], { type: 'image/jpeg' })`, creates an object URL (revoking the prior URL), and updates `<img src={frameSrc}>`.
- **Input Forwarding (`+page.svelte:192-265`, `ApplicatorBrowserSessionService.cs:524-621`):**
  - Pointer coordinates are mapped linearly from `frameImgEl.getBoundingClientRect()` to CSS viewport coordinates (`remoteWidth` × `remoteHeight`, `1600×1000`).
  - Events forwarded: `mousemove`, `mousedown`, `mouseup`, `wheel`, `keydown`, `keyup`, `type` (`InsertTextAsync`), `navigate`, `back`, `reload`, and `select_option`.
  - `<select>` workaround (`TryEmitSelectMenuAsync` / `ApplySelectOptionAsync`, lines `623-776`): Because headless Chromium native `<select>` popups render outside CDP's screencast compositor surface, left-click `mouseup` inspects `document.elementFromPoint` / `activeElement` across same-origin frames, sends a `select_menu` JSON payload with options and rect, renders a floating Svelte dropdown over the image, and applies selections via Playwright `IElementHandle.SelectOptionAsync`.
  - **No viewport resize:** There is no resize message; viewport stays fixed at `1600×1000`.
- **Performance & Functional Bottlenecks:**
  1. **Unthrottled `mousemove` over serialized `_inputLock`:** Every pixel `mousemove` in Svelte triggers a WebSocket JSON frame and awaits `Page.Mouse.MoveAsync` inside `_inputLock` (`ApplicatorBrowserSessionService.cs:527`), creating input queue lag under rapid mouse movement.
  2. **High per-frame payload without backpressure:** Streaming up to `3200×2000` JPEG at quality `92` with `everyNthFrame: 1` and awaiting `ws.SendAsync` sequentially per socket can saturate slow WAN connections (e.g., Coolify cloud deployment to operator desktop).
  3. **No popup/new-tab (`window.open` / `target="_blank"`) handling:** Only the initial `page` is screencast; links opening a new tab leave the operator viewing the old tab.
  4. **No file upload/download bridge** for external portal document attachments.

---

## G. Session Management

- **Creation:** `POST /api/drafts/{draftId}/session/start` creates an `ActiveBrowserSession` keyed by `draftId` in `ConcurrentDictionary<long, ActiveBrowserSession> _sessions` (`ApplicatorBrowserSessionService.cs:29`). Calling `start` while active attaches to the existing session (`lines 99-111`).
- **Termination:**
  1. Explicit `POST /api/drafts/{draftId}/session/close` removes from `_sessions` and disposes CDP, `IBrowserContext`, and WebSockets (`lines 263-273, 791-808`).
  2. Background `Timer` (`_idleCleanupTimer`) runs every 2 minutes and disposes sessions where `LastActivityUtc < UtcNow - IdleTimeoutMinutes` (default `30`, clamped `5–180`, `lines 45, 354-364`).
  3. Server shutdown calls `DisposeAsync`.
- **Cookies & Local Storage:** Ephemeral in-memory inside `IBrowserContext`. `StorageStatePath` is never saved or restored. Closing a session or restarting the API wipes all cookies (`cf_clearance`, JSF/portal session cookies, `localStorage`).
- **Concurrency:** Multiple drafts can run simultaneously in `_sessions` with **no upper concurrency cap** (`MaxConcurrentSessions` does not exist). Multiple WebSocket clients can attach to the same `draftId`, sharing `_lastFrame` and broadcasting frames (`_sockets` dictionary).
- **Recovery After Refresh / Disconnect / Restart:**
  - **Browser refresh:** If the API process has not restarted, `GET /api/drafts/{id}` returns `hasActiveBrowserSession: true` and `activeBrowserUrl`, so `loadDraft()` automatically calls `connectWebSocket()`, receives `meta` + cached `_lastFrame`, and resumes seamlessly (`+page.svelte:119-121`).
  - **WebSocket drop:** No automatic reconnect loop exists in `+page.svelte`; the user must refresh or restart.
  - **API restart:** All in-memory `_sessions` are lost. However, SQL Server still holds `Stage = "BrowserRunning"` (`applicator_drafts`), causing the UI to show the `"Live Browser Active"` badge and `"Live session open..."` pause banner alongside `"Live browser is stopped"` (observed directly in `/applications/1`).
- **State Lost if Browser Engine/Host Changes:** Any mid-flight portal session cookies, Cloudflare `cf_clearance` cookies, multi-step wizard state, or unrecorded reference numbers held only in the remote Chromium context are lost if the browser session is closed or moved.

---

## H. Deployment Architecture

- **Backend Container (`backend/Dockerfile`):**
  - Build stage: `mcr.microsoft.com/dotnet/sdk:9.0`
  - Runtime stage: `mcr.microsoft.com/playwright/dotnet:v1.52.0-noble` (Ubuntu 24.04 Noble with Playwright .NET + Chromium runtime dependencies pre-installed; `ASPNETCORE_URLS=http://+:8080`).
- **Frontend Container (`frontend/Dockerfile`):**
  - Build stage: `node:22-alpine` (`npm ci`, `PUBLIC_API_URL` build arg, `npm run build` static output).
  - Runtime stage: `nginx:alpine` serving `/usr/share/nginx/html` with SPA fallback `try_files $uri $uri/ /index.html;`.
- **Orchestration (`docker-compose.yml`):**
  - `sqlserver` (`mcr.microsoft.com/mssql/server:2022-latest`, `1435:1433`, volume `applicator_sql_data`).
  - `api` (`./backend/Dockerfile`, `5155:8080`, `ASPNETCORE_ENVIRONMENT=Production`, `ApplicatorBrowser__Headless: "true"`).
  - `web` (`./frontend/Dockerfile`, `5180:80`, `PUBLIC_API_URL=http://localhost:5155`).
- **X11 / Xvfb / VNC / noVNC:** **Not installed** in `backend/Dockerfile` or `docker-compose.yml`.
- **Coolify Configuration:** **None found** in the repository (no `coolify*`, `.github/`, or Traefik label definitions exist in `external_applicator_portal`).
- **Reverse Proxy & WebSockets:** `frontend/Dockerfile`'s Nginx does **not** reverse-proxy `/api` or `/ws`; the static SPA connects directly to `PUBLIC_API_URL` (`API_BASE_URL` / `WS_BASE_URL` in `frontend/src/lib/api.ts:1-5`). If deployed behind Coolify/Traefik in production over HTTPS, TLS termination must forward WebSocket `Upgrade` / `Connection: Upgrade` headers to port `8080` of the `api` container, and `PUBLIC_API_URL` must be an `https://` URL (which `WS_BASE_URL` converts to `wss://`).
- **Resource & Concurrency Limits:** **None configured** in `docker-compose.yml` (no `mem_limit`, `cpus`, or `shm_size` — note `--disable-dev-shm-usage` is passed to Chromium as a workaround for Docker's default 64MB `/dev/shm`), and no max-session cap exists in `ApplicatorBrowserSessionService`.
- **Dev vs. Prod Differences:**
  - Dev uses Windows host, `(localdb)\MSSQLLocalDB`, `vite dev` on `:5180`, `dotnet run` on `:5155`, Swagger enabled (`Program.cs:81-85`), `appsettings.Development.json` (Vertex express Gemini endpoint + key).
  - Prod (`docker-compose.yml`) uses Linux `noble` container, SQL Server 2022 container, Nginx static files, `ASPNETCORE_ENVIRONMENT=Production` (Swagger off), env-var injected secrets (`ConnectionStrings__DefaultConnection`, `Jwt__Key`, `DedicatedOcr__Gemini__ApiKey`).

---

## I. Cloudflare Failure Analysis

### 1. Verified Findings (Directly Observed in Repo, Logs, and Uploaded Screenshot)
1. **Screenshot (`media_1798122178213_66a75213.png`):** Shows the Cloudflare Turnstile widget displaying a red exclamation mark, `"Verification failed"`, `"Troubleshoot"`, `"CLOUDFLARE"`, and `"Verification failed. Please try again. [Retry]"`.
2. **Automated Browser Environment (`ApplicatorBrowserSessionService.cs:120-135, 299-315` & `appsettings.json:31-38`):**
   - Pages open inside Playwright `1.52.0` headless Chromium (`Headless = true`, `chromium_headless_shell` locally / `playwright/dotnet:v1.52.0-noble` in Docker).
   - Launch arguments include `--no-sandbox`, `--disable-dev-shm-usage`, `--high-dpi-support=1`, `--window-size=1600,1000`.
   - `NewContextAsync` sets `DeviceScaleFactor = 2.0`, `Locale = "en-US"`, `TimezoneId = "Asia/Bahrain"`.
   - Target URL is `https://connect.tasheer.com/appointment-services/booking-steps` (`SaudiVfsEntryUrl`).
3. **Absence of Browser Telemetry in Code (`ApplicatorBrowserSessionService.cs` & `task-270.log`):**
   - `ApplicatorBrowserSessionService.cs` has **no** handlers on `page.Console`, `page.PageError`, `page.RequestFailed`, or `page.Response`.
   - `task-270.log` (live API log from this session) shows only ASP.NET Core startup and EF Core SQL queries — **0 browser console messages, 0 Turnstile error codes, 0 network failure records**.
4. **Cross-Origin Frame Handling:** `DetectBarrierAsync` (`BahrainVisaApplicatorAdapter.cs:22-24`) reads `iframe.src` / `title` (`turnstile`, `captcha`, etc.) rather than accessing cross-origin Turnstile DOM. `TryEmitSelectMenuAsync` (`ApplicatorBrowserSessionService.cs:777-805`) catches and ignores cross-origin frame access errors.

### 2. Confirmed vs. Suspected Causes
| Diagnostic Item | Status | Evidence / Assessment |
| :--- | :--- | :--- |
| Browser console errors | **Not available** | Not logged by `ApplicatorBrowserSessionService`. |
| Turnstile error code (e.g. `110200` / `300010` / `600010`) | **Not available** | Widget shows `"Verification failed"` + `"Troubleshoot"` link; exact code was not captured. |
| Failed network requests / CSP errors | **Not available** | No `RequestFailed` / `Response` logging exists. |
| Automated/headless Chromium detection | **Suspected (Primary Hypothesis)** | Playwright headless Chromium sets `navigator.webdriver = true`, uses `HeadlessChrome` / headless shell signatures and Playwright CDP runtime artifacts, and proxies mouse events artificially (`Page.Mouse.MoveAsync` / `DownAsync` / `UpAsync`) over WebSocket — all standard Turnstile risk signals that cause verification failure even with human clicks. |
| Host IP / VPN / Datacenter IP reputation | **Unverified Possible Factor** | Depending on whether the screenshot came from local dev or a Coolify cloud server, datacenter IPs (and timezone/IP mismatch if `TimezoneId = "Asia/Bahrain"` differs from server IP geolocation) can also trigger Turnstile failures. |
| Click coordinate or iframe targeting issue | **Ruled out for widget trigger** | The widget transitioned from initial state to `"Verification failed"` and shows `"Please try again."` / `"Retry"`, meaning the click or challenge execution occurred and Cloudflare's backend/script rejected the verification. |

---

## K. Alternative Architecture Feasibility Comparison

| Option | Compatibility with Existing Arch | Preserves Auto-Fill | Preserves Doc Uploads | Legitimate Result Retrieval | Human Verification Support | Backend Changes | Frontend Changes | Deployment Complexity | Security & Privacy | Known Limitations | Est. Effort |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **A. Standard local Chrome/Edge + manual verification** | High (uses existing OCR & draft UI) | Partial (copy-paste or bookmarklet only) | Manual in local browser | Manual ref # entry (same as today) | **Native (100%)** | Low (disable/remove browser session UI or keep optional) | Low (replace live pane with "Open Portal" + copy helpers) | **Very Low** | High (no server browser state; PII stays on operator browser) | Loses automated 1-click field filling on Bahrain/Tasheer | 1–2 days |
| **B. Browser extension for operator-assisted form filling** | High (pairs with existing REST API & JWT) | **Yes (100%, often better DOM access)** | Partial/Yes (operator picks local file; extension can't bypass OS file dialog silently without operator click) | **Yes** (extension can read confirmation ref # with operator consent) | **Native (100%)** | Low (CORS + optional draft token/manifest endpoint) | Low–Med (extension trigger / sync status in studio) | Medium (unpackaged/private Chrome Web Store distribution to operators) | High (scoped permissions to `evisa.gov.bh`, `connect.tasheer.com`, and portal API) | Requires operators to install/update extension; Chrome/Edge only | 1–2 weeks |
| **C. Local .NET desktop companion app** | Medium (calls existing REST API) | Partial/Yes (via CDP/extension/clipboard) | Limited unless paired with extension/WebView2 | Manual or extension-assisted | **Native** if launching Chrome; risky if automating | Low | Low | High (Windows installer, code signing, auto-update) | Medium (local token storage) | Heavyweight for something a browser extension handles natively | 2–4 weeks |
| **D. WebView2-based desktop app** | Medium | **Yes** (`ExecuteScriptAsync` in WebView2) | Manual in WebView2 | **Yes** (host app reads confirmation DOM after submit) | **High** (Edge WebView2 uses real Edge binary, not Playwright headless; though some strict anti-bot systems still prefer full browser profile) | Low–Med | Medium (replaces web studio browser pane or wraps SPA) | High (Windows-only MSIX/installer, WebView2 runtime) | Medium (embedded credentials/cookies in desktop profile) | Windows-only; still an embedded container rather than user's primary Chrome/Edge profile | 2–3 weeks |
| **E. Remote interactive desktop (headed real Chrome + Xvfb + VNC/noVNC or WebRTC)** | High (keeps everything inside web portal UI) | **Medium–High** (via Chrome extension or local CDP if enabled—though CDP flag can still signal automation) | **Yes** (server mounts/exposes downloaded passport file inside remote desktop) | **Yes** (manual or extension) | **Medium** (headed real Chrome passes far better than Playwright headless shell, **but** datacenter/cloud server IP reputation on Coolify can still fail Turnstile!) | Medium–High (session orchestration, container-per-user or Xvfb display manager, noVNC proxy) | Medium (embed noVNC/WebRTC canvas instead of JPEG WebSocket) | **Very High** (heavy RAM/CPU per container, Xvfb/VNC/websockify, Coolify multi-container scaling) | Medium–Low (sensitive PII/passports & payment sessions live on server desktop) | High server resource cost (500MB–1.5GB RAM per operator); cloud datacenter IP may still trigger Turnstile | 2–3 weeks |
| **F. Official external website API integration** | Cleanest if available | N/A (API payload) | N/A (API upload) | **Yes (100%)** | N/A (server-to-server) | High (API client) | Low | Low | Highest | **Not publicly available** for `evisa.gov.bh` or `connect.tasheer.com` (requires government/Tasheer B2B partnership) | Blocked / External |
| **G. Hybrid: Existing Web Portal + Operator Local Browser + Extension** | **Highest** (preserves 100% of OCR, DB, drafts, audit logs) | **Yes (100%)** (extension fetches verified applicant JSON from API and fills active tab on demand) | **Yes** (operator downloads passport from portal or selects local file directly in portal) | **Yes** (extension offers "Save Reference # to Draft" button after submit) | **Native (100%)** (genuine local Chrome/Edge, real residential/office IP, zero Playwright/CDP flags) | Low (add passport download endpoint if needed + CORS for extension origin) | Low–Med (studio shows "Open in Local Browser" + extension connection/sync state) | Low–Medium (private Chrome/Edge extension + existing web deployment; drops Playwright from API container!) | **High** (operator's real browser handles payments/OTPs; JWT-scoped API access; no server-side payment screen capture) | Operators must use Chrome/Edge with the internal extension installed | 1–2 weeks |

---

## L. Recommended Production Architecture

### Primary Recommendation: **Option G — Hybrid Web Portal + Operator-Controlled Local Browser Extension**

1. **Why it solves the Cloudflare Turnstile failure legitimately:**
   - The target portals (`connect.tasheer.com`, `evisa.gov.bh`) run directly in the operator's **standard, non-automated local Chrome/Edge** over their real office/residential network, with zero Playwright/CDP/headless signals. No anti-bot bypass or spoofing is needed.
2. **How existing portal capabilities are preserved:**
   - **Passport OCR & Review:** Unchanged (`DedicatedGeminiPassportOcrService` + `/applications/[id]`).
   - **Guided Auto-Fill:** Port the pure DOM-matching logic from `BahrainVisaApplicatorAdapter` / `SaudiVfsApplicatorAdapter` (`FillMatchingInputsAsync` & `FillByVisibleLabelsAsync`) into a lightweight **Manifest V3 Chrome/Edge extension** content script triggered only when the operator clicks **"Fill This Page"** in the extension side-panel/popup.
   - **Document Uploads:** Add an authenticated endpoint (`GET /api/drafts/{draftId}/applicants/{applicantId}/passport`) so the operator can download/drag the verified passport image directly from the studio into the portal's file picker.
   - **Reference Capture & Audit:** Keep `PUT /api/drafts/{draftId}` and `POST /api/drafts/{draftId}/session/step` (`MarkPayment`, `Complete`) — the extension can either read the visible reference number on the confirmation page into a prefilled prompt or let the operator confirm it in the studio.
3. **Operational & Security Gains:**
   - Eliminates heavy Chromium/Playwright memory overhead (`~300–600MB+` per instance) and WebSocket JPEG streaming bandwidth from the backend API container (`backend/Dockerfile` can revert to lightweight `mcr.microsoft.com/dotnet/aspnet:9.0`).
   - Card/BENEFIT payment screens never stream through the portal backend.

### Fallback Recommendation (Only if Zero-Install Browser UI is Mandatory): **Option A (Immediate) -> Option E (with Residential/Office Egress)**
- **Immediate zero-effort fallback (Option A):** Keep the portal as the OCR + data-preparation workspace, add one-click "Copy" buttons per field (including Issue Date) and "Open Portal" links in `/applications/[id]`, and let operators paste/submit in their normal browser for Cloudflare-gated sites.
- **Option E caveat:** Running real headed Chrome inside Xvfb + noVNC on Coolify removes Playwright flags, **but** if Coolify runs on a cloud VPS (Hetzner/AWS/DO), Cloudflare Turnstile may still reject datacenter IPs unless traffic egresses via a clean non-datacenter network.

---

## M. Missing Information & Unanswered Questions

1. **Exact Turnstile Error Code & Console Telemetry:** What error code is shown when clicking the `"Troubleshoot"` link on the Turnstile widget (e.g., `110200` domain mismatch, `300010`/`300030` challenge failure, `600010` generic failure), and what appears in browser DevTools Console / Network?
2. **Runtime Environment of the Screenshot:** Did the failure occur on local Windows dev (`localhost:5155`) or on a deployed Coolify/cloud server (where datacenter IP reputation also applies)?
3. **Coolify / Production Proxy Configuration:** No Coolify manifest or reverse-proxy config exists in this repository; TLS, WebSocket timeout, and proxy header behavior in production cannot be verified from repo files alone.
4. **Target Website Account & Document Requirements:** On `connect.tasheer.com` and `evisa.gov.bh (nav=A0S)`, which later steps require uploading passport/photo/hotel PDFs, and are operators currently uploading those manually?
5. **Operator Environment Constraints:** Are all operators on managed Windows/macOS desktops using Chrome or Edge where an internal enterprise/unpacked extension can be installed, or do operators require zero-install access from locked-down devices?

---

## J. Relevant Source Code & Sanitized Configurations

*(Appendices below contain sanitized configurations and the complete source code of the browser subsystem as inspected on disk.)*

### J.1 Sanitized `backend/src/TexasApplicatorPortal.Api/appsettings.json`

```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.AspNetCore": "Warning"
    }
  },
  "AllowedHosts": "*",
  "ConnectionStrings": {
    "DefaultConnection": "Server=(localdb)\\MSSQLLocalDB;Database=TexasApplicatorPortalDb;Trusted_Connection=True;TrustServerCertificate=True;"
  },
  "Jwt": {
    "Issuer": "TexasApplicatorPortal",
    "Audience": "TexasApplicatorPortalClients",
    "Key": "[REDACTED_JWT_KEY]",
    "ExpiryMinutes": 720
  },
  "DedicatedOcr": {
    "DailySoftLimit": 500,
    "Gemini": {
      "BaseUrl": "https://generativelanguage.googleapis.com/v1beta",
      "Model": "gemini-3.5-flash-lite",
      "ThinkingLevel": "LOW",
      "TimeoutSeconds": 45,
      "ApiKey": "[REDACTED_GEMINI_API_KEY]"
    }
  },
  "ApplicatorBrowser": {
    "Headless": true,
    "ExecutablePath": "",
    "ScreencastQuality": 92,
    "ViewportWidth": 1600,
    "ViewportHeight": 1000,
    "DeviceScaleFactor": 2.0,
    "IdleTimeoutMinutes": 30,
    "BahrainVisaEntryUrl": "https://www.evisa.gov.bh/VISA/visaInput?nav=A0S&A0S=a",
    "BahrainVisaCheckEntryUrl": "https://www.evisa.gov.bh/VISA/visaInput?nav=E01&E01=e",
    "SaudiVfsEntryUrl": "https://connect.tasheer.com/appointment-services/booking-steps"
  },
  "Cors": {
    "AllowedOrigins": [
      "http://localhost:5173",
      "http://localhost:5180",
      "http://localhost:4173",
      "http://localhost:3000"
    ]
  }
}
```

### J.2 Sanitized `backend/src/TexasApplicatorPortal.Api/appsettings.Development.json`

```json
{
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.AspNetCore": "Warning"
    }
  },
  "ConnectionStrings": {
    "DefaultConnection": "Server=(localdb)\\MSSQLLocalDB;Database=TexasApplicatorPortalDb;Trusted_Connection=True;TrustServerCertificate=True;"
  },
  "DedicatedOcr": {
    "Gemini": {
      "BaseUrl": "https://aiplatform.googleapis.com/v1",
      "Model": "gemini-3.5-flash-lite",
      "ApiKey": "[REDACTED_GEMINI_API_KEY]"
    }
  }
}
```

*(Note: `appsettings.Development.json` has no `ApplicatorBrowser` section; all browser settings fall back to `appsettings.json`.)*

### J.3 `backend/Dockerfile`, `frontend/Dockerfile`, `docker-compose.yml`, and `.env.example`

**`backend/Dockerfile`:**
```dockerfile
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
WORKDIR /src

COPY TexasApplicatorPortal.sln ./
COPY src/TexasApplicatorPortal.Domain/TexasApplicatorPortal.Domain.csproj src/TexasApplicatorPortal.Domain/
COPY src/TexasApplicatorPortal.Contracts/TexasApplicatorPortal.Contracts.csproj src/TexasApplicatorPortal.Contracts/
COPY src/TexasApplicatorPortal.Application/TexasApplicatorPortal.Application.csproj src/TexasApplicatorPortal.Application/
COPY src/TexasApplicatorPortal.Infrastructure/TexasApplicatorPortal.Infrastructure.csproj src/TexasApplicatorPortal.Infrastructure/
COPY src/TexasApplicatorPortal.Api/TexasApplicatorPortal.Api.csproj src/TexasApplicatorPortal.Api/
RUN dotnet restore src/TexasApplicatorPortal.Api/TexasApplicatorPortal.Api.csproj

COPY . .
RUN dotnet publish src/TexasApplicatorPortal.Api/TexasApplicatorPortal.Api.csproj -c Release -o /app/publish /p:UseAppHost=false

# Playwright runtime with Chromium pre-installed
FROM mcr.microsoft.com/playwright/dotnet:v1.52.0-noble AS runtime
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "TexasApplicatorPortal.Api.dll"]
```

**`frontend/Dockerfile`:**
```dockerfile
FROM node:22-alpine AS build
WORKDIR /app
COPY package*.json ./
RUN npm ci
COPY . .
ARG PUBLIC_API_URL=http://localhost:5155
ENV PUBLIC_API_URL=${PUBLIC_API_URL}
RUN npm run build

FROM nginx:alpine AS runtime
COPY --from=build /app/build /usr/share/nginx/html
RUN printf 'server {\n\tlisten 80;\n\tlocation / {\n\t\troot /usr/share/nginx/html;\n\t\ttry_files $uri $uri/ /index.html;\n\t}\n}\n' > /etc/nginx/conf.d/default.conf
EXPOSE 80
```

**`docker-compose.yml` (sanitized placeholders):**
```yaml
services:
  sqlserver:
    image: mcr.microsoft.com/mssql/server:2022-latest
    environment:
      ACCEPT_EULA: "Y"
      MSSQL_SA_PASSWORD: "${APPLICATOR_SQL_PASSWORD:-[REDACTED_SQL_PASSWORD]}"
    ports:
      - "1435:1433"
    volumes:
      - applicator_sql_data:/var/opt/mssql

  api:
    build:
      context: ./backend
      dockerfile: Dockerfile
    depends_on:
      - sqlserver
    environment:
      ASPNETCORE_ENVIRONMENT: Production
      ConnectionStrings__DefaultConnection: "Server=sqlserver,1433;Database=TexasApplicatorPortalDb;User Id=sa;Password=${APPLICATOR_SQL_PASSWORD:-[REDACTED_SQL_PASSWORD]};TrustServerCertificate=True;"
      Jwt__Key: "${APPLICATOR_JWT_KEY:-[REDACTED_JWT_KEY]}"
      DedicatedOcr__Gemini__ApiKey: "${APPLICATOR_OCR_GEMINI_API_KEY:-}"
      ApplicatorBrowser__Headless: "true"
      Cors__AllowedOrigins__0: "http://localhost:5180"
    ports:
      - "5155:8080"

  web:
    build:
      context: ./frontend
      dockerfile: Dockerfile
      args:
        PUBLIC_API_URL: "http://localhost:5155"
    depends_on:
      - api
    ports:
      - "5180:80"

volumes:
  applicator_sql_data:
```

**Relevant Environment Variable Names (`.env.example` & `docker-compose.yml`):**
- `APPLICATOR_OCR_GEMINI_API_KEY` (maps to `DedicatedOcr__Gemini__ApiKey`)
- `APPLICATOR_SQL_PASSWORD` (maps into `ConnectionStrings__DefaultConnection` & `MSSQL_SA_PASSWORD`)
- `APPLICATOR_JWT_KEY` (maps to `Jwt__Key`)
- `ApplicatorBrowser__Headless`
- `Cors__AllowedOrigins__0`
- `PUBLIC_API_URL` (frontend build-time arg)
- `ASPNETCORE_ENVIRONMENT`, `ASPNETCORE_URLS`

### J.4 Browser-Related Dependency Declarations

**`backend/src/TexasApplicatorPortal.Infrastructure/TexasApplicatorPortal.Infrastructure.csproj`:**
```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net9.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>

  <ItemGroup>
    <FrameworkReference Include="Microsoft.AspNetCore.App" />
  </ItemGroup>

  <ItemGroup>
    <PackageReference Include="BCrypt.Net-Next" Version="4.0.3" />
    <PackageReference Include="Microsoft.EntityFrameworkCore.Design" Version="9.0.0">
      <IncludeAssets>runtime; build; native; contentfiles; analyzers; buildtransitive</IncludeAssets>
      <PrivateAssets>all</PrivateAssets>
    </PackageReference>
    <PackageReference Include="Microsoft.EntityFrameworkCore.SqlServer" Version="9.0.0" />
    <PackageReference Include="Microsoft.Playwright" Version="1.52.0" />
    <PackageReference Include="System.IdentityModel.Tokens.Jwt" Version="8.19.1" />
  </ItemGroup>

  <ItemGroup>
    <ProjectReference Include="..\TexasApplicatorPortal.Application\TexasApplicatorPortal.Application.csproj" />
    <ProjectReference Include="..\TexasApplicatorPortal.Domain\TexasApplicatorPortal.Domain.csproj" />
  </ItemGroup>
</Project>
```

**`frontend/package.json`:**
```json
{
  "name": "texas-applicator-portal-frontend",
  "private": true,
  "version": "0.1.0",
  "type": "module",
  "scripts": {
    "dev": "vite dev",
    "build": "vite build",
    "preview": "vite preview",
    "prepare": "svelte-kit sync || echo ''",
    "check": "svelte-kit sync && svelte-check --tsconfig ./tsconfig.json"
  },
  "devDependencies": {
    "@sveltejs/adapter-static": "^3.0.10",
    "@sveltejs/kit": "^2.63.0",
    "@sveltejs/vite-plugin-svelte": "^7.1.2",
    "@tailwindcss/vite": "^4.3.2",
    "lucide-svelte": "^1.0.1",
    "svelte": "^5.56.1",
    "svelte-check": "^4.6.0",
    "tailwindcss": "^4.3.2",
    "typescript": "^6.0.3",
    "vite": "^8.0.16"
  }
}
```

### J.5 `backend/src/TexasApplicatorPortal.Application/Common/Options/ApplicatorOptions.cs`

```csharp
namespace TexasApplicatorPortal.Application.Common.Options;

public sealed class DedicatedOcrOptions
{
    public const string SectionName = "DedicatedOcr";
    public GeminiOcrOptions Gemini { get; set; } = new();
    public int DailySoftLimit { get; set; } = 500;
}

public sealed class GeminiOcrOptions
{
    public string BaseUrl { get; set; } = "https://generativelanguage.googleapis.com/v1beta";
    public string Model { get; set; } = "gemini-3.5-flash-lite";
    public string ThinkingLevel { get; set; } = "LOW";
    public int TimeoutSeconds { get; set; } = 45;
    public string? ApiKey { get; set; }
}

public sealed class BrowserSessionOptions
{
    public const string SectionName = "ApplicatorBrowser";
    public bool Headless { get; set; } = true;
    public string? ExecutablePath { get; set; }
    public int ScreencastQuality { get; set; } = 92;
    public int ViewportWidth { get; set; } = 1600;
    public int ViewportHeight { get; set; } = 1000;
    public float DeviceScaleFactor { get; set; } = 2.0f;
    public int IdleTimeoutMinutes { get; set; } = 30;
    public string BahrainVisaEntryUrl { get; set; } = "https://www.evisa.gov.bh/VISA/visaInput?nav=A0S&A0S=a";
    public string BahrainVisaCheckEntryUrl { get; set; } = "https://www.evisa.gov.bh/VISA/visaInput?nav=E01&E01=e";
    public string SaudiVfsEntryUrl { get; set; } = "https://connect.tasheer.com/appointment-services/booking-steps";
}
```

### J.6 `DependencyInjection.cs` and `Program.cs` (Sanitized)

**`backend/src/TexasApplicatorPortal.Infrastructure/DependencyInjection.cs`:**
```csharp
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TexasApplicatorPortal.Application.Common.Interfaces;
using TexasApplicatorPortal.Application.Common.Options;
using TexasApplicatorPortal.Application.Features.Applicator;
using TexasApplicatorPortal.Infrastructure.Persistence;
using TexasApplicatorPortal.Infrastructure.Services.Auth;
using TexasApplicatorPortal.Infrastructure.Services.Browser;
using TexasApplicatorPortal.Infrastructure.Services.Ocr;

namespace TexasApplicatorPortal.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddApplicatorInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? "Server=(localdb)\\MSSQLLocalDB;Database=TexasApplicatorPortalDb;Trusted_Connection=True;TrustServerCertificate=True;";

        services.AddDbContext<ApplicatorDbContext>(options =>
            options.UseSqlServer(connectionString));

        services.AddScoped<IApplicatorDbContext>(sp => sp.GetRequiredService<ApplicatorDbContext>());

        services.Configure<DedicatedOcrOptions>(configuration.GetSection(DedicatedOcrOptions.SectionName));
        services.Configure<BrowserSessionOptions>(configuration.GetSection(BrowserSessionOptions.SectionName));
        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));

        services.AddHttpClient("DedicatedPassportOcr");

        services.AddScoped<IJwtTokenService, JwtTokenService>();
        services.AddScoped<IDedicatedPassportOcrService, DedicatedGeminiPassportOcrService>();
        services.AddScoped<IDraftService, DraftService>();

        services.AddSingleton<IGuidedTargetAdapter, BahrainVisaApplicatorAdapter>();
        services.AddSingleton<IGuidedTargetAdapter, BahrainVisaCheckApplicatorAdapter>();
        services.AddSingleton<IGuidedTargetAdapter, SaudiVfsApplicatorAdapter>();
        services.AddSingleton<IApplicatorBrowserSessionService, ApplicatorBrowserSessionService>();

        return services;
    }
}
```

**`backend/src/TexasApplicatorPortal.Api/Program.cs` (seeded dev passwords redacted):**
```csharp
using System;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using TexasApplicatorPortal.Application.Features.Applicator;
using TexasApplicatorPortal.Domain.Entities;
using TexasApplicatorPortal.Infrastructure;
using TexasApplicatorPortal.Infrastructure.Persistence;
using TexasApplicatorPortal.Infrastructure.Services.Auth;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

builder.Services.AddApplicatorInfrastructure(builder.Configuration);

var jwtSection = builder.Configuration.GetSection(JwtOptions.SectionName);
var jwtOptions = jwtSection.Get<JwtOptions>() ?? new JwtOptions();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidAudience = jwtOptions.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.Key))
        };

        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/ws/sessions"))
                {
                    context.Token = accessToken;
                }
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
                     ?? ["http://localhost:5173", "http://localhost:5180", "http://localhost:3000"];

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.WithOrigins(allowedOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors();
app.UseWebSockets(new WebSocketOptions
{
    KeepAliveInterval = TimeSpan.FromSeconds(20)
});

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "TexasApplicatorPortal.Api" }));

app.Map("/ws/sessions/{draftId:long}", async (
    long draftId,
    HttpContext context,
    IApplicatorBrowserSessionService browserService) =>
{
    if (!context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }

    if (context.User.Identity?.IsAuthenticated != true)
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return;
    }

    long.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId);
    var role = context.User.FindFirstValue(ClaimTypes.Role) ?? "Operator";

    using var webSocket = await context.WebSockets.AcceptWebSocketAsync();
    await browserService.AttachWebSocketAsync(draftId, userId, role, webSocket, context.RequestAborted);
}).RequireAuthorization();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ApplicatorDbContext>();
    await db.Database.MigrateAsync();
    await SeedUsersAsync(db);
}

app.Run();

static async Task SeedUsersAsync(ApplicatorDbContext db)
{
    if (!await db.Users.AnyAsync())
    {
        db.Users.AddRange(
            new ApplicatorUser
            {
                Name = "Portal Admin",
                Email = "admin@texasapplicator.local",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("[REDACTED_SEED_PASSWORD]"),
                Role = "Admin",
                IsActive = true
            },
            new ApplicatorUser
            {
                Name = "Visa Operator",
                Email = "operator@texasapplicator.local",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("[REDACTED_SEED_PASSWORD]"),
                Role = "Operator",
                IsActive = true
            }
        );
        await db.SaveChangesAsync();
    }
}
```

### J.7 `backend/src/TexasApplicatorPortal.Api/Controllers/DraftsController.cs`

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TexasApplicatorPortal.Application.Features.Applicator;
using TexasApplicatorPortal.Contracts.Applicator;

namespace TexasApplicatorPortal.Api.Controllers;

[ApiController]
[Route("api/drafts")]
[Authorize]
public sealed class DraftsController : ControllerBase
{
    private readonly IDraftService _draftService;
    private readonly IApplicatorBrowserSessionService _browserService;

    public DraftsController(
        IDraftService draftService,
        IApplicatorBrowserSessionService browserService)
    {
        _draftService = draftService;
        _browserService = browserService;
    }

    private (long UserId, string Role) CurrentActor()
    {
        long.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId);
        var role = User.FindFirstValue(ClaimTypes.Role) ?? "Operator";
        return (userId, role);
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ApplicatorDraftSummaryDto>>> List(CancellationToken ct)
    {
        var (userId, role) = CurrentActor();
        return Ok(await _draftService.ListDraftsAsync(userId, role, ct));
    }

    [HttpGet("{draftId:long}")]
    public async Task<ActionResult<ApplicatorDraftDetailDto>> Get(long draftId, CancellationToken ct)
    {
        var (userId, role) = CurrentActor();
        try
        {
            var draft = await _draftService.GetDraftAsync(draftId, userId, role, ct);
            return draft == null ? NotFound() : Ok(draft);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    [HttpPost]
    public async Task<ActionResult<ApplicatorDraftDetailDto>> Create([FromBody] CreateDraftRequest request, CancellationToken ct)
    {
        var (userId, _) = CurrentActor();
        var created = await _draftService.CreateDraftAsync(userId, request, ct);
        return CreatedAtAction(nameof(Get), new { draftId = created.Id }, created);
    }

    [HttpPut("{draftId:long}")]
    public async Task<ActionResult<ApplicatorDraftDetailDto>> Update(long draftId, [FromBody] UpdateDraftRequest request, CancellationToken ct)
    {
        var (userId, role) = CurrentActor();
        var updated = await _draftService.UpdateDraftAsync(draftId, userId, role, request, ct);
        return updated == null ? NotFound() : Ok(updated);
    }

    [HttpPost("{draftId:long}/applicants/passport")]
    [RequestSizeLimit(15 * 1024 * 1024)]
    public async Task<ActionResult<ApplicatorApplicantDto>> UploadPassport(
        long draftId,
        IFormFile file,
        CancellationToken ct)
    {
        if (file == null || file.Length == 0)
            return BadRequest(new { message = "Passport file is required." });

        using var ms = new MemoryStream();
        await file.CopyToAsync(ms, ct);

        var (userId, role) = CurrentActor();
        try
        {
            var applicant = await _draftService.UploadPassportAndExtractAsync(
                draftId, userId, role, ms.ToArray(), file.FileName, file.ContentType, ct);
            return Ok(applicant);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPut("{draftId:long}/applicants/{applicantId:long}")]
    public async Task<ActionResult<ApplicatorApplicantDto>> UpdateApplicant(
        long draftId,
        long applicantId,
        [FromBody] UpsertApplicantRequest request,
        CancellationToken ct)
    {
        var (userId, role) = CurrentActor();
        var updated = await _draftService.UpdateApplicantAsync(draftId, applicantId, userId, role, request, ct);
        return updated == null ? NotFound() : Ok(updated);
    }

    [HttpDelete("{draftId:long}/applicants/{applicantId:long}")]
    public async Task<IActionResult> DeleteApplicant(long draftId, long applicantId, CancellationToken ct)
    {
        var (userId, role) = CurrentActor();
        var deleted = await _draftService.DeleteApplicantAsync(draftId, applicantId, userId, role, ct);
        return deleted ? NoContent() : NotFound();
    }

    [HttpGet("{draftId:long}/session/status")]
    public async Task<ActionResult<BrowserSessionStatusDto>> SessionStatus(long draftId, CancellationToken ct)
    {
        var (userId, role) = CurrentActor();
        try
        {
            return Ok(await _browserService.GetStatusAsync(draftId, userId, role, ct));
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
    }

    [HttpPost("{draftId:long}/session/start")]
    public async Task<ActionResult<StartSessionResponse>> StartSession(long draftId, CancellationToken ct)
    {
        var (userId, role) = CurrentActor();
        try
        {
            return Ok(await _browserService.StartSessionAsync(draftId, userId, role, ct));
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
    }

    [HttpPost("{draftId:long}/session/step")]
    public async Task<ActionResult<StartSessionResponse>> ExecuteStep(
        long draftId,
        [FromBody] BrowserStepActionRequest request,
        CancellationToken ct)
    {
        var (userId, role) = CurrentActor();
        try
        {
            return Ok(await _browserService.ExecuteGuidedStepAsync(draftId, userId, role, request, ct));
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (Exception ex) when (ex is InvalidOperationException || ex is ArgumentException)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("{draftId:long}/session/close")]
    public async Task<IActionResult> CloseSession(long draftId, CancellationToken ct)
    {
        var (userId, role) = CurrentActor();
        try
        {
            await _browserService.CloseSessionAsync(draftId, userId, role, ct);
            return NoContent();
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
    }
}
```

### J.8 `backend/src/TexasApplicatorPortal.Infrastructure/Services/Browser/ApplicatorBrowserSessionService.cs`

```csharp
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;
using TexasApplicatorPortal.Application.Common.Interfaces;
using TexasApplicatorPortal.Application.Common.Options;
using TexasApplicatorPortal.Application.Features.Applicator;
using TexasApplicatorPortal.Contracts.Applicator;
using TexasApplicatorPortal.Domain.Entities;

namespace TexasApplicatorPortal.Infrastructure.Services.Browser;

/// <summary>
/// Manages per-draft interactive Chromium browser sessions via Playwright + Chrome DevTools Protocol (CDP).
/// Streams live JPEG screencast frames over WebSocket to the portal UI and forwards operator mouse/keyboard actions
/// so humans can review forms, pick slots, clear CAPTCHAs/OTPs, and pay safely inside the browser panel.
/// </summary>
public sealed class ApplicatorBrowserSessionService : IApplicatorBrowserSessionService, IAsyncDisposable
{
    private readonly ConcurrentDictionary<long, ActiveBrowserSession> _sessions = new();
    private readonly SemaphoreSlim _browserInitLock = new(1, 1);
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IEnumerable<IGuidedTargetAdapter> _adapters;
    private readonly BrowserSessionOptions _options;
    private readonly ILogger<ApplicatorBrowserSessionService> _logger;
    private readonly Timer _idleCleanupTimer;

    private IPlaywright? _playwright;
    private IBrowser? _browser;

    public ApplicatorBrowserSessionService(
        IServiceScopeFactory scopeFactory,
        IEnumerable<IGuidedTargetAdapter> adapters,
        IOptions<BrowserSessionOptions> options,
        ILogger<ApplicatorBrowserSessionService> logger)
    {
        _scopeFactory = scopeFactory;
        _adapters = adapters;
        _options = options.Value;
        _logger = logger;
        _idleCleanupTimer = new Timer(_ => _ = CleanupIdleSessionsAsync(), null, TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(2));
    }

    public bool HasActiveSession(long draftId) => _sessions.ContainsKey(draftId);

    public string? GetActiveUrl(long draftId)
        => _sessions.TryGetValue(draftId, out var session) ? session.CurrentUrl : null;

    public async Task<BrowserSessionStatusDto> GetStatusAsync(long draftId, long userId, string role, CancellationToken ct = default)
    {
        var draft = await LoadAuthorizedDraftAsync(draftId, userId, role, ct)
                    ?? throw new KeyNotFoundException("Draft not found.");

        if (_sessions.TryGetValue(draftId, out var session))
        {
            var title = await session.SafeGetTitleAsync();
            var barrier = await session.Adapter.DetectCaptchaOrSecurityBarrierAsync(session.Page, ct);
            return new BrowserSessionStatusDto(
                DraftId: draftId,
                IsActive: true,
                Stage: draft.Stage,
                CurrentUrl: session.Page.Url,
                PageTitle: title,
                PauseReason: draft.PauseReason,
                CaptchaOrSecurityDetected: barrier,
                StartedAtUtc: session.StartedAtUtc
            );
        }

        return new BrowserSessionStatusDto(
            DraftId: draftId,
            IsActive: false,
            Stage: draft.Stage,
            CurrentUrl: null,
            PageTitle: null,
            PauseReason: draft.PauseReason,
            CaptchaOrSecurityDetected: false,
            StartedAtUtc: null
        );
    }

    public async Task<StartSessionResponse> StartSessionAsync(long draftId, long userId, string role, CancellationToken ct = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicatorDbContext>();

        var draft = await QueryAuthorizedDraft(db, draftId, userId, role, includeChildren: true, ct)
                    ?? throw new KeyNotFoundException("Draft not found.");

        var adapter = ResolveAdapter(draft.TargetType);

        if (_sessions.TryGetValue(draftId, out var existing))
        {
            existing.Touch();
            return new StartSessionResponse(
                DraftId: draftId,
                SessionStatus: "Running",
                Stage: draft.Stage,
                CurrentUrl: existing.Page.Url,
                PauseReason: draft.PauseReason,
                Message: "Attached to active live browser session."
            );
        }

        var scaleFactor = Math.Clamp(_options.DeviceScaleFactor, 1.0f, 3.0f);
        var browser = await EnsureBrowserAsync(ct);
        var context = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            ViewportSize = new ViewportSize
            {
                Width = _options.ViewportWidth,
                Height = _options.ViewportHeight
            },
            DeviceScaleFactor = scaleFactor,
            Locale = "en-US",
            TimezoneId = "Asia/Bahrain"
        });

        var page = await context.NewPageAsync();
        var cdp = await context.NewCDPSessionAsync(page);

        var session = new ActiveBrowserSession(draftId, adapter, context, page, cdp, _options, _logger);
        await session.StartScreencastAsync();

        _sessions[draftId] = session;

        var entryUrl = adapter.GetEntryUrl();
        try
        {
            await page.GotoAsync(entryUrl, new PageGotoOptions
            {
                WaitUntil = WaitUntilState.DOMContentLoaded,
                Timeout = 45000
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Navigation to {Url} timed out or partially loaded for draft {DraftId}", entryUrl, draftId);
        }

        var barrier = await adapter.DetectCaptchaOrSecurityBarrierAsync(page, ct);
        draft.Stage = barrier ? ApplicatorStages.WaitingForHumanAction : ApplicatorStages.BrowserRunning;
        draft.PauseReason = barrier
            ? "Security / CAPTCHA gate appeared on portal entry. Solve it directly in the live window below."
            : "Live session open. Navigate to the form step and click Guided Fill, or interact directly.";
        draft.UpdatedAtUtc = DateTime.UtcNow;

        db.StepLogs.Add(new ApplicatorStepLog
        {
            DraftId = draft.Id,
            ActorUserId = userId,
            Stage = draft.Stage,
            Message = $"Started live browser session at {page.Url}",
            CreatedAtUtc = DateTime.UtcNow
        });

        await db.SaveChangesAsync(ct);
        await session.BroadcastStatusAsync(draft.Stage, draft.PauseReason);

        return new StartSessionResponse(
            DraftId: draft.Id,
            SessionStatus: "Running",
            Stage: draft.Stage,
            CurrentUrl: page.Url,
            PauseReason: draft.PauseReason,
            Message: "Live browser session started."
        );
    }

    public async Task<StartSessionResponse> ExecuteGuidedStepAsync(
        long draftId,
        long userId,
        string role,
        BrowserStepActionRequest request,
        CancellationToken ct = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicatorDbContext>();

        var draft = await QueryAuthorizedDraft(db, draftId, userId, role, includeChildren: true, ct)
                    ?? throw new KeyNotFoundException("Draft not found.");

        var action = (request.Action ?? string.Empty).Trim();
        _sessions.TryGetValue(draftId, out var session);
        session?.Touch();

        var currentUrl = session?.Page.Url;
        var nextStage = draft.Stage;
        var pauseReason = draft.PauseReason;
        var logMessage = $"Operator action: {action}";

        switch (action)
        {
            case "AutoFill":
                if (session == null)
                    throw new InvalidOperationException("No active browser session. Start the live browser first.");

                var outcome = await session.Adapter.TryFillCurrentStepAsync(session.Page, draft, ct);
                nextStage = outcome.NextStage;
                currentUrl = outcome.CurrentUrl ?? session.Page.Url;
                pauseReason = outcome.PauseReason;
                logMessage = outcome.LogMessage;
                break;

            case "PauseForHuman":
                nextStage = ApplicatorStages.WaitingForHumanAction;
                pauseReason = string.IsNullOrWhiteSpace(request.PauseReason)
                    ? "Paused by operator for manual CAPTCHA / OTP / detail entry."
                    : request.PauseReason.Trim();
                logMessage = pauseReason;
                break;

            case "MarkFinalReview":
                nextStage = ApplicatorStages.WaitingForFinalReview;
                pauseReason = string.IsNullOrWhiteSpace(request.PauseReason)
                    ? "Ready for final human review before submitting."
                    : request.PauseReason.Trim();
                logMessage = "Marked for final human review.";
                break;

            case "MarkPayment":
                nextStage = ApplicatorStages.WaitingForPayment;
                pauseReason = string.IsNullOrWhiteSpace(request.PauseReason)
                    ? "Waiting for manual fee payment."
                    : request.PauseReason.Trim();
                logMessage = "Marked as Waiting For Payment.";
                break;

            case "Complete":
                nextStage = ApplicatorStages.Completed;
                pauseReason = null;
                draft.CompletedAtUtc = DateTime.UtcNow;
                if (!string.IsNullOrWhiteSpace(request.ExternalReferenceNo))
                    draft.ExternalReferenceNo = request.ExternalReferenceNo.Trim();
                logMessage = string.IsNullOrWhiteSpace(draft.ExternalReferenceNo)
                    ? "Application marked Completed by operator."
                    : $"Application marked Completed (Ref: {draft.ExternalReferenceNo}).";
                break;

            case "Cancel":
                nextStage = ApplicatorStages.Cancelled;
                pauseReason = "Application cancelled by operator.";
                logMessage = "Application cancelled by operator.";
                break;

            default:
                throw new ArgumentException($"Unsupported step action: '{action}'.");
        }

        draft.Stage = nextStage;
        draft.PauseReason = pauseReason;
        draft.UpdatedAtUtc = DateTime.UtcNow;

        db.StepLogs.Add(new ApplicatorStepLog
        {
            DraftId = draft.Id,
            ActorUserId = userId,
            Stage = nextStage,
            Message = logMessage,
            Details = currentUrl,
            CreatedAtUtc = DateTime.UtcNow
        });

        await db.SaveChangesAsync(ct);

        if (session != null)
            await session.BroadcastStatusAsync(nextStage, pauseReason);

        return new StartSessionResponse(
            DraftId: draft.Id,
            SessionStatus: session != null ? "Running" : "Stopped",
            Stage: nextStage,
            CurrentUrl: currentUrl,
            PauseReason: pauseReason,
            Message: logMessage
        );
    }

    public async Task CloseSessionAsync(long draftId, long userId, string role, CancellationToken ct = default)
    {
        var draft = await LoadAuthorizedDraftAsync(draftId, userId, role, ct)
                    ?? throw new KeyNotFoundException("Draft not found.");
        _ = draft;

        if (_sessions.TryRemove(draftId, out var session))
        {
            await session.DisposeAsync();
        }
    }

    public async Task AttachWebSocketAsync(long draftId, long userId, string role, WebSocket socket, CancellationToken ct)
    {
        var draft = await LoadAuthorizedDraftAsync(draftId, userId, role, ct);
        if (draft == null)
        {
            await socket.CloseAsync(WebSocketCloseStatus.PolicyViolation, "Unauthorized draft", ct);
            return;
        }

        if (!_sessions.TryGetValue(draftId, out var session))
        {
            await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Session not running", ct);
            return;
        }

        await session.HandleWebSocketClientAsync(socket, ct);
    }

    private IGuidedTargetAdapter ResolveAdapter(string targetType)
    {
        return _adapters.FirstOrDefault(a => string.Equals(a.TargetType, targetType, StringComparison.OrdinalIgnoreCase))
               ?? throw new InvalidOperationException($"No guided adapter configured for '{targetType}'.");
    }

    private async Task<IBrowser> EnsureBrowserAsync(CancellationToken ct)
    {
        if (_browser != null && _browser.IsConnected)
            return _browser;

        await _browserInitLock.WaitAsync(ct);
        try
        {
            if (_browser != null && _browser.IsConnected)
                return _browser;

            _playwright ??= await Playwright.CreateAsync();

            var launchOptions = new BrowserTypeLaunchOptions
            {
                Headless = _options.Headless,
                Args = new[]
                {
                    "--no-sandbox",
                    "--disable-dev-shm-usage",
                    "--high-dpi-support=1",
                    $"--window-size={_options.ViewportWidth},{_options.ViewportHeight}"
                }
            };

            if (!string.IsNullOrWhiteSpace(_options.ExecutablePath))
                launchOptions.ExecutablePath = _options.ExecutablePath;

            _browser = await _playwright.Chromium.LaunchAsync(launchOptions);
            return _browser;
        }
        finally
        {
            _browserInitLock.Release();
        }
    }

    private async Task<ApplicatorDraft?> LoadAuthorizedDraftAsync(long draftId, long userId, string role, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicatorDbContext>();
        return await QueryAuthorizedDraft(db, draftId, userId, role, includeChildren: false, ct);
    }

    private static async Task<ApplicatorDraft?> QueryAuthorizedDraft(
        IApplicatorDbContext db,
        long draftId,
        long userId,
        string role,
        bool includeChildren,
        CancellationToken ct)
    {
        IQueryable<ApplicatorDraft> query = db.Drafts;
        if (includeChildren)
        {
            query = query
                .Include(d => d.Applicants.OrderBy(a => a.SortOrder))
                .Include(d => d.StepLogs);
        }

        var draft = await query.FirstOrDefaultAsync(d => d.Id == draftId, ct);
        if (draft == null)
            return null;

        if (!string.Equals(role, "Admin", StringComparison.OrdinalIgnoreCase) && draft.OperatorUserId != userId)
            return null;

        return draft;
    }

    private async Task CleanupIdleSessionsAsync()
    {
        var cutoff = DateTime.UtcNow.AddMinutes(-Math.Clamp(_options.IdleTimeoutMinutes, 5, 180));
        foreach (var kv in _sessions)
        {
            if (kv.Value.LastActivityUtc < cutoff && _sessions.TryRemove(kv.Key, out var stale))
            {
                _logger.LogInformation("Closing idle applicator browser session for draft {DraftId}", kv.Key);
                await stale.DisposeAsync();
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _idleCleanupTimer.DisposeAsync();

        foreach (var key in _sessions.Keys.ToList())
        {
            if (_sessions.TryRemove(key, out var s))
                await s.DisposeAsync();
        }

        if (_browser != null)
            await _browser.CloseAsync();
        _playwright?.Dispose();
        _browserInitLock.Dispose();
    }

    private sealed class ActiveBrowserSession : IAsyncDisposable
    {
        private readonly ConcurrentDictionary<Guid, WebSocket> _sockets = new();
        private readonly SemaphoreSlim _inputLock = new(1, 1);
        private readonly BrowserSessionOptions _options;
        private readonly ILogger _logger;
        private byte[]? _lastFrame;
        private IElementHandle? _activeSelectHandle;
        private IFrame? _activeSelectFrame;

        public long DraftId { get; }
        public IGuidedTargetAdapter Adapter { get; }
        public IBrowserContext Context { get; }
        public IPage Page { get; }
        public ICDPSession Cdp { get; }
        public DateTime StartedAtUtc { get; } = DateTime.UtcNow;
        public DateTime LastActivityUtc { get; private set; } = DateTime.UtcNow;
        public string CurrentUrl => Page.Url;

        public ActiveBrowserSession(
            long draftId,
            IGuidedTargetAdapter adapter,
            IBrowserContext context,
            IPage page,
            ICDPSession cdp,
            BrowserSessionOptions options,
            ILogger logger)
        {
            DraftId = draftId;
            Adapter = adapter;
            Context = context;
            Page = page;
            Cdp = cdp;
            _options = options;
            _logger = logger;
        }

        public void Touch() => LastActivityUtc = DateTime.UtcNow;

        public async Task StartScreencastAsync()
        {
            Cdp.Event("Page.screencastFrame").OnEvent += async (_, payload) =>
            {
                if (!payload.HasValue) return;
                try
                {
                    var data = payload.Value.GetProperty("data").GetString();
                    var sessionId = payload.Value.GetProperty("sessionId").GetInt32();

                    await Cdp.SendAsync("Page.screencastFrameAck", new Dictionary<string, object>
                    {
                        ["sessionId"] = sessionId
                    });

                    if (!string.IsNullOrEmpty(data))
                    {
                        var bytes = Convert.FromBase64String(data);
                        _lastFrame = bytes;
                        await BroadcastBinaryAsync(bytes);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Screencast frame ack/broadcast warning for draft {DraftId}", DraftId);
                }
            };

            var scaleFactor = Math.Clamp(_options.DeviceScaleFactor, 1.0f, 3.0f);
            await Cdp.SendAsync("Page.enable");
            await Cdp.SendAsync("Page.startScreencast", new Dictionary<string, object>
            {
                ["format"] = "jpeg",
                ["quality"] = Math.Clamp(_options.ScreencastQuality, 35, 95),
                ["maxWidth"] = (int)Math.Round(_options.ViewportWidth * scaleFactor),
                ["maxHeight"] = (int)Math.Round(_options.ViewportHeight * scaleFactor),
                ["everyNthFrame"] = 1
            });
        }

        public async Task<string?> SafeGetTitleAsync()
        {
            try { return await Page.TitleAsync(); }
            catch { return null; }
        }

        public async Task BroadcastStatusAsync(string stage, string? pauseReason)
        {
            var msg = JsonSerializer.Serialize(new
            {
                type = "status",
                stage,
                url = Page.Url,
                pauseReason
            });
            var bytes = Encoding.UTF8.GetBytes(msg);
            foreach (var (id, ws) in _sockets)
            {
                if (ws.State != WebSocketState.Open)
                {
                    _sockets.TryRemove(id, out _);
                    continue;
                }
                try
                {
                    await ws.SendAsync(bytes, WebSocketMessageType.Text, true, CancellationToken.None);
                }
                catch
                {
                    _sockets.TryRemove(id, out _);
                }
            }
        }

        public async Task HandleWebSocketClientAsync(WebSocket socket, CancellationToken ct)
        {
            var clientId = Guid.NewGuid();
            _sockets[clientId] = socket;
            Touch();

            try
            {
                var metaMsg = JsonSerializer.Serialize(new
                {
                    type = "meta",
                    width = _options.ViewportWidth,
                    height = _options.ViewportHeight,
                    url = Page.Url
                });
                if (socket.State == WebSocketState.Open)
                    await socket.SendAsync(Encoding.UTF8.GetBytes(metaMsg), WebSocketMessageType.Text, true, ct);

                if (_lastFrame != null && socket.State == WebSocketState.Open)
                    await socket.SendAsync(_lastFrame, WebSocketMessageType.Binary, true, ct);

                var buffer = new byte[16 * 1024];
                while (socket.State == WebSocketState.Open && !ct.IsCancellationRequested)
                {
                    var result = await socket.ReceiveAsync(buffer, ct);
                    if (result.MessageType == WebSocketMessageType.Close)
                        break;

                    if (result.MessageType == WebSocketMessageType.Text)
                    {
                        var json = Encoding.UTF8.GetString(buffer, 0, result.Count);
                        await DispatchInputCommandAsync(json);
                    }
                }
            }
            catch (OperationCanceledException) { }
            catch (WebSocketException) { }
            finally
            {
                _sockets.TryRemove(clientId, out _);
                if (socket.State == WebSocketState.Open)
                {
                    try { await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closed", CancellationToken.None); }
                    catch { /* ignore */ }
                }
            }
        }

        private async Task BroadcastBinaryAsync(byte[] frameBytes)
        {
            foreach (var (id, ws) in _sockets)
            {
                if (ws.State != WebSocketState.Open)
                {
                    _sockets.TryRemove(id, out _);
                    continue;
                }
                try
                {
                    await ws.SendAsync(frameBytes, WebSocketMessageType.Binary, true, CancellationToken.None);
                }
                catch
                {
                    _sockets.TryRemove(id, out _);
                }
            }
        }

        private async Task DispatchInputCommandAsync(string json)
        {
            Touch();
            await _inputLock.WaitAsync();
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                var type = root.GetProperty("type").GetString();

                switch (type)
                {
                    case "mousemove":
                        await Page.Mouse.MoveAsync(root.GetProperty("x").GetSingle(), root.GetProperty("y").GetSingle());
                        break;

                    case "mousedown":
                    {
                        var x = root.GetProperty("x").GetSingle();
                        var y = root.GetProperty("y").GetSingle();
                        var button = ParseMouseButton(root);
                        await Page.Mouse.MoveAsync(x, y);
                        await Page.Mouse.DownAsync(new MouseDownOptions { Button = button });
                        break;
                    }

                    case "mouseup":
                    {
                        var x = root.GetProperty("x").GetSingle();
                        var y = root.GetProperty("y").GetSingle();
                        var button = ParseMouseButton(root);
                        await Page.Mouse.MoveAsync(x, y);
                        await Page.Mouse.UpAsync(new MouseUpOptions { Button = button });
                        if (button == MouseButton.Left)
                        {
                            await TryEmitSelectMenuAsync(x, y);
                        }
                        break;
                    }

                    case "select_option":
                    {
                        var index = root.TryGetProperty("index", out var idxEl) ? idxEl.GetInt32() : -1;
                        var value = root.TryGetProperty("value", out var valEl) ? valEl.GetString() : null;
                        await ApplySelectOptionAsync(index, value);
                        break;
                    }

                    case "wheel":
                        await Page.Mouse.WheelAsync(
                            root.TryGetProperty("deltaX", out var dx) ? dx.GetSingle() : 0,
                            root.TryGetProperty("deltaY", out var dy) ? dy.GetSingle() : 0);
                        break;

                    case "keydown":
                        if (root.TryGetProperty("key", out var kd) && kd.GetString() is string keyDown && !string.IsNullOrEmpty(keyDown))
                            await Page.Keyboard.DownAsync(keyDown);
                        break;

                    case "keyup":
                        if (root.TryGetProperty("key", out var ku) && ku.GetString() is string keyUp && !string.IsNullOrEmpty(keyUp))
                            await Page.Keyboard.UpAsync(keyUp);
                        break;

                    case "type":
                        if (root.TryGetProperty("text", out var txt) && txt.GetString() is string text && !string.IsNullOrEmpty(text))
                            await Page.Keyboard.InsertTextAsync(text);
                        break;

                    case "navigate":
                        if (root.TryGetProperty("url", out var urlEl) && urlEl.GetString() is string targetUrl &&
                            Uri.TryCreate(targetUrl, UriKind.Absolute, out var parsed) &&
                            (parsed.Scheme == Uri.UriSchemeHttp || parsed.Scheme == Uri.UriSchemeHttps))
                        {
                            await Page.GotoAsync(parsed.ToString(), new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded, Timeout = 30000 });
                            await BroadcastStatusAsync(ApplicatorStages.BrowserRunning, null);
                        }
                        break;

                    case "back":
                        await Page.GoBackAsync();
                        break;

                    case "reload":
                        await Page.ReloadAsync();
                        break;
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Input forward warning for draft {DraftId}", DraftId);
            }
            finally
            {
                _inputLock.Release();
            }
        }

        private async Task TryEmitSelectMenuAsync(float x, float y)
        {
            await ClearPendingSelectAsync();

            foreach (var frame in Page.Frames)
            {
                try
                {
                    var offset = await GetFrameViewportOffsetAsync(frame);
                    if (offset == null) continue;

                    var localX = x - offset.Value.Left;
                    var localY = y - offset.Value.Top;
                    if (localX < 0 || localY < 0) continue;

                    var info = await frame.EvaluateAsync<JsonElement?>(@"([lx, ly]) => {
                        const hit = document.elementFromPoint(lx, ly);
                        const active = document.activeElement;
                        const sel = (hit && hit.tagName === 'SELECT')
                            ? hit
                            : (active && active.tagName === 'SELECT' ? active : null);
                        if (!sel || sel.disabled) return null;
                        if (hit && hit.tagName === 'IFRAME') return null;

                        const r = sel.getBoundingClientRect();
                        if (lx < r.left - 4 || lx > r.right + 4 || ly < r.top - 4 || ly > r.bottom + 4) {
                            return null;
                        }

                        return {
                            left: r.left,
                            top: r.top,
                            width: r.width,
                            height: r.height,
                            selectedIndex: sel.selectedIndex,
                            options: Array.from(sel.options).map((o, idx) => ({
                                index: idx,
                                value: o.value,
                                text: (o.text || '').trim(),
                                disabled: !!o.disabled
                            }))
                        };
                    }", new object[] { localX, localY });

                    if (info is null || info.Value.ValueKind == JsonValueKind.Null)
                        continue;

                    var handle = await frame.EvaluateHandleAsync(@"([lx, ly]) => {
                        const hit = document.elementFromPoint(lx, ly);
                        const active = document.activeElement;
                        if (hit && hit.tagName === 'SELECT') return hit;
                        if (active && active.tagName === 'SELECT') return active;
                        return null;
                    }", new object[] { localX, localY });

                    _activeSelectHandle = handle.AsElement();
                    _activeSelectFrame = frame;

                    if (_activeSelectHandle == null)
                    {
                        await handle.DisposeAsync();
                        continue;
                    }

                    var el = info.Value;
                    var msg = JsonSerializer.Serialize(new
                    {
                        type = "select_menu",
                        rect = new
                        {
                            left = el.GetProperty("left").GetDouble() + offset.Value.Left,
                            top = el.GetProperty("top").GetDouble() + offset.Value.Top,
                            width = el.GetProperty("width").GetDouble(),
                            height = el.GetProperty("height").GetDouble()
                        },
                        selectedIndex = el.GetProperty("selectedIndex").GetInt32(),
                        options = el.GetProperty("options")
                    });
                    var bytes = Encoding.UTF8.GetBytes(msg);

                    foreach (var (id, ws) in _sockets)
                    {
                        if (ws.State != WebSocketState.Open)
                        {
                            _sockets.TryRemove(id, out _);
                            continue;
                        }
                        try
                        {
                            await ws.SendAsync(bytes, WebSocketMessageType.Text, true, CancellationToken.None);
                        }
                        catch
                        {
                            _sockets.TryRemove(id, out _);
                        }
                    }
                    return;
                }
                catch
                {
                    // Continue checking other frames if one is detached or cross-origin.
                }
            }
        }

        private async Task<(double Left, double Top)?> GetFrameViewportOffsetAsync(IFrame frame)
        {
            if (frame == Page.MainFrame)
                return (0, 0);

            try
            {
                var frameEl = await frame.FrameElementAsync();
                var box = await frameEl.BoundingBoxAsync();
                if (box == null) return null;
                return (box.X, box.Y);
            }
            catch
            {
                return null;
            }
        }

        private async Task ApplySelectOptionAsync(int index, string? value)
        {
            try
            {
                if (_activeSelectHandle != null)
                {
                    if (index >= 0)
                    {
                        await _activeSelectHandle.SelectOptionAsync(new SelectOptionValue { Index = index });
                    }
                    else if (value != null)
                    {
                        await _activeSelectHandle.SelectOptionAsync(new SelectOptionValue { Value = value });
                    }
                    return;
                }

                var frame = _activeSelectFrame ?? Page.MainFrame;
                await frame.EvaluateAsync(@"([idx, val]) => {
                    const el = document.activeElement;
                    if (!el || el.tagName !== 'SELECT') return;
                    if (idx >= 0 && idx < el.options.length) {
                        el.selectedIndex = idx;
                    } else if (val !== null) {
                        el.value = val;
                    }
                    el.dispatchEvent(new Event('input', { bubbles: true }));
                    el.dispatchEvent(new Event('change', { bubbles: true }));
                }", new object?[] { index, value });
            }
            finally
            {
                await ClearPendingSelectAsync();
            }
        }

        private async Task ClearPendingSelectAsync()
        {
            _activeSelectFrame = null;
            if (_activeSelectHandle != null)
            {
                try { await _activeSelectHandle.DisposeAsync(); } catch { }
                _activeSelectHandle = null;
            }
        }

        private static MouseButton ParseMouseButton(JsonElement root)
        {
            if (!root.TryGetProperty("button", out var btn))
                return MouseButton.Left;
            return btn.GetInt32() switch
            {
                1 => MouseButton.Middle,
                2 => MouseButton.Right,
                _ => MouseButton.Left
            };
        }

        public async ValueTask DisposeAsync()
        {
            await ClearPendingSelectAsync();
            foreach (var (_, ws) in _sockets)
            {
                if (ws.State == WebSocketState.Open)
                {
                    try { await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "Session stopped", CancellationToken.None); }
                    catch { /* ignore */ }
                }
            }
            _sockets.Clear();

            try { await Cdp.SendAsync("Page.stopScreencast"); } catch { /* ignore */ }
            try { await Cdp.DisposeAsync(); } catch { /* ignore */ }
            try { await Context.CloseAsync(); } catch { /* ignore */ }
            _inputLock.Dispose();
        }
    }
}
```

### J.9 Target Adapters (`IGuidedTargetAdapter.cs`, `SaudiVfsApplicatorAdapter.cs`, `BahrainVisaCheckApplicatorAdapter.cs`)

**`backend/src/TexasApplicatorPortal.Infrastructure/Services/Browser/IGuidedTargetAdapter.cs`:**
```csharp
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Playwright;
using TexasApplicatorPortal.Application.Features.Applicator;
using TexasApplicatorPortal.Domain.Entities;

namespace TexasApplicatorPortal.Infrastructure.Services.Browser;

public interface IGuidedTargetAdapter
{
    string TargetType { get; }
    string GetEntryUrl();

    Task<bool> DetectCaptchaOrSecurityBarrierAsync(IPage page, CancellationToken ct = default);
    Task<bool> DetectPaymentScreenAsync(IPage page, CancellationToken ct = default);

    /// <summary>
    /// Assists the human operator by inspecting visible form fields on the current page
    /// and pre-filling matching applicant/draft fields. Never solves CAPTCHAs and never clicks Final Submit or Pay.
    /// </summary>
    Task<AdapterStepOutcome> TryFillCurrentStepAsync(IPage page, ApplicatorDraft draft, CancellationToken ct = default);
}
```

**`backend/src/TexasApplicatorPortal.Infrastructure/Services/Browser/SaudiVfsApplicatorAdapter.cs`:**
```csharp
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;
using TexasApplicatorPortal.Application.Common.Options;
using TexasApplicatorPortal.Application.Features.Applicator;
using TexasApplicatorPortal.Domain.Entities;

namespace TexasApplicatorPortal.Infrastructure.Services.Browser;

/// <summary>
/// Guided form-assist adapter for Saudi VFS / Tasheer appointments (connect.tasheer.com).
/// Strict human-in-the-loop: never bypasses Cloudflare/Turnstile/CAPTCHA or books/pays unattended.
/// </summary>
public sealed class SaudiVfsApplicatorAdapter : IGuidedTargetAdapter
{
    private readonly BrowserSessionOptions _options;

    public SaudiVfsApplicatorAdapter(IOptions<BrowserSessionOptions> options)
    {
        _options = options.Value;
    }

    public string TargetType => ApplicatorTargets.SaudiVfs;

    public string GetEntryUrl() => _options.SaudiVfsEntryUrl;

    public Task<bool> DetectCaptchaOrSecurityBarrierAsync(IPage page, CancellationToken ct = default)
        => GuidedFormDomHelpers.DetectBarrierAsync(page);

    public Task<bool> DetectPaymentScreenAsync(IPage page, CancellationToken ct = default)
        => GuidedFormDomHelpers.DetectPaymentAsync(page);

    public async Task<AdapterStepOutcome> TryFillCurrentStepAsync(IPage page, ApplicatorDraft draft, CancellationToken ct = default)
    {
        if (await DetectCaptchaOrSecurityBarrierAsync(page, ct))
        {
            return new AdapterStepOutcome(
                ApplicatorStages.WaitingForHumanAction,
                page.Url,
                "VFS security check / Turnstile / CAPTCHA / OTP detected. Complete it manually in the live browser window below.",
                "Paused automatically on Saudi VFS security check for human interaction."
            );
        }

        if (await DetectPaymentScreenAsync(page, ct))
        {
            return new AdapterStepOutcome(
                ApplicatorStages.WaitingForPayment,
                page.Url,
                "VFS fee payment page reached. Complete payment manually after checking slot & applicant details.",
                "Paused automatically on Saudi VFS payment page."
            );
        }

        var primary = draft.Applicants.OrderBy(a => a.SortOrder).FirstOrDefault();
        if (primary == null)
        {
            return new AdapterStepOutcome(
                ApplicatorStages.WaitingForHumanAction,
                page.Url,
                "Add at least one applicant before running Guided Fill.",
                "No applicants found on draft for Saudi VFS Guided Fill."
            );
        }

        var mappings = new List<(string[] Keywords, string? Value)>
        {
            (["first", "given"], primary.FirstName),
            (["last", "surname"], primary.LastName),
            (["passport", "traveldoc"], primary.PassportNumber),
            (["dob", "birth"], primary.DateOfBirth?.ToString("dd/MM/yyyy")),
            (["issuedate", "issue_date", "dateofissue", "date_of_issue", "issue"], primary.IssueDate?.ToString("dd/MM/yyyy")),
            (["expiry", "validuntil"], primary.ExpiryDate?.ToString("dd/MM/yyyy")),
            (["email", "mail"], draft.CustomerEmail),
            (["phone", "mobile", "contact"], draft.CustomerPhone),
            (["center", "centre"], draft.VfsCenter),
            (["category", "visatype"], draft.VisaCategory)
        };

        var filledCount = await GuidedFormDomHelpers.FillMatchingInputsAsync(page, mappings);

        if (await GuidedFormDomHelpers.DetectFinalReviewButtonAsync(page))
        {
            return new AdapterStepOutcome(
                ApplicatorStages.WaitingForFinalReview,
                page.Url,
                "Appointment summary / final confirmation step reached. Review slot date, center, and applicant spelling before clicking Confirm manually.",
                $"Filled {filledCount} visible Saudi VFS field(s) and paused for human final review."
            );
        }

        return new AdapterStepOutcome(
            ApplicatorStages.WaitingForHumanAction,
            page.Url,
            filledCount > 0
                ? $"Filled {filledCount} Saudi VFS input(s). Complete center/slot/category dropdowns in the live window and proceed."
                : "No empty matching inputs found on this Saudi VFS view. Use the interactive screen to log in, pick slot/center, or proceed.",
            $"Guided Fill completed on Saudi VFS screen ({filledCount} field(s) populated)."
        );
    }
}
```

**`backend/src/TexasApplicatorPortal.Infrastructure/Services/Browser/BahrainVisaCheckApplicatorAdapter.cs`:**
```csharp
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using Microsoft.Playwright;
using TexasApplicatorPortal.Application.Common.Options;
using TexasApplicatorPortal.Application.Features.Applicator;
using TexasApplicatorPortal.Domain.Entities;

namespace TexasApplicatorPortal.Infrastructure.Services.Browser;

/// <summary>
/// Guided form-assist adapter for Bahrain eVisa Status Check (evisa.gov.bh nav=E01).
/// Shares Bahrain DOM field-matching logic with BahrainVisaApplicatorAdapter.
/// </summary>
public sealed class BahrainVisaCheckApplicatorAdapter : IGuidedTargetAdapter
{
    private readonly BrowserSessionOptions _options;
    private readonly BahrainVisaApplicatorAdapter _inner;

    public BahrainVisaCheckApplicatorAdapter(IOptions<BrowserSessionOptions> options)
    {
        _options = options.Value;
        _inner = new BahrainVisaApplicatorAdapter(options);
    }

    public string TargetType => ApplicatorTargets.BahrainVisaCheck;

    public string GetEntryUrl() => _options.BahrainVisaCheckEntryUrl;

    public Task<bool> DetectCaptchaOrSecurityBarrierAsync(IPage page, CancellationToken ct = default)
        => _inner.DetectCaptchaOrSecurityBarrierAsync(page, ct);

    public Task<bool> DetectPaymentScreenAsync(IPage page, CancellationToken ct = default)
        => _inner.DetectPaymentScreenAsync(page, ct);

    public Task<AdapterStepOutcome> TryFillCurrentStepAsync(IPage page, ApplicatorDraft draft, CancellationToken ct = default)
        => _inner.TryFillCurrentStepAsync(page, draft, ct);
}
```

### J.10 `frontend/src/lib/api.ts`

```ts
export const API_BASE_URL =
	(import.meta.env.PUBLIC_API_URL as string | undefined)?.replace(/\/+$/, '') ||
	'http://localhost:5155';

export const WS_BASE_URL = API_BASE_URL.replace(/^http/i, 'ws');

export interface ApplicatorUser {
	id: number;
	name: string;
	email: string;
	role: string;
}

export interface PassportOcrStatus {
	isAvailable: boolean;
	engine: string;
	endpoint: string;
	hasSeparateApiKey: boolean;
	callsToday: number;
	dailySoftLimit: number;
	error?: string | null;
}

export interface ApplicatorApplicant {
	id: number;
	sortOrder: number;
	prefix?: string | null;
	firstName?: string | null;
	lastName?: string | null;
	passportNumber?: string | null;
	dateOfBirth?: string | null;
	issueDate?: string | null;
	expiryDate?: string | null;
	nationalityCode?: string | null;
	nationality?: string | null;
	issuingCountryCode?: string | null;
	gender?: string | null;
	mrzVerified: boolean;
	ocrConfidence?: string | null;
	ocrWarnings: string[];
	isHumanVerified: boolean;
	passportFileName?: string | null;
}

export interface ApplicatorStepLog {
	id: number;
	stage: string;
	message: string;
	details?: string | null;
	createdAtUtc: string;
}

export type ApplicatorTargetType = 'SaudiVfs' | 'BahrainVisa' | 'BahrainVisaCheck';

export interface ApplicatorDraftSummary {
	id: number;
	referenceCode: string;
	targetType: ApplicatorTargetType | string;
	stage: string;
	primaryApplicantName?: string | null;
	applicantCount: number;
	visaCategory?: string | null;
	vfsCenter?: string | null;
	pauseReason?: string | null;
	externalReferenceNo?: string | null;
	hasActiveBrowserSession: boolean;
	updatedAtUtc: string;
}

export interface ApplicatorDraftDetail {
	id: number;
	referenceCode: string;
	targetType: ApplicatorTargetType | string;
	stage: string;
	customerEmail?: string | null;
	customerPhone?: string | null;
	visaCategory?: string | null;
	vfsCenter?: string | null;
	preferredDateFrom?: string | null;
	preferredDateTo?: string | null;
	travelDate?: string | null;
	hotelOrHostAddress?: string | null;
	pauseReason?: string | null;
	externalReferenceNo?: string | null;
	notes?: string | null;
	hasActiveBrowserSession: boolean;
	activeBrowserUrl?: string | null;
	createdAtUtc: string;
	updatedAtUtc: string;
	completedAtUtc?: string | null;
	applicants: ApplicatorApplicant[];
	stepLogs: ApplicatorStepLog[];
}

export interface StartSessionResponse {
	draftId: number;
	sessionStatus: string;
	stage: string;
	currentUrl?: string | null;
	pauseReason?: string | null;
	message: string;
}

const TOKEN_KEY = 'tx_applicator_token';
const USER_KEY = 'tx_applicator_user';

export function getToken(): string | null {
	if (typeof localStorage === 'undefined') return null;
	return localStorage.getItem(TOKEN_KEY);
}

export function getStoredUser(): ApplicatorUser | null {
	if (typeof localStorage === 'undefined') return null;
	const raw = localStorage.getItem(USER_KEY);
	if (!raw) return null;
	try {
		return JSON.parse(raw) as ApplicatorUser;
	} catch {
		return null;
	}
}

export function saveAuth(token: string, user: ApplicatorUser) {
	localStorage.setItem(TOKEN_KEY, token);
	localStorage.setItem(USER_KEY, JSON.stringify(user));
}

export function clearAuth() {
	localStorage.removeItem(TOKEN_KEY);
	localStorage.removeItem(USER_KEY);
}

async function apiFetch<T>(path: string, init: RequestInit = {}): Promise<T> {
	const token = getToken();
	const headers = new Headers(init.headers);
	if (token) headers.set('Authorization', `Bearer ${token}`);

	if (!(init.body instanceof FormData) && !headers.has('Content-Type') && init.body) {
		headers.set('Content-Type', 'application/json');
	}

	const res = await fetch(`${API_BASE_URL}${path}`, { ...init, headers });
	if (res.status === 401) {
		clearAuth();
		if (typeof window !== 'undefined' && !window.location.pathname.startsWith('/login')) {
			window.location.href = '/login';
		}
		throw new Error('Please sign in again.');
	}

	if (!res.ok) {
		let message = `Request failed (${res.status})`;
		try {
			const data = await res.json();
			if (data?.message) message = data.message;
		} catch {
			// ignore non-json
		}
		throw new Error(message);
	}

	if (res.status === 204) return undefined as T;
	return (await res.json()) as T;
}

export const api = {
	login: (email: string, password: string) =>
		apiFetch<{ accessToken: string; expiresAtUtc: string; user: ApplicatorUser }>('/api/auth/login', {
			method: 'POST',
			body: JSON.stringify({ email, password })
		}),

	getOcrStatus: () => apiFetch<PassportOcrStatus>('/api/ocr/status'),

	listDrafts: () => apiFetch<ApplicatorDraftSummary[]>('/api/drafts'),

	getDraft: (id: number) => apiFetch<ApplicatorDraftDetail>(`/api/drafts/${id}`),

	createDraft: (payload: {
		targetType: string;
		visaCategory?: string;
		vfsCenter?: string;
		customerEmail?: string;
		customerPhone?: string;
		notes?: string;
	}) =>
		apiFetch<ApplicatorDraftDetail>('/api/drafts', {
			method: 'POST',
			body: JSON.stringify(payload)
		}),

	updateDraft: (id: number, payload: Record<string, string | null | undefined>) =>
		apiFetch<ApplicatorDraftDetail>(`/api/drafts/${id}`, {
			method: 'PUT',
			body: JSON.stringify(payload)
		}),

	uploadPassport: (draftId: number, file: File) => {
		const fd = new FormData();
		fd.append('file', file);
		return apiFetch<ApplicatorApplicant>(`/api/drafts/${draftId}/applicants/passport`, {
			method: 'POST',
			body: fd
		});
	},

	updateApplicant: (
		draftId: number,
		applicantId: number,
		payload: {
			prefix?: string;
			firstName: string;
			lastName: string;
			passportNumber: string;
			dateOfBirth: string;
			issueDate?: string;
			expiryDate: string;
			nationalityCode?: string;
			nationality: string;
			issuingCountryCode?: string;
			gender?: string;
			isHumanVerified: boolean;
		}
	) =>
		apiFetch<ApplicatorApplicant>(`/api/drafts/${draftId}/applicants/${applicantId}`, {
			method: 'PUT',
			body: JSON.stringify(payload)
		}),

	deleteApplicant: (draftId: number, applicantId: number) =>
		apiFetch<void>(`/api/drafts/${draftId}/applicants/${applicantId}`, {
			method: 'DELETE'
		}),

	startSession: (draftId: number) =>
		apiFetch<StartSessionResponse>(`/api/drafts/${draftId}/session/start`, {
			method: 'POST'
		}),

	executeStep: (
		draftId: number,
		action: 'AutoFill' | 'PauseForHuman' | 'MarkFinalReview' | 'MarkPayment' | 'Complete' | 'Cancel',
		extra?: { pauseReason?: string; externalReferenceNo?: string }
	) =>
		apiFetch<StartSessionResponse>(`/api/drafts/${draftId}/session/step`, {
			method: 'POST',
			body: JSON.stringify({ action, ...extra })
		}),

	closeSession: (draftId: number) =>
		apiFetch<void>(`/api/drafts/${draftId}/session/close`, {
			method: 'POST'
		})
};

export const TARGET_OPTIONS: ReadonlyArray<{
	value: ApplicatorTargetType;
	label: string;
	subtitle: string;
	defaultCategory: string;
}> = [
	{
		value: 'SaudiVfs',
		label: 'Saudi VFS Appointment',
		subtitle: 'connect.tasheer.com',
		defaultCategory: 'Saudi Tourist / Business Visa'
	},
	{
		value: 'BahrainVisa',
		label: 'Bahrain VISA Applicator',
		subtitle: 'evisa.gov.bh · Apply',
		defaultCategory: '14 Days Tourist eVisa'
	},
	{
		value: 'BahrainVisaCheck',
		label: 'Bahrain VISA Check',
		subtitle: 'evisa.gov.bh · Status Check',
		defaultCategory: 'Visa Status Check'
	}
];

export function targetLabel(targetType: string): string {
	const match = TARGET_OPTIONS.find((t) => t.value === targetType);
	if (match) return match.label;
	switch (targetType) {
		case 'SaudiVfs':
			return 'Saudi VFS Appointment';
		case 'BahrainVisaCheck':
			return 'Bahrain VISA Check';
		case 'BahrainVisa':
			return 'Bahrain VISA Applicator';
		default:
			return targetType;
	}
}

export function stageLabel(stage: string): string {
	switch (stage) {
		case 'DraftCreated':
			return 'Draft Created';
		case 'OcrVerified':
			return 'Passport Ready';
		case 'BrowserRunning':
			return 'Live Browser Active';
		case 'WaitingForHumanAction':
			return 'Needs Your Input';
		case 'WaitingForFinalReview':
			return 'Final Review';
		case 'WaitingForPayment':
			return 'Ready for Payment';
		case 'Completed':
			return 'Submitted';
		case 'Cancelled':
			return 'Cancelled';
		case 'Failed':
			return 'Needs Attention';
		default:
			return stage;
	}
}

export function stageBadgeClass(stage: string): string {
	switch (stage) {
		case 'Completed':
			return 'bg-emerald-50 text-emerald-700 border-emerald-200';
		case 'WaitingForHumanAction':
		case 'WaitingForFinalReview':
		case 'WaitingForPayment':
			return 'bg-amber-50 text-amber-800 border-amber-200';
		case 'BrowserRunning':
		case 'OcrVerified':
			return 'bg-sky-50 text-sky-700 border-sky-200';
		case 'Cancelled':
		case 'Failed':
			return 'bg-rose-50 text-rose-700 border-rose-200';
		default:
			return 'bg-slate-100 text-slate-700 border-slate-200';
	}
}
```

### J.11 `frontend/src/routes/applications/[id]/+page.svelte`

````svelte
<script lang="ts">
	import { onDestroy, onMount } from 'svelte';
	import { page } from '$app/stores';
	import {
		api,
		getToken,
		stageBadgeClass,
		stageLabel,
		targetLabel,
		WS_BASE_URL,
		type ApplicatorApplicant,
		type ApplicatorDraftDetail
	} from '$lib/api';
	import {
		ArrowLeft,
		Upload,
		CheckCircle2,
		AlertTriangle,
		Play,
		Square,
		Wand2,
		PauseCircle,
		CreditCard,
		Save,
		Trash2,
		RefreshCw,
		Send,
		Maximize2,
		Minimize2
	} from 'lucide-svelte';

	const draftId = $derived(Number($page.params.id));

	let draft = $state<ApplicatorDraftDetail | null>(null);
	let loading = $state(true);
	let errorMsg = $state('');
	let successBanner = $state('');

	let uploadingPassport = $state(false);
	let savingDraft = $state(false);
	let savingApplicantId = $state<number | null>(null);
	let sessionBusy = $state(false);

	// Editable draft fields
	let customerEmail = $state('');
	let customerPhone = $state('');
	let visaCategory = $state('');
	let vfsCenter = $state('');
	let travelDate = $state('');
	let hotelOrHostAddress = $state('');
	let notes = $state('');

	// Editable applicant buffers keyed by applicant id
	let edits = $state<Record<number, {
		prefix: string;
		firstName: string;
		lastName: string;
		passportNumber: string;
		dateOfBirth: string;
		issueDate: string;
		expiryDate: string;
		nationality: string;
		gender: string;
		isHumanVerified: boolean;
	}>>({});

	// Live remote browser state (Option A)
	let ws: WebSocket | null = null;
	let frameSrc = $state<string | null>(null);
	let lastBlobUrl: string | null = null;
	let liveUrl = $state('');
	let quickTypeText = $state('');
	let externalRefInput = $state('');
	let showCompleteBox = $state(false);
	let viewportEl = $state<HTMLDivElement | null>(null);
	let frameImgEl = $state<HTMLImageElement | null>(null);
	let wsConnected = $state(false);
	let wideBrowser = $state(false);
	let remoteWidth = $state(1600);
	let remoteHeight = $state(1000);

	interface RemoteSelectOption {
		index: number;
		value: string;
		text: string;
		disabled: boolean;
	}

	interface OpenRemoteSelect {
		rect: { left: number; top: number; width: number; height: number };
		selectedIndex: number;
		options: RemoteSelectOption[];
	}

	let openSelect = $state<OpenRemoteSelect | null>(null);
	let selectFilter = $state('');
	let filteredSelectOptions = $derived.by(() => {
		if (!openSelect) return [];
		const q = selectFilter.trim().toLowerCase();
		if (!q) return openSelect.options;
		return openSelect.options.filter((o) => o.text.toLowerCase().includes(q));
	});
	let selectMenuStyle = $derived.by(() => {
		if (!openSelect) return '';
		const { left, top, width, height } = openSelect.rect;
		const openUpward = (top + height) / remoteHeight > 0.65;
		const leftPct = Math.max(0, Math.min(72, (left / remoteWidth) * 100));
		const minWidthPct = Math.max(14, Math.min(45, (width / remoteWidth) * 100));
		const verticalPos = openUpward
			? `bottom: ${((remoteHeight - top) / remoteHeight) * 100}%;`
			: `top: ${((top + height) / remoteHeight) * 100}%;`;
		return `left: ${leftPct}%; min-width: ${minWidthPct}%; ${verticalPos}`;
	});

	function syncFormState(data: ApplicatorDraftDetail) {
		draft = data;
		customerEmail = data.customerEmail || '';
		customerPhone = data.customerPhone || '';
		visaCategory = data.visaCategory || '';
		vfsCenter = data.vfsCenter || '';
		travelDate = data.travelDate || '';
		hotelOrHostAddress = data.hotelOrHostAddress || '';
		notes = data.notes || '';
		liveUrl = data.activeBrowserUrl || '';
		externalRefInput = data.externalReferenceNo || '';

		const nextEdits: typeof edits = {};
		for (const app of data.applicants) {
			nextEdits[app.id] = {
				prefix: app.prefix || '',
				firstName: app.firstName || '',
				lastName: app.lastName || '',
				passportNumber: app.passportNumber || '',
				dateOfBirth: app.dateOfBirth || '',
				issueDate: app.issueDate || '',
				expiryDate: app.expiryDate || '',
				nationality: app.nationality || '',
				gender: app.gender || 'Male',
				isHumanVerified: app.isHumanVerified
			};
		}
		edits = nextEdits;
	}

	async function loadDraft() {
		loading = true;
		errorMsg = '';
		try {
			const data = await api.getDraft(draftId);
			syncFormState(data);
			if (data.hasActiveBrowserSession) {
				connectWebSocket();
			}
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Unable to load draft.';
		} finally {
			loading = false;
		}
	}

	function disconnectWebSocket() {
		if (ws) {
			ws.close();
			ws = null;
		}
		wsConnected = false;
		openSelect = null;
	}

	function connectWebSocket() {
		disconnectWebSocket();
		const token = getToken();
		if (!token) return;

		const url = `${WS_BASE_URL}/ws/sessions/${draftId}?access_token=${encodeURIComponent(token)}`;
		const socket = new WebSocket(url);
		socket.binaryType = 'arraybuffer';

		socket.onopen = () => {
			wsConnected = true;
		};

		socket.onmessage = (event) => {
			if (event.data instanceof ArrayBuffer) {
				const blob = new Blob([event.data], { type: 'image/jpeg' });
				const nextUrl = URL.createObjectURL(blob);
				if (lastBlobUrl) URL.revokeObjectURL(lastBlobUrl);
				lastBlobUrl = nextUrl;
				frameSrc = nextUrl;
			} else if (typeof event.data === 'string') {
				try {
					const payload = JSON.parse(event.data);
					if (payload.type === 'meta') {
						if (payload.width) remoteWidth = Number(payload.width);
						if (payload.height) remoteHeight = Number(payload.height);
						if (payload.url) liveUrl = payload.url;
					} else if (payload.type === 'status' && draft) {
						draft.stage = payload.stage || draft.stage;
						draft.pauseReason = payload.pauseReason ?? draft.pauseReason;
						if (payload.url) liveUrl = payload.url;
						openSelect = null;
					} else if (payload.type === 'select_menu') {
						openSelect = {
							rect: payload.rect,
							selectedIndex: payload.selectedIndex ?? -1,
							options: Array.isArray(payload.options) ? payload.options : []
						};
						selectFilter = '';
					}
				} catch {
					// ignore malformed message
				}
			}
		};

		socket.onclose = () => {
			wsConnected = false;
		};

		ws = socket;
	}

	function sendWs(payload: Record<string, unknown>) {
		if (ws && ws.readyState === WebSocket.OPEN) {
			ws.send(JSON.stringify(payload));
		}
	}

	function mapCoords(clientX: number, clientY: number) {
		const target = frameImgEl ?? viewportEl;
		if (!target) return { x: 0, y: 0 };
		const rect = target.getBoundingClientRect();
		if (rect.width <= 0 || rect.height <= 0) return { x: 0, y: 0 };
		const targetWidth = remoteWidth;
		const targetHeight = remoteHeight;
		const x = Math.max(0, Math.min(targetWidth, ((clientX - rect.left) / rect.width) * targetWidth));
		const y = Math.max(0, Math.min(targetHeight, ((clientY - rect.top) / rect.height) * targetHeight));
		return { x: Math.round(x), y: Math.round(y) };
	}

	function handleMouseMove(e: MouseEvent) {
		const { x, y } = mapCoords(e.clientX, e.clientY);
		sendWs({ type: 'mousemove', x, y });
	}

	function handleMouseDown(e: MouseEvent) {
		openSelect = null;
		viewportEl?.focus();
		const { x, y } = mapCoords(e.clientX, e.clientY);
		sendWs({ type: 'mousedown', x, y, button: e.button });
	}

	function handleMouseUp(e: MouseEvent) {
		const { x, y } = mapCoords(e.clientX, e.clientY);
		sendWs({ type: 'mouseup', x, y, button: e.button });
	}

	function handleWheel(e: WheelEvent) {
		e.preventDefault();
		sendWs({ type: 'wheel', deltaX: e.deltaX, deltaY: e.deltaY });
	}

	function handleKeyDown(e: KeyboardEvent) {
		if (e.key === 'Escape' && openSelect) {
			e.preventDefault();
			openSelect = null;
			return;
		}
		e.preventDefault();
		sendWs({ type: 'keydown', key: e.key });
	}

	function pickRemoteSelectOption(opt: RemoteSelectOption) {
		if (opt.disabled) return;
		sendWs({ type: 'select_option', index: opt.index, value: opt.value });
		openSelect = null;
		selectFilter = '';
		viewportEl?.focus();
	}

	function handleKeyUp(e: KeyboardEvent) {
		e.preventDefault();
		sendWs({ type: 'keyup', key: e.key });
	}

	async function handlePassportUpload(e: Event) {
		const input = e.currentTarget as HTMLInputElement;
		const file = input.files?.[0];
		if (!file) return;

		uploadingPassport = true;
		errorMsg = '';
		successBanner = '';
		try {
			await api.uploadPassport(draftId, file);
			const refreshed = await api.getDraft(draftId);
			syncFormState(refreshed);
			successBanner = `Passport read and added from ${file.name}. Review the fields below.`;
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Passport OCR failed.';
		} finally {
			uploadingPassport = false;
			input.value = '';
		}
	}

	async function handleSaveApplicant(app: ApplicatorApplicant) {
		const edit = edits[app.id];
		if (!edit) return;
		savingApplicantId = app.id;
		errorMsg = '';
		successBanner = '';
		try {
			await api.updateApplicant(draftId, app.id, {
				prefix: edit.prefix,
				firstName: edit.firstName,
				lastName: edit.lastName,
				passportNumber: edit.passportNumber,
				dateOfBirth: edit.dateOfBirth,
				issueDate: edit.issueDate || undefined,
				expiryDate: edit.expiryDate,
				nationality: edit.nationality,
				nationalityCode: app.nationalityCode || undefined,
				issuingCountryCode: app.issuingCountryCode || undefined,
				gender: edit.gender,
				isHumanVerified: true
			});
			const refreshed = await api.getDraft(draftId);
			syncFormState(refreshed);
			successBanner = `Saved verified details for ${edit.firstName} ${edit.lastName}.`;
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Failed to update applicant.';
		} finally {
			savingApplicantId = null;
		}
	}

	async function handleDeleteApplicant(applicantId: number) {
		errorMsg = '';
		try {
			await api.deleteApplicant(draftId, applicantId);
			const refreshed = await api.getDraft(draftId);
			syncFormState(refreshed);
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Failed to remove applicant.';
		}
	}

	async function handleSaveDraftDetails(e: SubmitEvent) {
		e.preventDefault();
		savingDraft = true;
		errorMsg = '';
		successBanner = '';
		try {
			const updated = await api.updateDraft(draftId, {
				customerEmail,
				customerPhone,
				visaCategory,
				vfsCenter,
				travelDate: travelDate || null,
				hotelOrHostAddress,
				notes
			});
			syncFormState(updated);
			successBanner = 'Application contact and trip details saved.';
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Failed to save draft.';
		} finally {
			savingDraft = false;
		}
	}

	async function handleStartSession() {
		sessionBusy = true;
		errorMsg = '';
		successBanner = '';
		try {
			const res = await api.startSession(draftId);
			const refreshed = await api.getDraft(draftId);
			syncFormState(refreshed);
			liveUrl = res.currentUrl || liveUrl;
			connectWebSocket();
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Could not launch live browser.';
		} finally {
			sessionBusy = false;
		}
	}

	async function handleStopSession() {
		sessionBusy = true;
		errorMsg = '';
		try {
			await api.closeSession(draftId);
			disconnectWebSocket();
			frameSrc = null;
			const refreshed = await api.getDraft(draftId);
			syncFormState(refreshed);
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Could not close session.';
		} finally {
			sessionBusy = false;
		}
	}

	async function runStep(
		action: 'AutoFill' | 'PauseForHuman' | 'MarkFinalReview' | 'MarkPayment' | 'Complete',
		extra?: { pauseReason?: string; externalReferenceNo?: string }
	) {
		sessionBusy = true;
		errorMsg = '';
		successBanner = '';
		try {
			const res = await api.executeStep(draftId, action, extra);
			const refreshed = await api.getDraft(draftId);
			syncFormState(refreshed);
			if (res.currentUrl) liveUrl = res.currentUrl;
			successBanner = res.message;
			showCompleteBox = false;
		} catch (err) {
			errorMsg = err instanceof Error ? err.message : 'Step action failed.';
		} finally {
			sessionBusy = false;
		}
	}

	function handleNavigateUrl(e: SubmitEvent) {
		e.preventDefault();
		if (liveUrl.trim()) {
			sendWs({ type: 'navigate', url: liveUrl.trim() });
		}
	}

	function handleSendQuickText(e: SubmitEvent) {
		e.preventDefault();
		if (quickTypeText) {
			sendWs({ type: 'type', text: quickTypeText });
			quickTypeText = '';
		}
	}

	onMount(() => {
		loadDraft();
	});

	onDestroy(() => {
		disconnectWebSocket();
		if (lastBlobUrl) URL.revokeObjectURL(lastBlobUrl);
	});
</script>

<div class="max-w-[1600px] mx-auto px-5 py-6 space-y-5">
	<div class="flex flex-wrap items-center justify-between gap-3">
		<div class="flex items-center gap-3">
			<a
				href="/"
				class="inline-flex items-center gap-1.5 rounded-md border border-slate-300 bg-white px-3 py-1.5 text-sm font-medium text-slate-700 hover:bg-slate-50"
			>
				<ArrowLeft class="w-4 h-4" />
				Back
			</a>

			{#if draft}
				<div>
					<div class="flex items-center gap-2.5">
						<h1 class="text-xl font-semibold text-slate-900">{draft.referenceCode}</h1>
						<span class="px-2.5 py-0.5 rounded-full text-xs font-medium border {stageBadgeClass(draft.stage)}">
							{stageLabel(draft.stage)}
						</span>
						<span class="text-xs font-medium text-slate-600">
							{targetLabel(draft.targetType)}
						</span>
					</div>
					{#if draft.externalReferenceNo}
						<div class="text-xs text-slate-600 mt-0.5">Submitted Portal Reference: {draft.externalReferenceNo}</div>
					{/if}
				</div>
			{/if}
		</div>
	</div>

	{#if errorMsg}
		<div class="rounded-md border border-rose-200 bg-rose-50 px-4 py-3 text-sm text-rose-700">
			{errorMsg}
		</div>
	{/if}

	{#if successBanner}
		<div class="rounded-md border border-emerald-200 bg-emerald-50 px-4 py-3 text-sm text-emerald-800">
			{successBanner}
		</div>
	{/if}

	{#if loading || !draft}
		<div class="bg-white border border-slate-200 rounded-lg p-10 text-center text-sm text-slate-600">
			Loading application studio...
		</div>
	{:else}
		<div class="grid grid-cols-1 xl:grid-cols-12 gap-5 items-start">
			<!-- Left column: Passport OCR + Applicant Review + Contact/Trip + Step History -->
			<div class="{wideBrowser ? 'xl:col-span-12 order-2 grid grid-cols-1 lg:grid-cols-3 gap-0 divide-y lg:divide-y-0 lg:divide-x divide-slate-200' : 'xl:col-span-4 divide-y divide-slate-200'} bg-white border border-slate-200 rounded-lg">
				<!-- Passport Upload & Applicants -->
				<section class="p-5 space-y-4">
					<div class="flex items-center justify-between gap-2">
						<h2 class="text-base font-semibold text-slate-900">Passport & applicants</h2>

						<label
							class="inline-flex items-center gap-1.5 rounded-md px-3 py-1.5 text-xs font-semibold cursor-pointer {draft.applicants.length === 0
								? 'bg-slate-900 text-white hover:bg-slate-800'
								: 'border border-slate-300 bg-white text-slate-800 hover:bg-slate-50'}"
						>
							<Upload class="w-3.5 h-3.5" />
							{uploadingPassport ? 'Reading Passport...' : 'Upload Passport'}
							<input
								type="file"
								accept="image/*,application/pdf"
								class="hidden"
								disabled={uploadingPassport}
								onchange={handlePassportUpload}
							/>
						</label>
					</div>

					{#if draft.applicants.length === 0}
						<div class="rounded-md border border-dashed border-slate-300 bg-slate-50 p-5 text-center text-sm text-slate-600">
							Upload a passport photo or PDF to extract biographical details and check MRZ digits.
						</div>
					{:else}
						<div class="space-y-5">
							{#each draft.applicants as app, idx (app.id)}
								{@const edit = edits[app.id]}
								<div class="pt-4 border-t border-slate-200 first:border-t-0 first:pt-0 space-y-3">
									<div class="flex items-center justify-between">
										<div class="flex items-center gap-2">
											<span class="text-sm font-semibold text-slate-900">
												Applicant {idx + 1}
											</span>
											{#if app.mrzVerified}
												<span class="inline-flex items-center gap-1 text-xs font-medium text-emerald-700 bg-emerald-50 px-2 py-0.5 rounded-full">
													<CheckCircle2 class="w-3 h-3" />
													MRZ Verified
												</span>
											{:else}
												<span class="inline-flex items-center gap-1 text-xs font-medium text-amber-800 bg-amber-50 px-2 py-0.5 rounded-full">
													<AlertTriangle class="w-3 h-3" />
													Verify Carefully
												</span>
											{/if}
										</div>

										<button
											type="button"
											onclick={() => handleDeleteApplicant(app.id)}
											class="text-xs text-rose-700 hover:text-rose-900 inline-flex items-center gap-1 cursor-pointer"
										>
											<Trash2 class="w-3.5 h-3.5" />
											Remove
										</button>
									</div>

									{#if app.ocrWarnings.length > 0}
										<div class="rounded-md bg-amber-50 border border-amber-200 px-3 py-2 text-xs text-amber-900 space-y-0.5">
											{#each app.ocrWarnings as w}
												<div>• {w}</div>
											{/each}
										</div>
									{/if}

									{#if edit}
										<div class="grid grid-cols-2 sm:grid-cols-3 gap-2.5 text-sm">
											<div>
												<label for={`prefix-${app.id}`} class="block text-xs text-slate-600 mb-1">Prefix</label>
												<input
													id={`prefix-${app.id}`}
													bind:value={edit.prefix}
													class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm"
												/>
											</div>
											<div>
												<label for={`fname-${app.id}`} class="block text-xs text-slate-600 mb-1">Given Name</label>
												<input
													id={`fname-${app.id}`}
													bind:value={edit.firstName}
													class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm"
												/>
											</div>
											<div>
												<label for={`lname-${app.id}`} class="block text-xs text-slate-600 mb-1">Surname</label>
												<input
													id={`lname-${app.id}`}
													bind:value={edit.lastName}
													class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm"
												/>
											</div>

											<div>
												<label for={`pp-${app.id}`} class="block text-xs text-slate-600 mb-1">Passport No.</label>
												<input
													id={`pp-${app.id}`}
													bind:value={edit.passportNumber}
													class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm"
												/>
											</div>
											<div>
												<label for={`dob-${app.id}`} class="block text-xs text-slate-600 mb-1">Birth Date</label>
												<input
													id={`dob-${app.id}`}
													type="date"
													bind:value={edit.dateOfBirth}
													class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm"
												/>
											</div>
											<div>
												<label for={`iss-${app.id}`} class="block text-xs text-slate-600 mb-1">Issue Date</label>
												<input
													id={`iss-${app.id}`}
													type="date"
													bind:value={edit.issueDate}
													class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm"
												/>
											</div>
											<div>
												<label for={`exp-${app.id}`} class="block text-xs text-slate-600 mb-1">Expiry Date</label>
												<input
													id={`exp-${app.id}`}
													type="date"
													bind:value={edit.expiryDate}
													class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm"
												/>
											</div>

											<div>
												<label for={`nat-${app.id}`} class="block text-xs text-slate-600 mb-1">Nationality</label>
												<input
													id={`nat-${app.id}`}
													bind:value={edit.nationality}
													class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm"
												/>
											</div>
											<div>
												<label for={`gen-${app.id}`} class="block text-xs text-slate-600 mb-1">Gender</label>
												<select
													id={`gen-${app.id}`}
													bind:value={edit.gender}
													class="w-full rounded-md border border-slate-300 px-2.5 py-1.5 text-sm bg-white"
												>
													<option value="Male">Male</option>
													<option value="Female">Female</option>
													<option value="Other">Other</option>
												</select>
											</div>
											<div class="col-span-2 sm:col-span-3 flex justify-end pt-1">
												<button
													type="button"
													disabled={savingApplicantId === app.id}
													onclick={() => handleSaveApplicant(app)}
													class="inline-flex items-center justify-center gap-1.5 rounded-md border border-slate-300 bg-white px-3.5 py-1.5 text-xs font-semibold text-slate-800 hover:bg-slate-50 cursor-pointer"
												>
													<Save class="w-3.5 h-3.5" />
													{savingApplicantId === app.id ? 'Saving...' : app.isHumanVerified ? 'Update Details' : 'Confirm & Save'}
												</button>
											</div>
										</div>
									{/if}
								</div>
							{/each}
						</div>
					{/if}
				</section>

				<!-- Contact & Trip Form -->
				<section class="p-5">
					<h2 class="text-base font-semibold text-slate-900 mb-3">Contact & portal details</h2>
					<form onsubmit={handleSaveDraftDetails} class="space-y-3 text-sm">
						<div class="grid grid-cols-1 sm:grid-cols-2 gap-3">
							<div>
								<label for="d-email" class="block text-xs text-slate-600 mb-1">Contact Email</label>
								<input
									id="d-email"
									type="email"
									bind:value={customerEmail}
									class="w-full rounded-md border border-slate-300 px-3 py-1.5"
								/>
							</div>
							<div>
								<label for="d-phone" class="block text-xs text-slate-600 mb-1">Contact Phone</label>
								<input
									id="d-phone"
									type="text"
									bind:value={customerPhone}
									class="w-full rounded-md border border-slate-300 px-3 py-1.5"
								/>
							</div>
							<div>
								<label for="d-cat" class="block text-xs text-slate-600 mb-1">Visa Category</label>
								<input
									id="d-cat"
									type="text"
									bind:value={visaCategory}
									class="w-full rounded-md border border-slate-300 px-3 py-1.5"
								/>
							</div>
							<div>
								<label for="d-tdate" class="block text-xs text-slate-600 mb-1">Travel Date</label>
								<input
									id="d-tdate"
									type="date"
									bind:value={travelDate}
									class="w-full rounded-md border border-slate-300 px-3 py-1.5"
								/>
							</div>
						</div>

						{#if draft.targetType === 'SaudiVfs'}
							<div>
								<label for="d-center" class="block text-xs text-slate-600 mb-1">VFS Center</label>
								<input
									id="d-center"
									type="text"
									bind:value={vfsCenter}
									class="w-full rounded-md border border-slate-300 px-3 py-1.5"
								/>
							</div>
						{:else}
							<div>
								<label for="d-host" class="block text-xs text-slate-600 mb-1">Bahrain Hotel / Host Address</label>
								<input
									id="d-host"
									type="text"
									bind:value={hotelOrHostAddress}
									class="w-full rounded-md border border-slate-300 px-3 py-1.5"
								/>
							</div>
						{/if}

						<div class="flex justify-end pt-1">
							<button
								type="submit"
								disabled={savingDraft}
								class="inline-flex items-center gap-1.5 rounded-md border border-slate-300 bg-white px-3.5 py-1.5 text-xs font-semibold text-slate-800 hover:bg-slate-50 cursor-pointer"
							>
								<Save class="w-3.5 h-3.5" />
								{savingDraft ? 'Saving...' : 'Save Details'}
							</button>
						</div>
					</form>
				</section>

				<!-- Audit Log -->
				<section class="p-5">
					<h2 class="text-base font-semibold text-slate-900 mb-3">Activity log</h2>
					<div class="divide-y divide-slate-100 max-h-56 overflow-y-auto pr-1">
						{#each draft.stepLogs as log (log.id)}
							<div class="text-xs py-2 first:pt-0 last:pb-0">
								<div class="font-medium text-slate-900">{log.message}</div>
								<div class="text-slate-600 mt-0.5">
									{stageLabel(log.stage)} · {new Date(log.createdAtUtc).toLocaleTimeString()}
								</div>
							</div>
						{/each}
					</div>
				</section>
			</div>

			<!-- Right column: Option A Live Interactive Browser Viewport -->
			<div class="{wideBrowser ? 'xl:col-span-12 order-1' : 'xl:col-span-8'} bg-white border border-slate-200 rounded-lg overflow-hidden">
				<div class="p-4 border-b border-slate-200 space-y-3">
					<div class="flex flex-wrap items-center justify-between gap-2">
						<div>
							<h2 class="text-base font-semibold text-slate-900">Live portal browser</h2>
							<p class="text-xs text-slate-600">
								Interact directly below for CAPTCHAs, slot picks, OTPs, and payment.
							</p>
						</div>

						<div class="flex flex-wrap items-center gap-2">
							<button
								type="button"
								onclick={() => (wideBrowser = !wideBrowser)}
								class="inline-flex items-center gap-1.5 rounded-md border border-slate-300 bg-white px-3 py-2 text-xs font-medium text-slate-700 hover:bg-slate-50 cursor-pointer"
								title={wideBrowser ? 'Return to split layout' : 'Expand browser to full width'}
							>
								{#if wideBrowser}
									<Minimize2 class="w-3.5 h-3.5" />
									Split View
								{:else}
									<Maximize2 class="w-3.5 h-3.5" />
									Wide View
								{/if}
							</button>
							{#if !draft.hasActiveBrowserSession && !wsConnected}
								<button
									type="button"
									disabled={sessionBusy}
									onclick={handleStartSession}
									class="inline-flex items-center gap-1.5 rounded-md bg-slate-900 px-3.5 py-2 text-xs font-semibold text-white hover:bg-slate-800 disabled:opacity-60 cursor-pointer"
								>
									<Play class="w-3.5 h-3.5" />
									{sessionBusy ? 'Launching...' : 'Start Live Browser'}
								</button>
							{:else}
								<button
									type="button"
									disabled={sessionBusy}
									onclick={() => runStep('AutoFill')}
									class="inline-flex items-center gap-1.5 rounded-md bg-sky-700 px-3.5 py-2 text-xs font-semibold text-white hover:bg-sky-800 disabled:opacity-60 cursor-pointer"
								>
									<Wand2 class="w-3.5 h-3.5" />
									Fill Visible Fields
								</button>
								<button
									type="button"
									disabled={sessionBusy}
									onclick={() => runStep('MarkPayment')}
									class="inline-flex items-center gap-1.5 rounded-md border border-slate-300 bg-white px-3 py-2 text-xs font-medium text-slate-800 hover:bg-slate-50 cursor-pointer"
								>
									<CreditCard class="w-3.5 h-3.5" />
									Payment Step
								</button>
								<button
									type="button"
									disabled={sessionBusy}
									onclick={() => (showCompleteBox = !showCompleteBox)}
									class="inline-flex items-center gap-1.5 rounded-md border border-emerald-300 bg-emerald-50 px-3 py-2 text-xs font-semibold text-emerald-800 hover:bg-emerald-100 cursor-pointer"
								>
									<CheckCircle2 class="w-3.5 h-3.5" />
									Mark Submitted
								</button>
								<button
									type="button"
									disabled={sessionBusy}
									onclick={handleStopSession}
									class="inline-flex items-center gap-1.5 rounded-md border border-slate-300 bg-white px-3 py-2 text-xs font-medium text-rose-700 hover:bg-rose-50 cursor-pointer"
								>
									<Square class="w-3.5 h-3.5" />
									Stop
								</button>
							{/if}
						</div>
					</div>

					{#if showCompleteBox}
						<div class="rounded-md border border-emerald-200 bg-emerald-50 p-3 flex flex-wrap items-center gap-2">
							<input
								type="text"
								placeholder="Optional Gov / VFS Reference Number"
								bind:value={externalRefInput}
								class="flex-1 min-w-[200px] rounded-md border border-emerald-300 bg-white px-3 py-1.5 text-sm"
							/>
							<button
								type="button"
								onclick={() => runStep('Complete', { externalReferenceNo: externalRefInput })}
								class="rounded-md bg-emerald-700 px-3.5 py-1.5 text-xs font-semibold text-white hover:bg-emerald-800 cursor-pointer"
							>
								Confirm Completed
							</button>
						</div>
					{/if}

					{#if draft.pauseReason}
						<div class="rounded-md border border-amber-200 bg-amber-50 px-3.5 py-2.5 text-xs text-amber-900 flex items-center gap-2">
							<PauseCircle class="w-4 h-4 shrink-0 text-amber-700" />
							<span>{draft.pauseReason}</span>
						</div>
					{/if}

					{#if wsConnected}
						<form onsubmit={handleNavigateUrl} class="flex items-center gap-2">
							<button
								type="button"
								onclick={() => sendWs({ type: 'back' })}
								class="rounded-md border border-slate-300 bg-white px-2.5 py-1.5 text-xs font-medium text-slate-700 hover:bg-slate-50 cursor-pointer"
							>
								Back
							</button>
							<button
								type="button"
								onclick={() => sendWs({ type: 'reload' })}
								class="rounded-md border border-slate-300 bg-white p-1.5 text-slate-700 hover:bg-slate-50 cursor-pointer"
								title="Reload page"
							>
								<RefreshCw class="w-3.5 h-3.5" />
							</button>
							<input
								type="url"
								bind:value={liveUrl}
								class="flex-1 rounded-md border border-slate-300 px-3 py-1.5 text-xs text-slate-800"
							/>
							<button
								type="submit"
								class="rounded-md border border-slate-300 bg-white px-3 py-1.5 text-xs font-medium text-slate-800 hover:bg-slate-50 cursor-pointer"
							>
								Go
							</button>
						</form>
					{/if}
				</div>

				<!-- Remote Screencast Frame Canvas -->
				<div class="bg-slate-950">
					<!-- svelte-ignore a11y_no_noninteractive_tabindex -->
					<div
						bind:this={viewportEl}
						tabindex="0"
						role="application"
						aria-label="Live interactive remote browser screen"
						onmousemove={handleMouseMove}
						onmousedown={handleMouseDown}
						onmouseup={handleMouseUp}
						onwheel={handleWheel}
						onkeydown={handleKeyDown}
						onkeyup={handleKeyUp}
						style={frameSrc || wsConnected ? `aspect-ratio: ${remoteWidth} / ${remoteHeight};` : 'min-height: 360px;'}
						class="relative w-full mx-auto bg-slate-950 overflow-hidden focus:outline-none focus:ring-2 focus:ring-inset focus:ring-sky-500 select-none flex items-center justify-center"
					>
						{#if frameSrc}
							<img
								bind:this={frameImgEl}
								src={frameSrc}
								alt="Live remote browser frame"
								draggable="false"
								class="w-full h-full object-contain pointer-events-none"
							/>
							{#if openSelect}
								<!-- svelte-ignore a11y_no_static_element_interactions -->
								<div
									onmousedown={(e) => e.stopPropagation()}
									onmouseup={(e) => e.stopPropagation()}
									onwheel={(e) => e.stopPropagation()}
									onkeydown={(e) => {
										e.stopPropagation();
										if (e.key === 'Escape') {
											openSelect = null;
											viewportEl?.focus();
										} else if (e.key === 'Enter' && filteredSelectOptions.length === 1) {
											e.preventDefault();
											pickRemoteSelectOption(filteredSelectOptions[0]);
										}
									}}
									onkeyup={(e) => e.stopPropagation()}
									style={selectMenuStyle}
									class="absolute z-20 max-w-[320px] rounded-md border border-slate-300 bg-white text-slate-900 shadow-lg overflow-hidden"
								>
									{#if openSelect.options.length > 8}
										<div class="p-1.5 border-b border-slate-200 bg-slate-50">
											<input
												type="text"
												bind:value={selectFilter}
												placeholder="Filter options..."
												class="w-full rounded border border-slate-300 bg-white px-2 py-1 text-xs text-slate-900 focus:border-sky-600 focus:outline-none"
											/>
										</div>
									{/if}
									<div class="max-h-60 overflow-y-auto py-1">
										{#if filteredSelectOptions.length === 0}
											<div class="px-3 py-1.5 text-xs text-slate-600">No matching options</div>
										{:else}
											{#each filteredSelectOptions as opt (opt.index)}
												<button
													type="button"
													disabled={opt.disabled}
													onclick={() => pickRemoteSelectOption(opt)}
													class="w-full text-left px-3 py-1.5 text-xs transition-colors cursor-pointer disabled:opacity-40 disabled:cursor-not-allowed {opt.index === openSelect.selectedIndex
														? 'bg-sky-700 text-white font-medium'
														: 'text-slate-800 hover:bg-slate-100'}"
												>
													{opt.text || opt.value || '(blank)'}
												</button>
											{/each}
										{/if}
									</div>
								</div>
							{/if}
						{:else}
							<div class="flex flex-col items-center justify-center text-slate-200 p-6 text-center space-y-2">
								<div class="text-sm font-medium">
									{wsConnected ? 'Waiting for live screen frame...' : 'Live browser is stopped'}
								</div>
								<p class="text-xs text-slate-300 max-w-sm">
									Click "Start Live Browser" to open {targetLabel(draft.targetType)} inside this pane.
								</p>
							</div>
						{/if}
					</div>

					{#if wsConnected}
						<form onsubmit={handleSendQuickText} class="p-2.5 bg-slate-900 border-t border-slate-800 flex items-center gap-2">
							<input
								type="text"
								bind:value={quickTypeText}
								placeholder="Paste or type text into the focused field inside the live screen..."
								class="flex-1 rounded-md border border-slate-700 bg-slate-800 px-3 py-1.5 text-xs text-white placeholder-slate-400 focus:outline-none focus:border-sky-500"
							/>
							<button
								type="submit"
								class="inline-flex items-center gap-1 rounded-md bg-slate-700 px-3 py-1.5 text-xs font-medium text-white hover:bg-slate-600 cursor-pointer"
							>
								<Send class="w-3.5 h-3.5" />
								Send Text
							</button>
						</form>
					{/if}
				</div>
			</div>
		</div>
	{/if}
</div>
````
