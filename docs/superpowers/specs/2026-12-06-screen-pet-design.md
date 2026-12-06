# Screen Pet: Tasarım

Tarih: 2026-12-06
Durum: onay bekliyor

## Amaç ve neden

Kullanıcı kendi evcil hayvanının fotoğrafından üretilmiş, gerçeğine benzeyen piksel art bir karakteri Mac masaüstünde gezdirir. Ürün iki kapıdan kullanılır:

- **Claude Code skill'i:** skill'i çağıran kişi için adımları yönetir.
- **Mac uygulaması:** skill kullanmayan kişiler aynı işi uygulamadan yapar.

Herkesin ücretsiz ve API anahtarı olmadan kullanabilmesi isteniyor. Bu yüzden görsel üretimini ürün yapmaz; kullanıcı sprite görselini ChatGPT'de (ya da benzeri bir araçta) hazır bir prompt ile üretir, ürün o görseli alıp temizler, karelere ayırır ve canlandırır.

## Hedefler

- Kullanıcının getirdiği sprite görselinden, masaüstünde pencerelerin üstünde gezen animasyonlu bir pet çıkarmak.
- Altı hareket: **idle (ayakta bekleme), oturma, yürüme, koşma, esneme, uyuma.**
- Her hareket için ChatGPT'ye verilecek kaliteli, hazır bir prompt.
- Üretim kusurlarına dayanıklılık: kenar temizliği ve bozuk kareyi çıkarabilme.
- Anahtarsız, ücretsiz, hesap gerektirmeyen kullanım.

## Hedef olmayanlar (ilk sürüm)

- Uygulamanın içinde görsel üretmek ya da API anahtarıyla otomatik üretim. Sonraki sürümde eklenebilir; kare işleme hattı aynı kalır.
- Birden fazla pet aynı anda.
- Birden fazla ekranda gezinme. Pet ana ekranda kalır.
- Pencerelerin üstüne tırmanma, fareyi kovalama gibi etkileşimler.
- Windows ve Linux.

## Başarısızlık sayılacak durumlar

- Petin kenarında magenta ya da pembe hale kalması.
- Petin kullanıcının işini engellemesi: tıklamaları yutması, odak çalması, tam ekran uygulamada öne çıkması.
- Kullanıcının bozuk bir kareye mahkûm kalması.
- Kurulum ya da kullanım için ücret, anahtar ya da hesap gerekmesi.

## Kısıtlar

- macOS 14 ve üzeri, Apple Silicon ve Intel.
- Swift ile native uygulama. Geliştirme ortamı: Xcode 27.2, Swift 6.4.
- ChatGPT çıktısı her seferinde farklıdır: kare sayısı, aralıklar ve boyut değişebilir; bazı kareler bozuk gelebilir. İşleme hattı sabit ızgara varsaymaz.
- Her değişiklik için önce GitHub issue açılır, commit o issue'ya bağlanır ve push edilir.

## Değerlendirilen yaklaşımlar

| Yaklaşım | Artısı | Eksisi | Karar |
|---|---|---|---|
| Kodla çizim (Claude fotoğrafa bakıp piksel piksel çizer) | Anahtarsız, kareler tutarlı | 40 ve 64 piksellik iki denemede kalite yetersiz bulundu | Elendi |
| Mac'te yerel görsel modeli | Ücretsiz, anahtarsız, fotoğraf cihazdan çıkmaz | Yaklaşık 5 GB indirme, 8 GB RAM'li Mac'lerde zorlanır, kareler arası tutarlılık belirsiz | Denenmedi, ertelendi |
| API anahtarıyla otomatik üretim | Tek adım | Anahtar ve ücret gerekir | Sonraki sürüme bırakıldı |
| **Kullanıcı ChatGPT'de üretir, ürün işler** | Ücretsiz, anahtarsız, istenen kalite | Arada elle bir adım var, çıktı kusurlu gelebilir | **Seçildi** |

Seçilen yaklaşım gerçek bir ChatGPT çıktısıyla denendi: 8 kare otomatik ayrıldı, kenar halesi temizlendi, bozuk gelen bir kare çıkarılınca yürüyüş akıcı kaldı.

## Nasıl çalışır

### Kullanıcının yolu

1. Kullanıcı uygulamadan ya da skill'den bir hareketin prompt'unu kopyalar.
2. Prompt'u pet fotoğrafıyla birlikte ChatGPT'ye yapıştırır ve çıkan görseli kaydeder.
3. Görseli uygulamaya sürükler ve hangi harekete ait olduğunu seçer (skill'de dosya yolunu verir).
4. Uygulama arka planı siler, kareleri ayırır ve önizleme gösterir. Kullanıcı bozuk kareleri tek tıkla çıkarır ve kaydeder.
5. Pet masaüstünde belirir. Diğer hareketler aynı yolla tek tek eklenir.

**Yalnızca yürüme zorunludur.** Diğer beş hareket eklendikçe pet onları da kullanmaya başlar. ChatGPT'nin ücretsiz hesabında günlük görsel sınırı olduğundan altı hareketi birkaç güne yaymak gerekebilir.

### Prompt'lar

- Ortak gövde: karaktere sadakat, gerçekçi oranlar, detaylı piksel art stili, yerleşim ve magenta arka plan kuralları. Denenen ikinci sürüm (`docs/prototype/prompt-walk-v2.txt`) temel alınır; iki ekleme yapılır: "her karede dört bacak eksiksiz çizilsin" ve "kareler görseli doldursun".
- Her hareketin kendi animasyon bölümü vardır. Tüm hareketler yandan görünüm, sağa bakar; sola gidiş görüntü çevrilerek elde edilir.
- Karakterin hareketler arasında aynı kalması için kullanıcıya tüm hareketleri **aynı ChatGPT sohbetinde** üretmesi söylenir. İlk mesaj tam prompt'tur; sonrakiler "aynı karakter, aynı stil, aynı yerleşim, yeni hareket: ..." biçiminde kısa takip prompt'larıdır.
- Kare sayıları: yürüme 8, koşma 8, idle 6, oturma 6, esneme 8, uyuma 6. (Yapımcının kararı; denemelerle değişebilir.)

### Görsel işleme hattı

Girdi: düz magenta zeminli, tek sıra kareler içeren bir görsel. Çıktı: şeffaf zeminli, aynı boyutta, aynı taban çizgisine hizalı kareler.

1. **Arka plan silme:** magenta fazlalığı (kırmızı ve mavinin yeşilden ne kadar yüksek olduğu) eşiğin üstündeki pikseller şeffaf yapılır.
2. **Kenar temizliği:** kesim sınırına 3 piksel mesafedeki pembeye kaymış pikseller tüy tonuna geri çekilir. Gövdenin içindeki pembeye (burun, kulak içi) dokunulmaz.
3. **Kare ayırma:** dolu sütun grupları bulunur; sabit ızgara varsayılmaz. Çok dar gruplar (toz, leke) atılır.
4. **Hizalama:** her kare kendi sınırına kırpılır, ortak boyutlu hücreye yatayda ortalanarak ve tabana yaslanarak yerleştirilir.
5. **Kare seçimi:** kullanıcının çıkardığı kareler atlanır.

Bu hat denemede Python ile kanıtlandı; üründe Swift ile yeniden yazılır ve örnek görsellerle test edilir. Deneme dosyaları repodadır:

- `docs/prototype/slice_prototype.py`: çalışan Python denemesi; eşikler ve kenar temizliği kuralı buradadır.
- `docs/prototype/sample-walk-chatgpt.png`: denemede kullanılan gerçek ChatGPT çıktısı (7. karesi bozuk gelmiştir; test örneği olarak kullanılır).
- `docs/prototype/prompt-walk-v2.txt`: bu çıktıyı üreten prompt.

**Ayırma yanlış çıkarsa** (iki kare birbirine değdiği için birleşirse ya da bir kare ikiye bölünürse): kullanıcı beklenen kare sayısını girer, görsel o sayıda eşit genişlikte hücreye bölünür. Bu da işe yaramazsa kullanıcıya görseli ChatGPT'de yeniden üretmesi söylenir. Elle birleştirme ya da bölme aracı ilk sürümde yoktur. (Yapımcının kararı.)

### Hareketler arası boyut tutarlılığı

Her hareket ayrı bir görselden geldiği için petin boyutu hareketten harekete değişebilir. Bu yüzden her hareketin kendi ölçek değeri vardır ve pet tanımında saklanır. İçe aktarma penceresinde yeni hareket, yürüme karesinin soluk görüntüsüyle üst üste gösterilir; kullanıcı bir kaydırıcıyla boyutu yürümeye uydurur. Komut satırı aracında aynı değer bir seçenekle verilir. Başlangıç değeri otomatik tahmin edilir; tahmin yöntemi yapımcıya bırakılmıştır. (Yapımcının kararı.)

### Uygulamanın parçaları

- **Çekirdek kitaplık:** görsel işleme hattı, pet verisinin okunup yazılması, davranış mantığı. Arayüzden bağımsızdır, birim testleri burada yazılır.
- **Komut satırı aracı:** aynı kitaplığı kullanır. Skill bu aracı çağırır (sprite içe aktarma, uygulamayı başlatma).
- **Uygulama:** menü çubuğu simgesi, pet penceresi ve içe aktarma penceresi.

### Pet penceresi

- Kenarlıksız, şeffaf, pet boyutunda küçük bir pencere; normal pencerelerin üstünde durur, tüm masaüstlerinde görünür, odak almaz.
- Pet ana ekranın alt kenarında, Dock'un üstünde sağa sola hareket eder.
- Pencere yalnızca petin kapladığı küçük alanı örter; ekranın geri kalanındaki tıklamalar etkilenmez. Pet fareyle tutulup sürüklenebilir, bırakılınca zemine döner.
- Kareler keskin piksellerle (yumuşatma olmadan) çizilir. Boyut küçük, orta, büyük olarak seçilebilir.
- Tam ekran bir uygulama öndeyken pet görünmez.

### Davranış

Pet rastgele sürelerle hareketler arasında geçer; yalnızca yüklenmiş hareketler kullanılır.

- **Yürüme, koşma:** ekran kenarına gelince döner. Koşma daha hızlı ve daha seyrektir.
- **Idle, oturma:** yerinde döngü.
- **Uyuma:** oturmadan sonra gelir, uzun sürer. Uyanınca varsa esneme oynar.
- **Esneme:** bir kez oynar, sonra idle'a geçer.

Süreler ve olasılıklar yapımcıya bırakılmıştır.

### Menü çubuğu

Sprite içe aktar, prompt kopyala (altı hareket), pet boyutu, peti gizle ya da göster, açılışta başlat, çık.

### Veri

Pet, kullanıcının Application Support klasöründe saklanır: hareket başına kare PNG'leri ve kare sayısı, hız gibi bilgileri tutan bir tanım dosyası. Kullanıcının yüklediği özgün görsel de saklanır; böylece kare seçimi sonradan değiştirilebilir.

### Skill

Repo içinde bir klasör olarak durur ve kullanıcı tarafından Claude Code'a kurulur. Çağrıldığında:

1. Uygulama kurulu mu bakar; değilse GitHub Releases'tan son sürümü indirip kurar.
2. İstenen hareketin prompt'unu verir ve kullanıcıyı ChatGPT adımında yönlendirir.
3. Kullanıcının verdiği görsel dosyasını komut satırı aracıyla içe aktarır, ayrılan kareleri kullanıcıya gösterir ve bozuk kare varsa çıkarır.
4. Uygulamayı başlatır.

### Dil

Prompt'lar İngilizcedir; görsel modelleri İngilizce talimatı daha tutarlı uygular. Uygulama arayüzü İngilizce ve Türkçe olarak baştan çevrilebilir kurulur. Skill, kullanıcının yazdığı dilde konuşur. Repo belgeleri (README) İngilizcedir. (Yapımcının kararı.)

### Dağıtım

Uygulama GitHub Releases üzerinden zip olarak dağıtılır. Proje sahibinin Apple geliştirici hesabı vardır; uygulama Developer ID ile imzalanır ve Apple'ın onay sürecinden (notarization) geçirilir. Böylece indiren kişi uygulamayı uyarı ya da elle izin gerekmeden açar. İmzalama için gereken sertifika ve kimlik bilgileri repoya konmaz; proje sahibinin Mac'inde kalır.

## Çalışma sırası

Her madde bir GitHub issue'dur; sırayla yapılır, her biri test edilip push edilir.

1. Tasarım dokümanı (bu dosya)
2. Proje iskeleti: çekirdek kitaplık, komut satırı aracı, uygulama hedefleri
3. Görsel işleme hattı ve testleri
4. Pet verisinin saklanması
5. Komut satırı aracı: içe aktarma
6. Pet penceresi ve yürüme
7. Davranış: altı hareket arasında geçiş
8. İçe aktarma penceresi: sürükle bırak, kare seçimi, önizleme
9. Menü çubuğu ve ayarlar
10. Altı hareketin prompt'ları
11. Skill
12. Paketleme ve yayın

## Yapımcıya bırakılanlar

Hareket süreleri ve olasılıkları, yürüme hızı, kare hızı, arka plan silme eşikleri, pencere ve menü ayrıntıları, dosya biçimleri, uygulama simgesi.
