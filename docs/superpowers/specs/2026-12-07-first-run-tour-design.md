# İlk açılış tanıtım turu — ek tasarım

Ana tasarım: `2026-12-06-screen-pet-design.md`. İlgili ekler: `2026-12-06-multi-pet-design.md`, `2026-12-07-speech-bubbles-design.md`, `2026-12-07-presence-and-encounters-design.md`.

## Neden

Uygulamayı ilk kez açan kişi hiçbir şey görmüyor: Dock simgesi yok, ekranda pet yok, yalnızca menü çubuğunda bir pati var. Ne yapacağı yalnızca README'de yazıyor. Kullanıcı "ilk defa indirenler için bir tanıtım turu" istedi ve önerilen yolu seçti: uygulamayla gelen bir rehber pet turu kendi balonlarıyla anlatır.

## Hedefler

1. İlk açılışta ekrana hazır bir örnek pet iner; kullanıcı ürünü ilk saniyede görür.
2. Pet, balonlarıyla kullanıcıya sırayla şunları yaptırır: sevme, tutup kaldırma, bırakma.
3. Tur, kullanıcıyı pati menüsüne ve kendi petini oluşturmanın üç adımına götürür (istemi kopyala, ChatGPT'de üret, içe aktar).
4. Tur atlanabilir ve menüden yeniden başlatılabilir.

## Hedef olmayanlar

- Hesap, e-posta, izin isteme; ağ isteği.
- Video, animasyonlu ekran turu, ekranı karartan vurgu katmanı.
- ChatGPT'yi uygulamanın içinden açmak ya da görsel üretmek.
- Her menü öğesini tek tek anlatmak.

## Başarısızlık sayılacak durumlar

- Mevcut kullanıcıya (kütüphanesinde pet olan) güncellemeden sonra turun kendiliğinden çıkması ya da kütüphanesine örnek pet eklenmesi.
- Turun atlanamaması, bir adımda takılı kalması (kullanıcı istenen hareketi yapmazsa) ya da her açılışta yeniden çıkması.
- Turun kullanıcının işini engellemesi: tıklamaları yutan pencere, odağı çalan pencere, kapanmayan balon.
- Tur cümlelerinin balona sığmaması, fontta olmayan karakter içermesi.
- Örnek petin kullanıcı tarafından silinememesi ya da silindikten sonra geri gelmesi.
- Tur sırasında petin ilgisiz cümleler söyleyip tur balonunun üstüne yazması.

## Yaklaşımlar

| Yaklaşım | Durum |
|---|---|
| Rehber pet turu balonlarıyla anlatır, son adımda pati menüsünün altında küçük bir kart açılır | **Seçildi** (kullanıcı "önerin ile devam edelim" dedi): ürün ilk saniyede görünür, kullanıcı dokunarak öğrenir |
| Yalnızca çok sayfalı karşılama penceresi | Olmadı: pet görünmeden anlatmak sönük |
| Pencere + pet birlikte | Olmadı: en çok iş, iki ayrı anlatım |

Örnek pet görseli: depodaki kaniş sprite sheet'i (`Tests/ScreenPetCoreTests/Fixtures/sample-grid8.png`). Kullanıcı onayladı.

## Tasarım

### Ne zaman başlar

- Kendiliğinden: yalnızca kütüphanede hiç pet yokken ve tur daha önce görülmemişken. O anda örnek pet kütüphaneye normal bir pet olarak eklenir (adı "Boncuk") ve tur başlar.
- Menüden: "Tanıtım Turu" / "Show Tour" öğesi her zaman vardır. Rehber, o an görünen ilk pettir; hiç pet yoksa örnek pet eklenir; petler gizliyse önce gösterilir.
- Tur bitince ya da atlanınca "görüldü" olarak kaydedilir. Kütüphanesinde pet olan mevcut kullanıcıda tur kendiliğinden hiç başlamaz.
- Örnek pet sıradan bir pettir: yeniden adlandırılır, gizlenir, silinir; silinince geri gelmez.

### Adımlar

Her adımda rehber petin üstünde kapanmayan bir tur balonu durur. Adım, kullanıcı isteneni yapınca ilerler; yapmazsa süre dolunca kendiliğinden ilerler (tur hiçbir adımda takılmaz).

| # | Balon (TR / EN) | İlerleme koşulu | Süre sınırı |
|---|---|---|---|
| 1 | "Merhaba! Ben Boncuk." / "Hi! I'm Boncuk." (rehber başka bir petse onun adı; ad sığmazsa "Merhaba!" / "Hi there!") | kendiliğinden | 3 sn |
| 2 | "Üstüme gel, sev beni!" / "Hover over me to pet me!" | pet sevildi | 20 sn |
| 3 | "Şimdi tut ve kaldır!" / "Now grab me and lift!" | pet tutulup kaldırıldı | 20 sn |
| 4 | "Bırak, düşeyim!" / "Let go, I'll drop!" | pet yere indi (3. adım atlandıysa bu adım da atlanır) | 20 sn |
| 5 | "Yukarıdaki patiye bak!" / "Look at the paw up top!" | kart açıldı | 2 sn |
| 6 | (kart açıkken) "Hadi, kendi petini yap!" / "Go on, make your own pet!" | kart kapandı | kart kapanana kadar, en çok 120 sn |

- Kullanıcı isteneni yapınca pet kısa bir sevinç cümlesi söyler ("Mırr… Harika!", "Hop! İşte böyle!", "Of! İyi iniş!" gibi) ve yaklaşık 1,5 sn sonra sıradaki adıma geçilir.
- Bütün cümleler tek satır, en çok 26 karakter, yalnızca fonttaki karakterler.
- Tur sürerken rehber petin diğer cümleleri (boşta, uyku, karşılama, selamlaşma) susar; rehber pet selamlaşmaya girmez. Diğer petler olağan davranır.
- Kullanıcı uzakta sayılırsa tur bekler; dönünce kaldığı adımdan sürer.

### Kart (pati menüsünün altında)

- 5. adımda menü çubuğundaki pati simgesine bağlı küçük bir kart açılır (menünün kendisi açılmaz). Kart, patinin yerini gösterir ve kendi petini yapmanın üç adımını anlatır:
  1. İstemi kopyala — düğme: "Prompt Kopyala" / "Copy Prompt" (menüdeki adla aynı) (tek görselli istemi panoya kopyalar; basılınca "Kopyalandı" görünür).
  2. ChatGPT'de petinin fotoğrafıyla birlikte yapıştır, çıkan görseli indir.
  3. İçe aktar — düğme: "İçe Aktar…" / "Import…" (içe aktarma penceresini açar ve turu bitirir).
- Altında "Bitir" / "Done". Kartın dışına tıklamak kartı kapatmaz; Esc ve "Bitir" kapatır.
- Görünüm: uygulamanın piksel diliyle uyumlu (balonun renkleri ve Pixelify Sans başlıkta; gövde metni okunaklı sistem fontu), açık ve koyu görünümde okunur. Kart odağı zorla almaz.

### Atlama

- Tur sürerken pati menüsünün en üstünde "Turu Atla" / "Skip Tour" görünür. Atlanınca balon ve kart kapanır, tur "görüldü" sayılır.
- Rehber pet gizlenir ya da silinirse, ya da Konuşma Balonları kapatılırsa tur biter (görüldü sayılır). Konuşma Balonları kapalıyken menüden tur başlatılırsa yalnızca kart açılır.

### Kayıt ve doğrulama

- "Tur görüldü" ayarı kalıcıdır.
- `--demo-tour`: turu ayarlara bakmadan başlatır ve hiçbir ayarı yazmaz (doğrulama için; önceki `--demo-*` kararlarıyla aynı).

### Boyut ve lisans

- Örnek pet uygulama paketine girer; pakete eklediği boyut 1 MB'ı geçmez.
- Görsel depo sahibinin kendi üretimidir; README'de örnek petten söz edilir.

## Uygulayana bırakılanlar

- Örnek petin pakette nasıl saklanacağı (hazır kareler ya da küçültülmüş sheet) ve kütüphaneye nasıl ekleneceği.
- Sevinç cümlelerinin tam listesi; kartın ölçüleri ve iç boşlukları.
- Tur balonunun olağan balondan görsel farkı (varsa).
