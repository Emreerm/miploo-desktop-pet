# Mac App Store sürümü — ek tasarım

Ana tasarım: `2026-12-06-screen-pet-design.md`. İlgili: `2026-12-07-first-run-tour-design.md`.

## Neden

Depo bugün yalnızca doğrudan dağıtıma (GitHub, Developer ID + notarization) göre kurulu. Kullanıcı Mac App Store'da da yayımlamak istiyor. Mağaza, App Sandbox'ı ve paketteki her çalıştırılabilir dosyanın sandbox'lı olmasını şart koşuyor.

## Ölçülenler (2026-12-08, sandbox'lı deneme uygulaması)

| Uygulamanın kullandığı şey | Sandbox'ta |
|---|---|
| Uzakta olma algısı (`CGEventSource.secondsSinceLastEventType`) | Çalışıyor |
| `SMAppService.mainApp.status` okuma | Çalışıyor |
| Pet klasöründe `flock` ve klasör izleme (`O_EVTONLY`) | Çalışıyor |
| `DistributedNotificationCenter` (userInfo'suz) | Çalışıyor |
| `Application Support` | Kapsayıcıya gidiyor: `~/Library/Containers/<bundle id>/Data/Library/Application Support` |
| Gerçek `~/Library/Application Support/ScreenPet` klasörünü okuma | Reddediliyor |

Ölçülmeyenler: Çöp Kutusu'na taşıma, dosya seçme penceresi, sürükle-bırak, "Girişte Başlat"ı açıp kapama.

## Hedefler

1. Aynı koddan iki sürüm çıkar: bugünkü doğrudan sürüm (değişmez) ve sandbox'lı mağaza sürümü.
2. Mağaza sürümü tek başına tam çalışır: ilk açılış turu, Prompt Kopyala, içe aktarma penceresi, bütün pet davranışları, dil, "Girişte Başlat".
3. Mağazaya yüklenecek imzalı `.pkg` tek komutla üretilir; sertifika yoksa betik neyin eksik olduğunu söyleyip durur.
4. Mağaza kaydı için gereken metinler (açıklama, anahtar kelimeler, gizlilik politikası, inceleme notu) depoda hazır durur, Türkçe ve İngilizce.

## Hedef olmayanlar

- Mağaza sürümünde `screenpet-cli` ve Claude Code skill'i (kullanıcı kararı: "Mağazada skill yok").
- Mevcut petleri kapsayıcıya otomatik taşımak (yayımlanmış sürüm yok; yalnızca depo sahibinin petleri var, bir kez elle kopyalanır).
- Bundle kimliğini ya da iç adları değiştirmek.
- Uygulama içi satın alma, hesap, ağ isteği, analitik.
- App Store Connect'e yükleme ve incelemeye gönderme (depo sahibi yapar).

## Başarısızlık sayılacak durumlar

- Doğrudan sürümün davranışının ya da `scripts/build-app.sh` / `scripts/release.sh` çıktısının değişmesi.
- Mağaza paketinde `screenpet-cli`nin ya da sandbox'sız bir çalıştırılabilir dosyanın bulunması.
- Mağaza sürümünde skill'e ya da komut satırı aracına işaret eden, çalışmayan bir menü öğesi ya da metin.
- Sertifika, sağlama profili ya da parolanın depoya girmesi.
- Doğrulamanın depo sahibinin gerçek kapsayıcısına, pet klasörüne ya da ayarlarına yazması.

## Yaklaşımlar

| Yaklaşım | Durum |
|---|---|
| İki sürüm; mağaza sürümünde skill yok | **Seçildi** (kullanıcı): en az iş, uygulama tek başına yeterli |
| İki sürüm; skill görseli uygulamaya açtırır | Olmadı: kullanıcı istemedi |
| Tek sürüm, araç ortak grup klasörüyle | Olmadı: en çok iş, aracın Terminal'den verilen dosyayı okuyamama sorunu kalır |

## Tasarım

### Paketleme

- `scripts/build-app.sh` bir sürüm seçeneği alır (`EDITION=direct` varsayılan, `EDITION=store`). `store`:
  - pakete yalnızca `ScreenPet` çalıştırılabilirini koyar (`screenpet-cli` yok);
  - `scripts/Miploo-store.entitlements` ile imzalar: `com.apple.security.app-sandbox`, `com.apple.security.files.user-selected.read-only`;
  - `Info.plist`e `ITSAppUsesNonExemptEncryption = false` ekler; `CFBundleVersion` ayrı bir yapı numarasıdır (`BUILD`, tam sayı, varsayılan 1);
  - `PROFILE` verilmişse sağlama profilini `Contents/embedded.provisionprofile` olarak gömer;
  - imza kimliği verilmemişse ad-hoc imzalar (yerel deneme için), verilmişse "Apple Distribution" olmalıdır.
- Yeni `scripts/store-package.sh <sürüm>`: `SIGN_IDENTITY` (Apple Distribution), `INSTALLER_IDENTITY` (Mac Installer Distribution / 3rd Party Mac Developer Installer) ve `PROFILE` ister; mağaza sürümünü kurar, `productbuild` ile imzalı `dist/Miploo-<sürüm>.pkg` üretir, paketi doğrular. Yükleme yapmaz.
- Doğrulama için `BUNDLE_ID` ortam değişkeni bundle kimliğini geçersiz kılabilir (yalnızca yerel deneme; kapsayıcı gerçek olandan ayrı olsun diye).

### Uygulama

- Kod tek kalır; sandbox yalnızca imza yetkisidir. Pet klasörü kendiliğinden kapsayıcıya gider.
- Gizlilik bildirimi `PrivacyInfo.xcprivacy` pakete girer: veri toplanmaz, izleme yok; kullanılan "nedeni bildirilmesi gereken" API'ler (UserDefaults, dosya zaman damgası) nedenleriyle yazılır.
- Sandbox'ta farklı davranan bir şey bulunursa (Çöp'e taşıma, dosya seçme, sürükle-bırak) düzeltilir; düzeltme iki sürümde de aynı kodla çalışmalıdır.

### Mağaza metinleri (`docs/app-store/`)

- `listing.md`: ad, alt başlık (30 karakter), tanıtım metni, açıklama, anahtar kelimeler (100 karakter), kategori, yaş derecelendirmesi yanıtları, destek adresi; TR ve EN. "ChatGPT" yalnızca açıklamada, üçüncü taraf bir ürün olarak geçer; ad, alt başlık ve anahtar kelimelerde geçmez.
- `privacy.md`: gizlilik politikası (veri toplanmaz, ağ isteği yok); depo üzerinden bir adresle yayımlanabilir.
- `review-notes.md`: inceleme ekibi için not (uygulama menü çubuğunda yaşar, Dock simgesi yoktur, nasıl denenir, nasıl kapatılır).
- `checklist.md`: depo sahibinin App Store Connect'te yapacakları, sırayla.
- Ekran görüntüleri bu işin dışında; ayrı bir iş olarak ele alınır.

### README

- Kısa bir "Mac App Store sürümü" bölümü: farkları (araç ve skill yok, petler kapsayıcıda durur) ve iki sürümün aynı anda kurulmaması gerektiği.

## Doğrulama

- `swift build` uyarısız, `swift test` tam yeşil.
- `EDITION=store BUNDLE_ID=com.emreerim.ScreenPet.storecheck OUT_DIR=<geçici>` ile ad-hoc kurulum: pakette `screenpet-cli` yok, `codesign -d --entitlements` sandbox'ı gösteriyor, uygulama açılıyor, ilk açılışta örnek pet iniyor (tek pencere görüntüsü), kapsayıcı deneme kimliğinin altında.
- `EDITION` verilmeden kurulum bugünküyle aynı içerikte.
- Elle denenmesi gerekenler (girdi gerektirdiği için ben yapamam) açıkça listelenir: dosya seçme, sürükle-bırak, pet silme (Çöp), "Girişte Başlat".

## Uygulayana bırakılanlar

- Sürüm seçeneğinin betik içindeki yapısı; `Info.plist` anahtarlarının nasıl eklendiği.
- Mağaza metinlerinin tam sözleri (README'nin ve afişin diliyle uyumlu).
