# DynamicBaba

Windows 11 için ekranın üstünde duran, fareyle açılan küçük bir ada. C#, .NET 10, WPF.

## Modüller

Her biri tray menüsündeki **Modüller** altından açılıp kapatılır.

| Modül | Ne gösterir |
|---|---|
| Saat | Saat ve tarih |
| Müzik | Spotify, tarayıcı ve öteki oynatıcılar: şarkı, kapak, sarma, düğmeler; birden çoksa ikonlarıyla aralarında geçiş |
| SteelSeries Sonar | Ana ses ve kullanılan kanallar, klavyeden değişen kanalın bildirimi, sustur, ChatMix, medya EQ favorileri (klasik mod) |
| Ses | Ses tuşlarının değiştirdiği ses; Sonar açıkken ana ses Sonar sayfasındadır |
| Uygulama sesleri | Ses çıkaran veya penceresi açık programların ayrı ayrı sesi, ses sayfasının altındaki ikinci menüde |
| Pil | Laptop ve Arctis GameBuds |
| G-Helper | Güç modu, ısı, fanlar, sonraki mod |
| Bluetooth | Bağlı aygıtlar ve pilleri; Pil açıksa onun sayfasında |

Şarkı varken adanın tamamı kapağın rengini alır, çalarken panel müzik sayfasıyla açılır.

Panelde tekerlek sayfa değiştirir; sağdaki noktalara da tıklanabilir. Sayfayı sıralamak için noktasını
yukarı aşağı sürükle.

## Kapalı ada

Sol, orta ve sağ bölümde ne duracağı tray menüsündeki **Kapalı ada** altından seçilir; boştayken ve müzik
çalarken ayrı ayrı. Bilgisi olmayan bölüm yer kaplamaz. Müzik çalarken bildirim gelirse ada ikiye bölünür.
Müzik çubukları gerçek sesi ölçmez.

## Şarkı sözleri

Spotify'da çalan şarkının zamanlı sözü, ada açıkken ikinci menüde, kapalıyken küçük bir hapta görünür; hap
tıklamayı engellemez. Ne zaman ve nerede duracağı tray menüsündeki **Şarkı sözü** altından seçilir.

Sözler [LRCLIB](https://lrclib.net)'den alınır. Bunun için oraya yalnızca şarkı ve sanatçı adı gönderilir;
**Kapalı** seçilirse hiçbir şey gönderilmez. Spotify dışındaki oynatıcılar için söz aranmaz.

Tercihler `%LOCALAPPDATA%\DynamicBaba\settings.json` dosyasındadır.

## Derleme ve deneme

```powershell
dotnet build src/DynamicBaba.App -c Release
dotnet test tests/DynamicBaba.Tests
```

`DynamicBaba.exe --test song,lyrics,countdown,mixer,fakeapps,open` ayrı bir deneme adası açar. Gerçek modüller adıyla
eklenir: `spotify` (müzik), `sonar`, `volume`, `apps`, `battery`, `ghelper`, `bluetooth`.

## Kaynaklar

Aşağıdaki aygıt ve programların resmî belgesi yok. Yalnızca protokol bilgisi (sorgu numaraları, bayt
düzeni, adresler, kısayol) bu projelerden öğrenildi; kodları kopyalanmadı veya çevrilmedi.

- [HeadsetControl](https://github.com/Sapd/HeadsetControl) (GPL-3.0): Arctis GameBuds pil sorgusu
- [G-Helper](https://github.com/seerge/g-helper) (GPL-3.0): ASUS ısı ve fan sensör numaraları, ayar dosyası alanları, mod kısayolu
- [SteelSeries-NET-API](https://github.com/DataNext27/SteelSeries-NET-API): Sonar'ın yerel adresleri
