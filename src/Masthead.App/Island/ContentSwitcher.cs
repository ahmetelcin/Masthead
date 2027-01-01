using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Masthead.Core.Animation;

namespace Masthead.App.Island;

/// <summary>
/// İçerikler arasında geçiş yapar: eskisi iyice solmadan yenisi başlamaz, yenisi bulanıktan netleşir.
/// Böylece iki yazı okunur hâlde üst üste binmez.
/// </summary>
public sealed class ContentSwitcher(IslandAnimator animator) : Canvas
{
    private const double MaxBlur = 9, SlideDistance = 14, MinScale = 0.6;
    /// <summary>Eski içerik bunun altına inince yenisi belirmeye başlar.</summary>
    private const double Gone = 0.15;

    private sealed record Layer(object Identity, Border Host, Spring Opacity, ScaleTransform Scale, TranslateTransform Offset, int Direction, bool FromTop)
    {
        public BlurEffect? Blur { get; set; }
    }

    private readonly List<Layer> _layers = [];

    /// <summary>En son gösterilen içerik bu mu?</summary>
    public bool IsShown(object identity) => _layers.Count > 0 && _layers[^1].Identity.Equals(identity);

    /// <summary>
    /// İçeriği gösterir ve kapladığı boyutu döndürür. Kimlik aynıysa yerinde günceller.
    /// </summary>
    /// <param name="resized">Aynı görünüm yeniden gösteriliyorsa boyutunun değişmiş olabileceği.</param>
    /// <param name="direction">Yeni içerik aşağıdan (1) veya yukarıdan (-1) kayarak gelir.</param>
    /// <param name="fromTop">İçerik üst kenara yaslanır; boyu değişen menünün üst çubuğu yerinden oynamaz.</param>
    public Size Show(object identity, FrameworkElement view, bool resized = true, int direction = 0, bool fromTop = false)
    {
        var layer = _layers.Count > 0 && _layers[^1].Identity.Equals(identity) ? _layers[^1] : null;
        if (layer is null)
        {
            foreach (var old in _layers)
            {
                old.Opacity.Target = 0;
                old.Host.IsHitTestVisible = false;
            }
            var scale = new ScaleTransform();
            var offset = new TranslateTransform();
            layer = new Layer(identity,
                new Border { RenderTransform = new TransformGroup { Children = { scale, offset } }, Opacity = 0 },
                animator.Add(new Spring(0, 0.20, 1, 0.004), fades: true), scale, offset, direction, fromTop);
            _layers.Add(layer);
            Children.Add(layer.Host);
        }

        var host = layer.Host;
        if (host.Child == view && !resized)
            return new Size(host.Width, host.Height);
        // Aynı görünüm solmakta olan katmanda kalmış olabilir; iki yerde birden duramaz.
        if (view.Parent is Border previous && previous != host)
            previous.Child = null;
        host.Child = view;
        host.Width = host.Height = double.NaN;
        host.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        // Çift sayı: merkezlenince metin yarım piksele düşüp bulanıklaşmaz.
        host.Width = 2 * Math.Ceiling(host.DesiredSize.Width / 2);
        host.Height = 2 * Math.Ceiling(host.DesiredSize.Height / 2);
        return new Size(host.Width, host.Height);
    }

    /// <summary>Görünmeyen hap yeniden açılırken önceki içeriği bir an gözükmesin.</summary>
    public void Clear()
    {
        foreach (var layer in _layers)
        {
            animator.Remove(layer.Opacity);
            layer.Host.Child = null;
        }
        _layers.Clear();
        Children.Clear();
    }

    /// <param name="width">Hapın o anki boyu; içerik sığmıyorsa kesilmek yerine küçülür.</param>
    public void ApplyFrame(double centerX, double centerY, double width, double height)
    {
        bool blocked = false;
        // Büyük menüye geçerken eskisi de üstte kalır; büyüyen adayla aşağı kaymaz.
        bool top = _layers.Count > 0 && _layers[^1].FromTop;
        for (int i = 0; i < _layers.Count; i++)
        {
            var layer = _layers[i];
            bool newest = i == _layers.Count - 1;
            if (!newest && layer.Opacity is { IsSettled: true, Value: 0 })
            {
                animator.Remove(layer.Opacity);
                Children.Remove(layer.Host);
                _layers.RemoveAt(i--);
                continue;
            }
            if (newest)
                layer.Opacity.Target = blocked ? 0 : 1;
            else
                blocked |= layer.Opacity.Value > Gone;

            double opacity = Math.Clamp(layer.Opacity.Value, 0, 1);
            layer.Host.Opacity = opacity;
            SetBlur(layer, newest && Quality.Current.Blur && !Motion.Reduced ? (1 - opacity) * MaxBlur : 0);
            double scale = Math.Clamp(Math.Min(width / Math.Max(layer.Host.Width, 1), layer.FromTop ? 1 : height / Math.Max(layer.Host.Height, 1)), MinScale, 1);
            layer.Scale.ScaleX = layer.Scale.ScaleY = scale;
            layer.Offset.X = centerX - layer.Host.Width / 2 * scale;
            layer.Offset.Y = centerY - (top || layer.FromTop ? height : layer.Host.Height * scale) / 2 + layer.Direction * SlideDistance * (1 - opacity) * (newest && !Motion.Reduced ? 1 : 0);
        }
    }

    private static void SetBlur(Layer layer, double radius)
    {
        if (radius < 0.3)
        {
            // Efekt takılı kaldıkça içerik her güncellemede yeniden bulanıklaştırılırdı.
            if (layer.Blur is not null)
                layer.Host.Effect = layer.Blur = null;
            return;
        }
        if (layer.Blur is null)
            layer.Host.Effect = layer.Blur = new BlurEffect { RenderingBias = RenderingBias.Performance, KernelType = KernelType.Box };
        layer.Blur.Radius = radius;
    }
}
