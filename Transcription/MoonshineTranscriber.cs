using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Mira.Desktop.Audio;

namespace Mira.Desktop.Transcription;

internal sealed record CaptionLine(string Text, TimeSpan Offset);
internal sealed record CaptionUpdate(IReadOnlyList<CaptionLine> Completed, string Draft);

internal sealed class MoonshineTranscriber : IDisposable
{
    private const int HeaderVersion = 30000;
    private const uint TinyStreaming = 2;
    private const uint ForceUpdate = 1;
    private static readonly int LineSize = Marshal.SizeOf<NativeLine>();
    private readonly HashSet<ulong> _completed = [];
    private int _model = -1;
    private int _stream = -1;
    private double _pendingAudio;
    private double _lastPass;
    private string _draft = "";

    public MoonshineTranscriber(string directory)
    {
        if (!File.Exists(Path.Combine(directory, "encoder.ort")))
            throw new InvalidOperationException("ملفات نموذج العربي مش موجودة. فكّي ضغط كل ملفات ميرا في نفس المجلد.");

        try
        {
            _model = Load(directory, TinyStreaming,
                [new NativeOption { Name = "max_tokens_per_second", Value = "13.0" },
                 new NativeOption { Name = "return_audio_data", Value = "false" }], 2, HeaderVersion);
            Check(_model);
            _stream = CreateStream(_model, 0);
            Check(_stream);
            Check(StartStream(_model, _stream));
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public CaptionUpdate? Add(AudioChunk chunk)
    {
        Check(AddAudio(_model, _stream, chunk.Samples, (ulong)chunk.Samples.Length, chunk.SampleRate, 0));
        _pendingAudio += (double)chunk.Samples.Length / chunk.SampleRate;
        if (_pendingAudio < Math.Clamp(_lastPass, 0.32, 3.2)) return null;
        _pendingAudio = 0;
        return Read(0);
    }

    public CaptionUpdate? Complete()
    {
        Check(StopStream(_model, _stream));
        return Read(ForceUpdate);
    }

    private CaptionUpdate? Read(uint flags)
    {
        var started = Stopwatch.GetTimestamp();
        Check(Transcribe(_model, _stream, flags, out var result));
        _lastPass = Stopwatch.GetElapsedTime(started).TotalSeconds;
        if (result == 0) return null;

        var transcript = Marshal.PtrToStructure<NativeTranscript>(result);
        var completed = new List<CaptionLine>();
        var draft = "";
        for (int index = 0; (ulong)index < transcript.LineCount; index++)
        {
            var line = Marshal.PtrToStructure<NativeLine>(transcript.Lines + checked(index * LineSize));
            if (line.Complete != 0 && !_completed.Add(line.Id)) continue;
            var text = Marshal.PtrToStringUTF8(line.Text)?.Trim() ?? "";
            if (text.Length == 0) continue;
            if (line.Complete != 0)
                completed.Add(new CaptionLine(text, TimeSpan.FromSeconds(line.StartTime)));
            else draft = text;
        }
        if (completed.Count == 0 && draft == _draft) return null;
        _draft = draft;
        return new CaptionUpdate(completed, draft);
    }

    public void Dispose()
    {
        if (_stream >= 0)
        {
            FreeStream(_model, _stream);
            _stream = -1;
        }
        if (_model >= 0)
        {
            FreeModel(_model);
            _model = -1;
        }
    }

    private static void Check(int result)
    {
        if (result < 0) throw new InvalidOperationException($"محرك الكتابة العربي واجه مشكلة ({result}).");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeOption
    {
        [MarshalAs(UnmanagedType.LPUTF8Str)] public string Name;
        [MarshalAs(UnmanagedType.LPUTF8Str)] public string Value;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeTranscript { public nint Lines; public ulong LineCount; }

    // Matches transcript_line_t in the Moonshine 0.1.6 x64 C header.
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeLine
    {
        public nint Text, Samples;
        public nuint SampleCount;
        public float StartTime, Duration;
        public ulong Id;
        public byte Complete, Updated, New, TextChanged, SpeakersChanged;
        public nint SpeakerSpans;
        public ulong SpeakerSpanCount;
        public uint LastLatency;
        public nint Words;
        public ulong WordCount;
    }

    [DllImport("moonshine.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "moonshine_load_transcriber_from_files")]
    private static extern int Load([MarshalAs(UnmanagedType.LPUTF8Str)] string directory, uint architecture,
        [In] NativeOption[] options, ulong optionCount, int headerVersion);

    [DllImport("moonshine.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "moonshine_create_stream")]
    private static extern int CreateStream(int model, uint flags);

    [DllImport("moonshine.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "moonshine_start_stream")]
    private static extern int StartStream(int model, int stream);

    [DllImport("moonshine.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "moonshine_stop_stream")]
    private static extern int StopStream(int model, int stream);

    [DllImport("moonshine.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "moonshine_transcribe_add_audio_to_stream")]
    private static extern int AddAudio(int model, int stream, [In] float[] samples, ulong sampleCount, int sampleRate, uint flags);

    [DllImport("moonshine.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "moonshine_transcribe_stream")]
    private static extern int Transcribe(int model, int stream, uint flags, out nint result);

    [DllImport("moonshine.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "moonshine_free_stream")]
    private static extern int FreeStream(int model, int stream);

    [DllImport("moonshine.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "moonshine_free_transcriber")]
    private static extern void FreeModel(int model);
}
