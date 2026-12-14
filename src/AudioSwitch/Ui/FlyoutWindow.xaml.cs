using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using AudioSwitch.Audio;
using AudioSwitch.Shell;

namespace AudioSwitch.Ui;

public partial class FlyoutWindow : Window
{
    private long _opened;

    public event Action<string>? DeviceChosen;
    public event Action? PreferencesRequested;
    public event Action? ExitRequested;

    public FlyoutWindow()
    {
        InitializeComponent();
    }

    public void Present(IReadOnlyList<AudioOutput> devices, string hotkey)
    {
        Bind(devices, hotkey);
        // Record this before Show. Showing the window takes focus, and the tray
        // click immediately gives it back. That deactivate must not count as a
        // click outside, or the menu hides and the rest of Present shows it again.
        _opened = Environment.TickCount64;
        if (!IsVisible)
        {
            BeginAnimation(OpacityProperty, null);
            Slide.BeginAnimation(TranslateTransform.YProperty, null);
            Opacity = 0;
            Slide.Y = 6;
            // A transparent window's first frame ignores Opacity and paints solid.
            // That frame stays off-screen. The menu fades in once it is in place.
            Left = -32000;
            Top = -32000;
            new WindowInteropHelper(this).EnsureHandle();
            Show();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, Reveal);
            return;
        }

        NativeWindow.PlaceAboveCursor(this);
        Activate();
    }

    public void UpdateContent(IReadOnlyList<AudioOutput> devices, string hotkey) => Bind(devices, hotkey);

    private void Reveal()
    {
        if (!IsVisible)
            return;

        UpdateLayout();
        NativeWindow.PlaceAboveCursor(this);
        FadeIn();
        Activate();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        NativeWindow.ConfigureFloating(this, noActivate: false, clickThrough: false);
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        if (Environment.TickCount64 - _opened < 200)
            return;
        Hide();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key != Key.Escape)
            return;
        Hide();
        e.Handled = true;
    }

    private void Bind(IReadOnlyList<AudioOutput> devices, string hotkey)
    {
        var current = devices.FirstOrDefault(device => device.IsDefault);
        if (current is null)
        {
            CurrentGlyph.Visibility = Visibility.Collapsed;
            CurrentTile.Visibility = Visibility.Collapsed;
            CurrentTitle.Text = "No playback device";
            CurrentSubtitle.Text = "Connect speakers or headphones.";
            CurrentSubtitle.Visibility = Visibility.Visible;
        }
        else
        {
            CurrentGlyph.Visibility = Visibility.Visible;
            CurrentTile.Visibility = Visibility.Visible;
            CurrentGlyph.Kind = current.GlyphKind;
            CurrentTitle.Text = current.Title;
            CurrentSubtitle.Text = current.Subtitle;
            CurrentSubtitle.Visibility = string.IsNullOrWhiteSpace(current.Subtitle) ? Visibility.Collapsed : Visibility.Visible;
        }

        var others = devices.Where(device => current is null || !string.Equals(device.Id, current.Id, StringComparison.OrdinalIgnoreCase)).ToList();
        var hasOthers = others.Count > 0;
        OutputsLabel.Visibility = hasOthers ? Visibility.Visible : Visibility.Collapsed;
        DeviceScroller.Visibility = hasOthers ? Visibility.Visible : Visibility.Collapsed;
        DeviceList.ItemsSource = others;
        HotkeyHint.Text = hotkey + " cycles outputs";
    }

    private void FadeIn()
    {
        if (!IsVisible)
            return;

        BeginAnimation(OpacityProperty, null);
        Slide.BeginAnimation(TranslateTransform.YProperty, null);
        Opacity = 0;
        Slide.Y = 6;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(110)));
        Slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(6, 0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
    }

    private void DeviceButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string id })
            return;
        DeviceChosen?.Invoke(id);
    }

    private void Preferences_Click(object sender, RoutedEventArgs e) => PreferencesRequested?.Invoke();

    private void Quit_Click(object sender, RoutedEventArgs e) => ExitRequested?.Invoke();
}
