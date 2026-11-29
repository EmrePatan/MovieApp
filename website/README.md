# Movie Cave public website

Static site for **https://moviecaveapp.com**.

Visual tokens match the mobile app (`MovieApp.Mobile` theme: `#050508` background, `#C4A35A` accent). The live `/`, `/movies`, `/tv`, and title pages are server-rendered by the API (`PublicWebSiteRenderer`) and proxied by the Worker; static files below cover legal, auth bridges, and `/app`.

## Routes

- `/` — catalog landing (API HTML via Worker; static `index.html` is fallback only)
- `/privacy/` — Privacy Policy
- `/terms/` — Terms of Service
- `/delete-account/` — account deletion instructions (Google Play URL)
- `/app/` — sends phones to their app store (shareable download link)

## Commands

```bash
npm ci
npm run build
npm run preview   # optional local Wrangler preview
```

See [CLOUDFLARE-DEPLOYMENT.md](./CLOUDFLARE-DEPLOYMENT.md) for Cloudflare Workers Git deployment settings.
