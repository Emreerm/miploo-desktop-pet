// Generated from Sources/ScreenPetCore/GreetingExchanges+Turkish.swift; do not retype.
// SpeechPoolsParityTests compares the table with the Swift file at test time.
namespace Miploo.Core;

public sealed partial record GreetingExchange
{
    internal static readonly IReadOnlyList<GreetingExchange> Turkish = Array.AsReadOnly([.. TurkishHellos(), .. TurkishChat(), .. TurkishDayParts()]);

    private static GreetingExchange[] TurkishHellos() =>
    [
        Make("nereye", "Selam! Nereye böyle?", named: "Selam {name}! Nereye?", reply: "Şöyle bir turluyorum."),
        Make("kimleri", "Ooo, kimleri görüyorum!", named: "Ooo, {name} gelmiş!", reply: "Geldim ya, özledin mi?"),
        Make("naber", "Naber, nasılsın?", named: "{name}, naber?", reply: "İyilik, sağlık!"),
        Make("ariyordum", "Tam seni arıyordum!", named: "{name}! Seni arıyordum!", reply: "İşte buradayım!", namedReply: "Buradayım {name}!"),
        Make("tesaduf", "Aa, ne tesadüf!", named: "Aa, {name}! Ne tesadüf!", reply: "Ekran küçük, olur böyle."),
        Make("komsu", "Selam komşu!", named: "{name} komşum, selam!", reply: "Sana da selam komşu!", namedReply: "Sana da selam {name}!"),
        Make("ayakustu", "Ayaküstü bir merhaba!", reply: "Merhaba, merhaba!", namedReply: "Merhaba {name}!"),
        Make("ozledim", "Seni özlemişim!", named: "{name}, seni özlemişim!", reply: "Ben de seni, hem de çok!"),
        Make("gorusmeyeli", "Görüşmeyeli çok oldu!", named: "{name}! Çok oldu ya!", reply: "Üç dakika oldu daha!"),
        Make("keyifler", "Keyifler nasıl?", named: "{name}, keyifler nasıl?", reply: "Keyfim yerinde, sağ ol!", namedReply: "Yerinde, sağ ol {name}!"),
    ];

    private static GreetingExchange[] TurkishChat() =>
    [
        Make("uyku", "Bugün kaç kere uyudun?", named: "{name}, kaç kere uyudun?", reply: "Saymayı bıraktım…"),
        Make("tok", "Karnın tok mu?", named: "{name}, karnın tok mu?", reply: "Tatlıya her zaman yer var!"),
        Make("bizimki", "Bizimki yine çalışıyor.", reply: "Bir mola versin artık!"),
        Make("imlec", "Fare imlecini gördün mü?", reply: "Gördüm, yakalayamadım!"),
        Make("kenar", "Ekranın ucuna gittin mi?", reply: "Gittim, ötesi yokmuş!"),
        Make("tuyler", "Bugün ışıl ışılsın!", named: "{name}, ışıl ışılsın!", reply: "Sağ ol, kendime bakarım!"),
        Make("kuyruk", "Kuyruğun ne kadar kabarık!", named: "{name}, kuyruğun şahane!", reply: "Bugün fön çektirdim!"),
        Make("pencere", "Pencereden baktın mı?", named: "{name}, dışarı baktın mı?", reply: "Baktım, bir şey kıpırdadı!"),
        Make("hava", "Bugün hava güzel mi?", reply: "Camdan güzel görünüyor."),
        Make("yaris", "Yarışalım mı?", named: "{name}, yarışalım mı?", reply: "Sonra, şimdi üşeniyorum."),
        Make("sik", "Bugün çok şıksın!", named: "{name}, bugün çok şıksın!", reply: "Sen de fena değilsin!"),
        Make("yuruyus", "Birlikte yürüyelim mi?", named: "{name}, yürüyelim mi?", reply: "Şimdi değil, dinleniyorum."),
        Make("ruya", "Rüyanda ne gördün?", reply: "Kocaman bir mama kabı!"),
        Make("simge", "Masaüstü ne kalabalık!", reply: "Bizden çok simge var!"),
        Make("klavye", "Klavye sesi ninni gibi.", reply: "Bayılıyorum o tıkırtıya."),
        Make("kose", "Sıcak bir köşe buldum!", reply: "Bana da yer aç biraz!", namedReply: "Bana da yer aç {name}!"),
        Make("gerinme", "Bugün gerindin mi?", named: "{name}, gerindin mi?", reply: "Üç kere, hem de uzun uzun!"),
        Make("yumak", "Oyuncağımı gördün mü?", reply: "Çöp kutusuna bak bence!"),
        Make("benim", "Burası benim köşem ama!", reply: "Paylaşırız, ekran geniş!"),
        Make("sikildim", "Canım sıkıldı biraz.", reply: "Gel, imleci kovalayalım!", namedReply: "Gel {name}, imleç avına!"),
        Make("tatli", "Sen hep böyle tatlı mısın?", reply: "Elimde değil, doğuştan!"),
        Make("sessiz", "Şşt, bizimki odaklandı.", reply: "Pati ucunda geçiyorum."),
        Make("okuyor", "Bizimki ne okuyor acaba?", reply: "Bilmem, çok uzun bir şey."),
        Make("bugun", "Bugün ne yaptın?", named: "{name}, bugün ne yaptın?", reply: "Bol bol esnedim."),
        Make("saklambac", "Saklambaç oynayalım mı?", named: "{name}, saklambaç?", reply: "Önce sen saklan!"),
        Make("pati", "Çak bir pati!", named: "{name}, çak bir pati!", reply: "Hop! Çaktım bile."),
        Make("mama", "Mama kabı dolu muydu?", reply: "Doluydu, şimdi bomboş!"),
    ];

    private static GreetingExchange[] TurkishDayParts() =>
    [
        Make("gunaydin", DayPart.Morning, "Günaydın! Uyandın mı?", named: "Günaydın {name}!", reply: "Daha yarı uyanığım…"),
        Make("kahvalti", DayPart.Morning, "Kahvaltı ettin mi?", named: "{name}, kahvaltı ettin mi?", reply: "Mamamı silip süpürdüm!"),
        Make("enerji", DayPart.Morning, "Sabah sabah ne bu enerji?", reply: "Güneş yüzüme vurdu!"),
        Make("kahve", DayPart.Morning, "Bizimki kahvesini içti mi?", reply: "İçiyor, az sonra uyanır."),
        Make("toplanti", DayPart.Day, "Bizimki toplantıda galiba.", reply: "Şşt, sessiz yürüyelim."),
        Make("yogun", DayPart.Day, "Bizimki bugün çok yoğun.", reply: "Biz de yoğunuz, uykudan!"),
        Make("gunduz", DayPart.Day, "Gündüz uykusu çeksek mi?", named: "{name}, kestirelim mi?", reply: "Ben çoktan başladım bile."),
        Make("mesai", DayPart.Day, "Mesai bitmedi mi daha?", named: "{name}, mesai bitmedi mi?", reply: "Daha biraz var, sabret."),
        Make("aksamlar", DayPart.Evening, "İyi akşamlar!", named: "İyi akşamlar {name}!", reply: "Sana da iyi akşamlar!"),
        Make("yemek", DayPart.Evening, "Akşam yemeği ne acaba?", reply: "Mis gibi kokular geliyor!"),
        Make("isbitti", DayPart.Evening, "Bizimki işi bıraktı mı?", reply: "Bırakır, akşam oldu artık."),
        Make("gunun", DayPart.Evening, "Günün nasıl geçti?", named: "{name}, günün nasıl geçti?", reply: "Yedim, uyudum, harikaydı!"),
        Make("uyumadin", DayPart.Night, "Sen de mi uyumadın?", named: "{name}, uyumadın mı?", reply: "Bizimki yatmadan yatmam."),
        Make("gezinti", DayPart.Night, "Gece gezintisi mi?", reply: "Ay ışığında yürüyorum."),
        Make("ayakta", DayPart.Night, "Bizimki hâlâ ayakta!", reply: "Bir de bana yat diyor!"),
        Make("esneme", DayPart.Night, "Esniyorum, sen de mi?", named: "{name}, esniyorum…", reply: "Bak, şimdi ben de esnedim."),
    ];
}
