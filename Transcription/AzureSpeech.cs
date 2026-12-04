using System.Threading.Channels;
using Microsoft.CognitiveServices.Speech;
using Microsoft.CognitiveServices.Speech.Audio;
using Mira.Desktop.Audio;

namespace Mira.Desktop.Transcription;

internal static class AzureSpeech
{
    public static async Task RunAsync(SpeechSettings settings, ChannelReader<AudioChunk> audio,
        Action<CaptionUpdate> update, CancellationToken cancellation)
    {
        var config = SpeechConfig.FromSubscription(settings.AzureKey, settings.AzureRegion);
        config.SpeechRecognitionLanguage = settings.NormalizedLanguage;
        using var format = AudioStreamFormat.GetWaveFormatPCM(CloudPcm.SampleRate, 16, 1);
        using var stream = AudioInputStream.CreatePushStream(format);
        using var input = AudioConfig.FromStreamInput(stream);
        using var recognizer = new SpeechRecognizer(config, input);
        using var feedCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        recognizer.Recognizing += (_, result) =>
        {
            if (!string.IsNullOrWhiteSpace(result.Result.Text)) update(new CaptionUpdate([], result.Result.Text.Trim()));
        };
        recognizer.Recognized += (_, result) =>
        {
            if (result.Result.Reason == ResultReason.RecognizedSpeech && !string.IsNullOrWhiteSpace(result.Result.Text))
                update(new CaptionUpdate([new CaptionLine(result.Result.Text.Trim(), TimeSpan.FromTicks(result.Result.OffsetInTicks))], ""));
            else if (result.Result.Reason == ResultReason.NoMatch) update(new CaptionUpdate([], ""));
        };
        recognizer.SessionStopped += (_, _) => finished.TrySetResult();
        recognizer.Canceled += (_, result) =>
        {
            if (result.Reason != CancellationReason.Error) { finished.TrySetResult(); return; }
            finished.TrySetException(new InvalidOperationException(result.ErrorCode switch
            {
                CancellationErrorCode.AuthenticationFailure or CancellationErrorCode.Forbidden =>
                    "Microsoft رفضت الدخول. راجعي مفتاح Speech والمنطقة.",
                CancellationErrorCode.TooManyRequests => "مشروع Microsoft وصل لحد الاستخدام. راجعي حساب Azure.",
                _ => "اتصال Microsoft اتقطع أو الخدمة ما استجابتش. راجعي الإنترنت وجرّبي تاني.",
            }));
        };

        await recognizer.StartContinuousRecognitionAsync().WaitAsync(TimeSpan.FromSeconds(12), cancellation);
        var feed = FeedAsync(stream, audio, feedCancellation.Token);
        try
        {
            if (await Task.WhenAny(feed, finished.Task) == finished.Task)
            {
                await finished.Task;
                if (!feed.IsCompleted)
                    throw new InvalidOperationException("اتصال Microsoft وقف أثناء الكتابة. ابدئي الكتابة تاني.");
            }
            await feed;
            await finished.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellation);
        }
        finally
        {
            feedCancellation.Cancel();
            try { await feed; } catch (Exception) { /* Preserve the first failure. */ }
        }
    }

    private static async Task FeedAsync(PushAudioInputStream stream, ChannelReader<AudioChunk> audio,
        CancellationToken cancellation)
    {
        try
        {
            await foreach (var chunk in audio.ReadAllAsync(cancellation))
            {
                var pcm = CloudPcm.Encode(chunk);
                if (pcm.Length != 0) stream.Write(pcm);
            }
        }
        finally { stream.Close(); }
    }
}
