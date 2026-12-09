# Miploo for Windows Privacy Policy

Last updated: 9 December 2026

Miploo is a small Windows app that shows pixel art pets on your screen. It lives in the notification area, next to the clock. This policy covers Miploo from the Microsoft Store and the zip version downloaded from GitHub.

## What Miploo collects

Nothing. Miploo collects no personal data, no usage data, no analytics and no crash reports. It has no account and no sign-in, shows no ads and does no tracking.

## Network

Miploo makes no network requests. It works fully offline.

To make a pet, you copy a text prompt from Miploo and paste it yourself, with a photo of your pet, into a ChatGPT chat. That happens in ChatGPT, a separate service of OpenAI, under your own account and its own privacy policy. Miploo never sends your photo anywhere and never sees it; it only reads the finished sprite sheet image that you choose to import. *Copy Prompt* only puts text on the clipboard; Miploo never reads the clipboard.

## What stays on your PC

- **Pets:** the sprite sheets you import and the frames cut from them, and each pet's name.
- **Settings:** pet size, speech bubbles on or off, language, hidden pets, whether the first-launch tour has run.
- **A log file**, `miploo.log` (at most 256 KB, plus one older copy), with start-up facts for troubleshooting: versions, screen size and scale, which pets started, and the kind of any error. When a full-screen program makes the pets step aside, it records that program's file name (for example `vlc.exe`), never a window title. It never leaves your PC unless you send it yourself.
- **Start with Windows:** in the Microsoft Store version, Windows keeps it as the app's startup task (*Settings > Apps > Startup*); in the zip version, as an entry in your user's Run key in the registry.

Where these files are:

- Microsoft Store version: the app's own folder, `%LOCALAPPDATA%\Packages\<Miploo's package folder>\LocalState`.
- Zip version: `%LOCALAPPDATA%\Miploo`.

They are stored only on your PC and are not shared with anyone, including the developer.

Miploo also reads Windows' "time since the last keyboard, mouse or touch input", once a second while a pet is on screen, so pets can fall asleep while you are away. It does not see what you type or where you click, and it stores nothing about it. To step aside for full-screen programs it looks at the size of the window in front and its program file name; it does not read the window's contents or title.

## Deleting your data

- **One pet:** paw menu > *Import Sprite Sheet…*, select the pet, click the trash can. The pet's files move to the Recycle Bin.
- **Everything, Microsoft Store version:** uninstall Miploo (right-click it in the Start menu > *Uninstall*, or *Settings > Apps > Installed apps*). Windows removes the app together with its folder, its pets and settings.
- **Everything, zip version:** turn *Start with Windows* off, quit Miploo (paw menu > *Quit Miploo*), then delete the folder you unzipped it to and the folder `%LOCALAPPDATA%\Miploo` (type it into File Explorer's address bar).

## Children

Miploo collects no data from anyone, children included.

## Changes

If this policy changes, the new version is published at the same address with a new date.

## Contact

Questions about privacy: use the support link on Miploo's Microsoft Store page, which opens the project's issue tracker on GitHub.

---

# Miploo Windows Gizlilik Politikası

Son güncelleme: 9 Aralık 2026

Miploo, ekranınızda piksel art petler gösteren küçük bir Windows uygulamasıdır. Saatin yanındaki bildirim alanında yaşar. Bu politika hem Microsoft Store'daki Miploo'yu hem de GitHub'dan indirilen zip sürümünü kapsar.

## Miploo neler toplar

Hiçbir şey. Miploo kişisel veri, kullanım verisi, analitik ya da çökme raporu toplamaz. Hesap ve oturum açma yoktur, reklam göstermez, izleme yapmaz.

## Ağ

Miploo hiçbir ağ isteği yapmaz; tamamen çevrimdışı çalışır.

Pet yapmak için Miploo'dan bir prompt metni kopyalar ve onu evcil hayvanınızın fotoğrafıyla birlikte kendiniz bir ChatGPT sohbetine yapıştırırsınız. Bu adım, OpenAI'nin ayrı bir hizmeti olan ChatGPT'de, kendi hesabınızla ve onun gizlilik politikasına göre gerçekleşir. Miploo fotoğrafınızı hiçbir yere göndermez, onu görmez bile; yalnızca içe aktarmayı seçtiğiniz bitmiş sprite sayfasını okur. *Prompt Kopyala* yalnızca panoya metin koyar; Miploo panoyu hiç okumaz.

## Bilgisayarınızda kalanlar

- **Petler:** içe aktardığınız sprite sayfaları, onlardan kesilen kareler ve her petin adı.
- **Ayarlar:** pet boyutu, konuşma balonlarının açık ya da kapalı olması, dil, gizlenen petler, ilk açılış turunun yapılıp yapılmadığı.
- **Bir kayıt dosyası**, `miploo.log` (en çok 256 KB, artı bir eski kopya): sorun gidermek için açılış bilgileri; sürümler, ekran boyutu ve ölçeği, hangi petlerin başladığı ve olası hataların türü. Tam ekran bir program petleri kenara çektirdiğinde o programın dosya adını yazar (örneğin `vlc.exe`), pencere başlığını asla yazmaz. Siz göndermedikçe bilgisayarınızdan çıkmaz.
- **Windows ile Başlat:** Microsoft Store sürümünde Windows bunu uygulamanın başlangıç görevi olarak tutar (*Ayarlar > Uygulamalar > Başlangıç*); zip sürümünde kayıt defterinde kullanıcınızın Run anahtarında bir girdi olarak.

Bu dosyaların yeri:

- Microsoft Store sürümü: uygulamanın kendi klasörü, `%LOCALAPPDATA%\Packages\<Miploo'nun paket klasörü>\LocalState`.
- Zip sürümü: `%LOCALAPPDATA%\Miploo`.

Bunlar yalnızca bilgisayarınızda durur; geliştirici dahil kimseyle paylaşılmaz.

Miploo ayrıca, ekranda bir pet varken saniyede bir, Windows'un "son klavye, fare ya da dokunma girdisinden bu yana geçen süre" bilgisini okur; böylece siz uzaktayken petler uykuya dalabilir. Ne yazdığınızı ya da nereye tıkladığınızı görmez, bu bilgiden hiçbir şey saklamaz. Tam ekran programlar için kenara çekilmek üzere öndeki pencerenin boyutuna ve program dosya adına bakar; pencerenin içeriğini ya da başlığını okumaz.

## Verilerinizi silmek

- **Tek bir pet:** pati menüsü > *Sprite Sayfası İçe Aktar…*, peti seçin, çöp kutusu simgesine tıklayın. Petin dosyaları Geri Dönüşüm Kutusu'na taşınır.
- **Hepsi, Microsoft Store sürümü:** Miploo'yu kaldırın (Başlat menüsünde sağ tıklayıp *Kaldır*, ya da *Ayarlar > Uygulamalar > Yüklü uygulamalar*). Windows uygulamayı klasörü, petleri ve ayarlarıyla birlikte kaldırır.
- **Hepsi, zip sürümü:** *Windows ile Başlat*'ı kapatın, Miploo'dan çıkın (pati menüsü > *Miploo'dan Çık*), sonra zip'i çıkardığınız klasörü ve `%LOCALAPPDATA%\Miploo` klasörünü silin (Dosya Gezgini'nin adres çubuğuna aynen yazın).

## Çocuklar

Miploo, çocuklar dahil hiç kimseden veri toplamaz.

## Değişiklikler

Bu politika değişirse yeni hali aynı adreste, yeni tarihle yayımlanır.

## İletişim

Gizlilikle ilgili sorularınız için Miploo'nun Microsoft Store sayfasındaki destek bağlantısını kullanın; projenin GitHub'daki issue sayfasını açar.
