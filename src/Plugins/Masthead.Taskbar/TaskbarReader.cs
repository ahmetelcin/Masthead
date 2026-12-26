using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using Masthead.Core.Content;
using Masthead.Progress;

namespace Masthead.Taskbar;

/// <summary>
/// Ana görev çubuğundaki düğmelerin ilerleme çubukları. Windows bunu erişilebilirlik üzerinden verir ve
/// değişince haber eder; yoklama gerekmez. Arayüz thread'inde kullanılmaz.
/// </summary>
/// <param name="changed">Bir çubuk çıktı, değişti veya kalktı; herhangi bir thread'de gelir.</param>
internal sealed class TaskbarReader(Action changed) : IDisposable
{
    /// <summary>Bazı programlar bitince çubuğunu kaldırmaz.</summary>
    private static readonly TimeSpan Stuck = TimeSpan.FromMinutes(5);
    private static readonly PropertyCondition Buttons = new(AutomationElement.ClassNameProperty, "Taskbar.TaskListButtonAutomationPeer");

    private readonly Dictionary<string, (string? Name, IslandIcon? Icon)> _programs = [];
    private readonly Dictionary<string, (double Value, long Since)> _values = [];
    private nint _window;
    private AutomationElement? _root;
    private AutomationPropertyChangedEventHandler? _handler;

    /// <returns>Yüzdesi belli olan işler; görev çubuğu bulunamazsa boş.</returns>
    public IReadOnlyList<ProgressItem> Read()
    {
        try
        {
            if (!Attach())
                return [];
            var cache = new CacheRequest { TreeScope = TreeScope.Element | TreeScope.Children };
            cache.Add(AutomationElement.NameProperty);
            cache.Add(AutomationElement.AutomationIdProperty);
            cache.Add(RangeValuePattern.ValueProperty);
            cache.Add(RangeValuePattern.MaximumProperty);
            AutomationElementCollection buttons;
            using (cache.Activate())
                buttons = _root!.FindAll(TreeScope.Descendants, Buttons);
            var items = new List<ProgressItem>();
            foreach (AutomationElement button in buttons)
            {
                if (Value(button) is { } value)
                    items.Add(Item(button.Cached.AutomationId, button.Cached.Name, value));
            }
            foreach (string gone in _values.Keys.Except(items.Select(i => i.Id)).ToArray())
                _values.Remove(gone);
            return [.. items.Where(i => Stopwatch.GetElapsedTime(_values[i.Id].Since) < Stuck).DistinctBy(i => i.Id)];
        }
        catch (Exception e) when (e is ElementNotAvailableException or COMException or InvalidOperationException or TimeoutException)
        {
            // Explorer yeniden başladı; sonraki okumada yeniden bağlanılır.
            Detach();
            return [];
        }
    }

    private static double? Value(AutomationElement button)
    {
        foreach (AutomationElement child in button.CachedChildren)
        {
            // Süresi belirsiz işlerde en büyük değer 0'dır; biten iş 1'de kalabilir.
            if (child.GetCachedPropertyValue(RangeValuePattern.MaximumProperty) is double max and > 0
                && child.GetCachedPropertyValue(RangeValuePattern.ValueProperty) is double value && value >= 0 && value < max)
                return value / max;
        }
        return null;
    }

    private ProgressItem Item(string automationId, string label, double value)
    {
        if (!_programs.TryGetValue(automationId, out var program))
            _programs[automationId] = program = AppIcons.OfProgram(automationId);
        // İçerik kimliğinin boyu sınırlı, yollar uzundur.
        string id = $"bar-{Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(automationId)), 0, 8)}";
        if (!_values.TryGetValue(id, out var last) || last.Value != value)
            _values[id] = (value, Stopwatch.GetTimestamp());
        return new ProgressItem(id, program.Name ?? TaskbarText.Name(label), value, Icon: program.Icon);
    }

    private bool Attach()
    {
        nint window = FindWindowEx(FindWindow("Shell_TrayWnd", null), 0, "Windows.UI.Composition.DesktopWindowContentBridge", null);
        if (window == _window && _root is not null)
            return true;
        Detach();
        if (window == 0)
            return false;
        _root = AutomationElement.FromHandle(window);
        _handler = (_, _) => changed();
        // Çubuk çıkınca ve kalkınca düğmenin yardım metni değişir.
        Automation.AddAutomationPropertyChangedEventHandler(_root, TreeScope.Descendants, _handler,
            RangeValuePattern.ValueProperty, AutomationElement.HelpTextProperty);
        _window = window;
        return true;
    }

    private void Detach()
    {
        if (_root is not null && _handler is not null)
        {
            try
            {
                Automation.RemoveAutomationPropertyChangedEventHandler(_root, _handler);
            }
            catch (Exception e) when (e is ElementNotAvailableException or COMException or InvalidOperationException or ArgumentException)
            {
            }
        }
        (_root, _handler, _window) = (null, null, 0);
    }

    public void Dispose() => Detach();

    [DllImport("user32.dll", EntryPoint = "FindWindowW", CharSet = CharSet.Unicode)]
    private static extern nint FindWindow(string name, string? title);

    [DllImport("user32.dll", EntryPoint = "FindWindowExW", CharSet = CharSet.Unicode)]
    private static extern nint FindWindowEx(nint parent, nint after, string name, string? title);
}
