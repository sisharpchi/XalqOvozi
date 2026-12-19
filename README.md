# XalqOvozi

XalqOvozi is an Uzbek Latin citizen appeals portal. Citizens record or attach an audio or video message, submit it without an account, and use a private receipt code to track it. The recipient and supervising Hokimlik work from the same PostgreSQL record. The app serves React, the API, and SignalR on one origin.

[SPEC.md](SPEC.md) is the MVP specification.

## Run the HTTPS demo

Install Docker with Compose and the .NET 10 SDK. Run these commands from the repository root in PowerShell. The first block prepares local credentials and a development certificate. Keep an existing `.env` and certificate when restarting an existing deployment.

```powershell
New-Item -ItemType Directory -Force .demo/tls | Out-Null
Copy-Item .env.example .env
```

Set unique URL-safe values for `POSTGRES_PASSWORD` and `CERT_PASSWORD` in `.env`. Keep `PORTAL_DEMO_ENABLED=true` for the synthetic demonstration. Export and trust the development certificate on the demo laptop using the value you set for `CERT_PASSWORD`.

```powershell
$certPassword = (Get-Content .env | Where-Object { $_ -like 'CERT_PASSWORD=*' }).Substring(14)
dotnet dev-certs https --trust --export-path .demo/tls/localhost.pfx --password $certPassword
docker compose up -d --wait db
docker compose build
$env:DemoSeedPassword = [System.Net.NetworkCredential]::new('', (Read-Host 'Demo account password' -AsSecureString)).Password
docker compose run --rm -e DemoSeedPassword app --seed-demo
Remove-Item Env:DemoSeedPassword
docker compose up -d --wait app
```

The demo password needs 12–128 characters, including uppercase and lowercase letters, a digit, and a symbol. Compose binds to the loopback interface by default. Open [the portal](https://localhost:8443) and check [readiness](https://localhost:8443/health/ready). The seed includes two appeals labeled Namuna with synthetic audio and video. On subsequent software updates, rebuild, run `docker compose run --rm app --migrate`, then run `docker compose up -d --wait app`. Migrations are explicit. Running the seed again preserves existing accounts, passwords and sample appeals.

The database, media originals, and Data Protection keys use separate named volumes. Preserve all three across restarts. Back up database and media together with the app stopped or the writes paused. Store keys and the certificate where only the service operator can read them. The app container runs as non-root and stores originals outside the web root. On Linux, the certificate mount must be readable by container UID 1654. To demo on a physical phone, use a LAN hostname and TLS certificate already trusted on the phone. Set `CERT_PATH`, `CERT_PASSWORD`, and `LISTEN_IP` for that host. If you put a proxy in front, set the app's `TrustedProxy` address, allow WebSocket upgrades, and set the proxy upload limit slightly above 50 MiB.

## Demo accounts

All accounts start with the password supplied at seed time. Use one browser profile per staff role if you want the dashboards open side by side.

| Login | Role |
|---|---|
| `superadmin.demo` | Global administrator |
| `hokim.admin` | Hokimlik administrator |
| `hokim.operator` | Hokimlik operator |
| `water.admin` | Water organization administrator |
| `water.employee` | Water employee, Aziza Ismoilova |
| `water.employee2` | Second Water employee |
| `electric.admin` | Electricity organization administrator |

1. Open the Hokimlik, Water and Electricity dashboards in separate sessions.
2. In a public browser session, choose **Murojaat yuborish**, enter a fictional name and Uzbek-format phone number, and select **Suv ta’minoti**. Record an audio clip, listen to it, agree to the demo privacy notice, and submit. Copy the reference and private tracking code.
3. Compare the reference and initial routing time in the Hokimlik and Water sessions. The Electricity dashboard stays outside the appeal's scope.
4. As Water admin, accept the appeal and assign Aziza Ismoilova. Sign in as `water.employee`, play the recording, start work, and publish an answer. As Hokimlik admin, review and close the appeal.
5. Choose **Murojaat holatini tekshirish** and enter the reference and code. Verify the published response. Reopen from the Hokimlik detail with a reason to see the response marked as historical.
6. Submit a video with **Bilmayman / hokimlik tekshirsin**. In the Hokimlik queue, review the complaint, enter a reason, and route it to Electricity. Confirm the recipient can play the original.
7. As global administrator, use **Tashkilotlar** to add or edit a recipient and **Xodimlar** to create or manage a staff account.

## Local development and verification

The fastest local setup is opening the Compose demo above. For hot reload, use a separate local PostgreSQL database and `ffprobe` on the path, or supply its path in `Media__Probe`. These environment values configure the API and Vite's loopback development proxy.

```powershell
$env:ConnectionStrings__Database = '<local PostgreSQL connection string>'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ASPNETCORE_URLS = 'http://localhost:5080'
$env:AllowLocalHttp = 'true'
$env:Portal__DemoEnabled = 'true'
$env:DemoSeedPassword = [System.Net.NetworkCredential]::new('', (Read-Host 'Demo account password' -AsSecureString)).Password
dotnet run --project backend/src/XalqOvozi.Api --no-launch-profile -- --seed-demo
Remove-Item Env:DemoSeedPassword
dotnet run --project backend/src/XalqOvozi.Api --no-launch-profile
```

In a second shell, run `npm ci` and `npm run dev -- --host localhost` in `frontend`, then open [Vite](http://localhost:5173). This HTTP mode is for localhost development. Set `API_PROXY_TARGET` in `frontend/.env.local` if the backend uses a different address. `VITE_KIOSK_IDLE_SECONDS` sets the inactivity limit at build time and defaults to 180.

Integration tests need `XALQ_TEST_DATABASE` set to a test-only PostgreSQL connection whose role can create a temporary database. They create and remove their own database. Set `XALQ_FFPROBE` if `ffprobe` is outside the path. Playwright targets a running, seeded app and reads the demo account password from `E2E_PASSWORD`.

```powershell
dotnet restore XalqOvozi.sln --locked-mode
dotnet format XalqOvozi.sln --verify-no-changes --no-restore
dotnet build XalqOvozi.sln -c Release --no-restore
dotnet test XalqOvozi.sln -c Release --no-build
cd frontend
npm ci
npm run lint
npm run typecheck
npm run test -- --run
npm run build
npx playwright install chromium
$env:E2E_BASE_URL = 'https://localhost:8443'
$env:E2E_PASSWORD = [System.Net.NetworkCredential]::new('', (Read-Host 'Demo account password' -AsSecureString)).Password
npm run e2e
Remove-Item Env:E2E_PASSWORD
```

## Demo limits

- Use fictional citizen information and synthetic recordings. The demo deadline is configurable and uses calendar days. The consent notice and manual triage are for demonstration. A public deployment requires authorized routing rules, privacy and retention decisions, and malware scanning.
- Audio files are limited to 15 MiB, video to 50 MiB. Browser audio stops after three minutes and video after two. Uploaded files are checked for size, format and media streams. Their duration is unrestricted within the byte limits. The server stores and streams the original codec.
- Automated Chromium and installed Edge tests use synthetic capture devices. The Android hardware recording check was deferred at the user's request. Testing on iOS Safari and capturing with a physical desktop microphone and camera remain open. Bundled spoken guidance was unavailable, so the recording screen uses Uzbek text instructions.
- The demo uses one supervisory level. Global administrators can manage separate Hokimlik scopes. The public portal serves the configured scope. Organization type and parent are fixed after creation to preserve routing history. Disabling a recipient removes it from active intake and disables staff access until it is re-enabled.

## Local release verification

Verified on Windows with Docker Desktop, .NET 10.0.16 and PostgreSQL 17. A fresh Compose deployment ran migrations, seeded the demo and served same-origin HTTPS. Restarting the app and database preserved the staff session, citizen tracking and byte-for-byte playback of the original recording. The HTTPS checks used the exported localhost certificate as the trust anchor.

The local release passed 12 .NET unit tests, 7 PostgreSQL integration tests, 9 Vitest tests and 6 Chromium end-to-end tests. The audio and video capture scenarios also passed in installed Microsoft Edge using synthetic devices. The browser suite checks responsive reflow at 320, 390, 768, 1024 and 1440 CSS pixels and runs axe scans on the public and staff screens. The public landing, submission, tracking, login and staff dashboard also reflowed at 200% browser zoom. The two authorized dashboards passed a two-second visibility check after submission.

On a Windows laptop with an i5-12450H and Docker configured for 12 logical CPUs and approximately 7.6 GiB of memory, a separate PostgreSQL database held 1,000 synthetic appeal rows across six statuses. An authenticated HTTPS client warmed each endpoint with 15 requests and measured 150 sequential requests per endpoint, including response reads. The 20-row list measured 19.3 ms p95 and dashboard statistics measured 13.4 ms p95. The timing excludes media upload and playback.
