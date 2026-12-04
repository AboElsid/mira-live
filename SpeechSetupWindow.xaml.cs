using System.IO;
using System.Windows;
using Mira.Desktop.Transcription;

namespace Mira.Desktop;

public partial class SpeechSetupWindow : Window
{
    private readonly SpeechSettings _settings;

    internal SpeechSetupWindow(SpeechSettings settings)
    {
        InitializeComponent();
        _settings = settings;
        Identifier.Text = settings.AzureRegion;
        Secret.Password = settings.AzureKey;
        Loaded += (_, _) => Identifier.Focus();
    }

    private void SaveClicked(object sender, RoutedEventArgs args)
    {
        var candidate = new SpeechSettings
        {
            AzureRegion = Identifier.Text.Trim().ToLowerInvariant(),
            AzureKey = Secret.Password.Trim(),
            Persist = false,
        };

        try
        {
            candidate.Validate(SpeechEngine.Azure);
            _settings.AzureRegion = candidate.AzureRegion;
            _settings.AzureKey = candidate.AzureKey;
            _settings.Save();
        }
        catch (InvalidOperationException error) { Feedback.Text = error.Message; return; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Feedback.Text = "ويندوز ما قدرش يحفظ الإعداد. اتأكدي إن مساحة التخزين متاحة.";
            return;
        }
        DialogResult = true;
    }
}
