# Konuşma balonları — ek tasarım

Ana tasarım: `2026-12-06-screen-pet-design.md`. Önceki ekler: `2026-12-06-grid-sheet-and-fall-design.md`, `2026-12-06-multi-pet-design.md`.

## Neden

Kullanıcı petin ara sıra üstünde piksel bir konuşma balonu çıkarıp kendi ağzından kısa bir cümle söylemesini istiyor; pet canlı ve karakterli hissettirsin.

## Hedefler

1. Belirli anlarda petin üstünde balon çıkar, içinde petin ağzından kısa bir cümle yazar.
2. Balon kullanıcının verdiği piksel balon görselinden üretilir; yazı piksel fontla yazılır, Türkçe harfler doğru görünür.
3. Balonlar işe engel olmaz: seyrek çıkar, tıklamaları yutmaz, menüden kapatılır.

## Hedef olmayanlar

- Kullanıcının kendi cümlelerini yazması, pet başına ayrı kişilik.
- Yapay zekâ ile üretilen ya da ekrandaki işe göre değişen cümleler; saat, hava, takvim.
- Ses. Petler arası konuşma (karşılıklı diyalog).
- Çok satırlı balon.

## Başarısızlık sayılacak durumlar

- Balonun tıklamaları yutması ya da pencerelerin üstünde kalıp işe engel olması.
- Türkçe harflerin başka bir fontla yamalı görünmesi ya da yazının balondan taşması.
- Balonların sık çıkıp rahatsız etmesi; aynı cümlenin art arda tekrarı.
- Balon yüzünden boştaki işlemci kullanımının artması (balon yokken ek zamanlayıcı ya da çizim olmamalı).
- Gizli petin ya da "Bütün Petleri Gizle" açıkken bir petin konuşması; pet kaybolunca balonun ekranda kalması.
- Bulanık (yumuşatılmış) piksel: balon ve yazı keskin piksel görünmeli.

## Yaklaşımlar

| Konu | Seçilen | Diğerleri ve neden olmadı |
|---|---|---|
| Font | Pixelify Sans (SIL OFL 1.1; Türkçe harflerin tamamı var; orantılı, balonda sıkı durur) | Kullanıcının verdiği Minecraft.ttf: Türkçe harf yok, lisans bilgisi yok. Monocraft: tek aralıklı, balonu gereksiz genişletir. Press Start 2P: çok geniş. |
| Balon | Verilen görsel gerçek piksel ızgarasına indirilir, üç parçaya (sol uç, esneyen orta, sağ uç) ve ayrı kuyruğa bölünür; tam sayı ölçekle, en yakın komşu ile çizilir | Görseli olduğu gibi ölçeklemek: kenarlar bulanık, metne göre genişleyemez. Balonu kodla çizmek: kullanıcının görseli kullanılmamış olur. |
| Cümleler | Uygulamaya gömülü hazır havuz, uygulamanın diline göre | Kullanıcı tanımlı cümleler: bu işin kapsamı dışında. |

Kullanıcı "önerinle devam et; amaç yalnızca piksel bir font" dedi.

## Tasarım

### Ne zaman konuşur

| Olay | Olasılık | Örnek (TR / EN) |
|---|---|---|
| Sevilmeye başladı | 1,0 | "Mırr… devam et" / "Purr… don't stop" |
| Tutulup kaldırıldı | 1,0 | "Hop! Nereye?" / "Whoa! Where to?" |
| Düşüp yere indi | 1,0 | "Of! İndim." / "Oof. Landed." |
| Uykuya daldı | 0,6 | "Zzz…" |
| Uyandı | 0,7 | "Günaydın!" / "Morning!" |
| Boşta (bekleme ya da oturma sırasında) | zamanlayıcı | "Karnım acıktı…" / "Snack time?" |

Sevilme, tutulup kaldırılma ve yere inme her zaman konuşur: 20 sn aralığa bakmaz, petin kendi balonunu hemen yenisiyle değiştirir ve başka bir pet konuşuyorsa sözü ondan alır.

- Boşta konuşma: pet başına, son balondan 90–240 sn sonra (rastgele), yalnızca bekleme ya da oturma sırasında.
- Uykuya dalma, uyanma ve boşta cümleleri için aynı petin iki balonu arasında en az 20 sn. Sevilme, aynı sevme boyunca bir kez konuşur.
- Bütün petler arasında aynı anda tek balon; biri konuşurken başka petin uykuya dalma, uyanma ya da boşta olayı sessizce atlanır.
- Aynı cümle aynı pet için art arda iki kez seçilmez. Olay başına her dilde en az 6 cümle (uykuya dalma için en az 3).
- Cümle en fazla 26 karakter, tek satır; yalnızca seçilen fontta bulunan karakterler. Bunlar testle doğrulanır.
- Cümleler petin ağzından, sevimli ve kısa; hakaret, argo, marka adı yok.

### Balonun ömrü

- Yazı daktilo gibi belirir: saniyede 30 karakter. Sonra okunma süresi: 1,8 sn + karakter başına 0,05 sn. Toplam 5 sn'yi geçmez.
- Beliriş ve kayboluş piksel tarzı: yumuşak geçiş yok; iki adımlı (küçük → tam) beliriş, tek adımda kayboluş.
- Pet sürüklenmeye başlarsa mevcut balon kapanır ("tutulup kaldırıldı" balonu hariç, o sürükleme boyunca kalabilir). Pet gizlenir, silinir ya da yeniden yüklenirse balon hemen kapanır.

### Görünüm ve yerleşim

- Balon ayrı, kenarsız, etkinleşmeyen bir pencerededir; fare olaylarını her zaman yok sayar; pet penceresiyle aynı katmandadır.
- Petin görünen piksellerinin hemen üstünde durur; kuyruk petin başına bakar. Ekran kenarında balon ekranın içine kaydırılır, kuyruk petin üstünde kalır; pet ekranın üstüne yakınsa balon ekran içinde kalacak kadar aşağı iner.
- Balon pikseli tam sayı ekran noktasıdır (Pet Boyutu ne olursa olsun balon aynı boyda); yazı rengi balonun koyu çerçeve rengidir; yazı kenar yumuşatması olmadan çizilir.
- Balon petle birlikte hareket eder; ek zamanlayıcı yoktur, petlerin ortak 30 Hz adımını kullanır.

### Ayar ve menü

- Menüde "Konuşma Balonları" / "Speech Bubbles" (işaretli = açık); varsayılan açık; ayar kalıcı.
- Kapalıyken hiçbir balon çıkmaz ve açık olan kapanır.

### Dosyalar ve lisans

- Font dosyası ve `OFL.txt` depoya girer; README'de fontun adı ve lisansı anılır. Font yalnızca uygulama sürecine kaydedilir, sisteme kurulmaz.
- Kullanıcının `Minecraft.ttf` dosyası depoya girmez. `text-bubble.png` kaynağı `docs/prototype/` altında saklanır; uygulama ondan türetilmiş küçük piksel görseli kullanır.
- Kaynaklar hem `swift run` ile hem `scripts/build-app.sh` ile kurulan uygulamada bulunur.

### Doğrulama için

- `--demo-speech <metin>`: varsayılan petin açılıştan kısa süre sonra bu metni söylemesi (fare olmadan görüntü almak için; önceki `--demo-*` kararlarıyla aynı).

## Uygulayana bırakılanlar

- Cümlelerin tam listesi (yukarıdaki kurallar içinde).
- Balon pikselinin kaç nokta olacağı, yazı boyutu, iç boşluklar.
- Kuyruğun ekran kenarında aynalanıp aynalanmayacağı.
