# Mac App Store yayın listesi

Depo sahibinin, Miploo'yu Mac App Store'a göndermek için sırayla yapacakları. Bundle kimliği `com.emreerim.ScreenPet`, görünen ad Miploo. Sertifika, sağlama profili ya da parola depoya girmez.

## Başlamadan önce: depo gizli

Depo bugün gizli (private). Destek adresi (issues sayfası), pazarlama adresi ve GitHub'daki gizlilik politikası depo gizliyken Apple'a ve kullanıcılara açılmaz; Apple çalışan bir destek adresi ister. 6. adımda adresleri yapıştırmadan önce şunlardan birini yap:

- [ ] Depoyu herkese açık (public) yap; ya da
- [ ] Bir destek sayfasını ve gizlilik politikasını başka bir yerde (örneğin herkese açık bir GitHub Pages sitesi) yayımla ve 6. ve 8. adımlarda o adresleri kullan. Bu durumda `privacy.md`'deki iletişim satırını da o destek adresiyle değiştir.
- [ ] Seçilen destek adresinin ve gizlilik politikası adresinin tarayıcıda oturum açmadan açıldığına bak.

**[ELLE]** ile işaretli adımlar, gönderimden önce sandbox'lı mağaza sürümünde elle denenmesi gerekenlerdir.

## 0. Önce: sandbox'lı sürümü elle dene

Gerçek kapsayıcıya dokunmamak için ayrı bir bundle kimliği ve geçici bir klasörle, ad-hoc imzalı kur:

```sh
OUT=$(mktemp -d)
EDITION=store BUNDLE_ID=com.emreerim.ScreenPet.storecheck OUT_DIR="$OUT" scripts/build-app.sh
```

Doğrudan sürüm (GitHub'daki Miploo) açıksa önce onu kapat (pati menüsü > *Miploo'dan Çık*); iki kopya aynı anda çalışmaz. Sonra `$OUT/Miploo.app`'i aç ve şunları dene:

- [ ] **[ELLE]** İlk açılış: Boncuk iner, tur başlar; *Turu Atla* ve *Tanıtım Turu* çalışır.
- [ ] **[ELLE]** *Prompt Kopyala*: prompt panoya gelir (bir metin düzenleyiciye yapıştırarak bak).
- [ ] **[ELLE]** *Sprite Sayfası İçe Aktar…* > dosya seçme penceresiyle bir sprite sayfası seç (örnek: `Tests/ScreenPetCoreTests/Fixtures/sample-grid8.png`), kaydet.
- [ ] **[ELLE]** Aynı görseli Finder'dan pencereye sürükleyip bırak, kaydet.
- [ ] **[ELLE]** Bir peti sil (çöp kutusu simgesi): dosyalar Çöp Sepeti'ne gider, Çöp'ten geri koyunca pet geri gelir.
- [ ] **[ELLE]** *Girişte Başlat*'ı aç, oturumu kapatıp aç, Miploo açılıyor mu bak; sonra kapat. (Deneme kimliğiyle açılan giriş öğesini iş bitince *Sistem Ayarları > Genel > Giriş Öğeleri ve Uzantılar*'dan da kaldır.)
- [ ] **[ELLE]** Okşama, kaldırıp bırakma, uzaktayken uyuma, iki pet selamlaşması, dil değiştirme.

İş bitince deneme kapsayıcısını sil: `~/Library/Containers/com.emreerim.ScreenPet.storecheck` ve `$OUT` klasörü.

Bir şey sandbox'ta farklı davranırsa gönderimden önce düzeltilmelidir.

## 1. Apple Developer Program üyeliği

- [ ] https://developer.apple.com/programs/ adresinden üye ol (yıllık ücretli). Üyelik onaylanana kadar sonraki adımlar açılmaz.

## 2. Bundle kimliğini kaydet

- [ ] Developer hesabı > *Certificates, Identifiers & Profiles* > *Identifiers* > **+** > *App IDs* > *App*.
- [ ] Platform macOS, *Explicit*, Bundle ID `com.emreerim.ScreenPet`, açıklama "Miploo". Ek yetenek (capability) seçme.

## 3. İki sertifikayı oluştur

Mac'te *Anahtar Zinciri Erişimi* ile bir CSR (Certificate Signing Request) üret, sonra *Certificates* > **+** ile:

- [ ] **Apple Distribution**: uygulamayı imzalar. Anahtar zincirinde "Apple Distribution: …" olarak görünür.
- [ ] **Mac Installer Distribution**: `.pkg`'yi imzalar. Anahtar zincirinde "3rd Party Mac Developer Installer: …" olarak görünür.

İkisini indirip çift tıklayarak kur, sonra kontrol et:

```sh
security find-identity -v -p codesigning     # Apple Distribution
security find-identity -v                    # 3rd Party Mac Developer Installer da listelenmeli
```

## 4. Sağlama profili

- [ ] *Profiles* > **+** > *Distribution* > *Mac App Store Connect*, App ID `com.emreerim.ScreenPet`, sertifika Apple Distribution.
- [ ] İndir ve depo dışında bir yerde tut (örneğin `~/Documents/Miploo/Miploo_AppStore.provisionprofile`). Depoya koyma.

## 5. App Store Connect kaydı ve ad

- [ ] https://appstoreconnect.apple.com > *Apps* > **+** > *New App*.
- [ ] Platform macOS, ad **Miploo**, birincil dil English (U.S.), Bundle ID `com.emreerim.ScreenPet`, SKU (örneğin `miploo-mac`).
- [ ] Ad başkası tarafından alınmışsa burada anlaşılır; o durumda `docs/app-store/listing.md` güncellenmeli.
- [ ] *Localizations*'a Türkçe ekle.

## 6. Mağaza metinlerini yapıştır

`docs/app-store/listing.md`'den, İngilizce ve Türkçe sayfalara ayrı ayrı:

- [ ] Ad, alt başlık, tanıtım metni, açıklama, anahtar kelimeler.
- [ ] Destek adresi `https://github.com/Emreerm/screen-pet-skill/issues`, pazarlama adresi `https://github.com/Emreerm/screen-pet-skill`.
- [ ] Kategori: Entertainment. Telif: `Copyright © 2026 Emre Erim`.
- [ ] Yaş derecelendirmesi: bütün sorular None / No (liste `listing.md`'de).
- [ ] Fiyat ve bulunabilirlik: fiyatı ve ülkeleri seç.
- [ ] *App Review Information*: `docs/app-store/review-notes.md`'deki notu yapıştır; *Sign-in required* kapalı. Apple'ın istediği iletişim bilgileri (ad, telefon, e-posta) yalnızca bu forma yazılır, depoya yazılmaz.

## 7. Gizlilik yanıtları

- [ ] *App Privacy* > *Get Started* > "Do you or your third-party partners collect data from this app?" > **No** → sonuç **Data Not Collected**.

## 8. Gizlilik politikasını yayımla

- [ ] `docs/app-store/privacy.md`'yi herkesin açabileceği bir adreste yayımla. Depo herkese açıksa dosyanın GitHub adresi yeter: `https://github.com/Emreerm/screen-pet-skill/blob/main/docs/app-store/privacy.md`. Depo gizliyse bu adres açılmaz; GitHub Pages ya da başka bir sayfa kullan.
- [ ] Adresi App Store Connect'te *Privacy Policy URL* alanına yaz ve tarayıcıda oturum açmadan açılıyor mu bak.

## 9. Paketi üret

Önce her şeyi commit edip push et; betik temiz ve push'lanmış bir ağaç ister, `swift build` ve `swift test` çalıştırır.

```sh
SIGN_IDENTITY="Apple Distribution: …" \
INSTALLER_IDENTITY="3rd Party Mac Developer Installer: …" \
PROFILE=~/Documents/Miploo/Miploo_AppStore.provisionprofile \
BUILD=1 \
scripts/store-package.sh 0.1.0
```

- [ ] Sonuç: imzalı `dist/Miploo-0.1.0.pkg`. Betik hiçbir şey yüklemez.
- [ ] Her yeni yüklemede `BUILD`'i bir artır (aynı sürüm numarasıyla ikinci yükleme için de). Yeni sürümde sürüm numarasını değiştir.

## 10. Transporter ile yükle

- [ ] Mac App Store'dan **Transporter**'ı kur, Apple hesabınla giriş yap.
- [ ] `dist/Miploo-0.1.0.pkg`'yi pencereye sürükle, *Deliver*.
- [ ] İşlenmesi birkaç dakika sürer; sonra App Store Connect'te sürümün *Build* bölümünden bu yapıyı seç. Şifreleme sorusu çıkmamalı (`ITSAppUsesNonExemptEncryption = false`).

## 11. Ekran görüntüleri (ayrı iş)

- [ ] En az bir, en çok on görüntü, 16:10 oranında şu boyutlardan biriyle: **1280×800**, **1440×900**, **2560×1600**, **2880×1800**.
- [ ] Bu iş bu listenin dışında, ayrı olarak hazırlanır; İngilizce ve Türkçe sayfalar için ayrı görüntüler yüklenebilir.

## 12. İncelemeye gönder

- [ ] Bütün alanlar dolu mu, yapı seçili mi, gizlilik ve yaş yanıtları kaydedildi mi bak.
- [ ] *Add for Review* > *Submit for Review*.
- [ ] Ret gelirse nedenini `review-notes.md` ve bu listeye işle.
