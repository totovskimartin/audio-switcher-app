using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using AudioSwitch.Audio;
using AudioSwitch.Shell;

namespace AudioSwitch.Ui;

public partial class OsdWindow : Window
{
    private readonly DispatcherTimer _timer;
    private int _generation;

    public OsdWindow()
    {
        InitializeComponent();
        _timer = new DispatcherTimer();
        _timer.Tick += (_, _) => BeginHide();
    }

    public void ShowDevice(string eyebrow, AudioOutput device, int durationMs)
    {
        Glyph.Kind = device.GlyphKind;
        Show(eyebrow, device.Title, device.Subtitle, durationMs);
    }

    public void ShowMessage(string eyebrow, string title, string subtitle, int durationMs)
    {
        Glyph.Kind = "Speaker";
        Show(eyebrow, title, subtitle, durationMs);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        NativeWindow.ConfigureFloating(this, noActivate: true, clickThrough: true);
    }

    private void Show(string eyebrow, string title, string subtitle, int durationMs)
    {
        var generation = ++_generation;
        _timer.Stop();
        EyebrowText.Text = eyebrow;
        HeadlineText.Text = title;
        DetailText.Text = subtitle;
        DetailText.Visibility = string.IsNullOrWhiteSpace(subtitle) ? Visibility.Collapsed : Visibility.Visible;

        BeginAnimation(OpacityProperty, null);
        Slide.BeginAnimation(TranslateTransform.YProperty, null);
        Opacity = 0;
        Slide.Y = 10;
        NativeWindow.PlaceBottomCenter(this);
        if (!IsVisible)
            base.Show();
        NativeWindow.PlaceBottomCenter(this);

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(140)));
        Slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(190)) { EasingFunction = ease });

        _timer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(durationMs, 600, 4000));
        if (generation == _generation)
            _timer.Start();
    }

    private void BeginHide()
    {
        _timer.Stop();
        var generation = _generation;
        var fade = new DoubleAnimation(0, TimeSpan.FromMilliseconds(180));
        fade.Completed += (_, _) =>
        {
            if (generation != _generation)
                return;
            BeginAnimation(OpacityProperty, null);
            Opacity = 0;
            Hide();
        };
        BeginAnimation(OpacityProperty, fade);
    }
}
