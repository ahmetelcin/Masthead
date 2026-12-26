namespace DynamicBaba.Core.Content;

/// <summary>Kapalı adanın bir bölümünde durabilecekler. Adları ayar dosyasına yazılır, değiştirilmemeli.</summary>
public enum ClosedSlot { Empty, Time, Date, Laptop, Earbuds, Volume, Mode, Cpu, Cover, Title, Bars, Timer, Event, Weather }

/// <summary>Modülün kapalı adada gösterilebilecek kısa bilgisi; ör. laptop pili.</summary>
public sealed record IslandFact(ClosedSlot Slot, string Text, IslandIcon? Icon = null);
