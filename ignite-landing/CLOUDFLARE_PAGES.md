# Cloudflare Pages Deployment Guide — IGNITE Website (`ignite-landing/`)

Die IGNITE-Projektwebseite (`v12.4.0`, Google Material 3 Design) ist vollständig als Multi-Page-Vite-Build für **Cloudflare Pages** vorbereitet.

## Option A: Direkt im Cloudflare Dashboard (ohne Secrets, ~1 Minute)

1. Im Cloudflare Dashboard **Workers & Pages → Create → Pages → Connect to Git** wählen.
2. Repository **`noackjona-hash/JonaNoackIgnite`** auswählen und folgende Build-Einstellungen setzen:
   * **Production branch:** `main`
   * **Root directory:** `ignite-landing`
   * **Build command:** `npm run build`
   * **Build output directory:** `dist`
   * **Environment variable:** `NODE_VERSION` = `22`
3. Auf **Save and Deploy** klicken. Danach baut und veröffentlicht Cloudflare Pages jeden Push auf `main` automatisch.

## Option B: Automatisiert über GitHub Actions (`.github/workflows/pages.yml`)

In GitHub unter **Settings → Secrets and variables → Actions** folgende zwei Repository-Secrets hinterlegen:
* `CLOUDFLARE_API_TOKEN` (Cloudflare API Token mit Berechtigung *Cloudflare Pages: Edit*)
* `CLOUDFLARE_ACCOUNT_ID` (deine Cloudflare Account ID)

Sobald beide Secrets hinterlegt sind, deployt `.github/workflows/pages.yml` nach jedem erfolgreichen Build automatisch via `wrangler`.

## Option C: Lokaler Ein-Befehl-Deploy per Wrangler CLI

```bash
cd ignite-landing
npm install
npm run deploy:cf
```

## Enthaltene Cloudflare-Dateien

* `ignite-landing/wrangler.jsonc` — Wrangler-Pages-Projektkonfiguration (`pages_build_output_dir: "./dist"`)
* `ignite-landing/public/_headers` — Security-Header (`X-Frame-Options: DENY`, `nosniff`, `Referrer-Policy`) & Edge-Caching für `/assets/*` und `/images/*`
* `ignite-landing/public/_redirects` — Kurzlinks `/download`, `/portable`, `/pdf`, `/poster`, `/github` → `v12.4.0` Release-Artefakte
* `ignite-landing/404.html` — Benutzerdefinierte Fehlerseite (automatisch von Cloudflare Pages ausgespielt)
* `ignite-landing/public/robots.txt` & `sitemap.xml` — Suchmaschinen-Indexierung
