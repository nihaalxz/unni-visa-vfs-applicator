# Texas External Applicator Portal

Standalone **human-monitored guided submission portal** for **Bahrain eVisa** (`evisa.gov.bh`) and **Saudi VFS Appointments** (`visa.vfsglobal.com`), isolated from the Sales and Operations portals.

## Key Architecture & Isolation

- **Separate Folder & Database**: Runs its own SQL Server database (`TexasApplicatorPortalDb`) with its own `ApplicatorDbContext`, users, drafts, applicants, OCR usage logs, and step logs.
- **Isolated Passport OCR API Key**: Strictly reads `DedicatedOcr:Gemini:ApiKey` or environment variable `APPLICATOR_OCR_GEMINI_API_KEY` (it never reads `GEMINI_API_KEY`), keeping OCR rate limits and billing separate from Sales Portal.
- **Option A — Embedded Interactive Live Browser**: Launches an isolated Playwright Chromium session on the backend, streams live frames via CDP (`Page.startScreencast`) over WebSockets into the web studio, and forwards mouse/keyboard input from the operator so CAPTCHAs, Turnstile/OTP gates, slot selection, final verification, and payment are always completed by a human.

## Local Development Setup

### 1. Set Your Separate Gemini OCR API Key

Set the dedicated environment variable (do not reuse Sales Portal's key if you want separate quota):

```powershell
$env:APPLICATOR_OCR_GEMINI_API_KEY = "YOUR_SEPARATE_GEMINI_API_KEY"
```

*(Or put it in `backend\src\TexasApplicatorPortal.Api\appsettings.Development.json` under `DedicatedOcr:Gemini:ApiKey`.)*

### 2. Install Playwright Chromium (First Time Only)

```powershell
cd backend
dotnet build
powershell -ExecutionPolicy Bypass -File src\TexasApplicatorPortal.Api\bin\Debug\net9.0\playwright.ps1 install chromium
```

### 3. Run the Backend API

```powershell
cd backend\src\TexasApplicatorPortal.Api
dotnet run --urls http://localhost:5155
```

Startup automatically applies EF Core migrations to `(localdb)\MSSQLLocalDB` (`TexasApplicatorPortalDb`) and seeds default local users:
- **Operator**: `operator@texasapplicator.local` / `Operator@12345`
- **Admin**: `admin@texasapplicator.local` / `Admin@12345`

### 4. Run the Frontend Studio

```powershell
cd frontend
npm install
npm run dev -- --port 5180
```

Open `http://localhost:5180`.
