# DynamicBaba

Windows 11 için ekranın üstünde duran, fareyle açılan küçük bir ada. C#, .NET 10, WPF.

## Modüller

Her biri tray menüsündeki **Modüller** altından açılıp kapatılır.

| Modül | Ne gösterir |
|---|---|
| Saat | Başka etkinlik yokken ana hapta |
| Spotify | Şarkı, kapak, sarma ve oynatma düğmeleri |
| SteelSeries Sonar | Kanal sesleri, sustur, ChatMix, medya EQ favorileri (klasik mod) |
| Ses | Ses tuşlarının değiştirdiği ses; Sonar açıkken Sonar'ın ana sesi |
| Pil | Laptop ve Arctis GameBuds |
| G-Helper | Güç modu, ısı, fanlar, sonraki mod |
| Bluetooth | Bağlı aygıtlar ve pilleri |

Panelde tekerlek sayfa değiştirir. Sayfayı sıralamak için başlığından tutup sağa sola sürükle.
Tercihler `%LOCALAPPDATA%\DynamicBaba\settings.json` dosyasındadır.

## Derleme ve deneme

```powershell
dotnet build src/DynamicBaba.App -c Release
dotnet test tests/DynamicBaba.Tests
```

`DynamicBaba.exe --test song,countdown,mixer,open` ayrı bir deneme adası açar. Gerçek modüller adıyla
eklenir: `spotify`, `sonar`, `volume`, `battery`, `ghelper`, `bluetooth`.

## Kaynaklar

Aşağıdaki aygıt ve programların resmî belgesi yok. Yalnızca protokol bilgisi (sorgu numaraları, bayt
düzeni, adresler, kısayol) bu projelerden öğrenildi; kodları kopyalanmadı veya çevrilmedi.

- [HeadsetControl](https://github.com/Sapd/HeadsetControl) (GPL-3.0): Arctis GameBuds pil sorgusu
- [G-Helper](https://github.com/seerge/g-helper) (GPL-3.0): ASUS ısı ve fan sensör numaraları, ayar dosyası alanları, mod kısayolu
- [SteelSeries-NET-API](https://github.com/DataNext27/SteelSeries-NET-API): Sonar'ın yerel adresleri
