export type Lang = 'tr' | 'en'

/** Speech lines are the app's own (SpeechLines.swift, GreetingExchanges+*.swift); hi[i] and reply[i] are one exchange. */
const tr = {
  metaTitle: 'Miploo · macOS ve Windows için piksel masaüstü petleri',
  metaDescription:
    'Kendi evcil hayvanını piksel art olarak masaüstüne taşı. Sen çalışırken yürüsün, uyuklasın, sana eşlik etsin. macOS ve Windows için.',
  nav: { how: 'Nasıl çalışır', features: 'Özellikler', download: 'İndir', langLabel: 'Dil' },
  hero: {
    pill: 'Mac ve Windows için Miploo',
    line1: 'Biraz piksel.',
    line2: 'Biraz arkadaşlık.',
    sub: ['Kendi evcil hayvanını masaüstüne taşı.', 'Sen çalışırken yürüsün, uyuklasın, sana eşlik etsin.'],
  },
  download: {
    mac: 'Mac için indir',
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
    side: 'Yürür, oturur, gerinir, uyuklar. Arada bir de iki çift laf eder.',
    cards: [
      { title: 'Sev, kaldır, bırak', text: 'Fareyi üstünde tut, sevilmek için durur. Yukarı sürükleyip bırak, geri düşer.' },
      { title: '5 pete kadar', text: 'Aynı anda gezerler; karşılaşınca birbirlerini adlarıyla selamlarlar.' },
      { title: 'Saate uyar', text: 'Gece daha çok uyuklar, sabah günaydın der, sen kalkınca uykuya dalar.' },
      { title: 'Yoldan çekilir', text: 'Pencere yok, simge kalabalığı yok. Küçük, orta ya da büyük boy.' },
    ],
    quietTitle: 'Sessiz ve tamamen sana ait.',
    privacy: ['Ücretsiz', 'Hesap yok', 'Ağ isteği yok', 'Veri toplanmaz', 'Türkçe ve İngilizce'],
  },
  platforms: {
    eyebrow: 'Mac ve Windows',
    title: ['Aynı dost.', 'İki masaüstü.'],
    side: 'İki sürüm de aynı şeyleri yapar; her biri kendi masaüstünün kurallarına uyar.',
    labels: ['Pati nerede', 'Nerede yürür', 'Açılışta', 'Gereken'],
    mac: ['Menü çubuğunda', 'Ekranın alt kenarında', 'İstersen kendiliğinden açılır', 'macOS 14 veya sonrası'],
    win: ['Saatin yanında', 'Görev çubuğunun üstünde', 'İstersen Windows ile başlar', 'Windows 10 (2004+) veya 11'],
    soon: 'Yakında',
  },
  cta: {
    eyebrow: 'Miploo’yu indir',
    title: ['Masaüstünde', 'küçük bir yer aç.'],
    sub: 'Kur, petini içe aktar, masaüstüne insin. Gerisini o halleder.',
    needs: 'macOS 14 veya sonrası · Windows 10 (2004+) veya 11',
  },
  footer: {
    tagline: 'Masaüstüne küçük bir mutluluk.',
    site: 'Site',
    help: 'Yardım',
    support: 'Destek',
    privacy: 'Gizlilik',
    source: 'Kaynak kod',
    free: 'Ücretsiz ve açık kaynak',
    counted: 'Site ziyaretleri anonim sayılır',
  },
}

export type Strings = typeof tr

const en: Strings = {
  metaTitle: 'Miploo · Pixel desktop pets for macOS and Windows',
  metaDescription:
    'Bring your own pet to your desktop, in pixel art. It strolls, naps and keeps you company while you work. For macOS and Windows.',
  nav: { how: 'How it works', features: 'Features', download: 'Download', langLabel: 'Language' },
  hero: {
    pill: 'Miploo for Mac & Windows',
    line1: 'Little pixels.',
    line2: 'Real company.',
    sub: ['Bring your own pet to your desktop.', 'It strolls, naps and keeps you company while you work.'],
  },
  download: {
    mac: 'Download for Mac',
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
    side: 'It strolls, sits, stretches and naps. Now and then it has a word to say.',
    cards: [
      { title: 'Pet it, lift it, drop it', text: 'Rest the mouse on it and it stops to be petted. Drag it up, let go, and it falls back down.' },
      { title: 'Up to 5 pets', text: 'They walk at the same time and greet each other by name when they meet.' },
      { title: 'Follows the clock', text: 'It naps more at night, says good morning, and dozes off when you step away.' },
      { title: 'Stays out of the way', text: 'No window, no icon clutter. Small, medium or large.' },
    ],
    quietTitle: 'Quiet, and entirely yours.',
    privacy: ['Free', 'No account', 'No network requests', 'No data collected', 'English and Turkish'],
  },
  platforms: {
    eyebrow: 'Mac and Windows',
    title: ['Same friend.', 'Two desktops.'],
    side: 'Both editions do the same things; each follows the rules of its own desktop.',
    labels: ['The paw lives', 'Pets walk', 'At startup', 'Requires'],
    mac: ['In the menu bar', 'Along the bottom of the screen', 'Can open by itself', 'macOS 14 or later'],
    win: ['Next to the clock', 'On top of the taskbar', 'Can start with Windows', 'Windows 10 (2004+) or 11'],
    soon: 'Soon',
  },
  cta: {
    eyebrow: 'Get Miploo',
    title: ['Make a little room', 'on your desktop.'],
    sub: 'Install it, import your pet, and let it land on your desktop. It takes it from there.',
    needs: 'macOS 14 or later · Windows 10 (2004+) or 11',
  },
  footer: {
    tagline: 'A little happiness for your desktop.',
    site: 'Site',
    help: 'Help',
    support: 'Support',
    privacy: 'Privacy',
    source: 'Source code',
    free: 'Free and open source',
    counted: 'Site visits are counted anonymously',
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
