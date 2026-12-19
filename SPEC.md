# XalqOvozi — Responsive Citizen Appeals Platform

**Document:** Complete MVP specification and implementation instructions for Codex  
**Version:** 1.0 · 18 December 2026  
**Target:** A working, polished, zero-paid-service demonstration for a district/city administration (Hokimlik).  
**Implementation language:** C# for the backend, TypeScript for the frontend.  
**Specification language:** English. **Default application language:** Uzbek (Latin).

> Build the smallest complete product that demonstrates the real business workflow. Do not build a mock dashboard, a separate mobile app, an AI platform, or a complex enterprise framework. Every required feature must work with persisted data and real media files.

## 1. Instructions for Codex

1. Inspect the current repository, existing tools and conventions. If it is empty, scaffold the structure in this document. Do not overwrite unrelated work.
2. Follow this specification as the source of truth. Prefer the simplest implementation that meets its acceptance criteria. Do not ask for decisions already made here.
3. Implement in vertical slices, starting with one real citizen submission visible in both authorized staff accounts. Then finish all MVP tasks in section 15.
4. Use actual database migrations, real browser recording, private file storage, real login and server-side authorization. Do not substitute static JSON, fake recording, artificial statistics or simulated network calls.
5. Keep architecture clean but lightweight: no MediatR, AutoMapper, generic repositories, unnecessary interfaces, microservices or custom framework.
6. Run formatting, lint, type checks, builds and tests after relevant changes. Fix failures; do not disable tests to pass CI. Commit incrementally if the repository workflow allows it.
7. Maintain a small README with setup, configuration, seeded demo accounts and a repeatable demo walkthrough. Never commit real secrets.
8. Continue until the definition of done is met, or report exact blockers, failed tests and unfinished work. Do not claim that a feature is complete unless verified.

## 2. Product goal and scope

Citizens, including elderly people and people with limited digital skills, submit an audio or video appeal without creating an account. They enter their full name, telephone number, choose a recipient (or ask the administration to route it), record or attach a message, review it and submit it.

The selected organization receives the appeal. At the same time, the supervising Hokimlik can see the same appeal and its routing timestamp. Staff log in through one shared login page. Authorized staff listen to or watch the recording, route, assign, process and respond to appeals. The Hokimlik monitors status and response deadlines.

**Core principle: one appeal, one reference, one original recording, one history, multiple authorized views.** Do not create duplicate appeals for the organization and Hokimlik.

### Required in MVP

- One mobile-first responsive website: phone, tablet, laptop, desktop and a future touchscreen kiosk.
- Public landing page with two prominent actions: Submit an appeal and Staff login; a smaller Track appeal link.
- No citizen account; name, phone, recipient choice and one audio OR video recording per appeal.
- Microphone/camera permission handling, recording timer, stop, preview, re-record, file-upload fallback, upload progress and receipt.
- Direct organization routing and manual Hokimlik triage when the citizen does not know the recipient.
- Staff authentication, roles, organization/territory-scoped authorization and account/organization management.
- Shared dashboard with real statistics, filters, search, pagination, recording playback, assignment, status, replies, deadlines and history.
- Immediate database visibility for both recipients and near-real-time UI updates through SignalR, with reconnect/refetch fallback.
- Citizen status tracking and published response using a private tracking code, without login.
- Uzbek Latin UI, accessible large controls and an optional replayable spoken instruction using bundled recordings if available (not a release blocker if recordings are unavailable; text must always work).
- Local deployment, demo data, tests and documentation. No mandatory paid services.

### Explicitly outside MVP

AI classification, transcription, LLMs, OneID, OTP/SMS, native apps, government API integration, live video calls, mandatory PWA installation, offline media queue, electronic signature, map analytics, automatic voice calls, professional kiosks and production compliance certification. Do not delay MVP to implement these.

## 3. Technology decisions — optimize delivery and runtime

| Layer | Selected stack | Reason |
|---|---|---|
| Backend | C# / ASP.NET Core .NET 10 LTS, Minimal APIs | Fast to implement with existing .NET expertise; efficient runtime and built-in authentication, authorization and validation primitives |
| Frontend | React + TypeScript + Vite | One responsive client; familiar tooling; quick builds and UI iteration |
| Styling | Tailwind CSS, Lucide icons | Consistent responsive styling; no heavy visual framework |
| Routing / server state | React Router, TanStack Query | Simple page routing, fetching, invalidation and retries |
| Database | PostgreSQL + EF Core 10 + compatible Npgsql provider | Existing ecosystem, relational constraints, concurrent staff operations, migrations |
| Auth | ASP.NET Core Identity + secure same-origin session cookie | No token refresh infrastructure or browser localStorage credentials |
| Real-time | ASP.NET Core SignalR + JavaScript client | Immediate staff dashboard invalidation after commits |
| Media | Browser MediaRecorder / getUserMedia; HTML audio/video players | Native browser capabilities, no paid SDK |
| Storage | Private server filesystem, persistent Docker volume | Minimal infrastructure, no object-storage server for MVP |
| Testing | xUnit, WebApplicationFactory, PostgreSQL integration tests, Vitest, Playwright | Real behavior, authorization, responsive and end-to-end checks |
| Deployment | Docker Compose (app + PostgreSQL); existing trusted HTTPS reverse proxy if needed | One small deployable application; zero mandatory external services |

Use stable compatible versions and lock files. Target `net10.0`; use the latest installed supported .NET 10 servicing patch. Do not switch to Rust, Go, Python, Flutter or Next.js for this MVP merely for theoretical speed. The bottleneck is delivery, upload/network performance and correct workflow, not language microbenchmarks. No claim that this stack is universally the fastest.

**Decision:** Use a pragmatic Clean Architecture monolith and same-origin cookies instead of JWT + refresh tokens, because there is only one first-party browser application. This reduces complexity. PostgreSQL is retained instead of introducing a temporary database with different SQL behavior.

## 4. High-level system design

```mermaid
flowchart TB
    C[Citizen: phone, tablet, PC or kiosk] --> W[One responsive React website]
    H[Hokimlik staff browser] --> W
    O[Organization staff browser] --> W
    W <-->|HTTPS / JSON / multipart| A[ASP.NET Core Minimal API]
    W <-->|Authenticated SignalR| S[Appeals Hub]
    A --> APP[Application services and authorization]
    APP --> DB[(PostgreSQL)]
    APP --> F[(Private media volume)]
    APP -->|After commit: invalidation| S
    S -->|Scoped notification| H
    S -->|Scoped notification| O
```

Production-style demo: build React and serve its static assets from ASP.NET Core under the same HTTPS origin. Use SPA fallback only for UI paths; unknown API paths must return API 404s. In development, Vite proxies `/api` and `/hubs` to ASP.NET Core. Avoid cross-origin cookies/CORS complexity. Use an HTTPS entry point trusted by the actual demo devices.

### Architecture boundaries

```mermaid
flowchart TD
    API[Api: endpoints, auth, composition, SignalR] --> APP[Application: use cases, policies, contracts]
    API --> INF[Infrastructure: EF, Identity, storage]
    INF --> APP
    APP --> DOM[Domain: entities, enums, workflow rules]
    INF --> DOM
```

Domain has no framework dependencies. Application contains focused use cases and small necessary ports, such as persistence or media storage. Infrastructure implements those ports using EF Core and filesystem. API is the composition root. Do not create a separate command, handler, validator and mapper for each trivial endpoint; use focused services, records and explicit projections.

## 5. Repository layout

```text
XalqOvozi/
  XalqOvozi.sln
  backend/
    src/
      XalqOvozi.Domain/           # entities, enums, transition rules
      XalqOvozi.Application/      # appeals, organizations, accounts, contracts
      XalqOvozi.Infrastructure/   # AppDbContext, migrations, Identity, media
      XalqOvozi.Api/              # Program, endpoint groups, policies, hubs
    tests/
      XalqOvozi.UnitTests/
      XalqOvozi.IntegrationTests/
  frontend/
    src/
      app/                       # router, providers, layout
      pages/                     # home, submit, track, login, dashboard
      features/
        appeals/                 # recording, upload, lists, detail, actions
        auth/
        organizations/
        users/
      components/                # reusable UI primitives
      lib/                       # API client, query keys, SignalR
      i18n/                      # Uzbek Latin strings, extension points
      styles/
    e2e/
  .github/workflows/ci.yml
  compose.yaml
  Dockerfile
  .env.example
  .gitignore
  README.md
  SPEC.md                        # this document (rename/copy when starting)
```

Keep one frontend, one application process and one database. Do not add Nx, Turborepo, Redis, Kubernetes, a message broker or a separate media microservice.

## 6. Roles and visibility

The demo is for a single supervisory Hokimlik and its configured organizations; retain `ParentId` to support a hierarchy later. Scope is determined from the authenticated user and server-side organization hierarchy, never from client claims in a request body.

| Role | Read scope | Write permissions |
|---|---|---|
| Citizen (public, no account) | Own limited tracking result with secret code only | Submit an appeal; cannot access staff endpoints |
| SuperAdmin | All configured scopes | Manage organizations and staff accounts, administrative operations; audit all access as appropriate |
| HokimlikAdmin | Own Hokimlik and subordinate organizations | Monitor, route/re-route, review replies, close, reopen, manage authorized accounts |
| HokimlikOperator | Same authorized supervisory scope | Triage, route, review, monitor, process appeals assigned to the Hokimlik if permitted |
| OrganizationAdmin | Own organization as current recipient only | Accept, assign, process, publish response, manage own employees |
| OrganizationEmployee | Appeals assigned to that employee in own organization | Start processing and submit response for those appeals |

An organization that originally received an appeal but is no longer its current recipient must not retain access to private media or the current appeal in MVP. Its earlier actions remain in the audit trail. An employee must not assign themselves or others without permission. Administrators may create only accounts and assign roles within their authority; no self-escalation. Disable accounts rather than deleting audit identities.

### Routing rules

- Public organizations list contains only active, approved recipients, not internal accounts.
- If a citizen selects an organization, save the selected ID and set the current recipient immediately. Save a `Routed` history event with UTC time in the same database transaction as creation. The supervising Hokimlik gets visibility immediately, not a duplicate row.
- If the citizen selects `I do not know`, set recipient to null and status to `PendingRouting`; the Hokimlik triage queue receives it.
- If the appeal is addressed to the Hokimlik itself, use it as the current recipient and process via authorized Hokimlik staff.
- Hokimlik staff may transfer an open appeal with a mandatory reason. Clear the previous assignee and set the new status to `New`; preserve original routing and deadline history.
- Do not automatically forward a complaint to the very person/organization complained about. Provide a manual safety/triage route (`Bilmayman / hokimlik tekshirsin`) and a review rule before forwarding. Citizen-selected direct routing is a synthetic-demo shortcut, not a validated official complaint intake policy.
- Server validates recipient active status and supervisory scope. No silent routing, rejection or deletion by AI.

## 7. End-to-end workflow diagrams

### Citizen submission and staff notification

```mermaid
sequenceDiagram
    actor C as Citizen
    participant W as Web client
    participant API as API
    participant FS as Private media storage
    participant DB as PostgreSQL
    participant H as Hokimlik dashboard
    participant O as Organization dashboard
    C->>W: Enter full name, phone, recipient
    C->>W: Record audio OR video, review
    W->>API: Multipart submission + idempotency key
    API->>API: Validate data, consent, recipient, limits
    API->>FS: Write validated media with generated key
    API->>DB: Transaction: appeal + file metadata + history
    alt Save succeeds
        DB-->>API: Committed
        API-->>W: Receipt reference + private tracking code
        API-->>H: Scoped AppealChanged event
        opt Recipient already assigned
            API-->>O: Scoped AppealChanged event
        end
        H->>API: Refetch authorized list/stats
        O->>API: Refetch authorized list/stats
    else Save fails
        API->>FS: Remove uncommitted file where possible
        API-->>W: Error, preserve draft for retry
    end
```

SignalR delivery is best-effort; committed database state is authoritative. Notification failure must never undo a successful submission. Reconnect, focus and periodic refresh recover missed events. For a lost receipt, a retry with the same idempotency secret must return the same appeal and tracking credential, not create a duplicate.

### Appeal lifecycle

```mermaid
stateDiagram-v2
    [*] --> PendingRouting: Unknown recipient
    [*] --> New: Known recipient
    PendingRouting --> New: Route to organization
    New --> Accepted: Accept
    Accepted --> InProgress: Assign and start
    InProgress --> Responded: Publish answer
    Responded --> Closed: Hokimlik review confirms
    Responded --> InProgress: Review requests correction
    Closed --> InProgress: Authorized reopen with reason
    New --> New: Re-route
    Accepted --> New: Re-route
    InProgress --> New: Re-route
```

Statuses are controlled by server rules, not arbitrary dropdown edits. Assignment can be made when accepted, before starting work. An OrganizationAdmin may assign an employee and start processing; an assigned employee may start processing. Hokimlik staff may execute these actions for appeals addressed directly to the Hokimlik. Closing and reopening require supervisory authorization. Reopening after closure must clear `ClosedAt`, require a reason and explicitly set a new review deadline if necessary, preserving the original deadline in history. `Overdue` is a derived flag, not a mutable workflow status. Keep a published reply when reopened; show tracking status as reopened/in progress and the reply as historical until a new response is published.

## 8. Data model

Use UUID primary keys for entities, EF Core migrations, `timestamptz` for UTC timestamps and bounded strings. Use explicit foreign keys and indexes; restrict deletes for referenced entities. Display dates in `Asia/Tashkent` (UTC+5). IDs, audit records and tracking secrets are not interchangeable.

```mermaid
erDiagram
    ORGANIZATIONS o|--o{ ORGANIZATIONS : supervises
    ORGANIZATIONS ||--o{ USERS : employs
    ORGANIZATIONS ||--o{ APPEALS : supervises
    ORGANIZATIONS o|--o{ APPEALS : receives
    USERS o|--o{ APPEALS : assigned_to
    APPEALS ||--|| APPEAL_FILES : contains_original
    APPEALS ||--o{ APPEAL_HISTORY : records
    APPEALS ||--o{ APPEAL_REPLIES : has
    USERS o|--o{ APPEAL_HISTORY : performs
    USERS ||--o{ APPEAL_REPLIES : authors
```

| Entity | Minimum columns |
|---|---|
| Organization | Id, Name, Type (Hokimlik/Organization), ParentId nullable, IsActive, CreatedAt |
| User (Identity) | Id, UserName, FullName, OrganizationId nullable only for global admin, IsActive, Identity role/password/security fields |
| Appeal | Id, ReferenceNumber unique, TrackingCodeHash, SubmissionKeyHash unique, FullName, PhoneNormalized, SupervisingOrganizationId, RequestedOrganizationId nullable, CurrentOrganizationId nullable, AssignedUserId nullable, MediaType, Status, CreatedAt, FirstRoutedAt nullable, LastRoutedAt nullable, AcceptedAt nullable, DeadlineAt, RespondedAt nullable, ClosedAt nullable, ConsentVersion, ConsentAt, Version |
| AppealFile | Id, AppealId unique, StorageKey unique, OriginalFileName (sanitized), ContentType, SizeBytes, Sha256, CreatedAt |
| AppealHistory | Id, AppealId, ActorUserId nullable for system/citizen, Action, FromStatus nullable, ToStatus nullable, FromOrganizationId nullable, ToOrganizationId nullable, Details (bounded), CreatedAt |
| AppealReply | Id, AppealId, AuthorUserId, Body, CreatedAt, PublishedAt |

Identity's built-in role tables are omitted from the diagram. Use `AppealHistory` for append-only business history; audit staff logins, administrative changes and sensitive media access through appropriate structured audit records without logging media/phone/tracking secrets. Consider a small `SecurityAudit` table if necessary.

- Unique index on `ReferenceNumber`; generate a race-safe value, e.g. `MR-2026-000001` using a database sequence (gaps are acceptable).
- Index `(SupervisingOrganizationId, CreatedAt)`, `(CurrentOrganizationId, Status, CreatedAt)`, `(AssignedUserId, Status)`, `DeadlineAt`, history `(AppealId, CreatedAt)`.
- `Version` is an optimistic concurrency token. Require expected version on workflow changes; return 409 on conflict and refetch.
- Tracking credential: high-entropy server-issued or browser-generated cryptographically random code (at least 128 bits). For minimal idempotent receipt recovery, generate the code client-side before submitting, retain it only in memory through retry, and store only a hash on the server. Use a separate cryptographically random submission key; retry must present both matching secrets. Never return a tracking code to someone with only a public reference number. Clear secrets from in-memory draft after receipt/reset; no persistent public-terminal storage.
- Public tracking returns status, reference, safe timestamps, recipient display name and published response only. Never return original recording, phone, name, internal notes or staff identifiers.
- Deadline: demo-configurable initial deadline (e.g. 15 calendar days). Do not present this as a complete implementation of legal rules. Transfer must not silently reset the clock. `IsOverdue` means no current valid response and now > deadline for nonclosed appeals; keep response timing history for reporting.

## 9. API contract

Use `/api/v1`, endpoint groups, typed request/response DTOs, consistent `ProblemDetails`, 400 validation, 401 authentication, 403 action denial, 404 for out-of-scope resources, 409 conflict, 413 upload limit, 415 unsupported media, 429 rate limit. Do not serialize EF entities directly.

| Method | Route | Purpose / access |
|---|---|---|
| GET | `/public/organizations` | Active recipient options |
| GET | `/auth/csrf` | Issue antiforgery request token for browser writes |
| POST | `/public/appeals` | Anonymous multipart submission; anti-spam and CSRF policy |
| POST | `/public/appeals/track` | Reference + secret tracking code in body; rate limited |
| POST | `/auth/login` | Username/password, Identity cookie |
| POST | `/auth/logout` | Sign out, protected against CSRF |
| GET | `/auth/me` | Current user, role, scoped capabilities |
| GET | `/appeals` | Authorized paginated/searchable list |
| GET | `/appeals/{id}` | Authorized detail and available actions |
| GET | `/appeals/{id}/media` | Authorized private streaming with byte ranges |
| GET | `/appeals/{id}/history` | Authorized append-only history |
| POST | `/appeals/{id}/route` | Authorized route/re-route + reason + version |
| POST | `/appeals/{id}/accept` | Accept + version |
| POST | `/appeals/{id}/assign` | Assign active scoped employee + version |
| POST | `/appeals/{id}/start` | Move to InProgress + version |
| POST | `/appeals/{id}/reply` | Publish answer + version; atomically set Responded |
| POST | `/appeals/{id}/close` | Supervisory review/closure + version |
| POST | `/appeals/{id}/reopen` | Correction or reopening + reason + version |
| GET | `/dashboard/stats` | Scoped totals and breakdowns |
| GET/POST/PATCH | `/organizations[/{id}]` | Scoped organization listing/management |
| GET/POST/PATCH | `/users[/{id}]` | Scoped staff listing/create/update/disable |
| POST | `/users/{id}/reset-password` | Authorized admin password reset |
| GET | `/health/live`, `/health/ready` | Minimal health checks, no secret details |
| SignalR | `/hubs/appeals` | Authenticated, server-assigned groups |

Public submission fields (multipart): `fullName`, `phone`, `organizationId` (optional), `mediaType` (`audio`/`video`), `media` (one file), `consentAccepted`, `consentVersion`, `submissionKey`, `trackingCode`. Server generates supervisory organization from configured public entry context, not from a caller-selected arbitrary scope. Response: `{ referenceNumber, status, submittedAt, recipientName }`; display the local tracking code on the receipt. Repeat with the same matching submission/tracking secrets returns the original receipt; mismatching retry returns conflict. Reject reused key with materially different payload if detectable, rather than overwriting.

List parameters: `page`, `pageSize` (default 20, max 100), `search` (reference, name, normalized phone, staff only), `status`, `organizationId`, `mediaType`, `overdue`, `from`, `to`. Stable newest-first ordering with ID tie-breaker. All filters apply after authorization scope. Dashboard counts are from real scoped queries, not hardcoded.

### Real-time event

`AppealChanged { appealId, eventType, version }` — no personal details or media URLs. The server assigns organization/supervisory and appropriate employee groups based on permissions, never accepts a client request to join arbitrary groups. Notify old and new scopes on re-route/assignment changes so lists are invalidated. Re-fetch data after receiving an event; never treat a notification as authorization. Disable/revoke affected sessions and reconnect/revalidate hubs when account roles or scopes change. Use authenticated API as the final authorization check.

## 10. Audio and video implementation

```mermaid
flowchart TD
    A[Choose Audio or Video] --> B{Browser supports recording?}
    B -->|Yes| C[Request permission on user action]
    B -->|No| F[Choose an existing recording]
    C -->|Granted| D[Record with timer and stop button]
    C -->|Denied or missing device| F
    D --> E[Preview / re-record]
    F --> E
    E --> G[Submit multipart with upload progress]
    G --> H{Server confirmed?}
    H -->|Yes| I[Receipt; clear draft and stop tracks]
    H -->|No| J[Keep draft in memory; retry safely]
    J --> G
```

- Use `navigator.mediaDevices.getUserMedia` and `MediaRecorder`. For video, request audio plus front camera (ideal `user` facing mode), ideal 720p and modest bitrate; device constraints are preferences, not hard requirements. Never auto-start camera or microphone on page load.
- Probe `MediaRecorder.isTypeSupported()` for available WebM/Opus/VP8 and MP4/AAC/H.264 variants; if none match, try browser default. Preserve actual Blob MIME type and extension. Do not label every file as MP4.
- Release all media tracks on stop, cancellation, route change and unmount. Revoke obsolete object URLs. Handle interruptions, permission denied, unsupported browser, missing devices, zero-byte recordings and upload failures with understandable instructions.
- Provide audio/video file input fallback (`accept` and optional `capture`); validate server-side regardless of client hint. Ensure it is accessible via keyboard and touch. Preview before submit; allow cancel/re-record.
- Initial demo limits: audio 180 seconds when recorded in browser and 15 MiB max; video 120 seconds when recorded in browser and 50 MiB max. Auto-stop recording at time/size threshold. Server enforces byte/type limits; if strict duration enforcement for uploaded files is required, use local `ffprobe` or reject unsupported duration cases. Do not pretend the client timer validates uploaded file duration.
- Use `multipart/form-data` and `XMLHttpRequest` upload progress or equivalent verified implementation. Prevent double submit; keep the Blob in memory on error. Display progress and server confirmation separately; 100% uploaded is not a successful registration.
- Server allowlist container signatures and types (WebM, Ogg, MP4/M4A, and selected audio formats such as WAV/MP3 when validated). Validate actual container/media stream using a reliable parser or local `ffprobe` if needed; never trust extensions or client MIME alone. Generate random file keys; never use client paths. Reject malformed/unsupported files safely.
- Stream uploads to a private staging location with bounded request/stream sizes. Finalize before committing file metadata, then clean up on DB failure. Handle process crashes with a simple stale orphan-file cleanup mechanism. Do not delete any referenced file; use age threshold and check against DB. Persistent storage must survive app restart.
- Play original audio/video using authenticated native HTML controls with `preload="metadata"`, byte-range support and correct content type. Add `Cache-Control: private, no-store`, `X-Content-Type-Options: nosniff`; never expose the upload folder via static file middleware.
- Test recording on Android Chrome and iOS Safari and playback on a desktop staff browser. Do not promise all codecs work everywhere. If cross-browser tests fail, add local FFmpeg conversion to a compatible playback derivative (e.g. MP4 H.264/AAC or audio MP3), retain original and show conversion state; do not use a paid API. Do not add conversion infrastructure before testing demonstrates it is needed.
- HTTPS is required for camera/microphone on remote devices; localhost is a development exception. A plain LAN HTTP IP URL will generally not work for recording. Provide clear HTTPS/permissions error and upload fallback.

## 11. UI/UX — design for elderly citizens first

### Design direction

**Minimal, calm, modern civic service.** No gradients, glassmorphism, decorative illustrations, excessive cards, carousels, complex charts or animation. Use generous whitespace, clear headings, real form labels, familiar icons with text and one primary action per step. Do not imitate official branding or use state emblems without permission.

| Token | Value |
|---|---|
| Primary | `#166534` (deep green), white foreground |
| Primary hover | `#14532D` |
| Background | `#F8FAFC` |
| Surface | `#FFFFFF` |
| Main text | `#172B22` |
| Secondary text | `#475569` |
| Border | `#CBD5E1` |
| Error | `#B91C1C` |
| Focus | `#2563EB`, visible 3px ring with offset |
| Typography | System sans-serif; no mandatory remote font |
| Public body / inputs | 18–20px, line-height 1.5 |
| Public heading | 28–40px responsive |
| Staff body | 14–16px, clear hierarchy |
| Touch target | Minimum 48x48px; public primary actions 56–72px high |
| Radius / spacing | 12px cards, 10px inputs; 4/8px spacing rhythm |

Use WCAG 2.2 AA as design/testing target, not a claim of certification: verify color contrast (4.5:1 normal text), keyboard navigation, visible focus, semantic labels, accessible error messages and reduced-motion support. Statuses must include words, not only colors. Support zoom to 200% and reflow at 320 CSS pixels; avoid horizontal scrolling except purpose-built data table containers. Use `aria-live` for upload/status changes, not every recording timer tick. Do not rely on hover. Never use placeholder text as the only label.

### Page map

```mermaid
flowchart TD
    Home[Home /] --> Submit[Submit /appeal/new]
    Home --> Track[Track /track]
    Home --> Login[Staff login /login]
    Submit --> Receipt[Receipt - in-memory state]
    Receipt --> Track
    Receipt --> Home
    Login --> Dashboard[/staff/dashboard]
    Dashboard --> List[/staff/appeals]
    List --> Detail[/staff/appeals/:id]
    Dashboard --> Orgs[/staff/organizations]
    Dashboard --> Users[/staff/users]
```

Paths are conceptual; implement with React Router. Receipt can be a state within submission page to avoid storing secrets in URLs. Route guards are UX only; API remains protected. On small screens staff sidebar becomes a labeled menu and table rows become compact cards or a responsive table. On kiosk use the public page fullscreen with OS/browser kiosk configuration; never require a separate app.

### Wireframe A — public home (desktop / mobile)

```text
DESKTOP / TABLET                        MOBILE
+-----------------------------------+   +----------------------+
| XalqOvozi       O'zbekcha          |   | XalqOvozi            |
|                                   |   |                      |
|          Sizni eshitamiz!         |   | Sizni eshitamiz!     |
|    Murojaatingizni yuboring       |   | Murojaat yuboring     |
|                                   |   |                      |
| +---------------+ +-------------+ |   | +------------------+ |
| | MIC           | | LOCK        | |   | | MIC              | |
| | Murojaat      | | Tizimga     | |   | | Murojaat yuborish| |
| | yuborish      | | kirish      | |   | +------------------+ |
| +---------------+ +-------------+ |   | +------------------+ |
|                                   |   | | Tizimga kirish   | |
| Murojaat holatini tekshirish       |   | +------------------+ |
+-----------------------------------+   | Holatni tekshirish   |
                                        +----------------------+
```

Public home uses one strong primary action, one outlined staff login action, a clearly visible tracking link and a short reassurance. Avoid distracting menus.

### Wireframe B — submission (three simple steps)

```text
+--------------------------------------+
| < Orqaga       Murojaat yuborish     |
| 1 Ma'lumot  >  2 Yozuv  >  3 Tasdiq |
|                                      |
| Ism va familiyangiz                  |
| [                                  ] |
| Telefon raqamingiz                   |
| [+998                              ] |
| Qaysi tashkilotga?                   |
| [ Bilmayman - hokimlik aniqlasin   v]|
|                                      |
| [           Davom etish             ]|
+--------------------------------------+

+--------------------------------------+
| 2 / 3        Murojaatingizni yozing  |
| [ MIC Ovozli ]     [ VIDEO Video ]    |
|                                      |
|       [ Camera preview if video ]    |
|                 00:23                |
|       [ Yozishni yakunlash ]         |
|                                      |
|       Tayyor faylni yuklash          |
| < Orqaga                             |
+--------------------------------------+

+--------------------------------------+
| 3 / 3           Tasdiqlash           |
| Name, phone, selected recipient      |
| [ Audio/video playback controls ]    |
| [ Qayta yozish ]                     |
| [ ] Maxfiylik shartlariga roziman    |
| [         Murojaatni yuborish       ]|
| Upload progress / useful error       |
+--------------------------------------+
```

Use short Uzbek labels; default phone prefix +998, numeric telephone keyboard, normalized Uzbek phone format (`+998` + 9 digits). Name accepts Uzbek Latin/Cyrillic and normal names with spaces, apostrophes, hyphens. Use validation near fields, preserve entered data between steps, offer back/cancel. No OTP in MVP. Text instruction on recording screen: `Muammoingizni, manzilini va qanday yordam kerakligini gapirib bering.` Recording is explicit, visible, and never starts without permission. No AI-generated summary in MVP.

### Wireframe C — receipt and tracking

```text
+--------------------------------------+
|             Qabul qilindi!           |
| Murojaat raqami: MR-2026-000001       |
| Maxfiy tekshirish kodi: [code]        |
| [ Nusxa olish ] [ Chop etish ]        |
| Tashkilot / Hokimlik saralashi       |
| [ Holatni tekshirish ]               |
| [ Bosh sahifaga qaytish ]             |
+--------------------------------------+
```

Explain that the private code must be kept and not shared. Print a simple receipt via CSS print rules; no printer integration. Tracking form requires both reference and code. On success show plain-language status and published answer (if any); no internal notes. Public kiosk mode clears recording, draft, tracking result and receipt on explicit finish or configurable inactivity timeout with a warning, never while actively recording/uploading. Do not store citizen drafts in localStorage. Use fictional data during demonstration.

### Wireframe D — shared staff dashboard

```text
+---------------------------------------------------------------------+
| XalqOvozi | Hokimlik / Organization name               User / Logout |
+---------------+-----------------------------------------------------+
| Dashboard     | Overview                                            |
| Murojaatlar   | [Jami] [Yangi] [Jarayonda] [Yakunlangan] [Kechikkan] |
| Tashkilotlar* |                                                     |
| Xodimlar*     | Appeals by organization (supervisory role only)     |
|               | [simple horizontal bars / counts]                   |
|               |                                                     |
|               | [Search] [Status] [Recipient] [Type] [Date]         |
|               | Ref | Citizen | Recipient | Type | Status | Date    |
|               | ... clickable rows, server pagination ...          |
+---------------+-----------------------------------------------------+
* Only when authorized. On mobile use a menu and cards / responsive list.
```

Use 5 KPI cards (total, new/unaccepted including pending routing as appropriate, in progress, closed, overdue); define category labels clearly and optionally show Responded awaiting review separately. Counts may overlap for overdue. Provide a small organization breakdown using accessible bars and numbers, no chart library required. Show loading skeleton, empty states, failure/retry and last updated state. Direct organization dashboards use same components but restricted data and actions.

### Wireframe E — staff appeal detail

```text
+---------------------------------------------------------------------+
| < Murojaatlar    MR-2026-000001              [Status: Yangi]          |
| Submitted: ...    Routed: ...     Deadline: ...                     |
+-----------------------------------+---------------------------------+
| AUDIO / VIDEO PLAYER              | Citizen: name, phone            |
| [ play / pause / seek / volume ]  | Recipient and assigned employee |
|                                   | [Accept / Route / Assign]       |
| Original recording                | [Start / Close / Reopen]*       |
+-----------------------------------+---------------------------------+
| Reply: [ textarea ]   [Publish response]*                           |
| History: created -> routed -> accepted -> assigned -> responded      |
+---------------------------------------------------------------------+
```

Only show actions returned by server capabilities for current role/status; backend enforces each action. Confirm consequential actions, require reasons for transfer/reopen, display audit timestamps and conflict handling. Do not autoplay private recordings. Staff media has captions/alternative text controls where practicable; transcription is intentionally deferred.

## 12. Security, privacy and operational constraints

- ASP.NET Core Identity, password hashing and lockout; secure, HttpOnly, SameSite session cookie. No token in localStorage. Explicit API 401/403, no HTML login redirect from JSON routes. Persist Data Protection keys in a protected volume for container restarts. Sign out and revoke disabled accounts; validate account active state and scoped permissions for each protected operation.
- Use antiforgery tokens for cookie-authenticated writes, including login/logout, and implement a consistent same-origin token flow for form submission. Verify header token on JSON actions as well as multipart endpoints. Do not disable antiforgery globally to make uploads work.
- Public create, login and tracking endpoints are rate limited; upload concurrency/size bounded; honeypot optional. Rate limits must consider shared kiosk/NAT use and not silently drop legitimate submissions. Trust forwarded headers only from the configured proxy.
- Object-level access checks on every appeal detail, file, history, list and mutation. Avoid IDOR by always loading within authorized scope. Cross-scope admin management and media tests mandatory. Do not log names/phone numbers, media content, passwords or tracking secrets in routine application logs.
- Treat every uploaded file as untrusted. Generated names, private directory, format validation, no execute permission, no static public paths, no arbitrary URL fetches. Protect server disk, enforce free-space limits, clean orphaned files, back up DB + media together. Malware scanning and retention policies must be resolved before public deployment.
- Render plain-text user content safely; no raw HTML or arbitrary file rendering. Set security headers (CSP compatible with required media/blob and SignalR, frame protection, nosniff, Referrer-Policy) and HTTPS. No external analytics or unnecessary third-party requests.
- Use mock citizen identities and consent text in demo. A real official intake workflow needs verified identity requirements, proper privacy notice/legal basis, retention and data residency, accessibility review, competent routing, statutory deadlines and authorized integration with existing government systems. Do not claim legal compliance or expose real citizen recordings over a public demo tunnel.
- Configure role access according to actual Hokimlik authority before production; visibility does not mean all staff or all organizations are entitled to every recording.

## 13. Performance and deployment

- Use EF Core `AsNoTracking` and DTO projections for reads, indexes, bounded pagination, asynchronous I/O and cancellation. No N+1 queries. Do not include media bytes or long replies in lists; use streaming/ranges for media playback.
- Lazy load staff route bundles; keep landing and submission small, local icons/fonts, minimal dependencies, stable query cache and event-driven refetch. No excessive background requests. Avoid expensive video processing on request threads unless unavoidable and measured.
- Demo goals (targets, not guarantees): ordinary list/stat API p95 < 500ms on a warmed local demo dataset of 1,000 appeals; both open dashboards reflect committed change within 2 seconds on a healthy connection, excluding upload; no UI freeze during upload. Measure and record environment/results. Upload time depends on network and file size.

```mermaid
flowchart LR
    P[Phone / tablet / PC] -->|Trusted HTTPS| R[HTTPS entry point]
    R --> A[Docker app: ASP.NET + React build]
    A --> D[(PostgreSQL container)]
    A --> V[(Media volume)]
    A --> K[(Data Protection keys volume)]
```

Build React in a Node LTS stage and publish .NET in SDK stage; final image uses ASP.NET runtime and non-root user with correct volume permissions. Compose starts app and PostgreSQL, with database health check and persistent volumes. Use environment variables or secrets for credentials; `.env.example` contains placeholders. Apply migrations via documented explicit command or a controlled one-shot development/demo job. Do not silently drop or recreate database on startup. Limit reverse-proxy request body slightly above app maximum and enable WebSocket upgrade for SignalR if used.

Typical commands (adapt to actual solution names and document exact working commands):

```bash
# Local dependencies / demo deployment
cp .env.example .env
docker compose up --build -d
# Apply migrations and seed demo data using the documented demo command
# Backend verification
dotnet build XalqOvozi.sln -c Release
dotnet test XalqOvozi.sln -c Release
# Frontend verification
cd frontend
npm ci
npm run lint
npm run typecheck
npm run test -- --run
npm run build
npx playwright test
```

For local development, use .NET dev HTTPS certificate on the laptop and Vite dev proxy. For other devices use a properly trusted LAN HTTPS certificate or temporary HTTPS tunnel restricted to synthetic demo data. Do not use certificate bypasses as a production solution. A free tunnel is optional, subject to current provider limits, not a hosting guarantee. If only one laptop is available, use separate browser profiles/contexts for citizen, Hokimlik and organization sessions.

## 14. Demo data and live demonstration script

Seed one supervising organization (`Demo Hokimlik`) and five child organizations (`Suv ta'minoti`, `Elektr ta'minoti`, `Gaz ta'minoti`, `Obodonlashtirish`, `Yo'llar`). Seed one user for each staff role and a second organization employee to demonstrate isolation. Usernames such as `superadmin.demo`, `hokim.admin`, `hokim.operator`, `water.admin`, `water.employee`, `electric.admin`. Passwords come from an explicit local demo seed configuration, not source code; seed only when demo environment is enabled. Seed a few fictional appeals with clearly labeled sample media if available. Real test submissions must work independently of seeding.

| Demo action | Expected observation |
|---|---|
| Open public site on a phone | Large responsive controls, no citizen login |
| Enter synthetic name/phone; select Water; record 10–20 seconds | Timer, review, playback and valid submission |
| Submit | A real receipt with reference and private tracking code |
| Open Water and Hokimlik dashboards in separate sessions | Same reference and routing time visible on both, without manual reload under healthy connection |
| Open Electricity dashboard | Water appeal is absent and its direct media URL is denied |
| Water admin accepts and assigns employee | Status and timeline update on both authorized dashboards |
| Employee opens and plays recording; starts work; publishes reply | Real answer persisted and visible to Hokimlik |
| Hokimlik reviews and closes | Closed status and history update |
| Citizen tracks using reference + code | Published response and final status; no staff/private details |
| Submit second appeal with unknown recipient | Hokimlik triage queue; route to chosen organization |
| Repeat with video | Real camera recording, upload and cross-device playback |

## 15. Implementation roadmap — build in this order

Estimate: roughly 5–8 focused working days for a small polished demo using an experienced developer with Codex assistance, depending on browser testing and setup. This is a planning estimate, not a guaranteed deadline; scope is fixed, avoid speculative extras. Prioritize a complete end-to-end path on day one or two. If blocked, keep the application runnable and fix the blocker before adding features.

### Phase 0 — Foundation

- [ ] Inspect repo; scaffold solution, React TypeScript app, compose, environment configuration, CI and README.
- [ ] Set up PostgreSQL, EF migrations, organization/users/entities, demo seed and health endpoints.
- [ ] Set up Identity, cookie auth, antiforgery, policies and scoped data access.
- [ ] Add design tokens, responsive layouts, Uzbek strings and common form components.
- **Exit gate:** app and DB run; migration works from empty DB; staff login and scope tests pass.

### Phase 1 — Real citizen submission (first vertical slice)

- [ ] Public home, recipient list, three-step form, phone/name validation and consent.
- [ ] Audio and video recording, playback preview, re-record, fallback upload, timer and permission handling.
- [ ] Streaming multipart validation, private file storage, atomic DB registration, history and idempotent receipt.
- [ ] Basic staff list/detail with real data, authorized media player and direct visibility for both recipient and Hokimlik.
- [ ] Public receipt, print/copy, tracking code and tracking API/page.
- **Exit gate:** real audio and video survive restart; both staff scopes see same record; third organization cannot see it.

### Phase 2 — Complete workflow

- [ ] Unknown-recipient queue, manual route/re-route with reasons and timestamps.
- [ ] Accept, assign, start, publish reply, supervisory close and reopen rules.
- [ ] Staff organization/account management, enable/disable and password reset.
- [ ] Audit timeline, deadline and overdue logic, concurrency handling.
- [ ] Real citizen tracking status and published response.
- **Exit gate:** direct and manual routing both complete full lifecycle with role enforcement.

### Phase 3 — Dashboard and responsive polish

- [ ] Real scoped KPI cards, organization breakdown, search, filters, pagination.
- [ ] SignalR scoped events, reconnect/refetch fallback and live dashboard invalidation.
- [ ] Mobile/tablet/desktop staff layouts; accessible forms, error/empty/loading states and action confirmations.
- [ ] Kiosk reset, print receipt, browser permission guidance and optional bundled spoken instruction if available.
- **Exit gate:** demo scenario runs smoothly on target screens; no fake data in metrics.

### Phase 4 — Release gate

- [ ] Integration and E2E tests below; manual Android/iOS/desktop media checks; fix incompatibilities.
- [ ] Verify CSRF, scope, upload size/type, private media, concurrency and idempotent retry protections.
- [ ] Test fresh compose deployment, persistence, health, restart, HTTPS and demo account setup.
- [ ] Build/lint/typecheck/test pass; README contains exact commands and known limitations; prepare demo walkthrough.
- **Exit gate:** all mandatory acceptance criteria pass or explicitly report remaining failures/blockers; no hidden mocks.

## 16. Test and acceptance matrix

| Area | Required tests |
|---|---|
| Domain | Valid transitions; reject invalid transition; assignment scope; re-route clears assignee; deadline and reopen history |
| API creation | Valid audio and video; missing data; malformed phone; inactive recipient; no consent; oversized/invalid file; duplicate retry; cleanup after failure |
| Authentication | Correct/wrong password, disabled account, logout, protected endpoint unauthenticated, CSRF rejection for missing/invalid token |
| Authorization | Hokimlik sees supervised appeals only; Org A cannot list/read/stream/change Org B appeals; employee sees assigned only; cross-scope account/role escalation rejected |
| Workflow | Direct routing and triage, timestamps, acceptance, assignment, publish reply, supervisory review, reopen; conflict returns 409 |
| Tracking | Valid reference+code; reference-only/wrong code denied; public response excludes PII, original media and internal notes; rate limiting |
| Media | Permission denial/fallback, stop and cleanup tracks, preview/re-record, empty blob, retry upload, byte ranges, private cache behavior, file persistence |
| Real-time | Both authorized dashboards invalidate on commit; no unauthorized notifications with private payload; reconnect catches missed changes |
| UI | 320/390/768/1024/1440px widths; no clipped controls; keyboard, focus, labels, contrast, loading/empty/error states, 200% zoom |
| Browser | Actual Android Chrome, iOS Safari, desktop Chrome/Edge; verify recorded files play on staff browser; report devices not available for testing |
| Deployment | Fresh database migrations, seed safety, restart persistence, health, HTTPS, environment configuration, no secrets in repository |

Use Playwright fake media devices or file fixtures for repeatable CI tests, but perform real-device checks separately; do not call fake-media tests proof of real camera compatibility. Use real PostgreSQL for relational and authorization integration tests (Testcontainers or a CI service). Unit-test pure rules without unnecessary mocks. CI must build .NET/React and run relevant tests on pull requests.

### Definition of done

The MVP is complete only when:

1. A citizen can actually record audio OR video, preview, submit name + phone + recording, and receive a real persisted reference and tracking credential.
2. The original media and metadata remain available after restart, with authorized playback only.
3. One appeal appears to the chosen organization and supervisory Hokimlik immediately after commit, with the same reference and recorded routing time; unknown recipient goes to triage.
4. Staff can log in, manage authorized accounts/organizations, route, accept, assign, process, respond and close/reopen according to permissions.
5. Unrelated organizations cannot access records, media, history or mutations by guessing IDs.
6. Citizen tracking works without an account and without public exposure of private data.
7. Responsive UI is simple, attractive, accessible and tested at target widths, with real statistics and failure states.
8. Build, tests, deployment and README work; demo is repeatable without paid APIs. Known device/codec and legal limitations are clearly documented.

## 17. Future improvements — do not implement now

Add Uzbek Cyrillic/Russian localization, verified identity/OneID, SMS/voice notification, formal complaint intake rules and approved government platform integration after stakeholder review. Then optionally add Whisper/local STT, AI routing suggestions with human oversight, accessible transcripts, S3-compatible object storage, robust media scanning/transcoding, PWA/kiosk deployment, offline encrypted queue, heatmaps and SLA analytics. Keep AI and integration behind future modules; no premature abstractions in MVP.

## 18. Official technical references

- .NET support policy: https://dotnet.microsoft.com/en-us/platform/support/policy
- ASP.NET Core antiforgery: https://learn.microsoft.com/en-us/aspnet/core/security/anti-request-forgery?view=aspnetcore-10.0
- SignalR authentication and authorization: https://learn.microsoft.com/en-us/aspnet/core/signalr/authn-and-authz?view=aspnetcore-10.0
- Browser media recording: https://developer.mozilla.org/en-US/docs/Web/API/MediaRecorder
- Browser codec detection: https://developer.mozilla.org/en-US/docs/Web/API/MediaRecorder/isTypeSupported_static
- Camera/microphone API: https://developer.mozilla.org/en-US/docs/Web/API/MediaDevices/getUserMedia
- WCAG 2.2: https://www.w3.org/TR/WCAG22/

**Final instruction to Codex:** Ship the complete basic workflow first. Use a clean, small codebase and one beautiful, accessible responsive interface. Prefer functioning end-to-end features over framework complexity. Do not stop at scaffolding. Verify the acceptance criteria and report actual test results and any remaining limitations.
