using System.IO;
using System.Threading.Channels;
using Mira.Desktop.Audio;

namespace Mira.Desktop.Transcription;

internal static class CaptionSession
{
    public static Task RunAsync(AudioInput input, SpeechEngine engine, SpeechSettings settings,
        Action ready, Action<float> level, Action<CaptionUpdate> update,
        CancellationToken cancellation) => Task.Run(async () =>
    {
        cancellation.ThrowIfCancellationRequested();
        settings.Validate(engine);
        using var model = engine == SpeechEngine.Local
            ? new MoonshineTranscriber(Path.Combine(AppContext.BaseDirectory, "models", "ar")) : null;
        cancellation.ThrowIfCancellationRequested();
        using var sourceCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        using var recognitionCancellation = new CancellationTokenSource();
        using var stopRecognition = cancellation.Register(() => recognitionCancellation.CancelAfter(TimeSpan.FromSeconds(8)));
        var chunks = Channel.CreateBounded<AudioChunk>(new BoundedChannelOptions(120)
        {
            SingleWriter = true,
            SingleReader = true,
            FullMode = BoundedChannelFullMode.DropOldest,
        });
        var startCapture = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (engine != SpeechEngine.Chrome) startCapture.SetResult();

        var capture = Task.Run(async () =>
        {
            try
            {
                await startCapture.Task.WaitAsync(sourceCancellation.Token);
                WasapiCapture.Run(input, ready, chunk =>
                {
                    level(chunk.Level);
                    if (!sourceCancellation.IsCancellationRequested)
                        chunks.Writer.TryWrite(chunk);
                }, sourceCancellation.Token);
            }
            finally { chunks.Writer.TryComplete(); }
        });

        try
        {
            if (engine == SpeechEngine.Chrome)
                await ChromeSpeech.RunAsync(chunks.Reader, settings.NormalizedLanguage, () => startCapture.TrySetResult(), update, recognitionCancellation.Token);
            else if (engine == SpeechEngine.Azure)
                await AzureSpeech.RunAsync(settings, chunks.Reader, update, recognitionCancellation.Token);
            else
            {
                await foreach (var chunk in chunks.Reader.ReadAllAsync())
                    if (model!.Add(chunk) is { } next) update(next);
                if (model!.Complete() is { } tail) update(tail);
            }
            await capture;
        }
        catch
        {
            sourceCancellation.Cancel();
            try { await capture; } catch (Exception) { /* Preserve the original failure. */ }
            throw;
        }
    });
}
