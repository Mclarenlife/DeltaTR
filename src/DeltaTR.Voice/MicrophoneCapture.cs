using System.Buffers.Binary;
using System.Runtime.InteropServices;
using NAudio.Wave;

namespace DeltaTR.Voice;

/// <summary>A single bounded PTT utterance, in RAM only. Stop closes the microphone before recognition.</summary>
public sealed class MicrophoneCapture : IDisposable
{
    private const int EndpointSilenceBytes = 16000; // 500 ms at 16 kHz, 16-bit mono.
    private const int MaxCaptureBytes = 512000;     // 16 seconds of PCM.
    private static readonly byte[] WaveHeader = EmptyPcmHeader();
    private readonly WaveInEvent input = new() { DeviceNumber = -1, WaveFormat = new WaveFormat(16000, 16, 1), BufferMilliseconds = 50 };
    private readonly MemoryStream buffer = new();
    private readonly TaskCompletionSource ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly object sync = new();
    private bool stopping, disposed, processedAudio;
    private SpeechInputProcessor? processor;

    public void SetProcessing(bool enhance, bool denoise)
    {
        lock (sync) processor = enhance || denoise ? new SpeechInputProcessor(enhance, denoise) : null;
    }
    public event Action<double>? LevelChanged;
    public event Action<Exception?>? MonitorEnded;

    public double PeakPercent { get; private set; }
    public bool HasEnded => ended.Task.IsCompleted;
    public int CapturedMilliseconds => (int)(buffer.Length / 32);

    public MicrophoneCapture(int deviceNumber = -1, bool levelOnly = false)
    {
        input.DeviceNumber = deviceNumber;
        input.DataAvailable += (_, e) =>
        {
            int peak = 0;
            double level;
            lock (sync)
            {
                if (disposed) return;
                // At most 16 seconds at 16 kHz mono PCM, even if the UI timer stalls.
                var length = Math.Min(e.BytesRecorded, MaxCaptureBytes - (int)buffer.Length);
                var samples = MemoryMarshal.Cast<byte, short>(e.Buffer.AsSpan(0, length));
                if (processor is not null)
                {
                    processor.Process(samples);
                    processedAudio = true;
                }
                foreach (var sample in samples) peak = Math.Max(peak, Math.Abs((int)sample));
                if (!levelOnly && length > 0)
                {
                    // The final MemoryStream doubling would reserve more than the entire allowed recording.
                    if (buffer.Capacity > MaxCaptureBytes / 2 && buffer.Length + length > buffer.Capacity)
                        buffer.Capacity = MaxCaptureBytes;
                    buffer.Write(e.Buffer, 0, length);
                }
                level = Math.Min(100, peak * 100d / 32768);
                PeakPercent = Math.Max(PeakPercent, level);
            }
            LevelChanged?.Invoke(level);
        };
        input.RecordingStopped += (_, e) =>
        {
            if (e.Exception is null || levelOnly) ended.TrySetResult();
            else ended.TrySetException(e.Exception);
            if (levelOnly) MonitorEnded?.Invoke(e.Exception);
        };
    }

    public static bool MeetsInputThreshold(double peakPercent, int threshold) =>
        peakPercent > 0 && peakPercent <= 100 && peakPercent >= threshold;

    public bool HasSustainedInput(int threshold) =>
        HasSustainedInput(MemoryMarshal.Cast<byte, short>(buffer.GetBuffer().AsSpan(0, (int)buffer.Length)), threshold);

    internal static bool HasSustainedInput(ReadOnlySpan<short> samples, int threshold)
    {
        // A PTT click can pass the peak gate on its own. Look for just 30 ms of
        // contiguous energy, well below the user's peak threshold, before decoding.
        const int window = 160; // 10 ms at 16 kHz
        double floor = Math.Max(12, 32768 * threshold / 100d * 0.1);
        int consecutive = 0;
        for (int i = 0; i + window <= samples.Length; i += window)
        {
            double energy = 0;
            foreach (var sample in samples.Slice(i, window)) energy += (double)sample * sample;
            consecutive = energy >= floor * floor * window ? consecutive + 1 : 0;
            if (consecutive >= 3) return true;
        }
        return false;
    }

    public void Start() => input.StartRecording();
    public async Task StopRecordingAsync()
    {
        if (!stopping && !HasEnded) { stopping = true; input.StopRecording(); }
        await ended.Task.WaitAsync(TimeSpan.FromSeconds(3));
    }

    public async Task<byte[]> StopAsync()
    {
        await StopRecordingAsync();
        return CreateRecordedWave();
    }

    public byte[]? CreatePreviewWave(int threshold)
    {
        lock (sync)
        {
            if (disposed || stopping || !MeetsInputThreshold(PeakPercent, threshold) || !HasSustainedInput(threshold)) return null;
            return CopyWave();
        }
    }

    public byte[] CreateRecordedWave()
    {
        if (!ended.Task.IsCompletedSuccessfully) throw new InvalidOperationException("录音尚未正常结束。");
        return CopyWave();
    }

    private byte[] CopyWave()
    {
        int length = checked((int)buffer.Length);
        var wave = PackWave(buffer.GetBuffer().AsSpan(0, length));
        Normalize(wave.AsSpan(WaveHeader.Length, length), PeakPercent, !processedAudio);
        return wave;
    }

    private static byte[] EmptyPcmHeader()
    {
        using var stream = new MemoryStream();
        new WaveFileWriter(stream, new WaveFormat(16000, 16, 1)).Dispose();
        return stream.ToArray();
    }

    private static byte[] PackWave(ReadOnlySpan<byte> pcm)
    {
        int dataLength = checked(pcm.Length + EndpointSilenceBytes);
        var wave = new byte[checked(WaveHeader.Length + dataLength)];
        WaveHeader.CopyTo(wave, 0);
        // For this PCM format the header ends with the data chunk's length.
        BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(4), wave.Length - 8);
        BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(WaveHeader.Length - 4), dataLength);
        pcm.CopyTo(wave.AsSpan(WaveHeader.Length));
        return wave;
    }

    private static void Normalize(Span<byte> pcm, double peakPercent, bool enabled)
    {
        var gain = enabled ? Math.Clamp(60d / Math.Max(1, peakPercent), 1, 4) : 1;
        if (gain == 1) return;
        var samples = MemoryMarshal.Cast<byte, short>(pcm);
        foreach (ref short sample in samples)
            sample = (short)Math.Clamp(sample * gain, short.MinValue, short.MaxValue);
    }

    /// <summary>Prepare a captured 16-bit mono 16 kHz utterance for the offline recognizer.</summary>
    public static byte[] PrepareWave(byte[] pcm, double peakPercent, bool normalizeQuietInput = true)
    {
        Normalize(pcm, peakPercent, normalizeQuietInput);
        return PackWave(pcm);
    }

    public void Dispose()
    {
        lock (sync) { if (disposed) return; disposed = true; }
        input.Dispose();
        lock (sync)
        {
            // MemoryStream.Dispose retains its array. An in-flight recognition task can still reference this capture.
            buffer.SetLength(0);
            buffer.Capacity = 0;
            buffer.Dispose();
        }
    }
}
