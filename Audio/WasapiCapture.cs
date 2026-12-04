using System.Diagnostics;
using System.Runtime.InteropServices;
using static Mira.Desktop.Audio.WasapiInterop;

namespace Mira.Desktop.Audio;

internal sealed record AudioChunk(float[] Samples, int SampleRate, float Level);

internal static class WasapiCapture
{
    public static void Run(AudioInput input, Action ready, Action<AudioChunk> receive, CancellationToken cancellation)
    {
        Check(CoInitializeEx(0, 0));
        IAudioClient? client = null;
        IAudioCaptureClient? capture = null;
        var started = false;
        try
        {
            cancellation.ThrowIfCancellationRequested();
            using var process = input.ProcessId is int target ? Process.GetProcessById(target) : null;
            bool isLoopback = process is not null || input.Kind == InputKind.SystemAudio;
            bool useEventCallback = input.Kind != InputKind.SystemAudio;
            client = process is not null
                ? OpenProcess(process.Id, cancellation)
                : input.Kind == InputKind.SystemAudio
                    ? OpenSystemAudio()
                    : OpenMicrophone();
            cancellation.ThrowIfCancellationRequested();

            // Process loopback and system render loopback capture stereo 44.1 kHz PCM.
            // Standard device loopback does not reliably support EventCallback across Windows drivers.
            var format = isLoopback ? WaveFormat.Pcm16(44100, 2) : WaveFormat.Pcm16(16000, 1);
            uint flags = ConvertPcm | DefaultResampleQuality;
            if (useEventCallback) flags |= EventCallback;
            if (isLoopback) flags |= Loopback;
            Check(client.Initialize(0, flags, 0, 0, format, 0));
            Check(client.GetService(typeof(IAudioCaptureClient).GUID, out var service));
            capture = (IAudioCaptureClient)service;

            using var eventHandle = useEventCallback ? new AutoResetEvent(false) : null;
            if (eventHandle is not null)
                Check(client.SetEventHandle(eventHandle.SafeWaitHandle.DangerousGetHandle()));
            Check(client.Start());
            started = true;
            try
            {
                ready();
                var assembler = new AudioAssembler((int)format.Rate, format.Channels, receive);
                WaitHandle[]? waits = eventHandle is not null ? [cancellation.WaitHandle, eventHandle] : null;
                var lastPacket = Stopwatch.StartNew();
                while (!cancellation.IsCancellationRequested)
                {
                    if (waits is not null)
                    {
                        int wake = WaitHandle.WaitAny(waits, 100);
                        if (wake == 0 || cancellation.IsCancellationRequested) break;
                    }
                    else
                    {
                        if (cancellation.WaitHandle.WaitOne(20) || cancellation.IsCancellationRequested) break;
                    }
                    if (process?.HasExited == true)
                        throw new InvalidOperationException("ديسكورد اتقفل. افتحيه وابدأي جلسة جديدة.");

                    bool received = false;
                    while (!cancellation.IsCancellationRequested)
                    {
                        Check(capture.GetNextPacketSize(out uint pending));
                        if (pending == 0) break;
                        Check(capture.GetBuffer(out nint data, out uint frames, out uint packetFlags, out _, out _));
                        try
                        {
                            if (frames == 0) break;
                            assembler.Push(data, checked((int)frames), (packetFlags & Silent) != 0 || data == 0);
                        }
                        finally { Check(capture.ReleaseBuffer(frames)); }
                        received = true;
                    }

                    if (received) lastPacket.Restart();
                    // When the target stops rendering, loopback may stop emitting packets.
                    // Advance the recognizer through real silence so its pending line can settle.
                    if (isLoopback && lastPacket.ElapsedMilliseconds >= 100)
                    {
                        assembler.Push(0, (int)format.Rate / 10, silent: true);
                        lastPacket.Restart();
                    }
                }
                assembler.Flush();
            }
            finally
            {
                client.Stop();
                started = false;
            }
        }
        finally
        {
            if (started) client?.Stop();
            Release(capture);
            Release(client);
            CoUninitialize();
        }
    }

    private static IAudioClient OpenProcess(int pid, CancellationToken cancellation)
    {
        var completion = new ActivationHandler();
        var parameters = new ActivationParameters { ActivationType = 1, ProcessId = (uint)pid, LoopbackMode = 0 };
        nint blob = Marshal.AllocHGlobal(Marshal.SizeOf<ActivationParameters>());
        Marshal.StructureToPtr(parameters, blob, false);
        var variant = new ActivationVariant { Type = 65, BlobSize = (uint)Marshal.SizeOf<ActivationParameters>(), Blob = blob };
        IActivationOperation? operation = null;
        bool returned = false;
        try
        {
            Check(ActivateAudioInterfaceAsync(@"VAD\Process_Loopback", typeof(IAudioClient).GUID, variant, completion, out operation));
            var client = completion.Result.Task.WaitAsync(TimeSpan.FromSeconds(8), cancellation).GetAwaiter().GetResult();
            returned = true;
            return client;
        }
        finally
        {
            if (operation is null || returned)
            {
                Marshal.FreeHGlobal(blob);
                Release(operation);
            }
            else
            {
                // A cancelled waiter does not cancel Microsoft's asynchronous COM activation.
                // Keep the handoff alive until the callback owns the result.
                _ = completion.Result.Task.ContinueWith(result =>
                {
                    if (result.IsCompletedSuccessfully) Release(result.Result);
                    _ = result.Exception;
                    Marshal.FreeHGlobal(blob);
                    Release(operation);
                }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
            GC.KeepAlive(completion);
        }
    }

    private static IAudioClient OpenMicrophone() => OpenDefaultEndpoint(dataFlow: 1);

    private static IAudioClient OpenSystemAudio() => OpenDefaultEndpoint(dataFlow: 0);

    private static IAudioClient OpenDefaultEndpoint(int dataFlow)
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        IMMDevice? device = null;
        try
        {
            Check(enumerator.GetDefaultAudioEndpoint(dataFlow, 0, out device));
            Check(device.Activate(typeof(IAudioClient).GUID, 23, 0, out object audioInterface));
            return (IAudioClient)audioInterface;
        }
        finally
        {
            Release(device);
            Release(enumerator);
        }
    }

    private static void Check(int result) => Marshal.ThrowExceptionForHR(result);

    private static void Release(object? reference)
    {
        if (reference is not null && Marshal.IsComObject(reference)) Marshal.ReleaseComObject(reference);
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    private sealed class ActivationHandler : IActivationHandler, IAgileObject
    {
        public TaskCompletionSource<IAudioClient> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int ActivateCompleted(IActivationOperation operation)
        {
            try
            {
                Check(operation.GetActivateResult(out int result, out object? audioInterface));
                Check(result);
                Result.TrySetResult((IAudioClient)audioInterface!);
            }
            catch (Exception error) { Result.TrySetException(error); }
            return 0;
        }
    }

    private sealed class AudioAssembler(int rate, int channels, Action<AudioChunk> receive)
    {
        private short[] _pcm = [];
        private float[] _samples = new float[rate / 10];
        private int _position;
        private float _energy;

        public void Push(nint data, int frames, bool silent)
        {
            if (!silent)
            {
                int count = checked(frames * channels);
                if (_pcm.Length < count) _pcm = new short[count];
                Marshal.Copy(data, _pcm, 0, count);
            }
            for (int i = 0; i < frames; i++)
            {
                int sum = 0;
                if (!silent)
                    for (int channel = 0; channel < channels; channel++) sum += _pcm[i * channels + channel];
                float mono = sum / (32768f * channels);
                _samples[_position++] = mono;
                _energy += mono * mono;
                if (_position == _samples.Length) Flush();
            }
        }

        public void Flush()
        {
            if (_position == 0) return;
            var samples = _position == _samples.Length ? _samples : _samples[.._position];
            float rms = MathF.Sqrt(_energy / _position);
            receive(new AudioChunk(samples, rate, MathF.Min(1, MathF.Sqrt(rms * 3))));
            _samples = new float[rate / 10];
            _position = 0;
            _energy = 0;
        }
    }
}
