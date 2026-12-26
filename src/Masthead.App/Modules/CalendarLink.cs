using Masthead.App.Platform;
using Masthead.Core.Languages;

namespace Masthead.App.Modules;

/// <summary>
/// Kullanıcının yapıştırdığı gizli iCal bağlantısı. Bağlantıyı bilen takvimi okuyabildiği için şifreli saklanır,
/// ekranda ve günlükte gösterilmez.
/// </summary>
public sealed class CalendarLink
{
    private readonly SecretFile _file;

    /// <param name="path">Şifreli dosya; <c>null</c> ise saklanmaz.</param>
    public CalendarLink(string? path)
    {
        _file = new SecretFile(path);
        Address = Parse(_file.Read());
    }

    public Uri? Address { get; private set; }

    /// <summary>Ayarlarda görünen durum.</summary>
    public string Status { get; private set; } = Texts.Get("calendar.connecting");

    public event Action? Changed;

    /// <summary>Herhangi bir thread'den gelebilir.</summary>
    public event Action? StatusChanged;

    /// <returns>Metin bir takvim bağlantısı değilse veya saklanamadıysa açıklaması.</returns>
    public string? Set(string text)
    {
        if (Parse(text) is not { } address)
            return Texts.Get("calendar.notLink");
        if (!_file.Write(address.AbsoluteUri))
            return Texts.Get("calendar.linkNotSaved");
        (Address, Status) = (address, Texts.Get("calendar.connecting"));
        Changed?.Invoke();
        return null;
    }

    public void Remove()
    {
        _file.Write(null);
        Address = null;
        Changed?.Invoke();
    }

    public void Report(string status)
    {
        if (status == Status)
            return;
        Status = status;
        StatusChanged?.Invoke();
    }

    /// <summary>Şifresiz (http) bağlantı kabul edilmez; adresi yoldaki herkes görürdü. Bu bilgisayarın kendisi hariç.</summary>
    private static Uri? Parse(string? text)
    {
        string link = text?.Trim() ?? "";
        if (link.StartsWith("webcal://", StringComparison.OrdinalIgnoreCase))
            link = string.Concat("https", link.AsSpan("webcal".Length));
        return Uri.TryCreate(link, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback) ? uri : null;
    }
}
