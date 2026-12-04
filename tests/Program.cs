using System.Diagnostics;
using System.Buffers.Binary;
using System.IO;
using System.Media;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Mira.Desktop;
using Mira.Desktop.Audio;
using Mira.Desktop.Transcription;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            switch (args[0])
            {
                case "tone": PlayTone(int.Parse(args[1])); return 0;
                case "model": VerifyModel(args[1]); break;
                case "capture": Task.Run(VerifyProcessCapture).GetAwaiter().GetResult(); break;
                case "pipeline": VerifyPipeline(args[1], SpeechEngine.Local).GetAwaiter().GetResult(); break;
                case "browser": VerifyPipeline(args[1], SpeechEngine.Chrome).GetAwaiter().GetResult(); break;
                case "cloud": VerifyCloud(); break;
                case "speech": PlayPcm(File.ReadAllBytes(args[1]), 16000, int.Parse(args[2]), 4200); return 0;
                case "ui": VerifyReading(args[1]); break;
                default: throw new ArgumentException("Expected model, capture, pipeline, browser, cloud, or ui.");
            }
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }

    private static void VerifyModel(string fixture)
    {
        using var model = new MoonshineTranscriber(Path.Combine(AppContext.BaseDirectory, "models", "ar"));
        var pcm = File.ReadAllBytes(fixture);
        const int rate = 16000;
        const int block = 2048;
        var complete = new List<CaptionLine>();
        int firstDraft = -1;

        for (int offset = 0; offset < pcm.Length / 2 + rate; offset += block)
        {
            var samples = new float[block];
            for (int i = 0; i < samples.Length && (offset + i) * 2 + 1 < pcm.Length; i++)
                samples[i] = BitConverter.ToInt16(pcm, (offset + i) * 2) / 32768f;
            if (model.Add(new AudioChunk(samples, rate, 0)) is not { } next) continue;
            if (firstDraft < 0 && next.Draft.Length > 0) firstDraft = offset + block;
            complete.AddRange(next.Completed);
        }
        if (model.Complete() is { } tail) complete.AddRange(tail.Completed);
        Require(firstDraft > 0 && firstDraft < pcm.Length / 2, "Arabic draft did not appear before the test clip ended.");
        Require(complete.Count > 0 && complete.Any(line => line.Text.Any(ch => ch is >= '\u0600' and <= '\u06FF')),
            "No finalized Arabic caption was produced.");
        Console.WriteLine($"Arabic partial after {firstDraft / (double)rate:F2} s of input, before the clip ended. Final text produced locally.");
    }

    private static void VerifyProcessCapture()
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var target = StartTone(440);
        using var unrelated = StartTone(880);
        List<double> intended = [], others = [];
        WasapiCapture.Run(new AudioInput(InputKind.Discord, target.Id), () => { }, chunk =>
        {
            intended.Add(ToneStrength(chunk.Samples, chunk.SampleRate, 440));
            others.Add(ToneStrength(chunk.Samples, chunk.SampleRate, 880));
            if (intended.Count > 35) cancellation.Cancel();
        }, cancellation.Token);
        Require(intended.Count > 10, "Windows did not provide enough captured blocks.");
        var wanted = intended.Max();
        var rejected = others.Max();
        Require(wanted > 0.003, "The target process's tone was not captured.");
        Require(rejected < wanted / 5, "Capture included audio from the unrelated process.");
        Console.WriteLine($"Process loopback captured its target and excluded an unrelated playback process ({wanted:F4} vs {rejected:F4}).");
        target.WaitForExit(5000);
        unrelated.WaitForExit(5000);
    }

    private static Process StartTone(int frequency)
        => StartSource("tone", frequency.ToString());

    private static Process StartSource(string mode, params string[] arguments)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add(mode);
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        return Process.Start(start) ?? throw new InvalidOperationException("Could not start the synthetic audio source.");
    }

    private static async Task VerifyPipeline(string fixture, SpeechEngine engine)
    {
        const double bytesPerSecond = 32000;
        int leadIn = engine == SpeechEngine.Chrome ? 4500 : 2100;
        double clipSeconds = new FileInfo(fixture).Length / bytesPerSecond;
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(clipSeconds + leadIn / 1000d + 10));
        using var source = StartSource("speech", Path.GetFullPath(fixture), leadIn.ToString());
        var complete = new List<CaptionLine>();
        var elapsed = Stopwatch.StartNew();
        double firstDraft = -1;
        await CaptionSession.RunAsync(new AudioInput(InputKind.Discord, source.Id), engine, new SpeechSettings(), () => { }, _ => { }, update =>
        {
            if (firstDraft < 0 && update.Draft.Length > 0) firstDraft = elapsed.Elapsed.TotalSeconds;
            complete.AddRange(update.Completed);
            if (complete.Any(line => line.Text.Any(ch => ch is >= '\u0600' and <= '\u06FF'))) cancellation.Cancel();
        }, cancellation.Token);
        Require(firstDraft > 0 && firstDraft < clipSeconds + leadIn / 1000d, "No draft reached the session before the target stopped speaking.");
        Require(complete.Any(line => line.Text.Any(ch => ch is >= '\u0600' and <= '\u06FF')), "No final Arabic line reached the session.");
        Console.WriteLine($"Target process audio reached {engine} Arabic captions. Draft during playback at {firstDraft - leadIn / 1000d:F2} s after speech started.");
    }

    private static double ToneStrength(float[] samples, int rate, int frequency)
    {
        double real = 0, imaginary = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            double angle = 2 * Math.PI * frequency * i / rate;
            real += samples[i] * Math.Cos(angle);
            imaginary += samples[i] * Math.Sin(angle);
        }
        return Math.Sqrt(real * real + imaginary * imaginary) / samples.Length;
    }

    private static void PlayTone(int frequency)
    {
        const int rate = 44100, count = rate * 3;
        var pcm = new byte[count * 2];
        for (int i = 0; i < count; i++)
        {
            short sample = (short)(1100 * Math.Sin(2 * Math.PI * frequency * i / rate));
            BitConverter.TryWriteBytes(pcm.AsSpan(i * 2, 2), sample);
        }
        PlayPcm(pcm, rate, 1050);
    }

    private static void PlayPcm(byte[] pcm, int rate, int leadIn, int tail = 1800)
    {
        using var wave = new MemoryStream();
        using (var writer = new BinaryWriter(wave, Encoding.ASCII, leaveOpen: true))
        {
            writer.Write("RIFF"u8); writer.Write(36 + pcm.Length); writer.Write("WAVEfmt "u8);
            writer.Write(16); writer.Write((short)1); writer.Write((short)1); writer.Write(rate);
            writer.Write(rate * 2); writer.Write((short)2); writer.Write((short)16);
            writer.Write("data"u8); writer.Write(pcm.Length); writer.Write(pcm);
        }
        wave.Position = 0;
        using var player = new SoundPlayer(wave);
        Thread.Sleep(leadIn);
        player.PlaySync();
        Thread.Sleep(tail);
    }

    private static void VerifyReading(string screenshot)
    {
        var app = new App();
        app.InitializeComponent();
        var window = new MainWindow(new SpeechSettings { Persist = false }) { ShowInTaskbar = false, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = -10000, Top = 10 };
        window.Show();
        Pump(window);
        var engines = (ComboBox)window.FindName("EngineChoice");
        var setup = (Button)window.FindName("EngineSettingsButton");
        var notice = (TextBlock)window.FindName("EngineDetails");
        var langPanel = (StackPanel)window.FindName("LanguagePanel");
        Require(engines.SelectedIndex == 0 && setup.Visibility == Visibility.Collapsed && langPanel.Visibility == Visibility.Collapsed, "Local must open by default.");
        engines.SelectedIndex = 1;
        Require(setup.Visibility == Visibility.Collapsed && langPanel.Visibility == Visibility.Visible && notice.Text.Contains("جوجل"), "Chrome must work without provider setup and show language selector.");
        engines.SelectedIndex = 2;
        Require(setup.Visibility == Visibility.Visible && langPanel.Visibility == Visibility.Visible && notice.Text.Contains("Microsoft"), "Microsoft setup or notice is unavailable.");
        engines.SelectedIndex = 0;

        window.SetCompactMode(true);
        Pump(window);
        Require(((Grid)window.FindName("CompactHeader")).Visibility == Visibility.Visible && window.Topmost, "Compact overlay mode failed to activate.");
        window.SetCompactMode(false);
        Pump(window);
        Require(((Grid)window.FindName("FullHeader")).Visibility == Visibility.Visible, "Compact overlay mode failed to restore.");
        var now = DateTimeOffset.Now;
        var scroller = (ScrollViewer)window.FindName("TranscriptScroll");
        for (int i = 0; i < 28; i++)
            window.ApplyCaption(new CaptionUpdate([new CaptionLine($"ده سطر اتكتب قبل الكلام الجديد، رقم {i + 1}.", TimeSpan.FromSeconds(i * 6))], ""), now);
        Pump(window);
        Require(scroller.ScrollableHeight > 100 && scroller.ScrollableHeight - scroller.VerticalOffset < 12, "The view did not reach newly appended text.");
        scroller.ScrollToVerticalOffset(70);
        Pump(window);
        var previous = scroller.VerticalOffset;
        window.ApplyCaption(new CaptionUpdate([new CaptionLine("جملة جديدة بتتكمل تحت الكلام السابق.", TimeSpan.FromMinutes(3))], "آخر كلام لسه بيتكتب، وممكن الكلمات تتعدل مع باقي الجملة."), now);
        Pump(window);
        Require(window.History.Count == 29 && window.History[0].Text.Contains("رقم 1."), "Earlier transcript entries were not preserved.");
        Require(Math.Abs(scroller.VerticalOffset - previous) < 2, "A new draft moved the reading position.");
        Require(((Button)window.FindName("LatestButton")).Visibility == Visibility.Visible, "The jump-to-latest control is unavailable.");
        engines.SelectedIndex = 1;
        Require(window.History.Count == 29, "Changing speech engines removed transcript history.");
        Console.WriteLine("WPF kept earlier lines and did not jump while reading above the bottom.");

        window.History.Clear();
        window.ApplyCaption(new CaptionUpdate([
            new CaptionLine("تمام، اتفقنا إن المقابلة تبقى الساعة خمسة.", TimeSpan.Zero),
            new CaptionLine("هكتب لك اسم المكان ورقم الحجز في الشات.", TimeSpan.FromSeconds(8)),
            new CaptionLine("حلو، هستناكي جنب المدخل الرئيسي.", TimeSpan.FromSeconds(16)),
        ], "وخلي بالك إن المدخل التاني…"), now);
        Pump(window);
        var target = new RenderTargetBitmap((int)window.ActualWidth, (int)window.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        target.Render(window);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(target));
        using (var stream = File.Create(screenshot)) png.Save(stream);
        window.Close();
    }

    private static void VerifyCloud()
    {
        var pcm = CloudPcm.Encode(new AudioChunk(Enumerable.Repeat(0.5f, 4410).ToArray(), 44100, 0));
        Require(pcm.Length == 3200, "PCM duration changed when converting Discord audio to 16 kHz.");
        Require(BinaryPrimitives.ReadInt16LittleEndian(pcm) == 16384, "PCM scaling or byte order is incorrect.");

        var azureConfig = Microsoft.CognitiveServices.Speech.SpeechConfig.FromSubscription(new string('a', 32), "westeurope");
        azureConfig.SpeechRecognitionLanguage = "ar-EG";
        using var azureFormat = Microsoft.CognitiveServices.Speech.Audio.AudioStreamFormat.GetWaveFormatPCM(16000, 16, 1);
        using var azureStream = Microsoft.CognitiveServices.Speech.Audio.AudioInputStream.CreatePushStream(azureFormat);
        using var azureInput = Microsoft.CognitiveServices.Speech.Audio.AudioConfig.FromStreamInput(azureStream);
        using var azure = new Microsoft.CognitiveServices.Speech.SpeechRecognizer(azureConfig, azureInput);
        azureStream.Write(pcm);
        azureStream.Close();
        Console.WriteLine("Azure native audio input and shared PCM conversion passed.");
    }

    private static void Pump(Window window)
    {
        window.UpdateLayout();
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
        window.UpdateLayout();
    }

    private static void Require(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
