# NoteHub

NoteHub is an engineering notes sharing and reading platform built with ASP.NET Core MVC and PostgreSQL.

## Current phase

Phase 1 establishes the .NET 10 solution, layered architecture, EF Core PostgreSQL configuration, seed data, and public homepage.

Phase 2 adds public branch, semester, subject, and database-backed notes catalogue routes:

- `/notes`
- `/branches`
- `/branches/{slug}`
- `/semesters`
- `/subjects`
- `/subjects/{slug}`

## Phase 3 administration

- Administrator login: `/Admin/Login`
- Development-only initial setup: `/Admin/Setup`
- Protected dashboard: `/Admin`
- Password change: `/Admin/ChangePassword`
- Branch management: `/Admin/Branches`
- Semester management: `/Admin/Semesters`
- Subject management: `/Admin/Subjects`
- Package management: `/Admin/Packages`
- Payment records and gateway status: `/Admin/Payments`
- Advertisement placements: `/Admin/Ads`
- Reports and visitor activity: `/Admin/Reports`, `/Admin/Visitors`

Do not enable `/Admin/Setup` outside Development. Create the initial administrator only through that route in a local development environment, then apply the migrations and authenticate.

## Phase 4 uploads

- Public submission: `/Submit`
- Submission status: `/Submit/Status`
- Administrator single upload: `/Admin/Upload`
- Administrator bulk upload: `/Admin/BulkUpload`
- Administrator submissions: `/Admin/Submissions`

Bulk upload accepts up to 25 individual PDF files per batch. ZIP archives are not accepted. Uploaded PDFs remain private until reviewed and published.
Subjects can be entered manually during uploads; a new name is added to the selected branch and semester, while an existing matching subject is reused. PDFs are checked for type, signature, size, and duplicate content.
In Development, PDFs use local private storage. In non-Development environments, configure `Cloudinary:CloudName`, `Cloudinary:ApiKey`, and `Cloudinary:ApiSecret`; PDFs are stored as authenticated Cloudinary raw assets and streamed through NoteHub's protected routes. Never configure uploaded learning material as public.
Public submissions and administrator uploads use private Cloudinary storage. Administrators can pause new uploads from the dashboard; uploads are disabled until Cloudinary is configured and an administrator enables them. Existing R2 files require their R2 credentials to remain configured; new R2 setup is deferred. See [DEPLOYMENT.md](./DEPLOYMENT.md) for setup and watermark format/license notes.

## Phase 5 notes library

- Search and catalogue: `/notes`
- Branch catalogue: `/branches`
- Subject catalogue: `/subjects`
- Published note detail: `/notes/{id}`
- Previous year question papers: `/pyq` (search by exam/subject and year)
- Admins can classify uploads as PYQs, maintain exam/year details, attach solution PDFs, and publish them through the existing verification flow.

Detail pages expose only published notes and keep private PDF paths off public responses.

## Phase 6 PDF reader

- Reader route: `/reader/{published-note-id}`
- Private file route: `/reader/file/{published-note-id}?token=...`
- PDF.js assets: `wwwroot/pdfjs`

The reader uses a 10-minute in-memory file token and does not expose permanent PDF URLs. Screenshot prevention is not guaranteed.

## Admin verification and visitors

- Notes review: `/Admin/Notes`
- Pending verification: `/Admin/Notes?state=pending`
- Admin uploads remain private until verified and explicitly published.
- Visitor activity: `/Admin/Visitors`
- Anonymous page views use a random cookie identifier; only its hash, path, and UTC timestamp are stored. IP addresses are not collected.

Create the first local administrator through `/Admin/Setup` while running in Development. The setup page becomes unavailable once an Identity user exists.

## Payments

Configure User Secrets or environment variables before testing checkout:

```powershell
dotnet user-secrets set "Razorpay:KeyId" "rzp_test_..." --project NoteHub.Web
dotnet user-secrets set "Razorpay:KeySecret" "..." --project NoteHub.Web
dotnet user-secrets set "Razorpay:WebhookSecret" "..." --project NoteHub.Web
```

Never commit the Razorpay secrets.

The checkout depends on valid Razorpay credentials and an HTTPS webhook endpoint at `/payment/webhook`. Enable UPI in the Razorpay merchant dashboard if customers should pay through a UPI app in hosted checkout. NoteHub verifies the checkout signature and confirms the captured payment, order, currency, and amount with Razorpay before creating download access; the signed webhook also handles confirmation if capture is delayed.

Direct UPI transfers use an admin-configured UPI ID or QR and remain pending until an administrator checks the transaction reference. A direct `upi://` link only opens an installed UPI app on supported phones; desktop users should scan the QR with a phone. Direct UPI cannot be automatically confirmed unless it is processed through a payment gateway.

Ads are displayed only for enabled placements with a valid AdSense publisher ID (`ca-pub-...`) and numeric ad unit ID in `/Admin/Ads`. AdSense account approval and publisher details are external prerequisites; placeholders do not generate ads.

## Production storage and deployment

See [DEPLOYMENT.md](./DEPLOYMENT.md) for the Vercel + Cloudflare Pages setup, Neon PostgreSQL configuration, Cloudinary secrets, migrations, legal-contact configuration, and backup requirements. A newly created production database does not automatically include local records or local PDF files.

## Prerequisites

- .NET 10 SDK
- PostgreSQL 14 or later
- Visual Studio Code

## Run locally

```powershell
dotnet restore
dotnet tool restore
dotnet ef database update --project NoteHub.Infrastructure --startup-project NoteHub.Web
dotnet run --project NoteHub.Web
```

Configure the `NoteHub` connection string in User Secrets or environment variables. Never commit real passwords.

```powershell
dotnet user-secrets init --project NoteHub.Web
dotnet user-secrets set "ConnectionStrings:NoteHub" "Host=localhost;Port=5432;Database=NoteHub;Username=postgres;Password=YOUR_PASSWORD" --project NoteHub.Web
```
