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
- Real AdSense values only after account approval

Use environment variables in production. Never commit `.env`, secrets, private PDFs, or certificates.
Cloudinary credentials must be set together. Outside Development, the application fails to start its PDF storage service unless all three Cloudinary settings are present. PDFs are uploaded as authenticated raw assets and are streamed through NoteHub after authorization. Do not change them to public assets.
Public user submissions continue to use private Cloudinary storage. Administrator uploads use private Cloudflare R2 and are disabled until all four R2 settings above are present; the app never silently redirects admin files to Cloudinary. Existing files are read from the provider recorded in their stored path.

Create an R2 bucket and an API token with only the object permissions the app needs for that bucket. Add the four R2 variables to the MonsterASP website environment. Keep the token secret; never paste credentials into chat or commit them. No database migration or file move is required for this provider split.

Paid downloads are watermarked on demand with the buyer email and `notehubmu.com`; stored originals are not modified. PDF, image (including animated GIF), DOCX, PPTX, and XLSX downloads retain their formats and receive watermarks. Legacy `.doc`, `.ppt`, and `.xls` files retain their formats but are not watermarked. Buyers with older purchases and no saved email must enter one on the access page before downloading.

PDF watermarking uses OnePDF, licensed under MIT or Apache-2.0. Magick.NET is licensed separately under Apache-2.0.

## Free MonsterASP + Cloudflare Pages deployment

The existing application is ASP.NET Core MVC with server-rendered Razor pages. To avoid a costly UI rewrite, the Pages Function in `functions/[[path]].js` proxies requests to the ASP.NET app hosted on MonsterASP. Cloudflare Pages is the public HTTPS entry point; the MVC HTML is still rendered by MonsterASP, not a separate static SPA.

This setup uses MonsterASP's free `*.runasp.net` origin, so the origin itself does not need a custom domain. The edge key blocks visitors from bypassing Cloudflare and accessing the origin directly. Create one random secret locally and enter the same value into MonsterASP and Cloudflare Pages; do not commit it or send it in chat. For example, in PowerShell:

```powershell
$rng = [Security.Cryptography.RandomNumberGenerator]::Create()
$bytes = New-Object byte[] 32
$rng.GetBytes($bytes)
[Convert]::ToBase64String($bytes)
$rng.Dispose()
```

### 1. Publish the ASP.NET app to MonsterASP

1. Create a MonsterASP Free website using .NET 10 and note its `https://<site>.runasp.net` address. The free plan has resource limits and does not include custom domains; keep the origin on its MonsterASP subdomain.
2. In the MonsterASP Control Panel, use **Git deploy** with this repository and select `NoteHub.Web\NoteHub.Web.csproj` as the .NET project. On the Free plan, pull and publish manually when you want to release a change.
3. Under **Scripting → Environment variables**, set `ASPNETCORE_ENVIRONMENT=Production`, the Neon `ConnectionStrings__NoteHub`, all Cloudinary and R2 values, `Cloudflare__OriginProxySecret` (the generated secret), and the applicable email, Razorpay, site URL, and bootstrap settings above. Restart the application after changing variables.
4. Apply database migrations to Neon from a trusted local machine before the first production release. Set `AdminBootstrap__Token` only for first-admin setup; remove it and restart the app afterward.

MonsterASP environment variables are managed in its control panel and override `appsettings.json`. Do not put production credentials in `appsettings.json`, the repository, or a GitHub token.

### 2. Create the Cloudflare Pages proxy

1. Create a Pages project connected to this repository. Use the repository root, no build command, and `public` as the build output directory. The checked-in `functions/[[path]].js` routes all site requests to the ASP.NET origin.
2. In the Pages project's **Production** variables, add `NOTEHUB_ORIGIN=https://<site>.runasp.net`. Add `NOTEHUB_EDGE_KEY` as an encrypted secret using the same value as `Cloudflare__OriginProxySecret` in MonsterASP. Do not use a preview deployment for production secrets.
3. Deploy the Pages project. Confirm its `*.pages.dev` address shows the NoteHub app and that the origin subdomain returns `403 Forbidden` when opened directly.

Pages Functions use the Workers Free quota (currently 100,000 requests per day). The Cloudflare Free plan also caps request bodies at 100 MB; NoteHub's upload UI currently caps each combined upload at 4 MB.

### 3. Connect `notehubmu.com` through Cloudflare DNS

1. Add `notehubmu.com` to the same Cloudflare account as the Pages project and choose the Free plan. Review the imported DNS records carefully; preserve any existing MX, TXT, email, and verification records.
2. Cloudflare will show two assigned nameservers. In the Northwest Registered Agent domain control panel, change the domain's nameservers to those exact two values. Do not guess or copy another zone's nameservers. Wait until Cloudflare marks the zone Active before continuing.
3. In the Pages project's **Custom domains**, add `notehubmu.com` and `www.notehubmu.com` and follow Cloudflare's prompts. Do not create a manual DNS record before adding the custom domain in Pages.
4. In Cloudflare, set SSL/TLS encryption mode to **Full (strict)** and enable **Always Use HTTPS** after both hostnames work. Keep the MonsterASP origin reachable only through the Pages proxy secret.

Nameserver changes can interrupt existing DNS/email if records were missed. Do not continue until the imported DNS zone has been checked against the current registrar/provider records. DNS activation and certificate issuance can take time.

The Free plans have limits: MonsterASP Free currently provides 256 MB RAM and 5 GB storage, and its application may recycle when resource limits are reached. Neon, Cloudinary, and R2 also have separate free-tier quotas. This is a $0 hosting attempt, not a guarantee of production capacity or uninterrupted availability; check current provider terms before relying on it.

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

## HTTPS

- Terminate HTTPS at IIS, Nginx, Azure App Service, or an equivalent reverse proxy.
- Enable HSTS only after the domain is fully HTTPS.
- Configure the production CSP for the real Razorpay and AdSense domains.
- Configure secure forwarding headers.

## External services

- Razorpay uses test keys during development and live keys only after merchant activation.
- Configure the Razorpay webhook URL to `/payment/webhook`.
- AdSense is disabled until real approved publisher values are entered.
- Admin payment QR images are still saved under the web application's local `wwwroot` storage. Move these to durable object storage or re-upload them after deployment; do not rely on container-local files surviving redeploys.
