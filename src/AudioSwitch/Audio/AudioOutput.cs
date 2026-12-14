namespace AudioSwitch.Audio;

public enum EndpointFormFactor
{
    RemoteNetworkDevice = 0,
    Speakers = 1,
    LineLevel = 2,
    Headphones = 3,
    Microphone = 4,
    Headset = 5,
    Handset = 6,
    UnknownDigitalPassthrough = 7,
    Spdif = 8,
    DigitalAudioDisplayDevice = 9,
    Unknown = 10
}

public sealed record AudioOutput(
    string Id,
    string Name,
    string Title,
    string Subtitle,
    EndpointFormFactor FormFactor,
    string GlyphKind,
    bool IsDefault)
{
    public static AudioOutput Create(string id, string name, EndpointFormFactor formFactor, bool isDefault, bool capture = false)
    {
        var (title, subtitle) = SplitName(name);
        return new AudioOutput(id, name, title, subtitle, formFactor, GlyphFor(formFactor, capture), isDefault);
    }

    public static (string Title, string Subtitle) SplitName(string name)
    {
        var open = name.LastIndexOf(" (", StringComparison.Ordinal);
        if (open > 0 && name.EndsWith(")", StringComparison.Ordinal))
            return (name[..open], name[(open + 2)..^1]);
        return (name, "");
    }

    public static AudioOutput? MatchingInput(AudioOutput playback, IReadOnlyList<AudioOutput> inputs)
    {
        if (string.IsNullOrWhiteSpace(playback.Subtitle))
            return null;

        var sameDevice = inputs.Where(input =>
            string.Equals(input.Subtitle, playback.Subtitle, StringComparison.OrdinalIgnoreCase)).ToList();
        if (sameDevice.Count == 0)
            return null;

        return sameDevice.FirstOrDefault(input => input.FormFactor is EndpointFormFactor.Headset or EndpointFormFactor.Microphone or EndpointFormFactor.Handset)
            ?? sameDevice[0];
    }

    public static string GlyphFor(EndpointFormFactor formFactor, bool capture = false) => formFactor switch
    {
        EndpointFormFactor.Microphone or EndpointFormFactor.Handset => "Microphone",
        EndpointFormFactor.Headphones or EndpointFormFactor.Headset => capture ? "Microphone" : "Headphones",
        EndpointFormFactor.DigitalAudioDisplayDevice => "Display",
        EndpointFormFactor.LineLevel or EndpointFormFactor.Spdif or EndpointFormFactor.UnknownDigitalPassthrough => "Jack",
        _ => capture ? "Microphone" : "Speaker"
    };
}
