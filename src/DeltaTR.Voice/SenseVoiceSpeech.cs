using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using DeltaTR.Engineer;
using NAudio.Wave;

namespace DeltaTR.Voice;

/// <summary>Bounded, local CPU recognition of a complete PTT utterance. No audio files or network requests.</summary>
public sealed partial class SenseVoiceSpeech
{
    private static readonly string ModelDirectory = Path.Combine(AppContext.BaseDirectory, "models", "sensevoice");
    private readonly SemaphoreSlim access = new(1);
    private SenseVoiceNative.Model? model;
    public bool Installed => File.Exists(Path.Combine(ModelDirectory, "model.int8.onnx")) &&
        File.Exists(Path.Combine(ModelDirectory, "tokens.txt"));

    public async Task<string> PreviewAsync(byte[] wave, string wakeWord, IReadOnlyList<string> vocabulary, CancellationToken token, bool openConversation = false)
    {
        var text = await TranscribeAsync(wave, token).ConfigureAwait(false);
        return openConversation ? text : text.Length == 0 ? "" : TelemetrySpeechMatcher.DisplayQuestion(text, wakeWord, vocabulary);
    }

    public async Task<VoiceResult> RecognizeAsync(byte[] wave, string wakeWord, IReadOnlyList<string> vocabulary, CancellationToken token, bool openConversation = false)
    {
        var transcript = await TranscribeAsync(wave, token).ConfigureAwait(false);
        return Select(transcript, wakeWord, vocabulary, openConversation);
    }

    public Task<string> TranscribeAsync(byte[] wave, CancellationToken token) => Task.Run(async () =>
    {
        token.ThrowIfCancellationRequested();
        var pcm = ReadPcm(wave);
        // A normalized sample has magnitude below 0.0001 exactly for integer values -3..3.
        if (!MemoryMarshal.Cast<byte, short>(pcm.Span).ContainsAnyExceptInRange((short)-3, (short)3)) return "";
        await access.WaitAsync(token).ConfigureAwait(false);
        try
        {
            token.ThrowIfCancellationRequested();
            model ??= LoadModel();
            token.ThrowIfCancellationRequested();
            using var stream = SenseVoiceNative.SherpaOnnxCreateOfflineStream(model);
            if (stream.IsInvalid) throw new InvalidOperationException("无法创建 SenseVoice 识别流。");
            AcceptPcm(stream, pcm.Span);
            SenseVoiceNative.SherpaOnnxDecodeOfflineStream(model, stream);
            token.ThrowIfCancellationRequested();
            var json = SenseVoiceNative.SherpaOnnxGetOfflineStreamResultAsJson(stream);
            if (json == IntPtr.Zero) throw new InvalidOperationException("SenseVoice 未返回识别结果。");
            try
            {
                using var result = JsonDocument.Parse(Marshal.PtrToStringUTF8(json)!);
                return ReadTranscript(result.RootElement);
            }
            finally { SenseVoiceNative.SherpaOnnxDestroyOfflineStreamResultJson(json); }
        }
        finally { access.Release(); }
    }, token);

    internal static string ReadTranscript(JsonElement result)
    {
        // sherpa may expose SenseVoice labels separately instead of embedding them in text.
        if (result.TryGetProperty("lang", out var lang) && lang.GetString() == "<|nospeech|>" ||
            result.TryGetProperty("event", out var sound) && NonSpeechEvent(sound.GetString())) return "";
        return CleanTranscript(result.GetProperty("text").GetString() ?? "");
    }

    private static bool NonSpeechEvent(string? label) => label is "<|BGM|>" or "<|Applause|>" or
        "<|Laughter|>" or "<|Cry|>" or "<|Sneeze|>" or "<|Breath|>" or "<|Cough|>";

    public static string CleanTranscript(string text)
    {
        if (!text.Contains("<|", StringComparison.Ordinal)) return text.Trim();
        if (text.Contains("<|nospeech|>", StringComparison.Ordinal) ||
            !text.Contains("<|Speech|>", StringComparison.Ordinal) && Tags().Matches(text).Any(m => NonSpeechEvent(m.Value))) return "";
        return Tags().Replace(text, "").Trim();
    }

    public static VoiceResult Select(string transcript, string wakeWord, IReadOnlyList<string> vocabulary, bool openConversation = false)
    {
        var text = CleanTranscript(transcript);
        if (text.Length == 0) return new(null, "SenseVoice 未听到清晰语音，请重新讲话。");
        if (openConversation || AiRadio.AfterWakeWord(text, wakeWord) is not null) return new(text, $"SenseVoice 听到“{text}”");
        var result = TelemetrySpeechMatcher.Match(text, wakeWord, vocabulary);
        return result with { Message = "SenseVoice · " + result.Message };
    }

    internal static ReadOnlyMemory<byte> ReadPcm(byte[] wave)
    {
        using var source = new MemoryStream(wave, writable: false);
        using var reader = new WaveFileReader(source);
        if (reader.WaveFormat.SampleRate != 16000 || reader.WaveFormat.BitsPerSample != 16 ||
            reader.WaveFormat.Channels != 1 || reader.WaveFormat.Encoding != WaveFormatEncoding.Pcm)
            throw new ArgumentException("SenseVoice 需要 16 kHz、16 位、单声道 PCM。", nameof(wave));
        if (reader.Length is < 2 or > 544000)
            throw new ArgumentException("语音输入为空或超过 17 秒。", nameof(wave));
        if ((reader.Length & 1) != 0) throw new ArgumentException("PCM 音频中存在不完整的采样。", nameof(wave));
        // Seek to the parsed data chunk, accounting for format extensions and metadata.
        reader.Position = 0;
        if (reader.Length > source.Length - source.Position) throw new EndOfStreamException("PCM 音频不完整。");
        return wave.AsMemory((int)source.Position, (int)reader.Length);
    }

    private static void AcceptPcm(SenseVoiceNative.Stream stream, ReadOnlySpan<byte> pcm)
    {
        var samples = MemoryMarshal.Cast<byte, short>(pcm);
        var waveform = new float[samples.Length];
        for (var i = 0; i < samples.Length; i++) waveform[i] = samples[i] / 32768f;
        SenseVoiceNative.SherpaOnnxAcceptWaveformOffline(stream, 16000, waveform, waveform.Length);
    }

    private SenseVoiceNative.Model LoadModel()
    {
        if (!Installed) throw new FileNotFoundException("缺少 SenseVoice 模型，请使用完整发布目录，或运行 scripts/install-sensevoice.ps1 后重新构建。");
        var config = new SenseVoiceNative.OfflineRecognizerConfig
        {
            feat_config = new() { sample_rate = 16000, feature_dim = 80 },
            model_config = new()
            {
                tokens = Path.Combine(ModelDirectory, "tokens.txt"), num_threads = 2, provider = "cpu", model_type = "sense_voice",
                sense_voice = new() { model = Path.Combine(ModelDirectory, "model.int8.onnx"), language = "zh", use_itn = 1 }
            },
            decoding_method = "greedy_search", max_active_paths = 4
        };
        var handle = SenseVoiceNative.SherpaOnnxCreateOfflineRecognizer(ref config);
        if (!handle.IsInvalid) return handle;
        handle.Dispose();
        throw new InvalidOperationException("SenseVoice 模型加载失败，请检查模型文件和 Windows x64 运行库。");
    }

    public async Task UnloadAsync()
    {
        await access.WaitAsync().ConfigureAwait(false);
        try { model?.Dispose(); model = null; }
        finally { access.Release(); }
    }

    [GeneratedRegex(@"<\|[^>]*\|>", RegexOptions.CultureInvariant)]
    private static partial Regex Tags();
}
