# Günün saati, kullanıcının varlığı ve petlerin karşılaşması — ek tasarım

Ana tasarım: `2026-12-06-screen-pet-design.md`. İlgili ekler: `2026-12-06-grid-sheet-and-fall-design.md` (rutinler), `2026-12-06-multi-pet-design.md`, `2026-12-07-speech-bubbles-design.md`.

## Neden

Kullanıcı petlerin "yaşıyor" gibi hissettirmesini istiyor: günün saatini ve kullanıcının bilgisayar başında olup olmadığını bilsinler, birden fazla pet varken birbirlerini fark etsinler.

## Hedefler

1. Pet günün saatine göre konuşur ve davranır (sabah günaydın der, gece daha çok uyur).
2. Kullanıcı bir süre bilgisayara dokunmayınca petler uykuya dalar; geri dönünce uyanır ve biri karşılar.
3. İki pet karşılaşınca durur, birbirine döner ve kısa bir selamlaşma yapar.

## Hedef olmayanlar

- Hava durumu, takvim, pil, açık uygulamaya göre davranış.
- Yeni çizim gerektiren her şey (yeni hareket satırı yok).
- Petlerin birbirini kovalaması, itmesi, birbirinden kaçınması; ikiden fazla petin ortak konuşması.
- Yeni ayar: bu davranışlar için menüye seçenek eklenmez (Konuşma Balonları kapalıysa selamlaşma balonsuz olur).
- Uyuyan petin yanından geçerken fısıldama gibi ek tepkiler.

## Başarısızlık sayılacak durumlar

- Öğleden sonra "Günaydın" denmesi; gece yarısı "Öğle yemeği" denmesi.
- Kullanıcı çalışırken petlerin "uzakta" sayılıp uyuması ya da kullanıcı dönünce uyanmaması.
- Petlerin sürekli selamlaşıp yürüyememesi; aynı çiftin kısa aralıkla yeniden selamlaşması.
- Selamlaşmanın sürükleme, düşme, sevme ya da uykuyu bölmesi.
- Karşılaşma yüzünden hareket halindeyken yön değiştirme (issue #40'ın geri gelmesi).
- İzin istenmesi (erişilebilirlik, giriş izleme) ya da boştaki işlemci kullanımının artması.
- Uzaktayken uyuyan petlerin pencere taşımaya devam etmesi (uyku, pencere hareketi yapmamalı).

## Yaklaşımlar

| Konu | Seçilen | Diğerleri ve neden olmadı |
|---|---|---|
| Kullanıcının varlığı | Sistemin "son girişten beri geçen süre" değeri (`CGEventSource.secondsSinceLastEventType`), saniyede bir okunur; izin gerektirmez | Fare/klavye dinleyicisi: izin ister. Ekran kilidi bildirimi: yalnızca kilitlenince çalışır. |
| Günün saati | Yerel saat, dört dilim | Gün doğumu/batımı: konum gerekir. |
| Karşılaşma | Koordinatör her adımda petlerin konumuna bakar; kural Core'da saf fonksiyon | Petlerin birbirini pencere olarak algılaması: gereksiz karmaşık. |

Kullanıcı "2 ve 3 ile başlayalım" dedi; ayrıntılar aşağıdaki gibi karara bağlandı.

## Tasarım

### Günün dilimleri

| Dilim | Saat (yerel) |
|---|---|
| Sabah | 06:00–11:00 |
| Gündüz | 11:00–18:00 |
| Akşam | 18:00–23:00 |
| Gece | 23:00–06:00 |

- Uykuya dalma cümleleri de dilime göredir: "İyi geceler" türü cümleler yalnızca akşam ve gece.
- Uyanma cümleleri dilime göredir: "Günaydın" türü cümleler yalnızca sabah; diğer dilimlerde saatten bağımsız uyanma cümleleri ("Ne kadar uyudum?").
- Boşta cümlelerine dilime özel cümleler eklenir (sabah: güne başlama; gündüz 12:00–14:00 arası: öğle yemeği; akşam: günün bitişi; gece: "Hâlâ uyumadın mı?"). Dilime özel cümle, o dilimin dışında hiç seçilmez. Her dilim ve dil için en az 4 özel boşta cümlesi; öğle yemeği için en az 2.
- Gece: kestirme rutininin ağırlığı 15 yerine 45, kestirme arası bekleme 120 sn yerine 60 sn, uyku adımı 20–60 sn yerine 60–180 sn. Diğer dilimlerde değerler aynı kalır.

### Kullanıcı uzakta

- Uzakta: son girişten beri 300 sn geçti. Döndü: uzaktayken bu süre 5 sn'nin altına düştü.
- Uzakta olunca her pet, o an oynadığı adım bitince uykuya geçer: esneme (varsa), sonra kullanıcı dönene kadar uyku. Uyku görseli yoksa oturma, o da yoksa bekleme pozunda kalır. Sürüklenen, düşen ya da sevilen pet önce onu bitirir.
- Dönünce: uyuyan pet esneyerek (varsa) uyanır, 1–2 sn bekler, rutinlerine döner. Yalnızca bir pet karşılama cümlesi söyler ("Hoş geldin!"; sabah diliminde ve o gün ilk dönüşse "Günaydın!" türü). Karşılama her dönüşte bir kez, olasılık 1,0.
- Uzaktayken pet konuşmaz (uykuya dalma cümlesi hariç) ve selamlaşmaz.
- Uzakta uykudan uyanış, kestirme bekleme süresini başlatır (pet karşıladıktan hemen sonra yeniden kestirmez).

### Karşılaşma

- Koşul: iki pet de rutin modunda, ayakta ya da yürüyor/koşuyor (uyumuyor, oturmuyor, esnemiyor), sürüklenmiyor; kullanıcı uzakta değil; görünen alanları üst üste binmiyor ve yatay aralıkları 24 noktadan az; ikisi de son 60 sn içinde selamlaşmamış; aynı çift son 180 sn içinde selamlaşmamış. Aynı adımda birden fazla çift uygunsa en yakın çift seçilir; aynı anda tek selamlaşma olur.
- Olan: ikisi de durur (hareket eden, fren yaparak; yön hareket halindeyken değişmez), durduktan sonra birbirine döner. Solda olan önce selam verir; balonu bitince diğeri karşılık verir. Sonra ikisi de 1–2 sn bekleyip yeni rutin seçer; ilk hareket adımlarında birbirlerinden uzaklaşan yöne giderler.
- Cümleler: selam ve karşılık için her dilde en az 6'şar cümle. Mümkünse karşıdaki petin adı geçer ("Selam Tarçın!"); ad cümleyi 26 karakterin üstüne çıkarıyorsa ya da fontta olmayan karakter içeriyorsa adsız cümle kullanılır.
- Konuşma Balonları kapalıysa ya da başka bir pet o an konuşuyorsa selamlaşma yine olur ama o balon atlanır; toplam duruş 8 sn'yi geçmez.
- Selamlaşma sırasında petlerden biri sürüklenir, sevilir ya da gizlenirse selamlaşma hemen biter; diğeri rutinine döner.

### Konuşma kuralları ile ilişki

- Karşılama, selam ve karşılık: olasılık 1,0; petin 20 sn aralığına takılmaz; ama başka bir petin açık balonunun yerine geçmez (söz boşalana kadar en fazla 2 sn bekler, sonra balonsuz devam eder). Sevme, kaldırma ve yere inme her zamanki gibi sözü alır.

### Maliyet

- Varlık ve saat saniyede bir kez okunur; karşılaşma denetimi mevcut ortak adımda yapılır, ek zamanlayıcı yoktur.
- Uzaktayken uyuyan petler pencere taşımaz.

## Uygulayana bırakılanlar

- Cümlelerin tam listesi.
- Selamlaşmada duruş sürelerinin 8 sn sınırı içindeki ayrıntısı.
- Doğrulama için başlatma argümanları (`--demo-away`, `--demo-hour <0-23>` gibi; önceki `--demo-*` kararlarıyla aynı).
