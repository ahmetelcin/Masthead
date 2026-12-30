using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Automation;

namespace Masthead.Taskbar;

/// <summary>Bir düğmedeki çubuk ve düğmenin programı.</summary>
internal sealed record ButtonBar(BarReading Bar, string AutomationId, string Label);

/// <summary>
/// Görev çubuklarındaki düğmelerin ilerleme çubukları. Windows bunu erişilebilirlik üzerinden verir ve
/// değişince haber eder; yalnızca okunur. Arayüz thread'inde kullanılmaz.
/// </summary>
/// <param name="changed">Bir çubuk çıktı, değişti veya kalktı; herhangi bir thread'de gelir.</param>
internal sealed class TaskbarReader(Action changed) : IDisposable
{
    private static readonly PropertyCondition Buttons = new(AutomationElement.ClassNameProperty, "Taskbar.TaskListButtonAutomationPeer");

    private readonly Dictionary<nint, (AutomationElement Root, AutomationPropertyChangedEventHandler Handler)> _bars = [];

    /// <param name="otherScreens">Öteki ekranların görev çubuklarına da bakılsın.</param>
    /// <returns>Görev çubuğu okunamadıysa <c>null</c>; çubuk yoksa boş liste.</returns>
    public IReadOnlyList<ButtonBar>? Read(bool otherScreens)
    {
        try
        {
            Attach(Windows(otherScreens));
            var cache = new CacheRequest { TreeScope = TreeScope.Element | TreeScope.Children };
            cache.Add(AutomationElement.NameProperty);
            cache.Add(AutomationElement.AutomationIdProperty);
            cache.Add(RangeValuePattern.ValueProperty);
            cache.Add(RangeValuePattern.MaximumProperty);
            var found = new List<ButtonBar>();
            int count = 0;
            foreach (var (root, _) in _bars.Values)
            {
                AutomationElementCollection buttons;
                using (cache.Activate())
                    buttons = root.FindAll(TreeScope.Descendants, Buttons);
                count += buttons.Count;
                foreach (AutomationElement button in buttons)
                {
                    if (Bar(button) is { } bar)
                        found.Add(new(bar, button.Cached.AutomationId, button.Cached.Name));
                }
            }
            // Düğmesiz görev çubuğu: Explorer henüz kuruluyor.
            return count == 0 ? null : [.. found.DistinctBy(b => b.Bar.Key)];
        }
        catch (Exception e) when (e is ElementNotAvailableException or COMException or InvalidOperationException or TimeoutException)
        {
            // Explorer yeniden başladı; sonraki okumada yeniden bağlanılır.
            Detach();
            return null;
        }
    }

    private static BarReading? Bar(AutomationElement button)
    {
        foreach (AutomationElement child in button.CachedChildren)
        {
            bool determinate = child.GetCachedPropertyValue(RangeValuePattern.MaximumProperty) is double and > 0;
            if (!determinate && child.Cached.AutomationId != "ProgressIndicator")
                continue;
            // Süresi belirsiz işlerde değer ve en büyük değer yoktur.
            double? fraction = determinate && child.GetCachedPropertyValue(RangeValuePattern.ValueProperty) is double value and >= 0
                ? BarStates.Fraction(value, (double)child.GetCachedPropertyValue(RangeValuePattern.MaximumProperty))
                : null;
            string name = child.Cached.Name;
            return new BarReading(Key(button.Cached.AutomationId), fraction,
                fraction is null ? BarState.Normal : BarStates.Parse(name), fraction is null ? null : name);
        }
        return null;
    }

    /// <summary>İçerik kimliğinin boyu sınırlı, yollar uzundur.</summary>
    private static string Key(string automationId) => $"bar-{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(automationId)), 0, 8)}";

    private static List<nint> Windows(bool otherScreens)
    {
        var windows = new List<nint>();
        foreach (string name in otherScreens ? ["Shell_TrayWnd", "Shell_SecondaryTrayWnd"] : new[] { "Shell_TrayWnd" })
        {
            nint tray = 0;
            while ((tray = FindWindowEx(0, tray, name, null)) != 0)
            {
                if (FindWindowEx(tray, 0, "Windows.UI.Composition.DesktopWindowContentBridge", null) is var bridge and not 0)
                    windows.Add(bridge);
            }
        }
        return windows;
    }

    private void Attach(List<nint> windows)
    {
        if (_bars.Count == windows.Count && windows.All(_bars.ContainsKey))
            return;
        Detach();
        foreach (nint window in windows)
        {
            var root = AutomationElement.FromHandle(window);
            AutomationPropertyChangedEventHandler handler = (_, _) => changed();
            // Çubuk çıkınca ve kalkınca düğmenin yardım metni değişir.
            Automation.AddAutomationPropertyChangedEventHandler(root, TreeScope.Descendants, handler,
                RangeValuePattern.ValueProperty, AutomationElement.HelpTextProperty);
            _bars[window] = (root, handler);
        }
    }

    private void Detach()
    {
        foreach (var (root, handler) in _bars.Values)
        {
            try
            {
                Automation.RemoveAutomationPropertyChangedEventHandler(root, handler);
            }
            catch (Exception e) when (e is ElementNotAvailableException or COMException or InvalidOperationException or ArgumentException)
            {
            }
        }
        _bars.Clear();
    }

    public void Dispose() => Detach();

    [DllImport("user32.dll", EntryPoint = "FindWindowExW", CharSet = CharSet.Unicode)]
    private static extern nint FindWindowEx(nint parent, nint after, string name, string? title);
}
