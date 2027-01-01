using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Masthead.App.Island;
using Masthead.Core.Languages;

namespace Masthead.App.Settings;

/// <summary>
/// Kurulumun açılışı: ada hapı belirir, birkaç dilde selam verir, sonra küçülüp sayfadaki logonun yerine oturur.
/// Tıklamak, Enter, Boşluk ya da Esc geçer.
/// </summary>
internal sealed class SetupIntro : Grid
{
    private const double GreetingWidth = 330, GreetingHeight = 108;
    private static readonly TimeSpan Greeting = TimeSpan.FromMilliseconds(620);
    private static readonly IEasingFunction Out = new CubicEase { EasingMode = EasingMode.EaseOut };

    private readonly TextBlock _text = new()
    {
        FontSize = 38,
        FontWeight = FontWeights.SemiBold,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        Opacity = 0,
        RenderTransform = new TranslateTransform(),
    };
    private readonly Border _pill;
    private readonly TranslateTransform _move = new();
    private readonly Action _done;
    private bool _finished;

    /// <param name="done">Bir kez çağrılır; sayfa artık görünebilir.</param>
    public SetupIntro(Action done)
    {
        _done = done;
        Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)); // Her yerinden tıklanabilsin.
        _pill = Logo(_text);
        _pill.HorizontalAlignment = HorizontalAlignment.Center;
        _pill.VerticalAlignment = VerticalAlignment.Center;
        _pill.Opacity = 0;
        _pill.RenderTransform = _move;
        Children.Add(_pill);
        MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            Finish();
        };
    }

    /// <summary>docs/icon.svg'deki logo; içi boş ya da yazılı.</summary>
    public static Border Logo(UIElement? inside = null) => new()
    {
        Child = inside,
        Width = 92,
        Height = 48,
        CornerRadius = new CornerRadius(24),
        BorderBrush = Brushes.White,
        BorderThickness = new Thickness(6),
        Background = new SolidColorBrush(Color.FromRgb(0x0C, 0x0D, 0x0F)),
        ClipToBounds = true,
    };

    /// <param name="logo">Hapın sonunda oturacağı yer.</param>
    public async void Play(FrameworkElement logo)
    {
        await Task.Delay(250);
        if (_finished)
            return;
        Animate(_pill, OpacityProperty, 0, 1, 220);
        // Köşe her karede yüksekliğin yarısı kalmalı.
        _pill.SizeChanged += (_, e) => _pill.CornerRadius = new CornerRadius(e.NewSize.Height / 2);
        Animate(_pill, WidthProperty, 48, GreetingWidth, 720, new BackEase { Amplitude = 0.25, EasingMode = EasingMode.EaseOut });
        Animate(_pill, HeightProperty, 48, GreetingHeight, 720, new BackEase { Amplitude = 0.25, EasingMode = EasingMode.EaseOut });
        await Task.Delay(380);
        string own = Texts.Get("setup.hello");
        foreach (string hello in new[] { own, "Merhaba", "Hello", "Hola", "Bonjour", "Ciao" }.Distinct(StringComparer.Ordinal))
        {
            if (_finished)
                return;
            _text.Text = hello;
            Animate(_text, OpacityProperty, 0, 1, 170);
            Animate(_text.RenderTransform, TranslateTransform.YProperty, 16, 0, 240);
            await Task.Delay(hello == own ? Greeting * 1.6 : Greeting);
            Animate(_text, OpacityProperty, 1, 0, 130);
            Animate(_text.RenderTransform, TranslateTransform.YProperty, 0, -14, 130);
            await Task.Delay(130);
        }
        if (_finished)
            return;
        var from = _pill.TranslatePoint(new Point(_pill.ActualWidth / 2, _pill.ActualHeight / 2), this);
        var to = logo.TranslatePoint(new Point(logo.ActualWidth / 2, logo.ActualHeight / 2), this);
        var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
        Animate(_pill, WidthProperty, GreetingWidth, logo.ActualWidth, 560, ease);
        Animate(_pill, HeightProperty, GreetingHeight, logo.ActualHeight, 560, ease);
        Animate(_move, TranslateTransform.YProperty, 0, to.Y - from.Y, 560, ease);
        await Task.Delay(580);
        Finish();
    }

    public void Finish()
    {
        if (_finished)
            return;
        _finished = true;
        _done();
    }

    /// <summary>Sayfanın parçaları sırayla belirip yerine kayar.</summary>
    public static void Reveal(UIElement page, int skip = 0)
    {
        if (Motion.Reduced || page is not Panel panel)
            return;
        int order = 0;
        foreach (UIElement child in panel.Children)
        {
            if (skip-- > 0)
                continue;
            var delay = TimeSpan.FromMilliseconds(Math.Min(order++, 8) * 38);
            var end = delay + TimeSpan.FromMilliseconds(300);
            var move = new TranslateTransform();
            child.RenderTransform = move;
            child.BeginAnimation(OpacityProperty, Late(0, child.Opacity, delay, end));
            move.BeginAnimation(TranslateTransform.YProperty, Late(18, 0, delay, end));
        }
    }

    private static DoubleAnimationUsingKeyFrames Late(double from, double to, TimeSpan start, TimeSpan end) => new()
    {
        FillBehavior = FillBehavior.Stop,
        KeyFrames = { new DiscreteDoubleKeyFrame(from, TimeSpan.Zero), new LinearDoubleKeyFrame(from, start), new EasingDoubleKeyFrame(to, end, Out) },
    };

    public static void Animate(IAnimatable target, DependencyProperty property, double from, double to, int milliseconds, IEasingFunction? ease = null) =>
        target.BeginAnimation(property, new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(milliseconds)) { EasingFunction = ease ?? Out }.Paced());
}
