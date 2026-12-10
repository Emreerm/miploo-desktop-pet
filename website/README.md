# Miploo website

The promo page for https://miploo.erim.digital: React + Vite + TypeScript, one page in Turkish and English (the language follows the browser, the TR / EN switch remembers the visitor's choice).

```sh
npm install
npm run dev      # local preview
npm run build    # static site in dist/, ready for any static host
```

## Store links

Set the two store URLs in `src/config.ts`. While a URL is empty its button shows "Yakında / Soon" and links nowhere; once a URL is filled in, the button goes to the store. The support and privacy links in the footer are set there too.

## Images

Everything on the page comes from the app itself: the sample pet's frames, the cat (a second pet cut by the importer), the sample sprite sheet, the app icon, the bubble colours and the Pixelify Sans font (OFL, `public/fonts/OFL.txt`). Figtree is self-hosted through Fontsource, so the page makes no third-party requests.

`scripts/prepare_assets.py <pet folder> <cat folder>` rebuilds `public/pet/`, `public/cat/`, the icons, the sample sheet, `og.png` and `src/data/sprites.json`. Each folder is one cut by the app's importer (`walk/`, `run/`, … and `pet.json`).

## Statistics

The site counts its own visits and shows them to the owner at `/admin/`: unique visitors, page views, country, language, device, referring site and clicks on the two store buttons. Visitors get no cookie and no IP address is stored; see [docs/website-privacy.md](../docs/website-privacy.md).

It runs on plain PHP with a SQLite file, which is what shared hosting such as Hostinger offers:

| File | What it does |
|---|---|
| `public/api/hit.php` | records a page view or a store-button click |
| `public/api/login.php`, `logout.php` | the owner's session |
| `public/api/stats.php` | the numbers for the admin page (signed-in owner only) |
| `public/api/lib.php` | storage, country lookup, session |
| `admin/index.html`, `src/admin/` | the admin page |

Three files are made locally and are not in the repository:

1. **The password.** `python3 scripts/make_admin_config.py` asks for a password at a hidden prompt and writes `public/api/config.php` (a salted hash, never the password).
2. **The country file.** Download the month's free "IP to Country Lite" CSV from [DB-IP](https://db-ip.com/db/download/ip-to-country-lite) and run `python3 scripts/build_geo.py <file.csv.gz>`; it writes `public/api/geo.bin`. Without it every country shows as unknown. The licence (CC BY 4.0) asks for the credit that the admin page and the privacy page carry.
3. **The data.** On the server the statistics live in a `miploo-data` folder beside the web root (on Hostinger, next to `public_html`), created on the first visit. No URL reaches it and uploading the site again does not touch it. Never delete it.

To publish: `npm run build`, then upload everything inside `dist/` (including the hidden `.htaccess` files in `api/`) to `public_html`.

To try it locally, run PHP beside Vite, with the data in a folder of your choice:

```sh
MIPLOO_DATA_DIR=/tmp/miploo-stats php -S 127.0.0.1:8788 -t public
```

Vite forwards `/api` to it, so `http://localhost:5173/admin/` works in development.
