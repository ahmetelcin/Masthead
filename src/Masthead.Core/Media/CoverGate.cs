using System.Security.Cryptography;

namespace Masthead.Core.Media;

/// <summary>
/// Kapağın o anki şarkıya ait olup olmadığını denetler. Şarkı değişince Windows bir süre önceki
/// kapağı verebilir; aynı resim ancak aynı albümde kabul edilir.
/// </summary>
public sealed class CoverGate
{
    private MediaTrack? _track;
    private byte[]? _hash;

    /// <param name="settled">Şarkı değişeli yeterince oldu; aynı resim artık eskiden kalmış olamaz.</param>
    /// <returns><c>false</c> ise resim önceki şarkıdan kalmıştır, gösterilmemeli.</returns>
    public bool Accept(MediaTrack track, ReadOnlySpan<byte> image, out bool isNew, bool settled = false)
    {
        byte[] hash = SHA256.HashData(image);
        bool same = _hash is not null && hash.AsSpan().SequenceEqual(_hash);
        isNew = !same || _track != track;
        if (same && !settled && track != _track && (track.Album.Length == 0 || track.Album != _track!.Album))
            return false;
        _track = track;
        _hash = hash;
        return true;
    }
}
