using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using DynamicBaba.App.Platform;
using DynamicBaba.Core.Modules;
using DynamicBaba.Core.Shelf;

namespace DynamicBaba.App.Modules;

/// <summary>Adaya bırakılan dosyalar. Yalnızca yerleri bellekte durur; günlüğe yazılmaz.</summary>
internal sealed class ShelfModule(FileDrops drops) : IIslandModule
{
    private readonly Lock _gate = new();
    private readonly FileShelf _shelf = new();
    private IIslandContext? _context;
    private bool _dropping;
    private int? _peeked;
    private byte[]? _preview;

    public string Id => ShelfContent.ModuleId;

    public async Task StartAsync(IIslandContext context, CancellationToken ct)
    {
        _context = context;
        drops.Hovering += OnHovering;
        drops.Dropped += OnDropped;
        drops.Enabled = true;
        await Task.Delay(Timeout.Infinite, ct);
    }

    private void OnHovering(bool over) => Change(() => _dropping = over);

    // Küçük resimler ve yavaş sürücüler arayüzü bekletmesin.
    private void OnDropped(IReadOnlyList<string> paths) => Task.Run(() =>
    {
        // Listeye en çok bu kadarı girer; fazlası için simge okunmaz.
        var files = paths.Select((path, i) => Describe(path, withIcon: i < FileShelf.Max)).OfType<ShelfFile>().ToArray();
        Change(() => _shelf.Add(files));
    });

    private static ShelfFile? Describe(string path, bool withIcon)
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists && !Directory.Exists(path))
                return null;
            return new ShelfFile(path, file.Exists ? file.Length : null, withIcon ? ShellApp.FileImage(path, side: 48) : null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private void Change(Action change)
    {
        lock (_gate)
        {
            change();
            if (ShelfContent.List(_shelf.Files, _shelf.LeftOut, _dropping) is { } list)
                _context!.Publish(list);
            else
                _context!.Remove(ShelfContent.ListId);
            if (!_dropping && _shelf.Find(_peeked) is { } file)
                _context.Publish(ShelfContent.Detail(file, _preview));
            else
                _context.Remove(ShelfContent.DetailId);
        }
    }

    public Task OnPanelAsync(bool open, CancellationToken ct)
    {
        if (_context is null)
            return Task.CompletedTask;
        ShelfFile[] files;
        lock (_gate)
            files = [.. _shelf.Files];
        // Dosya sürüklendiği yere taşınmış olabilir. Yavaş sürücü kilidi tutmasın diye önce bakılır.
        var gone = open ? files.Where(f => !Path.Exists(f.Path)).Select(f => f.Id).ToHashSet() : [];
        Change(() =>
        {
            (_peeked, _preview) = (null, null);
            if (gone.Count > 0)
                _shelf.Keep(f => !gone.Contains(f.Id));
        });
        return Task.CompletedTask;
    }

    public Task OnActionAsync(string contentId, string actionId, CancellationToken ct)
    {
        ShelfFile? file;
        if (ShelfContent.Peeked(actionId) is { } id)
        {
            lock (_gate)
                file = _shelf.Find(id);
            byte[]? preview = file?.Size is null ? null : ShellApp.FileImage(file.Path, side: 256, thumbnailOnly: true);
            Change(() => (_peeked, _preview) = (id, preview));
            return Task.CompletedTask;
        }
        if (contentId == ShelfContent.ListId)
        {
            if (actionId == ShelfContent.ClearAction)
                Change(_shelf.Clear);
            return Task.CompletedTask;
        }
        lock (_gate)
            file = _shelf.Find(_peeked);
        if (file is null)
            return Task.CompletedTask;
        try
        {
            switch (actionId)
            {
                case ShelfContent.RemoveAction:
                    Change(() => _shelf.Remove(file.Id));
                    break;
                case ShelfContent.OpenAction:
                    Process.Start(new ProcessStartInfo(file.Path) { UseShellExecute = true })?.Dispose();
                    break;
                case ShelfContent.FolderAction:
                    // explorer yolun yalnızca kendisini tırnak içinde ister; dosya adında tırnak olamaz.
                    Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{file.Path}\""))?.Dispose();
                    break;
            }
        }
        catch (Win32Exception e)
        {
            _context!.Log($"Dosya açılamadı: {e.NativeErrorCode}"); // İleti dosyanın adını taşır, yazılmaz.
        }
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        drops.Enabled = false;
        drops.Hovering -= OnHovering;
        drops.Dropped -= OnDropped;
        return ValueTask.CompletedTask;
    }
}
