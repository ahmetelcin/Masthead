# Masthead

Windows 11 için ekranın üstünde duran, fareyle açılan küçük bir ada. C#, .NET 10, WPF.

## Modüller

Her biri ayarlardaki **Programlar** bölümünden açılıp kapatılır.

| Modül | Ne gösterir |
|---|---|
| Saat | Saat ve tarih |
| Müzik | Spotify, tarayıcı ve öteki oynatıcılar: şarkı, kapak, sarma, düğmeler; birden çoksa ikonlarıyla aralarında geçiş |
| Bildirimler | Windows bildirimleri: gelen hapta, son sekizi sayfada; aç, kopyala, 1 saat sustur, sil ve uygulamanın kendi düğmeleri |
| Zamanlayıcı | Geri sayım (hazır süreler veya elle: `20`, `1:30`, `45 sn`, `2 sa`) ve kronometre; süre dolunca bildirim ve ses. Aynı anda bir tane, ada yeniden açılınca sürer |
| SteelSeries (eklenti) | Arctis GameBuds pili; Sonar: ana ses ve kullanılan kanallar, klavyeden değişen kanalın bildirimi, sustur, ChatMix, medya EQ favorileri (klasik mod) |
| Ses | Windows'un sesi. SteelSeries eklentisi, ses tuşları Sonar'ı değiştirirken bunun yerine geçer; GG kapanınca, yayıncı modunda veya çıkış başka aygıttayken Windows'unki geri gelir |
| Uygulama sesleri | Ses çıkaran veya penceresi açık programların ayrı ayrı sesi, ses sayfasının altındaki ikinci menüde |
| Pil | Laptop |
| G-Helper (eklenti) | Güç modu, ısı, fanlar, sonraki mod |
| Bluetooth | Bağlı aygıtlar ve pilleri; Pil açıksa onun sayfasında |
| Mikrofon ve kamera | Bir program kullanırken adada turuncu (mikrofon) ve yeşil (kamera) nokta, başlarken kısa bir hap, sayfasında programın adı. Bütün mikrofonları susturur (kırmızı nokta), Windows'un izin sayfasını açar. Sonar sayılmaz |
| Küçük göstergeler | Caps Lock, Num Lock ve laptop ekranının parlaklığı değişince kısa bir hap. Ses ile bu program açıkken Windows'un kendi ses ve parlaklık göstergesi gizlenir |
| Hızlı denetimler | Wi-Fi, Bluetooth (kapatmak ikinci basışı ister), mikrofon, laptop ekranının parlaklığı, ses çıkışı seçimi (ses Sonar'dan geçiyorsa SteelSeries eklentisi bunun yerine Sonar kanallarının aygıtını seçtirir), ekran görüntüsü ve kilit. Yalnızca düğmeye basınca değiştirir |
| Dosya rafı | Adaya bırakılan en çok 20 dosya veya klasör; satırı sürükleyince başka yere bırakılır, hepsi birden de sürüklenebilir. Yalnızca dosyanın yeri bellekte durur, ada kapanınca silinir |
| Takvim | Hafta (büyük menüde ay) ve seçili günün etkinlikleri, başlamadan 10 dakika önce hap, kapalı adada sıradaki etkinlik. Windows takvimini ve istenirse Google Takvim'in gizli iCal adresini yalnızca okur; internete ancak adres verilirse çıkılır. Büyük menüde yazarak etkinlik eklenir ("yarın 19:30 maç"); "Google'a ekle" ayrıca Google Takvim'in dolu yeni etkinlik sayfasını tarayıcıda açar. Adres ve eklenenler bu bilgisayarda şifreli durur |
| Hava durumu | Şimdiki hava, sonraki saatler, büyük menüde beş gün, kapalı adada sıcaklık. Şehir ayarlarda yazılınca başlar; yalnızca şehir adı ve yaklaşık konumu gönderilir. Veriler [Open-Meteo](https://open-meteo.com) (CC BY 4.0); ücretsiz hizmeti ticari olmayan kullanım içindir |
| Pano geçmişi | Son 20 kopyalama (yazı ve resim); tıklayınca yeniden kopyalar, sabitlenebilir. Kapalı başlar, yalnızca bellekte durur, şifre yöneticilerinin işaretledikleri alınmaz |

Bildirim gelince ada kendi sesini çalar (ayarlarda on ses, ya da Windows'unki). Bunun için Windows'un standart bildirim
sesleri ada açıkken "Yok" yapılır, kapanınca geri konur; ada çökerse sonraki açılışta düzelir. Kendi sesini çalan
uygulamalara, aramalara ve alarmlara dokunulmaz.

Şarkı varken adanın tamamı kapağın rengini alır, çalarken panel müzik sayfasıyla açılır.

Panelde tekerlek sayfa değiştirir; sağdaki noktalara da tıklanabilir. Sayfayı sıralamak için noktasını
yukarı aşağı sürükle.

## Büyük menü

Açık adanın köşesindeki ev simgesi adayı büyük menüye çevirir: üstte programların simgeleri, altta müzik, söz,
ses ve pil kartları. Simgeye basınca o programın sayfası açılır. Fare çekilince menü kapanır.

Bu sayfalar küçük adadakilerden geniştir: müzikte sözler kayar, seste uygulamaların sesi de durur, bildirimlerde
sekiz satır ve yanında seçilenin tamamı görünür. Yazarken sayfa yenilenmez.

## Ayarlar

Büyük menüdeki çark, tray simgesine sol tık ya da sağ tık menüsündeki **Ayarlar** açar. **Menüler** bölümünde her
programın küçük adada ve büyük menüde görünüp görünmeyeceği kutusuna basarak, sırası kutuyu sürükleyerek seçilir;
üstündeki önizleme sonucu hemen gösterir. Büyük menüde kapatılanlar ok tuşunun arkasında durur; gizlenen program
çalışmaya ve uyarı vermeye devam eder. **Kapalı ada** bölümünde önce hapın bir yerine, sonra orada ne duracağına basılır.

## Kapalı ada

Sol, orta ve sağ bölümde ne duracağı ayarlardaki **Kapalı ada** bölümünden seçilir; boştayken ve müzik
çalarken ayrı ayrı. Bilgisi olmayan bölüm yer kaplamaz. Müzik çalarken bildirim gelirse ada ikiye bölünür.
Müzik çubukları gerçek sesi ölçmez.

## Bildirimler

Bir uygulamanın peş peşe gelen bildirimleri tek hapta birleşir. Bildirim dururken ses değişirse göstergesi
altındaki hapta çıkar. Mesajda doğrulama kodu varsa **Kopyala** yalnızca kodu alır. Sayfada bir satıra
tıklamak uygulamayı açar, üstünde durmak tamamını ikinci menüde gösterir. Silinen veya açılan bildirim
Windows'un listesinden de kalkar.

Uygulama bildirimden yanıtlamayı destekliyorsa ikinci menüde yazı kutusu çıkar: Enter gönderir, Esc vazgeçer.
Yazarken ada açık kalır. Metin gizliyken kutu gösterilmez, çünkü kime yazıldığı görünmez.

Hangi uygulamaların görüneceği ve metnin gizlenmesi ayarlardaki **Bildirimler** bölümündedir. Metinler
yalnızca bellekte durur; dosyaya, günlüğe veya internete gitmez. Windows'un kendi
balonu gizlenir (aynı bölümden açılır); arama ve alarmlar yine çıkar. Windows'ta **Rahatsız etmeyin** açıkken ada da
bildirim göstermez, gelenler sayfada birikir.

Düğmeler ve yeni bildirimin hemen fark edilmesi, Windows'un belgelenmemiş bildirim veritabanı
(`wpndatabase.db`, yalnızca okunur) ile çalışır. O okunamazsa liste iki saniyede bir okunur.

## Şarkı sözleri

Spotify'da çalan şarkının zamanlı sözü, ada açıkken ikinci menüde, kapalıyken küçük bir hapta görünür; hap
tıklamayı engellemez. Ne zaman ve nerede duracağı ayarlardaki **Müzik** bölümünden seçilir.

Sözler [LRCLIB](https://lrclib.net)'den alınır. Bunun için oraya yalnızca şarkı ve sanatçı adı gönderilir;
**Kapalı** seçilirse hiçbir şey gönderilmez. Spotify dışındaki oynatıcılar için söz aranmaz.

Tercihler `%LOCALAPPDATA%\Masthead\settings.json` dosyasındadır.

## Derleme ve deneme

```powershell
dotnet build src/Masthead.App -c Release
dotnet test tests/Masthead.Tests
```

`Masthead.exe --test song,lyrics,countdown,mixer,fakeapps,open` ayrı bir deneme adası açar. Gerçek modüller adıyla
eklenir: `spotify` (müzik), `volume`, `apps`, `battery`, `bluetooth`, `timer`. Eklentiler `plugins=<klasör>` ile gelir.

## Kaynaklar

Aşağıdaki aygıt ve programların resmî belgesi yok. Yalnızca protokol bilgisi (sorgu numaraları, bayt
düzeni, adresler, kısayol) bu projelerden öğrenildi; kodları kopyalanmadı veya çevrilmedi.

- [HeadsetControl](https://github.com/Sapd/HeadsetControl) (GPL-3.0): Arctis GameBuds pil sorgusu
- [G-Helper](https://github.com/seerge/g-helper) (GPL-3.0): ASUS ısı ve fan sensör numaraları, ayar dosyası alanları, mod kısayolu
- [SteelSeries-NET-API](https://github.com/DataNext27/SteelSeries-NET-API): Sonar'ın yerel adresleri

## Lisans

[MIT](LICENSE). Kullanılan paketler [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) dosyasındadır.
Site: <https://ahmetelcin.github.io/Masthead/>, gizlilik: <https://ahmetelcin.github.io/Masthead/privacy.html>.

Masthead; Spotify, SteelSeries, ASUS, Google, Apple veya Microsoft ile bağlantılı değildir. Adlar sahiplerinin
markalarıdır.
