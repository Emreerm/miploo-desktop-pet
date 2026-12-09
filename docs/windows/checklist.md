# Miploo Windows: ilk deneme listesi

Bu liste deneme sürümleri içindir. Bu sürümde örnek pet Boncuk vardır: yürür, sevilir, kaldırılıp bırakılır,
balonla konuşur, başka bir petle karşılaşınca selamlaşır, sen uzaklaşınca uyur, dönünce karşılar ve tam ekran
uygulamalarda gizlenir. Pati simgesinin tam menüsü, ayarlar, kendi petini
içe aktarma ve tur henüz yoktur.

## İndirme ve çalıştırma

1. GitHub'da repoyu aç, **Actions** sekmesine gir, soldan **Windows edition** iş akışını seç.
2. En üstteki yeşil tikli çalıştırmayı aç. Sayfanın altındaki **Artifacts** bölümünden indir:
   - Intel ya da AMD işlemcili bilgisayar: `Miploo-windows-x64`
   - ARM işlemcili bilgisayar (ör. Snapdragon): `Miploo-windows-arm64`
3. İnen zip'e sağ tıkla, **Özellikler**'i aç, altta **Engellemeyi kaldır** kutusu varsa işaretle, **Tamam** de.
4. Zip'i bir klasöre çıkar (ör. Masaüstü'nde `Miploo`). Zip'in içinden çalıştırma.
5. `Miploo.exe`'ye çift tıkla. "Windows kişisel bilgisayarınızı korudu" uyarısı çıkarsa **Ek bilgi**, sonra
   **Yine de çalıştır**. Bu sürüm imzasız olduğu için çıkar; mağaza sürümünde çıkmaz.

Bilmen gerekenler:

- Pencere açılmaz. Pet görev çubuğunun üstünde belirir, saatin yanında bir pati simgesi olur. Simge
  görünmüyorsa saatin solundaki ok (^) işaretinin arkasındadır.
- Çıkmak için pati simgesine sağ tıkla, **Miploo’dan Çık**.
- Veriler: `%LOCALAPPDATA%\Miploo` (Gezgin'in adres çubuğuna aynen yaz). Kayıt dosyası: bu klasördeki
  `miploo.log`.
- Kaldırmak için: uygulamadan çık, çıkardığın klasörü ve `%LOCALAPPDATA%\Miploo` klasörünü sil.

## Kontrol listesi

Her madde için "tamam" ya da ne gördüğünü yaz. Sorunlu maddelerde, mümkünse yalnızca petin çevresini gösteren
bir ekran görüntüsü ekle.

| # | Bak | Doğru | Yanlış neye benzer |
|---|---|---|---|
| 1 | Uygulamayı aç | Birkaç saniye içinde Boncuk görev çubuğunun üstünde belirir | Hiçbir şey çıkmaz; ya da pati simgesi var ama pet yok |
| 2 | Petin arka planı | Saydam: arkasındaki pencere ya da masaüstü görünür | Petin çevresinde siyah ya da beyaz bir kutu |
| 3 | Pikseller | Keskin, kare pikseller | Bulanık ya da yumuşatılmış kenarlar |
| 4 | Ayaklar | Görev çubuğunun tam üst kenarında durur | Görev çubuğunun üstüne biner ya da arada boşluk kalır |
| 5 | Yürüme | Akıcı yürür, kenara gelince döner, ara sıra durur, oturur, uyur | Takılarak ilerler, ekrandan çıkar, hiç kıpırdamaz |
| 6 | Hareket değişimi | Yürümeden oturmaya geçerken yerinde kalır | Bir an için zıplar ya da yanlış boyutta görünür |
| 7 | Petin yanına tıkla | Tıklama arkadaki pencereye geçer | Tıklama yutulur, arkadaki pencere tepki vermez |
| 8 | Bir pencerede yazarken pete tıkla | Yazdığın pencere etkin kalır | Yazma odağı kaybolur |
| 9 | Alt+Tab ve görev çubuğu | Miploo listede ve görev çubuğunda yoktur | Miploo ayrı bir pencere olarak görünür |
| 10 | İmleci petin üstünde beklet | Yarım saniye sonra sevilme hareketi başlar, imleç gidince biter | Tepki vermez ya da hiç bitmez |
| 11 | Peti sol tuşla tutup yukarı kaldır, bırak | İmleci izler, bırakınca düşer, kısa bir süre sonra yürümeye devam eder | İmlecin gerisinde kalır, bırakınca havada kalır ya da imlece yapışık kalır |
| 12 | Sürüklerken Alt+Tab yap | Pet bırakılır ve düşer | Pet imlece yapışık kalır |
| 13 | Pete sağ tıkla | Hiçbir şey olmaz | Pet sürüklenir ya da menü açılır |
| 14 | Uygulamayı ikinci kez aç | İkinci kopya açılmaz, tek pet kalır | İki Boncuk görünür |
| 15 | Pati simgesinden çık | Pet ve simge hemen kaybolur | Simge imleci üstüne getirene kadar kalır; pet ekranda kalır |
| 16 | Çıkıp yeniden aç | Boncuk yeniden gelir, ikinci bir Boncuk eklenmez | İki Boncuk |

Varsa şunları da dene:

| # | Bak | Doğru | Yanlış neye benzer |
|---|---|---|---|
| 17 | Ekran ölçeği %125 ya da %150 (Ayarlar, Sistem, Ekran) | 2, 3 ve 4. maddeler aynı kalır | Bulanıklık, ayaklarda 1 piksel kayma |
| 18 | Görev çubuğunu otomatik gizle | Pet ekranın alt kenarında yürür | Havada kalır ya da ekranın altına iner |
| 19 | İkinci ekran | Pet ana ekranda yürür; ikinci ekrana sürüklenince boyutu değişmez | Boyutu değişir, tutma noktası kayar |
| 20 | Dokunmatik ekran ya da kalem | Parmakla tutup sürükleyebilirsin | Sürükleme hemen kesilir |

## Konuşma balonları

Pet kendiliğinden arada bir konuşur; seversen ya da kaldırıp bırakırsan hemen tepki verir. Beklemeden görmek
için çıkardığın klasörde adres çubuğuna `cmd` yazıp Enter'a bas, sonra:

```
Miploo.exe --demo-speech "Merhaba!"
```

| # | Bak | Doğru | Yanlış neye benzer |
|---|---|---|---|
| 21 | Balondaki yazı | Keskin, okunaklı; ç, ğ, ş, ı, İ, ö, ü doğru | Bulanık, eksik ya da yanlış harf |
| 22 | Balonun yeri | Petin hemen üstünde, kuyruğu pete bakar | Petten uzak, petin üstüne biner ya da petin arkasında kalır |
| 23 | Pet ekran kenarındayken | Balon ekranın içinde kalır | Balonun bir kısmı ekran dışında |
| 24 | Balona tıkla | Tıklama arkadaki pencereye geçer | Tıklama yutulur |
| 25 | Balonun çevresi | Saydam | Siyah, beyaz ya da pembe kutu ya da kenar |
| 26 | Balon belirirken ve yazı uzarken | Yumuşak, yerinde | Sıçrama, titreme, bir an eski yazı |
| 27 | Pet yürürken konuşursa | Balon petle birlikte gider | Geride kalır ya da zıplar |

## Selamlaşma

İki pet gerekir. İçe aktarma penceresi henüz olmadığı için deneme seçeneği kullan. Önce çalışan Miploo'dan
çık, sonra:

```
Miploo.exe --root C:\MiplooDeneme --demo-pets 2 --demo-meet
```

Bu komut ayrı bir klasör kullanır, kendi pet klasörüne dokunmaz. İki pet karşı karşıya başlar; buluşmaları
birkaç dakika sürebilir, çünkü arada oturup uyuyabilirler. Denemeden sonra `C:\MiplooDeneme` klasörünü
silebilirsin.

| # | Bak | Doğru | Yanlış neye benzer |
|---|---|---|---|
| 28 | İki pet yaklaşınca | Dururlar, birbirine dönerler | Birbirinin içinden geçer, yanlış yöne bakar |
| 29 | Selam | Biri konuşur, diğeri yanıt verir; aynı anda tek balon | İki balon üst üste, hiç balon yok |
| 30 | Sonra | Ayrılıp yürümeye devam ederler | Yerlerinde donup kalırlar |
| 31 | Selamlaşırken birini sürükle | Selamlaşma biter, diğeri yürümeye devam eder | Diğeri donup kalır, balon asılı kalır |

## Uzakta ve geri geldin

5 dakika klavye ve fareye dokunmazsan petler uyur; dönünce imlece en yakın pet seni karşılar. Beklemeden
görmek için (4. saniyede uzakta, 15. saniyede geri gelmiş sayar):

```
Miploo.exe --demo-away 4 --demo-back 15
```

| # | Bak | Doğru | Yanlış neye benzer |
|---|---|---|---|
| 32 | 5 dakika dokunma | Petler uykuya geçer | Yürümeye ve konuşmaya devam ederler |
| 33 | Fareyi oynat | Uyanırlar, tek bir pet "hoş geldin" der | Hiç selam yok, ya da birden fazla pet aynı anda konuşur |
| 34 | Bilgisayarı kilitle (Win+L), bir dakika bekle, aç | Selam masaüstü göründükten sonra gelir | Selam yok, ya da kilit ekranındayken söylenmiş (dönünce balon yok) |
| 35 | Yönetici izni penceresi (UAC) açıp kapat | Petler etkilenmez | Petler uyur ve seni karşılar |
| 36 | Bilgisayarı uyut, uyandır | Tek selam, petler yerinde | Petler sıçrar, art arda konuşurlar |

## Tam ekran uygulamalar

Öndeki uygulama ana ekranı tamamen kaplıyorsa petler ve balonlar gizlenir, kapanınca bir iki saniye içinde
aynı yerde geri gelir.

| # | Bak | Doğru | Yanlış neye benzer |
|---|---|---|---|
| 37 | Tarayıcıda bir videoyu tam ekran yap | Petler bir iki saniye içinde gizlenir | Videonun üstünde kalırlar |
| 38 | Tam ekrandan çık | Aynı yerde, aynı hâlde geri gelirler | Gelmezler, yer değiştirmiş ya da art arda konuşur hâlde gelirler |
| 39 | Tarayıcıda F11, bir oyun, bir sunum (varsa) | 37 ve 38 ile aynı | Üstte kalırlar ya da geri gelmezler |
| 40 | Pencereyi ekranı kaplayacak şekilde büyüt (tam ekran değil) | Petler görünür kalır | Petler kaybolur |
| 41 | Alt+Tab, Başlat menüsü, Win+Tab, Win+Shift+S | Petler görünür kalır | Bir an kaybolup geri gelirler |
| 42 | Görev çubuğunu otomatik gizle, sonra 40 ve 41'i yinele | Petler görünür kalır | Petler kaybolur |
| 43 | İkinci ekranda tam ekran video (varsa) | Ana ekrandaki petler görünür kalır | Petler kaybolur |
| 45 | Tam ekran video ya da oyun öndeyken Win+L, 30 saniye bekle, kilidi aç | Petler görünmez; selam ancak tam ekrandan çıkınca, bir kez gelir | Kilidi açınca selam videonun üstünde görünüp kesilir |
| 44 | Gündelik kullanım | Petler hiç nedensiz kaybolmaz | Belirli bir programı açınca kaybolurlar |

44. madde en önemlisi. 45. madde için `0b85f98` ve sonrası bir sürüm gerekir; tam düzeltme `711e74c` sürümündedir. Petler nedensiz kaybolursa hangi program öndeyken olduğunu yaz ve `miploo.log`
dosyasını gönder; kayıtta "full screen: pets hidden" satırı nedeni gösterir (program dosya adı ve pencere
türü yazılır, pencere başlığı yazılmaz).

## Pati menüsü

Saat yanındaki pati ikonuna sol ya da sağ tıkla; ikisi de aynı menüyü açar.

| # | Bak | Doğru | Yanlış neye benzer |
|---|---|---|---|
| 46 | Patiye sağ tıkla | Menü açılır: Prompt Kopyala, Pet Boyutu, Konuşma Balonları, Language / Dil, Peti Gizle, Windows ile Başlat, Miploo’dan Çık | Menü açılmaz ya da yalnızca "Çık" görünür |
| 46a | Patiye **sol** tıkla; sonra Esc'ye bas, yeniden aç, başka bir yere tıkla, yeniden aç, patiye bir daha tıkla | Menü imlecin yanında, ekranın içinde açılır; Esc, dışarı tıklama ve ikinci tık kapatır; ok tuşları ve Enter çalışır | Menü açılmaz, ekran dışına taşar, kapanmaz ya da görev çubuğunda yeni bir simge belirir |
| 47 | Pet Boyutu › Küçük, sonra Büyük | Pet hemen küçülür ve büyür, ayakları yerde kalır | Değişmez ya da havada kalır |
| 47a | Pet konuşurken Pet Boyutu › Küçük, sonra Büyük | Balon, yazısı ve kuyruğu petle birlikte küçülür ve büyür; açık balon aynı yazıyla hemen yeni boyuta geçer, keskin kalır; Orta eskisiyle aynıdır | Balon hep aynı boyutta kalır, bulanıklaşır ya da kuyruk petten kayar |
| 48 | Konuşma Balonları tikini kaldır | Görünen balon hemen kapanır, yenisi çıkmaz | Balonlar sürer |
| 49 | Language / Dil › English, sonra Türkçe | Menü ve sonraki balonlar o dile geçer | Menü eski dilde kalır |
| 50 | Peti Gizle, sonra Peti Göster | Pet kaybolur ve aynı yerde geri gelir | Geri gelmez |
| 51 | Prompt Kopyala › Yürüme, sonra Not Defteri'ne yapıştır | Uzun bir İngilizce metin yapışır; pati ikonu bir saniye onay işaretine döner | Hiçbir şey yapışmaz |
| 52 | Windows ile Başlat'ı işaretle, oturumu kapatıp aç | Miploo kendiliğinden başlar | Başlamaz |
| 53 | Windows ile Başlat tikini kaldır, oturumu kapatıp aç | Miploo başlamaz | Başlar |
| 54 | Uygulamayı kapatıp aç | Boyut, dil ve balon seçimlerin hatırlanır | Varsayılana döner |


## Pet klasörü

Pet klasörü `%LOCALAPPDATA%\Miploo\pets` altındadır (`--root` verdiysen o klasörün altında).

| # | Bak | Doğru | Yanlış neye benzer |
|---|---|---|---|
| 55 | Uygulama açıkken bir pet klasörünü Dosya Gezgini'nde sil | Pet birkaç saniye içinde ekrandan kaybolur, diğerleri sürer | Ekranda kalır ya da uygulama kapanır |
| 56 | Geri Dönüşüm Kutusu'ndan geri yükle | Pet birkaç saniye içinde geri gelir | Yeniden başlatmadan gelmez |

## İçe aktarma

Pati menüsünden "Sprite Sayfası İçe Aktar…" seç. Denemek için elinde ChatGPT'den aldığın bir sprite sayfası
(macenta ya da saydam arka planlı PNG) ve sıradan bir fotoğraf olsun.

| # | Bak | Doğru | Yanlış neye benzer |
|---|---|---|---|
| 57 | Pencereyi aç | Üstte pet şeridi, seçili pet çerçeveli; ortada bırakma alanı ve "Dosya Seç…" | Pencere açılmaz, boş gelir ya da ekrana sığmaz |
| 58 | "Dosya Seç…" ile bir yürüme sayfası seç | Kısa bir "Arka plan kaldırılıyor, kareler bulunuyor…", sonra "8 kare bulundu" ve kareler tek tek görünür | Kareler çıkmaz, bulanık görünür ya da pencere donar |
| 59 | Aynı dosyayı Dosya Gezgini'nden pencereye sürükleyip bırak | Aynı sonuç | Bırakma kabul edilmez |
| 60 | Bir fotoğraf bırak | Turuncu bir neden yazısı çıkar, pencere kullanılır kalır | Uygulama kapanır ya da pencere kilitlenir |
| 61 | Bir kareye tıkla | Kare soluklaşır ve üstü çizilir; altta "Animasyonda 7 / 8 kare" yazar; önizleme o kare olmadan oynar | Değişmez |
| 62 | Yürümeyi kaydet, sonra başka bir hareket (ör. oturma) yükle ve boyut kaydırıcısını oynat | Önizlemede pet büyür ve küçülür, soluk yürüme karesi yanında durur; "Önerilen"e tıklayınca geri döner | Önizleme oynamaz ya da kaydırıcı yokken takılır |
| 63 | "Kaydet"e bas | Pet ekranda hemen yeni hareketle görünür; pencerede "Kaydedildi." satırı çıkar | Yeniden başlatmadan görünmez |
| 64 | Sekiz satırlı (tüm hareketler) bir sayfa yükle | Her satır bir hareket kutusu olarak listelenir; kullanılamayan satır turuncu "Kaydedilmez" yazar; Kaydet diğerlerini kaydeder | Tek satır gibi işlenir ya da hiçbiri kaydedilmez |
| 65 | "Yeni Pet"e bas, ad yaz, Enter'a bas; sonra ada tıklayıp Esc'ye bas | Yeni pet şeride eklenir, ad kaydedilir; Esc eski adı geri getirir | Ad kaybolur ya da boş ada izin verir |
| 66 | Bir peti sil ve soruyu onayla; sonra Geri Dönüşüm Kutusu'na bak | Önce adıyla sorar; pet ekrandan ve şeritten kalkar; klasörü Geri Dönüşüm Kutusu'ndadır ve geri yüklenince pet döner | Sormadan siler ya da klasör kalıcı silinir |
| 67 | Bir sayfa yükle, kaydetmeden: başka pete tıkla, "Başka Dosya Seç…"e bas, pencereyi kapat | Her birinde soru çıkar; "Vazgeç" seçili gelir, Enter ve Esc işi korur | Sormadan işi atar |
| 68 | Kaydetmeden pati menüsünden "Miploo’dan Çık" | Pencere öne gelir ve sorar; Vazgeç uygulamayı açık tutar | Sormadan kapanır |
| 69 | Pencere açıkken seçili petin klasörünü Dosya Gezgini'nde sil | Şerit başka pete geçer, altta petin kaldırıldığı yazar | Pencere eski peti göstermeyi sürdürür ya da kapanır |
| 70 | Ekran ölçeğini %150 yap (Ayarlar › Ekran) ve pencereyi yeniden aç | Pencere ekrana sığar, yazılar kesilmez, kareler keskin kalır | Alt kısım (Kaydet) ekran dışında kalır |

## Tanıtım turu

İlk açılışı görmek için boş bir klasörle başlat: çıkardığın klasörde adres çubuğuna `cmd` yazıp Enter'a bas,
sonra `Miploo.exe --root C:\miploo-deneme` yaz (klasör yoksa oluşturulur; kendi petlerine dokunmaz).

| # | Bak | Doğru | Yanlış neye benzer |
|---|---|---|---|
| 71 | Boş klasörle ilk açılış | Boncuk ekrana gelir, balonla sırayla "beni sev / kaldır / bırak / yukarı bak" der; sen yapınca sevinir, yapmazsan bir süre sonra kendisi geçer. Sonunda saat köşesinde "Kendi petini yap" kartı açılır: üç adım, üç düğme | Pet gelmez, balon çıkmaz, kart hiç açılmaz ya da ekran dışında kalır |
| 72 | Karta bak | Piksel çerçeve ve yazılar keskin; kartın kuyruğu görev çubuğuna bakar; köşelerdeki saydam yerler arkadaki pencereyi gösterir | Bulanık, siyah köşeli ya da görev çubuğunun üstüne binmiş |
| 73 | Kartta "Prompt Kopyala"ya bas, Not Defteri'ne yapıştır | Düğme yaklaşık 1,5 saniye "Kopyalandı" yazar, sonra eski adına döner; uzun İngilizce prompt yapışır | Yapışmaz ya da "Kopyalandı"da kalır |
| 74 | "İçe Aktar…"a bas | İçe aktarma penceresi açılır, kart kapanır | Kart açık kalır ya da pencere gelmez |
| 75 | Tur sürerken pati menüsünü aç | En üstte "Turu Atla" var; aşağıdaki "Tanıtım Turu" gri | Menü değişmez |
| 76 | "Turu Atla"ya ya da kartta "Bitir"e bas (kart tıklandıktan sonra Esc ya da Enter da olur); uygulamayı kapatıp aynı klasörle aç | Balon ve kart kapanır; menüde "Turu Atla" kaybolur; yeniden açınca tur kendiliğinden başlamaz | Her açılışta yeniden çıkar |
| 76b | Menüden "Tanıtım Turu"na bas | Tur baştan başlar (petler gizliyse önce gösterilir); Konuşma Balonları kapalıysa sadece kart açılır | Hiçbir şey olmaz |
| 77 | Tur sürerken (balon varken) tam ekran bir video aç, bir dakika bekle, çık | Tam ekranda petler ve balon görünmez, tur beklemede kalır (süre işlemez); çıkınca aynı adım yeniden gelir. Kart açıksa video üstünde açık kalır; "Bitir" yine çalışır | Tur kendiliğinden biter ya da çıkınca balon gelmez |
| 77b | Tur sürerken bilgisayarı birkaç dakika kilitle (Win+L), sonra aç | Tur o sırada ilerlemez; dönünce aynı adım yeniden gelir | Dönünce tur bitmiş olur |
| 78 | Görev çubuğunu sırayla alta, üste, sola, sağa al (Görev çubuğu ayarları; Windows 11'de yalnız alt olur, o zaman alt + otomatik gizle); her seferinde menüden turu yeniden aç | Kart ekranın içinde, saat/pati köşesinde açılır; kuyruğu görev çubuğuna bakar (altta aşağı, üstte yukarı, solda sola, sağda sağa) | Kart görev çubuğunun üstüne biner, ekrandan taşar ya da kuyruğu ters yöne bakar |
| 78b | Ekran ölçeğini %125, %150, %200 yap; turu menüden aç | Kart keskin (bulanık değil), aynı köşede, yazılar taşmıyor | Bulanık, kesik yazı ya da ekran dışı |

Kart pati ikonunun tam altında değil, her zaman saat köşesinde açılır; ikon ok (^) işaretinin arkasındaysa da böyledir.

## Paketli sürüm

Store'a gidecek MSIX paketinin denemesi. Windows 11 ve yönetici hesabı gerekir. Kurma ve kaldırma adımları
`docs/microsoft-store/submission.md`'deki 5. adımdadır: **Run workflow**'da "placeholder" işaretli çalıştır,
`Miploo-windows-x64-msix-unsigned-placeholder`'ı (ARM'de `arm64`) indir, zip sürümünden çık, yönetici PowerShell'de
`Add-AppxPackage -Path <dosya> -AllowUnsigned` ile kur. Adında `PLACEHOLDER` geçen bu dosya yalnızca deneme içindir,
Store'a asla yüklenmez.

Bilmen gerekenler:

- Paketli kopyanın verileri kendi klasöründedir: `%LOCALAPPDATA%\Packages\<paket aile adı>\LocalState` (deneme
  paketinde klasör adı `Miploo.Placeholder_` ile başlar; Store'dan kurulunca Store kimliğiyle). Pet klasörü,
  `settings.json` ve `miploo.log` oradadır. Zip kopyasının `%LOCALAPPDATA%\Miploo` klasörüne dokunmaz; zip kopyasında
  yaptığın petler paketli kopyada görünmez ve otomatik taşınmaz: yeniden içe aktar, ya da iki kopya da kapalıyken
  `%LOCALAPPDATA%\Miploo` içindeki `pets` klasörünü ve `pets.json` dosyasını bu klasöre elle kopyala.
- Paketli kopyada "Windows ile Başlat" Windows'un başlangıç görevidir; Ayarlar › Uygulamalar › Başlangıç'ta da
  görünür. Zip kopyasınınki ayrı bir kayıttır (Run anahtarı). Paketli kopyaya geçerken zip kopyasında Windows ile
  Başlat'ı kapat ya da zip kopyasını sil; ikisi de açıksa her açılışta hangisinin başlayacağı belli olmaz ve petler
  kopyadan kopyaya değişir (88. madde).

| # | Bak | Doğru | Yanlış neye benzer |
|---|---|---|---|
| 79 | Deneme paketini kur (submission.md 5. adım: Windows 11, yönetici PowerShell, `Add-AppxPackage … -AllowUnsigned`) | Komut hatasız biter, Miploo Başlat menüsüne gelir | "imzasız", "yayımcı", "sideload" ya da "bağımlılık" hatası (sideload hatasında Geliştirici Modu'nu açıp yeniden dene) |
| 80 | Başlat menüsünde "Miploo" ara ve aç | Mor kare içinde kedi simgesi, adı "Miploo"; birkaç saniye içinde Boncuk görev çubuğunun üstüne gelir | Boş ya da beyaz simge, farklı ad, pet gelmez |
| 81 | Başlat'ta Miploo'yu sabitle, görev çubuğunda ara | Simge keskin, arkasında renkli bir kutu yok | Bulanık simge ya da simgenin arkasında düz renkli plaka |
| 82 | Saatin yanına bak | Tek bir pati simgesi | İki pati simgesi |
| 83 | `%LOCALAPPDATA%\Packages\Miploo.Placeholder_…\LocalState` klasörünü Gezgin'de aç | Klasör görünür; `pets` klasörü, `settings.json` ve `miploo.log` burada; pet boyutunu değiştirince `settings.json` güncellenir; zip kopyasının petleri burada yok | Klasör boş ya da yok; dosyalar `%LOCALAPPDATA%\Miploo`'da çıkar |
| 83b | İki kopya da kapalıyken `%LOCALAPPDATA%\Miploo` içindeki `pets` klasörünü ve `pets.json`'ı LocalState'e kopyala, paketli Miploo'yu aç | Zip kopyasının petleri paketli kopyada görünür | Petler gelmez ya da uygulama açılmaz |
| 84 | Pati menüsünden Windows ile Başlat'ı işaretle, oturumu kapatıp aç; sonra menüden kapat | Miploo kendiliğinden başlar; Ayarlar › Uygulamalar › Başlangıç'ta Miploo açık görünür. Menüden kapatınca orada da kapanır | Başlamaz, Ayarlar'da kapalı görünür ya da menüden kapatınca Ayarlar'da açık kalır |
| 85 | Ayarlar › Uygulamalar › Başlangıç'ta (ya da Görev Yöneticisi › Başlangıç uygulamaları'nda) Miploo'yu kapat, sonra pati menüsünü aç | Windows ile Başlat işaretsiz ve gri; tıklanamaz. Oturumu kapatıp açınca Miploo başlamaz | Menüde işaretli görünür ya da tıklanınca açık gibi davranır |
| 86 | Ayarlar › Uygulamalar › Başlangıç'ta Miploo'yu yeniden aç, sonra pati menüsünü aç | Windows ile Başlat işaretli ve yeniden kullanılabilir; işaret yalnızca oradan açılınca geri gelir | Gri kalır |
| 87 | Zip kopyası açıkken paketli Miploo'yu Başlat'tan aç; sonra ikisinden de çık ve tersini dene (bu yalnız gerçek Windows'ta denenebilir) | İkinci kopya sessizce kapanır: saatin yanında tek pati simgesi, petler iki katına çıkmaz | İki pati simgesi, iki Boncuk |
| 88 | Zip kopyasında da Windows ile Başlat'ı aç (ikisi de açık), oturumu birkaç kez kapatıp aç; her seferinde hangi kopyanın çalıştığına bak (paketli kopyanın petleri mi, zip kopyasınınkiler mi; Görev Yöneticisi › Ayrıntılar'da `Miploo.exe`'ye sağ tık › Dosya konumunu aç: `WindowsApps` altındaysa paketli). Sonra zip kopyasında Windows ile Başlat'ı kapat, yine oturumu kapatıp aç | İkisi açıkken her açılışta tek pati simgesi olur, ama çalışan kopya değişebilir ve petler onunla değişir: bu beklenen ama istenmeyen durumdur, yazıp bildir. Zip kopyasında kapatınca her açılışta paketli kopya, kendi petleriyle başlar; iki menü de kendi işaretini doğru gösterir, birinde kapatmak ötekini değiştirmez | İki pati simgesi; zip kopyasında kapattıktan sonra hâlâ zip kopyası başlıyor; birinde kapatınca öteki de kapanıyor |
| 89 | Paketli kopyada içe aktarma penceresinden bir peti sil | Pet Geri Dönüşüm Kutusu'na gider; geri yükleyince geri gelir | Kalıcı silinir ya da hata verir |
| 90 | Paketli Miploo'yu kaldır (yönetici PowerShell'de `Get-AppxPackage -AllUsers Miploo.Placeholder \| Remove-AppxPackage -AllUsers`; Store kopyasında Başlat'ta sağ tık › Kaldır) | Başlat menüsünden kalkar, `Packages` altındaki klasörü silinir, oturum açılışında artık başlamaz; `%LOCALAPPDATA%\Miploo` (zip kopyasının verileri) yerinde kalır | Kalıntı klasör, açılışta hata, zip kopyasının petleri silinmiş |
| 91 | Daha yüksek sürümlü bir paket çıktığında: önce bir pet ekle ve ayarları değiştir, sonra yeni paketi aynı komutla kur | Petler ve ayarlar aynen kalır | Boncuk'a ve varsayılan ayarlara döner |

## Bilinen eksikler

- Kenarlıksız tam ekran uygulamalarda petler yaklaşık bir saniye geç gizlenir.
- Windows 11 yeni simgeleri çoğu zaman ok (^) işaretinin arkasına koyar.
- Kaydedilmemiş bir içe aktarma varken Windows oturumu kapatılırsa uygulama sormadan kapanır.

## Sorun çıkarsa

1. Uygulamadan çık.
2. `%LOCALAPPDATA%\Miploo\miploo.log` dosyasını kopyala.
3. 2., 7., 24. ya da 25. madde yanlışsa şunu da dene. Çıkardığın klasörde adres çubuğuna `cmd` yazıp Enter'a bas, sonra:

   ```
   Miploo.exe --window-mode region
   ```

   Olmazsa çıkıp şunu dene:

   ```
   Miploo.exe --window-mode plain
   ```

   Her denemeden sonra `miploo.log` dosyasını ayrı bir adla sakla (ör. `miploo-region.log`).
4. Hangi maddelerin yanlış olduğunu ve kayıt dosyalarını gönder. Kayıt dosyasında klasör yolları dışında
   kişisel bilgi yoktur; yolda Windows kullanıcı adın geçer, istersen göndermeden önce sil.
