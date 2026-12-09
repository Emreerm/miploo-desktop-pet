export type Lang = 'tr' | 'en'

/** Speech lines are the app's own (SpeechLines.swift, GreetingExchanges+*.swift); hi[i] and reply[i] are one exchange. */
const tr = {
  metaTitle: 'Miploo · macOS ve Windows için piksel masaüstü petleri',
  metaDescription:
    'Kendi evcil hayvanını piksel art olarak masaüstüne taşı. Sen çalışırken yürüsün, uyuklasın, sana eşlik etsin. macOS ve Windows için.',
  nav: { how: 'Nasıl çalışır', features: 'Özellikler', download: 'İndir', langLabel: 'Dil' },
  hero: {
    eyebrow: 'macOS & Windows için küçük bir arkadaş',
    line1: 'Biraz piksel.',
    line2: 'Biraz arkadaşlık.',
    sub: ['Kendi evcil hayvanını masaüstüne taşı.', 'Sen çalışırken yürüsün, uyuklasın, sana eşlik etsin.'],
  },
  download: {
    mac: 'macOS için indir',
    win: 'Windows için indir',
    soon: 'Yakında',
    soonNote: 'Mac App Store ve Microsoft Store’da çok yakında.',
    macStore: 'Mac App Store',
    winStore: 'Microsoft Store',
  },
  demo: {
    title: 'Küçük dostunla tanış',
    platformLabel: 'Platform',
    hi: 'Bir merhaba ver',
    pet: 'Sev',
    walk: 'Yürüt',
    sleep: 'Uyut',
    menu: ['Sprite Sayfası İçe Aktar…', 'Prompt Kopyala', 'Pet Boyutu'],
    sceneLabel: 'Masaüstünde yürüyen bir kaniş ve bir kedi',
  },
  lines: {
    landed: ['Of! İndim.', 'Ta-da!', 'Tam on puan!', 'Sağ salim indim.'],
    petted: ['Mırr… devam et', 'Tam orası!', 'Biraz daha, lütfen…', 'Oh, ne güzel!', 'Mutluluktan eridim…'],
    hi: ['Selam! Nereye böyle?', 'Naber, nasılsın?', 'Aa, ne tesadüf!', 'Selam komşu!'],
    reply: ['Şöyle bir turluyorum.', 'İyilik, sağlık!', 'Ekran küçük, olur böyle.', 'Sana da selam komşu!'],
    sleep: ['Zzz…', 'Biraz kestireyim…', 'Gözlerim kapanıyor…'],
    walk: ['Biraz sıkıldım.', 'Mola verelim mi?', 'Burası artık benim yerim.'],
  },
  steps: {
    eyebrow: 'Tamamen sana ait',
    title: ['Onun fotoğrafı.', 'Senin masaüstün.'],
    side: 'Bir fotoğraftan başlayan küçük bir arkadaşlık.',
    items: [
      { title: 'Promptu kopyala', text: 'Menüdeki patiden Prompt Kopyala’yı seç.' },
      { title: 'AI sohbetinde oluştur', text: 'Fotoğrafı ve promptu ChatGPT sohbetine ekle; tek bir sprite sayfası çizsin.' },
      { title: 'Miploo’ya aktar', text: 'Görseli pencereye bırak; Miploo kareleri keser, petin masaüstüne iner.' },
    ],
    copied: 'Kopyalandı',
  },
  features: {
    title: ['Kendi halinde.', 'Hep yanında.'],
    items: ['5 pete kadar', 'Sev, taşı, bırak', 'Türkçe ve İngilizce'],
    privacy: ['Hesap yok', 'Ağ isteği yok', 'Veri toplanmaz'],
  },
  cta: { title: 'Masaüstünde küçük bir yer aç.' },
  footer: {
    tagline: 'Masaüstüne küçük bir mutluluk.',
    support: 'Destek',
    privacy: 'Gizlilik',
    note: 'ChatGPT, OpenAI’nin ayrı bir ürünüdür; Miploo, OpenAI ile bağlantılı değildir.',
  },
}

export type Strings = typeof tr

const en: Strings = {
  metaTitle: 'Miploo · Pixel desktop pets for macOS and Windows',
  metaDescription:
    'Bring your own pet to your desktop, in pixel art. It strolls, naps and keeps you company while you work. For macOS and Windows.',
  nav: { how: 'How it works', features: 'Features', download: 'Download', langLabel: 'Language' },
  hero: {
    eyebrow: 'A little friend for macOS & Windows',
    line1: 'Little pixels.',
    line2: 'Real company.',
    sub: ['Bring your own pet to your desktop.', 'It strolls, naps and keeps you company while you work.'],
  },
  download: {
    mac: 'Download for macOS',
    win: 'Download for Windows',
    soon: 'Soon',
    soonNote: 'Coming soon to the Mac App Store and the Microsoft Store.',
    macStore: 'Mac App Store',
    winStore: 'Microsoft Store',
  },
  demo: {
    title: 'Meet your little friend',
    platformLabel: 'Platform',
    hi: 'Say hi',
    pet: 'Pet',
    walk: 'Walk',
    sleep: 'Nap',
    menu: ['Import Sprite Sheet…', 'Copy Prompt', 'Pet Size'],
    sceneLabel: 'A poodle and a cat walking on a desktop',
  },
  lines: {
    landed: ['Oof. Landed.', 'Ta-da!', 'Stuck the landing!', 'Ten out of ten.'],
    petted: ['Purr… don’t stop', 'Right there!', 'A little more, please…', 'Best day ever!', 'Mmm, so nice…'],
    hi: ['Oh, hi there!', 'Look who’s here!', 'How’s it going?', 'Hello, neighbor!'],
    reply: ['Hey! Fancy meeting you!', 'Live and in pixels!', 'Pretty paw-some, thanks!', 'Howdy, neighbor!'],
    sleep: ['Zzz…', 'Just a little nap…', 'Eyes… closing…'],
    walk: ['I’m a little bored.', 'Break time?', 'This is my spot now.'],
  },
  steps: {
    eyebrow: 'All yours',
    title: ['Their photo.', 'Your desktop.'],
    side: 'A small friendship that starts with one photo.',
    items: [
      { title: 'Copy the prompt', text: 'Pick Copy Prompt from the paw menu.' },
      { title: 'Make it in an AI chat', text: 'Add the photo and the prompt to a ChatGPT chat; it draws one sprite sheet.' },
      { title: 'Import into Miploo', text: 'Drop the image on the window; Miploo cuts the frames and your pet lands.' },
    ],
    copied: 'Copied',
  },
  features: {
    title: ['Does its own thing.', 'Always nearby.'],
    items: ['Up to 5 pets', 'Pet it, lift it, drop it', 'English and Turkish'],
    privacy: ['No account', 'No network requests', 'No data collected'],
  },
  cta: { title: 'Make a little room on your desktop.' },
  footer: {
    tagline: 'A little happiness for your desktop.',
    support: 'Support',
    privacy: 'Privacy',
    note: 'ChatGPT is a separate product of OpenAI. Miploo is not affiliated with OpenAI.',
  },
}

export const strings: Record<Lang, Strings> = { tr, en }

export function initialLang(): Lang {
  try {
    const saved = localStorage.getItem('miploo-lang')
    if (saved === 'tr' || saved === 'en') return saved
  } catch {
    /* storage unavailable: fall through to the browser language */
  }
  return navigator.language?.toLowerCase().startsWith('tr') ? 'tr' : 'en'
}

export function pick<T>(list: readonly T[]): T {
  return list[Math.floor(Math.random() * list.length)]
}
