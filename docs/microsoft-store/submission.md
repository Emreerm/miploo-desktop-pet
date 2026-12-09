# Microsoft Store'a gönderim: adım adım

Bu belge Miploo'nun Windows sürümünü Microsoft Store'a göndermek içindir. Mağaza metinleri `listing.md`'de,
gizlilik politikası `privacy.md`'de, paketin nasıl yapıldığı `windows/packaging/README.md`'de.

Önemli kurallar:

- Partner Center'dan alacağın üç kimlik değeri (aşağıda 2. adım) **yalnızca** GitHub'daki repo secret'larına girer.
  Hiçbir dosyaya, commit'e, issue'ya ya da sohbete yazma; repo herkese açık.
- Sertifika, `.pfx` dosyası ya da parola repoya hiç girmez. Store paketi kendisi imzalar; CI imzalamaz.
- Adında `PLACEHOLDER-DO-NOT-UPLOAD` ya da `unsigned-placeholder` geçen bir dosyayı **asla** Store'a yükleme. O
  yalnızca kendi bilgisayarında denemek içindir.

## 1. Adı ayır

1. Partner Center'da **Apps and games** sayfasına gir, **New product**'a tıkla.
2. **MSIX or PWA app**'i seç.
3. Ad olarak `Miploo` yaz, **Check availability**'ye bas. Yeşil tik çıkarsa **Reserve product name**'e bas.

Ad üç ay ayrılı kalır; o süre içinde gönderim yapılmazsa ayırma düşer.

## 2. Üç kimlik değerini GitHub'a gir

1. Partner Center'da Miploo'nun sayfasında **Product management** > **Product identity**'yi aç. Üç değer var:
   - `Package/Identity/Name`
   - `Package/Identity/Publisher` (`CN=` ile başlar)
   - `Package/Properties/PublisherDisplayName`
2. GitHub'da repoda **Settings** > **Secrets and variables** > **Actions** > **Secrets** sekmesi >
   **New repository secret**. Üç secret oluştur, değerleri olduğu gibi yapıştır (baştaki ve sondaki boşluk olmadan):

   | Secret adı | Değer |
   |---|---|
   | `MSIX_IDENTITY_NAME` | `Package/Identity/Name` |
   | `MSIX_PUBLISHER` | `Package/Identity/Publisher` |
   | `MSIX_PUBLISHER_DISPLAY_NAME` | `Package/Properties/PublisherDisplayName` |

   **Variables** sekmesini değil **Secrets** sekmesini kullan: GitHub variable'ları kayıtlarda açıkça gösterir,
   secret'ları gizler (`***`).

Üçünü birden gir; biri eksikse paket yapımı durur ve "give all three identity values" der.

## 3. Paketi CI'dan indir

1. GitHub'da **Actions** > soldan **Windows edition** > sağda **Run workflow**. "placeholder" kutusu **boş**
   kalsın, **Run workflow**'a bas. (Secret'ları girdikten sonra yapılan her push da aynı işi görür.)
2. Çalıştırma yeşil bitince sayfanın altındaki **Artifacts**'tan `Miploo-windows-msixbundle`'ı indir. Adında
   `placeholder` geçmemeli; geçiyorsa secret'lar okunmamıştır, 2. adımı kontrol et.
3. Zip'i aç; içinde `Miploo.msixbundle` var. Store'a bu dosya yüklenir (hem x64 hem arm64 içindedir).

İstersen aynı sayfadaki `Miploo-windows-wack-report`'a da bak: Windows App Certification Kit raporu. Çalıştırıcıda
kit yoksa ya da kendi çalışmasını bitiremezse rapor olmaz; adımın yanında sarı bir uyarı görünür. Bu derlemeyi
bozmaz.

## 4. Gönderimi doldur

Partner Center'da Miploo > **Start your submission**. Sayfalar:

### Pricing and availability

Ücretsiz (**Free**), bütün pazarlar. Diğerleri varsayılan kalabilir.

### Properties

- **Category:** Entertainment. İkincil kategori yok.
- **Privacy policy:** "Does this product access, collect, or transmit personal information?" sorusuna **No**.
  Yine de gizlilik politikası adresini ver: repodaki `docs/microsoft-store/privacy.md` dosyasının GitHub adresi.
- **Website** ve **Support contact info:** Mac kaydındaki adreslerin aynısı (`docs/app-store/listing.md`, "URLs").
- **Product declarations:**
  - "This product incorporates generative AI features": **işaretleme**. Miploo kendisi yapay zekâ kullanmaz;
    kullanıcı prompt'u kendi ChatGPT hesabında kendisi kullanır.
  - "This product allows users to make purchases…": işaretleme.
  - "Customers can install this product to alternate drives…" ve "Windows can include this product's data in
    automatic backups to OneDrive": varsayılan (işaretli) kalsın.
- **System requirements:** boş bırakılabilir.

### Age ratings

IARC soru formu çıkar. Kategori sorusunda oyun değil uygulama olduğunu, eğlence türünde olduğunu seç. Sonraki bütün
içerik sorularına (şiddet, korku, küfür, cinsellik, uyuşturucu, kumar…) **No / None**. Etkileşim sorularına da
**No**:

| Soru konusu | Yanıt |
|---|---|
| Kullanıcılar birbiriyle konuşabiliyor ya da içerik paylaşabiliyor mu | No |
| Kullanıcının konumu paylaşılıyor mu | No |
| Uygulama içi satın alma, dijital ürün | No |
| Sınırsız internet erişimi (tarayıcı gibi) | No |
| Reklam | No |

Formda burada olmayan bir soru çıkarsa yanıt yine No / None. Beklenen sonuç en düşük derece (ör. PEGI 3, ESRB
Everyone, Microsoft 3+).

### Packages

`Miploo.msixbundle`'ı sürükle. Tablo **Windows 10/11 Desktop** gösterir; diğer cihaz aileleri (Xbox, Team, Holographic)
işaretliyse kaldır. Paket imzasızdır; bu normaldir, Store yayımlarken imzalar.

Bir sonraki sürümde `windows/Directory.Build.props` içindeki `<Version>`'ı büyüt (ör. `1.0.1.0`; son hane hep 0),
yeni paketi yükle.

### Store listings

**Manage additional languages** ile English (United States) ve Turkish (Türkiye) ekle; ikisini de `listing.md`'den
doldur. "What's new in this version" ilk gönderimde boş kalır.

Ekran görüntüleri: aşağıdaki "Ekran görüntüleri" bölümüne bak.

#### Ekran görüntüleri

Hazır: her dil için beş PNG, 2880 x 1800 (Mac App Store setiyle aynı boyut). Microsoft'un kuralı: Desktop için
PNG, en az 1366 x 768 (4K'ya, 3840 x 2160'a kadar), her dosya en çok 50 MB, en az bir, en çok on tane. Dosyalar
bunun içinde (her biri 2 MB'tan küçük).

Her dilin Store listing sayfasında **Screenshots** > **Desktop** alanına sırayla yükle:

| Sıra | English (United States) | Turkish (Türkiye) |
|---|---|---|
| 1 | `docs/microsoft-store/screenshots/en/1-hero.png` | `docs/microsoft-store/screenshots/tr/1-hero.png` |
| 2 | `docs/microsoft-store/screenshots/en/2-make.png` | `docs/microsoft-store/screenshots/tr/2-make.png` |
| 3 | `docs/microsoft-store/screenshots/en/3-touch.png` | `docs/microsoft-store/screenshots/tr/3-touch.png` |
| 4 | `docs/microsoft-store/screenshots/en/4-meet.png` | `docs/microsoft-store/screenshots/tr/4-meet.png` |
| 5 | `docs/microsoft-store/screenshots/en/5-quiet.png` | `docs/microsoft-store/screenshots/tr/5-quiet.png` |

İngilizce sayfaya yalnızca `en`, Türkçe sayfaya yalnızca `tr` dosyaları. Açıklama (caption) alanı isteğe bağlı,
boş kalabilir. Diğer cihaz aileleri (Xbox, HoloLens…) boş kalır.

**Store logos** ve **Trailers and additional assets** görselleri `docs/microsoft-store/art/` içinde hazır. Her dilin
listing sayfasında aşağıdaki alanlara yükle:

| Partner Center alanı | English (United States) | Turkish (Türkiye) |
|---|---|---|
| Store logos > 2:3 Poster art (1440 x 2160) | `art/poster-1440x2160-en.png` | `art/poster-1440x2160-tr.png` |
| Store logos > 1:1 Box art (2160 x 2160) | `art/box-2160x2160-en.png` | `art/box-2160x2160-tr.png` |
| Store logos > 1:1 App tile icon (300 x 300) | `art/tile-300x300.png` | `art/tile-300x300.png` |
| Trailers and additional assets > 16:9 Super hero art (3840 x 2160) | `art/super-hero-3840x2160.png` | `art/super-hero-3840x2160.png` |

Yollar `docs/microsoft-store/` altına göre. Kutucuk ve super hero art'ta yazı yok, iki dilde aynı dosya. Microsoft'un
kuralları (sayfa: Screenshots and images, learn.microsoft.com):

- Hepsi PNG, her dosya en çok 50 MB.
- Poster ve box art'ın alt üçte birine Store kendi yazısını koyabilir: orada yazı ya da önemli görsel olmamalı.
  Uygulama adı görselde olabilir, okunurluk için en az 4.5:1 kontrast. Bizde ad, tek satır ve pet üst üçte ikide.
- 300 x 300 kutucuk verilirse Store onu paketteki simgenin önüne koyar. `assets/app-logo.png`'nin küçültülmüş hâli.
- Super hero art: yazı yok, ürün adı yok, önemli öğe alt üçte birde değil, önemli kısım ortada (bazı
  düzenlerde kırpılır), uygulama arayüzü ve cihaz görseli yok. Bizde: indigo zemin üzerinde karşılaşan kedi ve köpek.
- Boş bırakılanlar: Xbox görselleri (branded key art, titled hero art, promotional square), Holographic 2:1 görsel
  ve trailer'lar; uygulama Xbox'ta ve HoloLens'te yayınlanmıyor, trailer da yok.

Görüntüleri yeniden üretmek için: `docs/microsoft-store/screenshots/src/README.md`.

### Submission options

**Restricted capabilities** bölümünde `runFullTrust` için açıklama istenir. Şunu yapıştır:

```
Miploo is a desktop app built with .NET and Avalonia, packaged with the Desktop Bridge (EntryPoint Windows.FullTrustApplication). runFullTrust is the standard capability for such packaged Win32 desktop apps; the app cannot run without it. It uses it only to do what a desktop pet needs: show small transparent click-through windows above the taskbar, a notification area (tray) icon and menu, read the time since the last input (GetLastInputInfo) so pets can sleep while the user is away, check whether a full-screen app is in front so pets step aside, and move a deleted pet's folder to the Recycle Bin. It makes no network requests, collects no data and has no account.
```

**Notes for certification** alanına şunu yapıştır:

```
Thank you for reviewing Miploo. No sign-in, no network, no purchases.

NOTIFICATION AREA APP, NO MAIN WINDOW
Miploo shows no main window and no taskbar button. Its commands are in the paw icon in the notification area next to the clock; on Windows 11 the icon may be behind the "Show hidden icons" arrow (^). Left or right click opens the menu.

FIRST LAUNCH
A bundled sample pet named Boncuk (a pixel art curly poodle) lands on top of the taskbar and gives a short tour in speech bubbles: pet it, lift it, drop it, then a card near the clock explains how to make your own pet. Each step moves on by itself after a short time. "Skip Tour" at the top of the paw menu ends it at once; "Show Tour" runs it again.

HOW TO TRY IT
- Petting: rest the mouse pointer on the pet for a moment, without clicking.
- Lifting: drag the pet upward with the left button and release it. It falls back to the taskbar.
- Pet Size, Speech Bubbles, Hide Pet, Language / Dil and Start with Windows are in the paw menu.
- Importing: "Import Sprite Sheet…" in the paw menu. No extra file is needed to review the app, because the sample pet is bundled. A sprite sheet is an image the user generates elsewhere from the text that "Copy Prompt" puts on the clipboard.
- Start with Windows uses the package's startup task (off by default; it can also be changed in Settings > Apps > Startup).

HOW TO QUIT
Paw menu > "Quit Miploo" (last item).
```

Sonra **Submit to the Store**.

### Formun gerçekte nasıl göründüğü (ilk gönderim, 2026-12-09)

İlk gönderimde Partner Center'da görülenler; yukarıdaki adımlardan ayrıldığı yerlerde bu notlar geçerlidir.

- **Pricing:** "Free" ayrı bir düğme değil. **Base price** altında önce bir **Currency** seç, sonra **Retail price**
  listesinden **Free**. Seçilmezse sayfa "You must configure a price for this product" der.
- **Properties > Privacy policy:** paket `runFullTrust` bildirdiği için gizlilik politikası adresi **zorunlu**
  ("Based on the capabilities your submission declares, a privacy policy URL is required"). Adres:
  `docs/microsoft-store/privacy.md` dosyasının GitHub adresi.
- **Properties > Display mode:** boş (yalnızca Windows Mixed Reality için).
- **Properties > System requirements:** yalnızca **Mouse > Minimum hardware**; gerisi boş / "Not specified".
- **Age ratings:** App Type olarak **All Other App Types**; dokuz sorunun hepsi **No**.
- **Packages:** `runFullTrust` için sarı bir uyarı çıkar; beklenen bir şeydir. Bundle "Neutral" görünür. İki dil
  (English (United States), Turkish (Türkiye)) paketten kendiliğinden gelir.
- **Store listings:** form poster alanını "9:16 Poster art" diye adlandırır (boyutlar aynı: 720 x 1080 / 1440 x 2160)
  ve "highly recommended, Windows 10/11'de ana logo" der; poster ve box art yüklenir. Kutucuk için üç alan var:
  300 x 300, 150 x 150, 71 x 71 (`art/tile-300x300.png`, `art/tile-150x150.png`, `art/tile-71x71.png`).
  **Keywords** alanı vardır (en çok 7 terim; `listing.md`, "Search terms"). Short title, Voice title, Additional
  license terms, Developed by, Trailers ve Xbox görselleri boş kalır.
- **Submission options:** "Notes for certification" bu sayfada bir kutu değil; **Additional Testing Information**
  bağlantısıyla açılan ayrı sayfadadır ve **Save description** ile kaydedilir. Credentials boş kalır.
- Gönderim düğmesinin adı **Submit for certification**. Sonrasında durum: Submission > Pre-processing >
  Certification > Publishing.

## 5. Paketi kendi bilgisayarında denemek (sertifikasız)

Store'a gitmeden önce paketi Windows 11'de deneyebilirsin. Hiçbir sertifika gerekmez ve hiçbir şey repoya girmez:
bunun için **yer tutucu (placeholder)** kimlikli paket kullanılır. Windows 11 imzasız bir paketi yalnızca
yayımcı adında özel bir işaret (OID) varsa kurar; yer tutucu kimlikte bu işaret vardır, gerçek kimlikte yoktur.
Gerçek kimlikli paket bu yüzden imzasız kurulamaz; o yalnızca Store içindir.

Önce açık olması gerekenler:

- Windows 11 (Ayarlar › Sistem › Hakkında'da "Windows 11" yazmalı). Windows 10 imzasız paket kurmaz.
- Yönetici hesabı: komut yönetici PowerShell'de çalışır.
- Uygulama yükleme açık olmalı. Windows 11'de varsayılan olarak açıktır. Kurulum "sideload" ya da "geliştirici
  modu" hatası verirse Ayarlar › Sistem › Geliştiriciler için › **Geliştirici Modu**'nu aç ve yeniden dene.
- Zip sürümü açıksa önce ondan çık (pati menüsü › Miploo'dan Çık). İkisi aynı anda çalışmaz: sonradan açılan
  sessizce kapanır.
- Zip sürümünde **Windows ile Başlat** açıksa önce onu kapat (zip sürümünün pati menüsünden), ya da zip sürümünü
  artık kullanmayacaksan klasörünü sil. İkisi de açık kalırsa oturum açılışında Windows ikisini birden başlatır;
  hangisi önce davranırsa o çalışır, öteki kapanır. İki kopyanın pet klasörleri ayrı olduğu için bir gün eski petler,
  ertesi gün yenileri gelir: petler kaybolup geri geliyormuş gibi görünür. Paketli sürüme geçerken Windows ile
  Başlat'ı yalnızca paketli sürümde açık tut.

Adımlar:

1. **Actions** > **Windows edition** > **Run workflow**, "placeholder" kutusunu **işaretle**, çalıştır.
   (Secret'lar girilmeden önceki her çalıştırma da yer tutucu paket üretir.)
2. Bitince bilgisayarına uyan paketi indir: Intel/AMD için `Miploo-windows-x64-msix-unsigned-placeholder`,
   ARM için `Miploo-windows-arm64-msix-unsigned-placeholder`. Zip'i aç; içinde
   `Miploo_x64-PLACEHOLDER-DO-NOT-UPLOAD.msix` gibi bir dosya var. Bundle'ı değil bu `.msix` dosyasını kullan.
3. Başlat'a sağ tıkla > **Terminal (Yönetici)** (ya da PowerShell'i yönetici olarak aç). Şunu yaz (yolu kendi
   dosyanınkiyle değiştir):

   ```powershell
   Add-AppxPackage -Path "$env:USERPROFILE\Downloads\Miploo_x64-PLACEHOLDER-DO-NOT-UPLOAD.msix" -AllowUnsigned
   ```

   Yönetici gerekir, çünkü imzasız ve program içeren bir paket bütün kullanıcılar için kurulur.
4. Miploo Başlat menüsünde görünür. Denemeleri `docs/windows/checklist.md`'deki "Paketli sürüm" bölümüyle yap.
5. Kaldırmak için yine yönetici PowerShell'de:

   ```powershell
   Get-AppxPackage -AllUsers Miploo.Placeholder | Remove-AppxPackage -AllUsers
   ```

   (Başlat menüsünde sağ tık › Kaldır yalnızca senin hesabından kaldırır; paket bütün kullanıcılar için kurulduğu
   için yukarıdaki komut tam temizler.) Paketli kopyanın petleri ve ayarları da onunla birlikte silinir.

Paketli kopyanın verileri zip sürümünden ayrıdır: `%LOCALAPPDATA%\Packages\<paket aile adı>\LocalState`
(deneme paketinde klasör adı `Miploo.Placeholder_` ile başlar; Store'dan kurulunca Store kimliğiyle). Gezgin'de
görünür. Zip sürümüyle eklediğin petler paketli kopyada görünmez ve otomatik taşınmaz: yeniden içe aktar, ya da iki
kopya da kapalıyken `%LOCALAPPDATA%\Miploo` içindeki `pets` klasörünü ve `pets.json` dosyasını LocalState klasörüne
elle kopyala.

Windows 10 imzasız paket kurmaz; orada paketli sürümü ancak Store'dan kurarak deneyebilirsin. Zip sürümü her
ikisinde de çalışır.

## Sık karşılaşılanlar

- **Deneme kurulumu `0x80073D2B` veriyor ("an unsigned package cannot include Executable activations"):**
  terminal yönetici olarak açılmamış. `net session` yaz; "Erişim engellendi" diyorsa pencereyi kapat, Başlat'a sağ
  tıkla › **Terminal (Yönetici)** ile aç ve komutu yeniden çalıştır. Paket bozuk değildir.
- **Yükleme "publisher does not match" diyor:** paket yer tutucu kimlikle yapılmış ya da secret'lar yanlış.
  Dosya adına bak; 2. adımı kontrol edip CI'ı yeniden çalıştır.
- **"Package/Identity/Name" uyuşmuyor:** `MSIX_IDENTITY_NAME` secret'ı Product identity sayfasındakiyle birebir
  aynı olmalı (büyük-küçük harf dahil).
- **Sürüm reddedildi:** son hane 0 olmalı ve her yeni gönderimde sürüm öncekinden büyük olmalı.
