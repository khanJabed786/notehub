# NoteHub Deployment Checklist

## Required secrets

- `ConnectionStrings__NoteHub`
- `Cloudflare__OriginProxySecret` (same secret as the Cloudflare Pages `NOTEHUB_EDGE_KEY`)
- `Cloudinary__CloudName`
- `Cloudinary__ApiKey`
- `Cloudinary__ApiSecret`
- `CloudflareR2__AccountId` (required for administrator uploads)
- `CloudflareR2__AccessKeyId` (required for administrator uploads)
- `CloudflareR2__SecretAccessKey` (required for administrator uploads)
- `CloudflareR2__BucketName` (required for administrator uploads)
- `Razorpay__KeyId` (only when enabling Razorpay)
- `Razorpay__KeySecret` (only when enabling Razorpay)
- `Razorpay__WebhookSecret` (only when enabling Razorpay)
- `Site__PublicBaseUrl=https://notehubmu.com` (used to create email links)
- `Email__SmtpHost`, `Email__SmtpPort`, `Email__FromAddress`, and `Email__FromName`
- `Email__SmtpUser` and `Email__SmtpPassword` when your mail provider requires authentication
- `Legal__OperatorName`, `Legal__PostalAddress`, `Legal__GrievanceOfficerName`, `Legal__GrievanceEmail`, and `Legal__GrievanceAddress` before public launch
- Real AdSense values only after account approval
- `Ads__ServingEnabled=false` by default; enable only after approval and required consent configuration

Use environment variables in production. Never commit `.env`, secrets, private PDFs, or certificates.
Cloudinary credentials must be set together. Outside Development, the application fails to start its PDF storage service unless all three Cloudinary settings are present. PDFs are uploaded as authenticated raw assets and are streamed through NoteHub after authorization. Do not change them to public assets.
Public user submissions continue to use private Cloudinary storage. Administrator uploads use private Cloudflare R2 only after all four R2 settings above are present and an admin enables uploads in `/Admin`. Uploads default to disabled, and the admin dashboard can pause new uploads without disabling access to existing files. The app never silently redirects admin files to Cloudinary. Existing files are read from the provider recorded in their stored path.

Create an R2 bucket and an API token with only the object permissions the app needs for that bucket. Keep the token secret; never paste credentials into chat or commit them. The dashboard reports tracked file sizes by uploading admin; legacy records without uploader IDs are grouped as unknown. These are database-recorded sizes, not a live Cloudflare bucket inventory, so out-of-band objects and orphaned files are not included.

Paid downloads are watermarked on demand with the buyer email and `notehubmu.com`; stored originals are not modified. PDF, image (including animated GIF), DOCX, PPTX, and XLSX downloads retain their formats and receive watermarks. Legacy `.doc`, `.ppt`, and `.xls` files retain their formats but are not watermarked. Buyers with older purchases and no saved email must enter one on the access page before downloading.

PDF watermarking uses OnePDF, licensed under MIT or Apache-2.0. Magick.NET is licensed separately under Apache-2.0.

## Vercel + Cloudflare Pages deployment

The existing Vercel project runs the ASP.NET Core MVC app from this repository. Cloudflare Pages provides the public HTTPS/custom-domain edge, Neon is the database, and private user-submitted files use Cloudinary. Administrator uploads use private Cloudflare R2 only after its subscription and credentials are available. The Pages Function proxies requests to Vercel and adds a shared edge secret; the app rejects direct-origin requests without it.

### Cost and production limitations

- Vercel Hobby is intended for personal, non-commercial use. Paid downloads, advertising revenue, or other commercial use may not be permitted on that plan; check the current Vercel terms and obtain an appropriate plan before enabling commercial activity.
- Cloudflare R2 has included monthly usage and usage-based overages. Review the current R2 pricing and billing page before activating it; the admin upload toggle pauses new NoteHub uploads but does not cancel the Cloudflare subscription or cap charges.
- Free tiers and provider offers have quotas and can change. Do not promise zero cost, uninterrupted service, or production suitability.

### 1. Configure the Vercel project

1. Use the existing Vercel project connected to this repository's `main` branch. The root `Dockerfile` builds and tests the .NET solution and publishes `NoteHub.Web`.
2. In **Project Settings → Environment Variables**, set the required values from `.env.example` for the **Production** environment. Keep secrets in provider settings; never commit `.env` or paste credentials into chat.
3. Set `Cloudflare__OriginProxySecret` as a Vercel Production secret. Set `NOTEHUB_ORIGIN=https://notehubmu.vercel.app` and the same value as `Cloudflare__OriginProxySecret` in the Cloudflare Pages Production settings under the encrypted secret name `NOTEHUB_EDGE_KEY`.
4. Configure Neon, Cloudinary, email, Razorpay, legal-contact, and advertising settings as needed. Leave `Ads__ServingEnabled=false` until approval and consent requirements are met. Keep the four R2 settings unset until R2 is active and the bucket credentials have been created; after setting them, explicitly enable admin uploads in `/Admin`.
5. Redeploy after changing environment variables. Verify the Vercel deployment directly and through the Cloudflare Pages address before connecting the public domain.

Generate a random edge secret locally and enter it directly in both provider dashboards; do not put it in chat. For example, in PowerShell:

```powershell
$rng = [Security.Cryptography.RandomNumberGenerator]::Create()
$bytes = New-Object byte[] 32
$rng.GetBytes($bytes)
[Convert]::ToBase64String($bytes)
$rng.Dispose()
```

### 2. Configure Cloudflare Pages

1. Keep the Pages project connected to this repository with no build command and `public` as its output directory. The checked-in `functions/[[path]].js` proxies requests to the ASP.NET origin.
2. In the Pages project's **Production** variables, set `NOTEHUB_ORIGIN=https://notehubmu.vercel.app` and encrypted `NOTEHUB_EDGE_KEY` to the same value as Vercel's `Cloudflare__OriginProxySecret`. Do not use preview secrets for production.
3. Redeploy Pages after changing variables. Confirm the `*.pages.dev` address returns the app successfully. The Vercel origin should reject requests that do not include the edge secret.

Pages Functions use the Workers Free quota (currently 100,000 requests per day). The Cloudflare Free plan also caps request bodies at 100 MB; NoteHub's upload UI currently caps each combined upload at 4 MB.

### 3. Connect `notehubmu.com` through Cloudflare DNS

The `notehubmu.com` zone is already active in Cloudflare. Add `notehubmu.com` and `www.notehubmu.com` under the Pages project's **Custom domains** and follow Cloudflare's prompts. Review the DNS changes before applying them: the current apex record is missing and `www` points to an old origin. Preserve all existing MX, TXT, email, and verification records. Do not add a manual DNS record before Pages requests the custom domain. Enable **Always Use HTTPS** only after both hostnames work.

DNS and certificate updates can take time. Do not remove the existing origin until the Vercel app, database connectivity, file access, downloads, and backups have been checked.

For SMTP, use your mail provider's SMTP host, TLS port (commonly `587`), sender address, and credentials. If using Gmail, use an App Password rather than your regular account password. `Email__SmtpUser` and `Email__SmtpPassword` must either both be set or both be empty. The app emails a private tracking link when a UPI reference is submitted and a download link after admin approval. The buyer should keep the tracking link; it continues to show the approved download page after approval.

## Database

```powershell
dotnet tool restore
dotnet tool run dotnet-ef database update --project NoteHub.Infrastructure\NoteHub.Infrastructure.csproj --startup-project NoteHub.Web\NoteHub.Web.csproj
```

Run migrations against the production database from a trusted local machine or deployment job after setting `ConnectionStrings__NoteHub` in that process. Take a database backup first. A new Neon database does not contain local NoteHub records; migrate seed/data and upload files separately if they are needed.

The application stores ASP.NET Core Data Protection keys in PostgreSQL so anti-forgery tokens and authentication cookies remain valid across container instances. Apply all pending migrations before deploying a version that depends on a new migration.

For the first production administrator, set `AdminBootstrap__Token` to a random secret of at least 32 characters, deploy, then visit `/Admin/Setup` and enter the token and administrator details. The endpoint is unavailable unless the token is configured and the database has no users. Remove the environment variable and redeploy after setup. Never share the token or administrator password in chat.

## Backup

Create PostgreSQL backups regularly:

```powershell
pg_dump --format=custom --file=notehub.backup --dbname="$env:NOTEHUB_DATABASE_URL"
```

Cloudinary stores private PDFs as authenticated raw assets. Create and test a backup/export plan for those files and database records; deleting the Cloudinary account or assets can make stored notes unavailable.

## PYQ, privacy, and advertising launch checks

- Apply the `AddPreviousYearQuestionSupport` migration and then `AddR2UploaderTracking` before deploying this version. PYQs use the admin review/publish flow; question attachments and optional solutions remain in the admin-owned private R2 bucket.
- Set truthful `Legal__*` values in `.env`. `/grievance` intentionally indicates when the operator/officer details are missing; it is not launch-ready until completed and verified.
- Have qualified Indian counsel confirm NoteHub's status and duties under the latest IT Rules and phased DPDP Act/Rules commencement. The policy text is a plain-language draft, not a compliance guarantee.
- Google AdSense approval is Google's decision. Keep placements disabled until approval and correct publisher/ads.txt settings. Configure a Google-certified TCF CMP in AdSense before serving personalized ads to EEA, UK, or Switzerland visitors.
- Ad rendering is globally gated by `Ads__ServingEnabled` (defaults to `false`); individual placements must also be enabled in `/Admin/Ads`.

## HTTPS

- Browser HTTPS terminates at Cloudflare. The Pages Function connects to the Vercel origin over HTTPS and forwards the shared origin secret. Keep both values private.
- Enable HSTS only after the domain and both public hostnames are fully HTTPS.
- Configure the production CSP for the real Razorpay and AdSense domains.

## External services

- Razorpay uses test keys during development and live keys only after merchant activation.
- Configure the Razorpay webhook URL to `/payment/webhook`.
- AdSense placements require the site's approval, `Ads__ServingEnabled=true`, and valid real publisher values. Before serving personalized ads to users in the EEA, UK, or Switzerland, configure a Google-certified CMP integrated with the TCF through AdSense. NoteHub's policy pages are not a substitute for provider consent configuration or legal review.
- Set the `Legal__*` values to the real operator and designated grievance contact details. The fallback text on `/grievance` is deliberately marked incomplete and is not launch-ready legal disclosure.
- Admin payment QR images use local `wwwroot/payment-qr`; keep a separate copy and re-upload if a deployment loses them.
