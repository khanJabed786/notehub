# NoteHub Deployment Checklist

## Required secrets

- `ConnectionStrings:NoteHub`
- `Razorpay:KeyId`
- `Razorpay:KeySecret`
- `Razorpay:WebhookSecret`
- Real AdSense values only after account approval

Use environment variables in production. Never commit `.env`, secrets, private PDFs, or certificates.

## Database

```powershell
dotnet tool restore
dotnet tool run dotnet-ef database update --project NoteHub.Infrastructure/NoteHub.Infrastructure.csproj --startup-project NoteHub.Web/NoteHub.Web.csproj
```

## Backup

Create PostgreSQL backups regularly:

```powershell
pg_dump --format=custom --file=notehub.backup --dbname="$env:NOTEHUB_DATABASE_URL"
```

Store private PDF and cover-image storage separately with encrypted backups and retention rules.

## HTTPS

- Terminate HTTPS at IIS, Nginx, Azure App Service, or an equivalent reverse proxy.
- Enable HSTS only after the domain is fully HTTPS.
- Configure the production CSP for the real Razorpay and AdSense domains.
- Configure secure forwarding headers.

## External services

- Razorpay uses test keys during development and live keys only after merchant activation.
- Configure the Razorpay webhook URL to `/payment/webhook`.
- AdSense is disabled until real approved publisher values are entered.
