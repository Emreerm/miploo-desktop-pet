// Text of the ten frames. Headlines and sub-lines are the Mac set's (docs/app-store/screenshots), reworded only where
// the Mac is named. Feature wording follows docs/microsoft-store/listing.md. Speech bubbles are not text here: they
// are PNGs drawn by the app's own bubble renderer (captures/bubbles, see README.md).
// In headlines, [[...]] is the phrase in yellow and | breaks the line.
window.COPY = {
  en: {
    badge: "Miploo for Windows",
    art: { line: "Your own pet, in pixel art" }, // poster and box art (art.js)
    search: "Search",
    clock: ["9:41 AM", "12/9/2026"],
    "1-hero": { head: "Your own pet,|in [[pixel art]]", sub: "It walks, naps and talks along the bottom of your screen." },
    "2-make": {
      head: "One image.|[[Eight]] actions.",
      sub: "Turn a photo of your pet into a desktop pet.",
      steps: [
        ["Copy the prompt", "From the paw by the clock"],
        ["Draw one image", "In your own chat, with your pet's photo"],
        ["Import it", "Miploo cuts the frames, you check them"],
      ],
    },
    "3-touch": { head: "Pet it. Lift it.|[[Drop it.]]", sub: "It notices you, and it answers back." },
    "4-meet": { head: "Up to five pets.|They [[say hi.]]", sub: "Each with its own name, walking at the same time." },
    "5-quiet": {
      head: "Naps when|you [[step away]]",
      sub: "And welcomes you back when you return.",
      cards: [
        ["System tray", "No taskbar button, no window in your way"],
        ["No account", "Nothing to sign up for"],
        ["No data", "Makes no network requests"],
        ["2 languages", "English and Turkish"],
      ],
    },
  },
  tr: {
    badge: "Windows için Miploo",
    art: { line: "Kendi petin, piksel art olarak" },
    search: "Ara",
    clock: ["09:41", "9.12.2026"],
    "1-hero": { head: "Kendi petin,|[[piksel art]] olarak", sub: "Ekranının altında gezinir, uyuklar, konuşur." },
    "2-make": {
      head: "Tek görsel.|[[Sekiz]] hareket.",
      sub: "Evcil hayvanının fotoğrafını masaüstü petine çevir.",
      steps: [
        ["Prompt'u kopyala", "Saatin yanındaki patiden"],
        ["Tek görsel çizdir", "Kendi sohbetinde, petinin fotoğrafıyla"],
        ["İçe aktar", "Miploo kareleri keser, sen kontrol edersin"],
      ],
    },
    "3-touch": { head: "Sev. Kaldır.|[[Bırak.]]", sub: "Seni fark eder, sana karşılık verir." },
    "4-meet": { head: "Beş pete kadar.|[[Selamlaşırlar.]]", sub: "Her birinin kendi adı var, hepsi aynı anda gezer." },
    "5-quiet": {
      head: "Sen kalkınca|[[uykuya dalar]]",
      sub: "Döndüğünde de seni karşılar.",
      cards: [
        ["Sistem tepsisi", "Görev çubuğu düğmesi yok, önünde pencere yok"],
        ["Hesap yok", "Kaydolacak bir şey yok"],
        ["Veri yok", "Hiçbir ağ isteği yapmaz"],
        ["2 dil", "Türkçe ve İngilizce"],
      ],
    },
  },
};
