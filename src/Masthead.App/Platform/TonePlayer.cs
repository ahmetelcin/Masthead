using System.IO;
using System.Media;
using Masthead.App.Logging;
using Masthead.Core.Notifications;

namespace Masthead.App.Platform;

/// <summary>Programın içindeki bildirim seslerini çalar. Yenisi eskisini keser.</summary>
internal static class TonePlayer
{
    private static readonly Lock Gate = new();
    private static SoundPlayer? _player;

    public static void Play(string id, NoticeVolume volume) => _ = Task.Run(() =>
    {
        try
        {
            using var resource = typeof(TonePlayer).Assembly.GetManifestResourceStream($"tones/{id}.wav");
            if (resource is null)
                return;
            using var bytes = new MemoryStream();
            resource.CopyTo(bytes);
            var player = new SoundPlayer(new MemoryStream(NoticeTone.Scale(bytes.ToArray(), NoticeTone.Gain(volume))));
            player.Load();
            lock (Gate)
            {
                _player?.Stop();
                _player?.Dispose();
                _player = player;
                player.Play();
            }
        }
        catch (Exception e) when (e is InvalidOperationException or IOException)
        {
            FileLog.Write("tones", $"Couldn't play the notification sound: {e.Message}");
        }
    });
}
