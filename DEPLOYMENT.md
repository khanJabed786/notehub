# NoteHub Deployment Checklist

## Required secrets

- `ConnectionStrings__NoteHub`
- `Cloudinary__CloudName`
- `Cloudinary__ApiKey`
- `Cloudinary__ApiSecret`
- `Razorpay__KeyId` (only when enabling Razorpay)
- `Razorpay__KeySecret` (only when enabling Razorpay)
- `Razorpay__WebhookSecret` (only when enabling Razorpay)
- Real AdSense values only after account approval

Use environment variables in production. Never commit `.env`, secrets, private PDFs, or certificates.
Cloudinary credentials must be set together. Outside Development, the application fails to start its PDF storage service unless all three Cloudinary settings are present. PDFs are uploaded as authenticated raw assets and are streamed through NoteHub after authorization. Do not change them to public assets.

## Vercel Container deployment

The repository root contains a Dockerfile for Vercel's Container Runtime. In Vercel, import the GitHub repository, use the repository root, and select the Container application preset. The Container Runtime is in Beta and has platform limits; verify current Vercel documentation before production use.

Add these environment variables to Vercel's Production environment before deploying:

- `ASPNETCORE_ENVIRONMENT=Production`
- `ConnectionStrings__NoteHub` set to the Neon PostgreSQL connection string
- `Cloudinary__CloudName`, `Cloudinary__ApiKey`, and `Cloudinary__ApiSecret`
- `AdminBootstrap__Token` only while creating the first production administrator; use a random value of at least 32 characters and remove it after setup
- Razorpay settings only after merchant credentials are ready

Vercel environment variable changes require a new deployment. Never paste secrets into GitHub, a Dockerfile, or a public issue.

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
