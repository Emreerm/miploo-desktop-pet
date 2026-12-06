# Birden fazla hayvan — ek tasarım

Ana tasarım: `2026-12-06-screen-pet-design.md`. Önceki ek: `2026-12-06-grid-sheet-and-fall-design.md`.

## Neden

Kullanıcı tek bir pet yerine birkaç hayvanını (örneğin köpeği ve kedisi) eklemek ve hepsini ekranda aynı anda görmek istiyor. Bugün depolama, uygulama, komut satırı ve skill tek pet varsayıyor.

## Hedefler

1. Kullanıcı içe aktarma penceresinden yeni hayvan ekler, hangisine yüklediğini seçer, adını değiştirir, siler.
2. Bütün hayvanlar ekranda aynı anda, birbirinden bağımsız dolaşır.
3. Mevcut pet hiçbir veri kaybetmeden ilk hayvan olur.
4. Menüden her hayvan tek tek gizlenip gösterilir.
5. Komut satırı ve skill belirli bir hayvana yükleyebilir.

## Hedef olmayanlar

- Hayvanlar arası etkileşim (kovalama, çarpışma, birbirinden kaçınma). Üst üste gelebilirler.
- Hayvan başına ayrı boyut; Pet Boyutu hepsi için ortak kalır.
- Hayvanları sıralama, kopyalama, dışa/içe paket olarak aktarma.
- Komut satırından yeniden adlandırma ve silme (pencereden yapılır).

## Başarısızlık sayılacak durumlar

- Güncellemeden sonra mevcut petin kaybolması ya da hareketlerinin eksilmesi.
- Bir hayvanın silinmesinin geri alınamaması ya da yanlış hayvanın silinmesi.
- Bir hayvana yapılan içe aktarmanın başka bir hayvana yazılması.
- Bir hayvanın bozuk klasörünün diğer hayvanların görünmesini engellemesi.
- Hayvan değiştirirken ya da yeni görsel bırakırken işaretlenmiş karelerin sormadan kaybolması (issue #28).
- Hayvan sayısı arttıkça boştaki işlemci kullanımının fark edilir biçimde artması; gizli hayvan hiç zaman harcamamalı.

## Yaklaşımlar

| Yaklaşım | Artı | Eksi |
|---|---|---|
| A. Her hayvana ayrı klasör + dizin dosyası (seçilen) | Tek yapı; mevcut `PetStore` her hayvan için aynen çalışır | Mevcut klasör bir kez taşınır |
| B. Mevcut pet yerinde, yeniler ayrı yerde | Taşıma yok | Kalıcı iki kod yolu |
| C. Tek manifestte bütün hayvanlar | Az dosya | Bir hayvandaki bozulma hepsini etkiler; mevcut hat değişir |

Kullanıcı A'yı ve "hepsi aynı anda dolaşsın"ı seçti.

## Tasarım

### Depolama

```
~/Library/Application Support/ScreenPet/
  pets.json                 dizin
  pets/<id>/                bir hayvan; içi bugünkü pet klasörüyle aynı (pet.json, <hareket>/…)
```

- `pets.json`: `{"version":1,"pets":[{"id":"…","name":"…","hidden":false}]}`; sıra, ekleme sırasıdır. İlk kayıt "varsayılan hayvan"dır.
- `id`: uygulamanın ürettiği, yalnızca `[a-z0-9-]` içeren kimlik. Klasör adı kimliktir, ad değildir; kullanıcının yazdığı ad hiçbir zaman dosya yolu olmaz.
- Ad: baştaki ve sondaki boşluklar atılır, 1–30 karakter, hayvanlar arasında benzersiz (büyük/küçük harf ayırmadan). Yeni hayvanın adı boş olan ilk "Pet N"dir.
- En fazla 5 hayvan.
- Dizin atomik yazılır (geçici dosya + yer değiştirme).

**Taşıma ve onarım** (Core'da tek yerde; dizin her okunduğunda uygulanır):

- Eski `pet/` klasöründe manifest varsa klasör silinmeden `pets/<yeni id>/` olarak yeniden adlandırılır ve dizine eklenir.
- `pets/` altında manifesti olan ama dizinde olmayan her klasör dizine eklenir. Böylece yarıda kalmış taşıma onarılır ve Çöp Sepeti'nden "Geri Koy" ile dönen hayvan yeniden görünür.
- Dizine bu yolla giren hayvanın adı boş olan ilk "Pet N"dir (ad yalnızca dizinde tutulur). 5 sınırı yalnızca yeni hayvan eklemeyi engeller; bulunan klasörler sınır aşılsa da dizine alınır, kullanıcının verisi gizlenmez.
- `pets.json` okunamıyorsa dosya silinmez: `pets.json.corrupt-<zaman>` adıyla kenara alınır ve dizin klasörlerden yeniden kurulur (adlar "Pet N" olur). Kullanıcıya ayrı bir hata ekranı gerekmez; olay günlüğe düşer.
- Dizinde olup klasörü olmayan hayvan boş hayvandır (henüz yürüme yok), hata değildir.
- Okuma yeni hayvan oluşturmaz: `pets`, `status` ve uygulamanın açılışı hiç hayvan yoksa boş liste görür. Boş "Pet 1", varsayılan hayvana ilk yazmada (içe aktarma) ve içe aktarma penceresi hiç hayvan yokken açıldığında oluşturulur.
- Dizini değiştiren her işlem (taşıma, onarım, ekleme, yeniden adlandırma, gizleme, silme) kitaplık kökündeki bir kilit dosyası üzerinden dışlayıcı dosya kilidiyle (`flock`) yapılır: kilidi al, dizini yeniden oku, değiştir, atomik yaz, kilidi bırak. Uygulama ile komut satırı aynı anda çalışınca değişiklik kaybolmaz ve eski klasör iki kez taşınmaz.

**Silme:** hayvanın klasörü Çöp Sepeti'ne taşınır, sonra dizinden çıkarılır. Çöp Sepeti'ne taşınamazsa hiçbir şey değişmez ve hata gösterilir. Son hayvan da silinebilir; bir sonraki erişimde boş "Pet 1" oluşur.

### Uygulama

- Her görünür hayvan için bugünkü pet denetleyicisinden bir tane çalışır: kendi penceresi, kendi davranış motoru, kendi sürükleme/düşme/sevme durumu.
- Gizli hayvanın (tek tek ya da "hepsini gizle" ile) penceresi ve zamanlayıcısı çalışmaz.
- Değişiklik bildirimi gelince dizin yeniden okunur: eklenen hayvan belirir, silinen kaybolur, diğerleri konumunu korur.
- Yeni görünen hayvanlar ekranın görünür genişliğine yayılarak başlar, üst üste başlamaz.
- Bir hayvan yüklenemezse yalnızca o gizlenir ve kaydı günlüğe düşer.
- `--demo-drop` ve `--demo-hover` varsayılan hayvana uygulanır.

### Menü

- "Hayvanlar" bölümü: her hayvan adıyla; tıklamak o hayvanı gizler/gösterir (işaretli = görünür).
- Mevcut "Peti Gizle" bütün hayvanları gizleyen genel anahtar olarak kalır.
- Prompt öğeleri ve içe aktarma öğesi değişmez.

### İçe aktarma penceresi

- En üstte hayvan sırası: her hayvanın küçük resmi (yürümenin ilk karesi; yoksa yer tutucu) ve adı; seçili olan belirgin. Sonda "Yeni hayvan" düğmesi; 5 hayvanda devre dışı ve nedenini söyler.
- Altındaki her şey (tek görsel şeridi, sekmeler, kareler, Kaydet) yalnızca seçili hayvana uygulanır; pencere başlığında ya da sırada hangi hayvana kaydedileceği her zaman görünür.
- Seçili hayvan için yeniden adlandırma (yerinde düzenleme; geçersiz ad neden geçersiz olduğunu söyler) ve silme (onay ister; onay metni hayvanın adını ve Çöp Sepeti'ne gideceğini söyler).
- Pencere açıldığında son seçilen hayvan, o yoksa varsayılan hayvan seçilidir.
- Kaydedilmemiş değişiklik varken (işaretlenmiş kare, yüklenmiş ama kaydedilmemiş görsel) hayvan değiştirmek, yeni görsel bırakmak ya da seçmek önce sorar: "Vazgeç" hiçbir şeyi değiştirmez. Bu, issue #28'i de kapatır.
- "Yeni hayvan" yeni boş hayvanı oluşturur, seçer ve adını düzenlemeye açar.

### Komut satırı

- `--pet <ad>`: hareket komutları (`import`, `import-sheet`, `exclude`, `status`, `remove`) o hayvana uygulanır; ad büyük/küçük harf ayırmadan eşleşir. Yoksa varsayılan hayvan. Bilinmeyen ad: çıkış 1, mevcut adları sayan tek satırlık hata.
- `pets`: hayvan başına bir JSON satırı: `{"name":"…","hidden":false,"actions":["walk",…]}`.
- Gizli bir hayvana içe aktarma onu görünür yapmaz ve çıktısı değişmez; skill `pets` çıktısındaki `hidden` alanından hayvanın gizli olduğunu görür ve kullanıcıya menüden gösterebileceğini söyler.
- `add-pet <ad>`: hayvan ekler, `{"name":"…","added":true}` yazar; geçersiz ad, aynı ad ya da 5 sınırı çıkış 1.
- `--root <klasör>` bugünkü anlamını korur: doğrudan tek bir pet klasörü, dizin yok (testler ve denemeler için). `--pet` ile birlikte verilemez.
- `--library <klasör>`: varsayılan `ScreenPet` klasörü yerine kullanılacak kitaplık kökü (testler ve denemeler için).

### Skill ve README

- Skill başta `pets` ile hayvanları öğrenir. Birden fazla hayvan varsa ya da kullanıcı yeni bir hayvandan söz ediyorsa hangisi olduğunu sorar; yeni hayvan için `add-pet`, sonra bütün komutlarda `--pet`.
- Tek hayvan varken akış bugünküyle aynıdır, `--pet` gerekmez.
- README birden fazla hayvanı, pencereden yönetimi ve yeni komutları anlatır.

## Uygulayana bırakılanlar

- Hayvan sırasının görsel ayrıntısı, yeniden adlandırma ve silme denetimlerinin yeri.
- Kimlik üretim biçimi.
- Yeni hayvanların başlangıç konumlarının tam dağılımı.
- Gizli/görünür durumunun dizinde tutulduğu göz önünde bulundurularak menü ile pencere arasındaki eşgüdüm.
