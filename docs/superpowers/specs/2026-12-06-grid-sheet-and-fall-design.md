# Tek görselden tüm hareketler, düşme, sevme ve davranış rutinleri — ek tasarım

Ana tasarım: `2026-12-06-screen-pet-design.md`. Bu belge ona dört ek getirir.

## Neden

- Hareketleri tek tek üretmek ChatGPT'nin ücretsiz günlük görsel sınırına takılıyor ve karakter hareketten harekete değişebiliyor.
- Pet sürüklenip yukarıda bırakıldığında zemine ışınlanıyor; düşmesi beklenir.
- Kullanıcı petiyle etkileşmek istiyor: fareyle üstüne gelince sevilsin.
- Davranış tek tek rastgele hareket seçiyor; kullanıcı anlamlı diziler istiyor ("gerilip yatsın, bazen koşsun").

## Kanıt (2026-12-06 denemesi)

Kullanıcının ChatGPT'de tek prompt ile ürettiği 1536x1024, 7 satır x 6 sütunluk sayfa mevcut hattan geçirildi:

- Yedi satırın yedisinde de 6 kare doğru bulundu; arka plan temiz silindi.
- Satırları eşit yüksekliğe bölmek yetmiyor: uyuma satırına komşu satırların patileri ve kulakları karıştı. Satırlar boş bantlardan bulunmalı.
- Satır başına önerilen ölçek tutarsız çıktı (uyuma 0,52, oturma 1,16). Tek sayfada her şey aynı ölçekte çizildiği için ölçek tahmini yapılmamalı.
- Her kare yaklaşık 190x130 piksel; Büyük boyutta (128 pt) yeterli.

## Hedefler

1. Kullanıcı tek bir görselle bütün hareketleri içe aktarabilir.
2. Bırakılan pet yerçekimiyle düşer.
3. Fare petin üstünde durunca pet sevilir.
4. Pet sürekli yürümez; hareketler anlamlı diziler halinde gelir.
5. Tek hareketlik yol çalışmaya devam eder (bozuk bir hareketi yeniden üretmek için).

## Hedef olmayanlar

- Pencerelerin üstüne çıkma, tırmanma, zıplama.
- İniş için ayrı kareler ya da ayrı bir "iniş" hareketi.
- Kalp, yazı gibi simgeler; ses.
- Günün saatine, kullanıcı etkinliğine göre davranış; ayarlanabilir kişilik.
- Hareketler arası geçiş kareleri (ayaktan yatmaya geçiş anidir).
- Satır sırasını kullanıcının elle eşleştirmesi (sıra prompt'ta sabit).

## Başarısızlık sayılacak durumlar

- Bir satır bozuk diye kullanıcının bütün sayfayı yeniden üretmek zorunda kalması.
- Çok satırlı sayfanın yanlışlıkla tek hareket olarak (ya da tersinin) sessizce kaydedilmesi.
- Düşme görseli olmayan petin düşmemesi ya da görünmez olması.
- Sevme yüzünden petin, fare yanından her geçtiğinde durup işe engel olması ya da tıklamaları yutması.
- Yalnızca yürümesi olan petin donup kalması.

## Yaklaşımlar

| Yaklaşım | Artı | Eksi |
|---|---|---|
| A. Tek görsel, 8 satır (seçilen) | Tek üretim, tutarlı karakter ve ölçek; denemede çalıştı | Kare başına daha az piksel; bir satır bozuksa o hareket ayrıca yeniden üretilir |
| B. İki görsele bölmek | Daha fazla detay | İki üretim, iki sohbet adımı; gerek kalmadı |
| C. Yalnızca tek tek | Değişiklik yok | Günlük sınır, tutarsız karakter |

## Tasarım

### Yedinci hareket: düşme (`fall`)

- 6 kare, 10 fps, havadayken döngü. İsteğe bağlı; yalnızca yürüme zorunlu kalır.
- Rastgele davranış seçimine girmez.
- Tetik: sürükleme bırakıldığında pet zeminin üstündeyse. Yerçekimi 2000 pt/s², ilk hız 0; zemine değince bekleme (yoksa yürüme) başlar.
- Sürüklenirken de düşme animasyonu oynar.
- Düşme görseli yoksa bekleme, o da yoksa yürüme karesiyle düşer.
- Yatay konum bırakılan yerde kalır; ekran sınırlarına kıstırılır.

### Sekizinci hareket: sevilme (`petted`)

- 6 kare, 8 fps, döngü. İsteğe bağlı. Rastgele seçime girmez.
- Tetik: fare, düğmeye basılmadan, petin görünen pikselleri üstünde 0,4 sn durursa. Gelip geçen fare tetiklemez.
- Pet durur ve sevilme animasyonu oynar; fare üstünden ayrıldıktan 0,6 sn sonra biter ve bekleme ile devam eder.
- Uyuyan pet uyanmaz; düşen ya da sürüklenen pet sevilmez. Sevilirken tıklayıp sürüklemek çalışmaya devam eder.
- Görseli yoksa oturma, o da yoksa bekleme, o da yoksa yürümenin ilk karesiyle durur.

### Davranış rutinleri

Tek tek rastgele hareket yerine pet bir rutin seçer ve adımlarını sırayla oynar:

| Rutin | Adımlar | Ağırlık |
|---|---|---|
| Gezinti | yürüme 4–10 sn, bekleme 2–5 sn | 35 |
| Etrafa bakma | bekleme 3–8 sn | 20 |
| Dinlenme | bekleme 1–2 sn, oturma 6–15 sn, bekleme 0,8–1,5 sn | 20 |
| Kestirme | esneme, uyuma 20–60 sn, esneme, bekleme 2–4 sn | 15 |
| Koşu | koşma 2–4 sn, aynı yöne bir tur yürüme, bekleme 2–4 sn | 10 |

Pet yönünü korur; yalnızca yeniden yürümeye ya da koşmaya başlarken döner. Ekran kenarına yaklaşınca yavaşlar ve adım ortasında dönmek yerine kenarda durur. Tekrarlanan hareketler (yürüme, koşma, bekleme, oturma, uyuma) animasyon turunun sonunda biter; süre bir sonraki tam tura yuvarlanır. Hız yavaşça artıp yavaşça azalır; koşu durmadan yürümeye geçer.

- Aynı rutin art arda iki kez seçilmez. Kestirmeden sonra 120 sn yeni kestirme olmaz.
- Görseli olmayan adım atlanır; hiçbir adımı oynanamayan rutin seçilmez. Yalnızca yürümesi olan pet Gezinti'yi yürüme adımıyla oynar ve duraklamalarda yürümenin ilk karesinde bekler.
- Hızlar korunur (yürüme 40, koşma 110 nokta/sn); tablodaki süreler tam animasyon turuna yuvarlanır. Eski "oturmadan sonra %40 uyuma" kuralı kalkar.
- Sevilme ve düşme rutini keser; bitince yeni rutin seçilir.

### Çok satırlı sayfa

- Satır sırası sabit: yürüme, koşma, bekleme, oturma, esneme, uyuma, düşme, sevilme.
- Satırlar, baştan sona arka plan olan yatay bantlarla ayrılır (sütun bulmanın dikey karşılığı). Sonra her satır mevcut hattan geçer.
- Tam 8 satır bulunmazsa hiçbir şey kaydedilmez; kullanıcıya kaç satır bulunduğu söylenir. Komut satırında `--rows walk,run,...` ile satırların hangi hareketler olduğu açıkça verilebilir (eski 7 satırlık ya da eksik sayfalar için).
- Bütün satırlar ölçek 1,0 ile kaydedilir.
- Sayfa başına hareket başı 6 kare beklenir; tek tek yolun kare sayıları (yürüme, koşma, esneme için 8) değişmez.
- Çıkarılacak kareler hareket bazında seçilir; en az 2 kare kuralı her hareket için ayrı uygulanır. 2 karenin altında kalan hareket kaydedilmez, diğerleri kaydedilir ve bu kullanıcıya söylenir.

### Yüzeyler

- **Komut satırı:** `import-sheet <görsel> [--exclude walk:5,6 --exclude fall:2] [--preview-dir <klasör>]`; hareket başına bir JSON satırı ve bir önizleme.
- **Uygulama:** içe aktarma penceresi bırakılan görselin çok satırlı olduğunu kendisi anlar (1'den fazla satır bandı); her hareketin sekmesi dolu gelir, kullanıcı kareleri işaretler ve tek "Kaydet" ile hepsini kaydeder. Yeni sekmeler: Düşme, Sevilme.
- **Menü:** "Prompt'u Kopyala" ilk sırada tek görsellik prompt'u verir; hareket başına prompt'lar altında kalır.
- **Skill:** önce tek görsellik prompt'u verir, `import-sheet` ile içe aktarır, sekiz önizlemeye bakar; bozuk hareket için tek hareketlik prompt'a düşer.
- **Prompt:** 8 satırlık metin (`docs/prototype/prompt-grid-v2.txt`) `Prompts` içine girer; 7 satırlık hali denendi, 8 satırlık hali kullanıcı denemesini bekliyor (satır yüksekliği 146 pikselden 128'e iner). Düşme satırı, denemede koşmaya fazla benzediği için "bacaklar aşağı sarkık, gövde dik eğimli" yönünde netleştirilir.

## Uygulayana bırakılanlar

- Satır bandı için en küçük yükseklik eşiği ve gürültü toleransı.
- İçe aktarma penceresinde sekiz sekmenin yerleşimi.
- Düşerken alt sınırda zıplama olmaması dışında iniş anının görsel ayrıntısı.

## Test malzemesi

Denemede kullanılan sayfa, ilk örnek gibi `docs/prototype/` altına ve test klasörüne örnek olarak eklenir.
