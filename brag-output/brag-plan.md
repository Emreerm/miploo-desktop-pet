# Miploo — brag plan

**What it is:** Miploo turns one ChatGPT image of your pet into a pixel-art pet that lives on your Mac's desktop.
**Who it's for:** Mac users who want their own pet (not a stock mascot) keeping them company while they work.
**What sets it apart:** it is *your* pet, made from one image; free, no account, no API key, no network requests; the pets talk, nap when you leave and greet each other.
**Angle:** "Your desktop just got a pet." Show the real pet doing real things, with the app's own bubble art, font, sprites and lines.
**Tone:** `default` — punchy, playful, clean. English (the README's language).
**Format:** landscape 1920×1080, 30 fps, 20.0 s (600 frames).
**Share caption:** Little pixels. Real company.

## Visual identity (from the project)

- Colors: banner indigo `#221672`, icon lilac `#B79BF2`, bubble paper `#F8ECD4`, bubble ink `#2C183C`, bubble shadow `#C8B8E0`.
- Font: Pixelify Sans (bundled with the app, OFL).
- Real assets reused: the app's `bubble.png` (three-sliced the way the app does it), the sample pet's frames produced by the app's own importer (`screenpet-cli import-sheet` into a throwaway library in `work/`), the sample sprite sheet, `assets/walk.gif` (the README's cat), the app icon.
- Real copy reused: speech lines from `SpeechLines` ("Oof. Landed.", "Purr… don't stop", "Wheee!", "Zzz…"), a greeting exchange from `GreetingExchanges+English` ("Oh, hi there!" / "Hey! Fancy meeting you!"), README claims ("free and needs no API key or account"), the banner's tagline.
- No personal data on screen. The only address shown is the public repository the README links to.

## Music

120 BPM, 4/4, C major, chiptune (square lead, triangle bass, soft kick and hat). One beat = 0.5 s = 15 frames; every cut lands on a beat. Effects (landing thump, bubble pops) are pitched in C and sit under the music.

## Storyboard

| # | Time | Beats | Scene |
|---|---|---|---|
| 1 Hook | 0.0–3.0 | 6 | A quiet desktop. The pet drops in from the top, lands on beat 3 (1.0 s): bubble "Oof. Landed." Headline: "Your desktop just got a pet." |
| 2 Reveal | 3.0–6.0 | 6 | The icon pops in beside the name, as on the banner: "Pixel desktop pets / Miploo / for macOS". |
| 3 Highlight | 6.0–10.0 | 8 | "From one ChatGPT image": the real sprite sheet, the grid snaps over it, then the pet plays its actions on the beat (Walk, Run, Sit, Sleep). From 8.0: "Free. No account. No API key." |
| 4 Highlight | 10.0–14.0 | 8 | In use: the pet walks, the pointer arrives, it gets petted ("Purr… don't stop", 11.5), then lifted ("Wheee!", 13.0). Headline: "Pet it. Lift it. Drop it." |
| 5 Highlight | 14.0–17.0 | 6 | Two pets meet, stop, face each other: "Oh, hi there!" (15.0) / "Hey! Fancy meeting you!" (16.0). Headline: "They even say hi." |
| 6 Outro | 17.0–20.0 | 6 | Icon, "Miploo", "Little pixels. Real company.", "Free for macOS", the repository address. The pet naps in the corner: "Zzz…". |

Poster: the settled reveal (scene 2), baked in as frame 0.
