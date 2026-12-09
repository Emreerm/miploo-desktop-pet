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
