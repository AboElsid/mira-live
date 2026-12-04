using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using Mira.Desktop.Audio;

namespace Mira.Desktop.Transcription;

internal enum SpeechEngine { Local, Chrome, Azure }

internal sealed class SpeechSettings
{
    public static readonly string[] SupportedLanguages = ["ar-EG", "ar-SA", "en-US"];

    private static readonly string PreferencesPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Mira", "speech.json");

    public string AzureRegion { get; set; } = Environment.GetEnvironmentVariable("MIRA_AZURE_SPEECH_REGION") ?? "";
    public string AzureKey { get; set; } = Environment.GetEnvironmentVariable("MIRA_AZURE_SPEECH_KEY") ?? "";
    public SpeechEngine Engine { get; set; } = SpeechEngine.Local;
    public InputKind Source { get; set; } = InputKind.Discord;
    public string Language { get; set; } = "ar-EG";
    public double FontSize { get; set; } = 25;
    public bool Pinned { get; set; }
    public bool DarkMode { get; set; } = true;
    internal bool Persist { get; set; } = true;

    public string NormalizedLanguage => SupportedLanguages.Contains(Language, StringComparer.OrdinalIgnoreCase)
        ? SupportedLanguages.First(x => x.Equals(Language, StringComparison.OrdinalIgnoreCase))
        : "ar-EG";

    public static SpeechSettings Load()
    {
        var settings = new SpeechSettings();
        try
        {
            if (File.Exists(PreferencesPath) &&
                JsonSerializer.Deserialize<Preferences>(File.ReadAllText(PreferencesPath)) is { } saved)
            {
                if (settings.AzureRegion.Length == 0) settings.AzureRegion = saved.AzureRegion ?? "";
                if (saved.Engine is { } engine && Enum.IsDefined(engine)) settings.Engine = engine;
                if (saved.Source is { } source && Enum.IsDefined(source)) settings.Source = source;
                if (!string.IsNullOrWhiteSpace(saved.Language)) settings.Language = saved.Language;
                if (saved.FontSize is { } font) settings.FontSize = Math.Clamp(font, 17, 43);
                if (saved.Pinned is { } pinned) settings.Pinned = pinned;
                if (saved.DarkMode is { } dark) settings.DarkMode = dark;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException) { }
        return settings;
    }

    public void Save()
    {
        if (!Persist) return;
        try
        {
            var directory = Path.GetDirectoryName(PreferencesPath)!;
            Directory.CreateDirectory(directory);
            var temp = PreferencesPath + ".tmp";
            var payload = JsonSerializer.Serialize(new Preferences(
                AzureRegion, Engine, Source, NormalizedLanguage, Math.Clamp(FontSize, 17, 43), Pinned, DarkMode));
            File.WriteAllText(temp, payload);
            File.Move(temp, PreferencesPath, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    public void Validate(SpeechEngine engine)
    {
        if (engine == SpeechEngine.Azure && (AzureKey.Length == 0 || !Regex.IsMatch(AzureRegion, @"\A[a-z0-9]{2,30}\z")))
            throw new InvalidOperationException("افتحي إعداد Microsoft واكتبي مفتاح Speech والمنطقة.");
    }

    private sealed record Preferences(
        string? AzureRegion,
        SpeechEngine? Engine = null,
        InputKind? Source = null,
        string? Language = null,
        double? FontSize = null,
        bool? Pinned = null,
        bool? DarkMode = null);
}
