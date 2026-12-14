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

    private bool _volumeWrite;
    private float? _level;
    private bool _muted;

    public event Action<string>? DeviceChosen;
    public event Action<string>? InputChosen;
    public event Action<float>? VolumeChosen;
    public event Action? MuteToggled;
    public event Action? PreferencesRequested;
    public event Action? ExitRequested;

    public FlyoutWindow()
    {
        InitializeComponent();
    }

    public void Present(IReadOnlyList<AudioOutput> devices, IReadOnlyList<AudioOutput> inputs, string hotkey)
    {
        Bind(devices, inputs, hotkey);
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

    public void UpdateContent(IReadOnlyList<AudioOutput> devices, IReadOnlyList<AudioOutput> inputs, string hotkey) =>
        Bind(devices, inputs, hotkey);

    public void SetVolume(float? level, bool muted)
    {
        _level = level;
        _muted = muted;
        if (IsInitialized)
            ApplyVolume();
    }

    public void SetMuted(bool muted)
    {
        _muted = muted;
        if (IsInitialized)
            ApplyMuteVisual();
    }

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

    private void Bind(IReadOnlyList<AudioOutput> devices, IReadOnlyList<AudioOutput> inputs, string hotkey)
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
        BindEndpoint(inputs, InputGlyph, InputTile, InputTitle, InputSubtitle, "No recording device", "Connect a microphone.");
        var otherInputs = inputs.Where(device => !device.IsDefault).ToList();
        var hasOtherInputs = otherInputs.Count > 0;
        InputsLabel.Visibility = hasOtherInputs ? Visibility.Visible : Visibility.Collapsed;
        InputScroller.Visibility = hasOtherInputs ? Visibility.Visible : Visibility.Collapsed;
        InputList.ItemsSource = otherInputs;
        HotkeyHint.Text = hotkey;
        ApplyVolume();
    }

    private static void BindEndpoint(
        IReadOnlyList<AudioOutput> devices,
        OutputGlyph glyph,
        System.Windows.Controls.Border tile,
        System.Windows.Controls.TextBlock title,
        System.Windows.Controls.TextBlock subtitle,
        string emptyTitle,
        string emptySubtitle)
    {
        var current = devices.FirstOrDefault(device => device.IsDefault);
        if (current is null)
        {
            glyph.Visibility = Visibility.Collapsed;
            tile.Visibility = Visibility.Collapsed;
            title.Text = emptyTitle;
            subtitle.Text = emptySubtitle;
            subtitle.Visibility = Visibility.Visible;
            return;
        }

        glyph.Visibility = Visibility.Visible;
        tile.Visibility = Visibility.Visible;
        glyph.Kind = current.GlyphKind;
        title.Text = current.Title;
        subtitle.Text = current.Subtitle;
        subtitle.Visibility = string.IsNullOrWhiteSpace(current.Subtitle) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ApplyVolume()
    {
        var available = _level is not null && CurrentTitle.Text != "No playback device";
        VolumeRow.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
        if (!available || _level is null)
            return;

        _volumeWrite = true;
        VolumeSlider.Value = Math.Clamp(Math.Round(_level.Value * 100), 0, 100);
        _volumeWrite = false;
        ApplyMuteVisual();
    }

    private void ApplyMuteVisual()
    {
        SpeakerWave.Visibility = _muted ? Visibility.Collapsed : Visibility.Visible;
        MuteSlash.Visibility = _muted ? Visibility.Visible : Visibility.Collapsed;
        MuteButton.ToolTip = _muted ? "Unmute" : "Mute";
        VolumeSlider.Opacity = _muted ? 0.45 : 1;
    }

    private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_volumeWrite)
            return;
        VolumeChosen?.Invoke((float)(VolumeSlider.Value / 100));
    }

    private void Mute_Click(object sender, RoutedEventArgs e) => MuteToggled?.Invoke();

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

    private void InputButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string id })
            return;
        InputChosen?.Invoke(id);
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
