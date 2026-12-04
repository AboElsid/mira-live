using System.Buffers.Binary;
using Mira.Desktop.Audio;

namespace Mira.Desktop.Transcription;

internal static class CloudPcm
{
    public const int SampleRate = 16000;

    public static byte[] Encode(AudioChunk chunk)
    {
        var source = chunk.Samples;
        double ratio = chunk.SampleRate / (double)SampleRate;
        int count = (int)Math.Round(source.Length / ratio);
        var pcm = new byte[count * sizeof(short)];
        for (int output = 0; output < count; output++)
        {
            float sample = ratio == 1 ? source[output] : Average(source, output * ratio, (output + 1) * ratio);
            var value = (short)Math.Clamp((int)Math.Round(sample * 32768), short.MinValue, short.MaxValue);
            BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(output * sizeof(short)), value);
        }
        return pcm;
    }

    private static float Average(float[] source, double start, double end)
    {
        end = Math.Min(end, source.Length);
        double weighted = 0;
        for (int input = (int)start; input < end; input++)
            weighted += source[input] * (Math.Min(end, input + 1) - Math.Max(start, input));
        return (float)(weighted / (end - start));
    }
}
