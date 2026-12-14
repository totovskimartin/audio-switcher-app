using System.Windows;
using System.Windows.Controls;

namespace AudioSwitch.Ui;

public partial class OutputGlyph : UserControl
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind),
        typeof(string),
        typeof(OutputGlyph),
        new PropertyMetadata("Speaker", OnKindChanged));

    public OutputGlyph()
    {
        InitializeComponent();
        ApplyKind();
    }

    public string Kind
    {
        get => (string)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    private static void OnKindChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is OutputGlyph { IsInitialized: true } glyph)
            glyph.ApplyKind();
    }

    private void ApplyKind()
    {
        var kind = Kind;
        SpeakerGroup.Visibility = kind is "Headphones" or "Display" or "Jack" or "Microphone"
            ? Visibility.Collapsed
            : Visibility.Visible;
        HeadphonesGroup.Visibility = kind == "Headphones" ? Visibility.Visible : Visibility.Collapsed;
        DisplayGroup.Visibility = kind == "Display" ? Visibility.Visible : Visibility.Collapsed;
        JackGroup.Visibility = kind == "Jack" ? Visibility.Visible : Visibility.Collapsed;
        MicrophoneGroup.Visibility = kind == "Microphone" ? Visibility.Visible : Visibility.Collapsed;
    }
}
