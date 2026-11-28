using System.Speech.Synthesis;
using NAudio.Wave;

namespace DeltaTR.Voice;

public sealed record VoiceResult(string? Text, string Message)
{
    public string DisplayMessage => Text is null ? Message : $"已识别“{Text}”";
}

/// <summary>Engineer speech output through the selected local or cloud voice.</summary>
public sealed class WindowsSpeech : IDisposable
{
    private string? speakerName;
    private CancellationTokenSource? activePlayback;
    private bool disposed;
    public int OutputDeviceNumber { get; set; } = -1;
    public bool CanSpeak => speakerName is not null || CloudVoice is not null;
    public string OutputDescription { get; private set; } = "未检测到中文系统声音，请安装中文语音包。";
    public event Action<string>? PlaybackStatus;

    public WindowsSpeech()
    {
        try
        {
            using var candidate = new SpeechSynthesizer();
            var voice = candidate.GetInstalledVoices().FirstOrDefault(v => v.Enabled && v.VoiceInfo.Culture.Name == "zh-CN");
            if (voice is null) return;
            speakerName = voice.VoiceInfo.Name;
            OutputDescription = "中文 · " + speakerName;
        }
        catch (Exception e) { OutputDescription = "播报不可用：" + e.Message; }
    }

    public TencentVoiceOptions? CloudVoice { get; set; }
    public int Rate { get; set; }

    public void Speak(string text, int volume = 80) => StartPlayback(text, volume, CloudVoice, Rate, preview: false);

    public void Preview(string text, int volume, TencentVoiceOptions? options, int rate = 0) => StartPlayback(text, volume, options, rate, preview: true);

    private void StartPlayback(string text, int volume, TencentVoiceOptions? cloud, int rate, bool preview)
    {
        if (disposed || string.IsNullOrWhiteSpace(text)) return;
        StopSpeaking();
        if (cloud is null && speakerName is null) { PlaybackStatus?.Invoke(OutputDescription); return; }
        _ = PlayAsync(ForSpeech(text), volume, OutputDeviceNumber, cloud, Math.Clamp(rate, -2, 2), preview);
    }

    private async Task PlayAsync(string text, int volume, int device, TencentVoiceOptions? cloud, int rate, bool preview)
    {
        using var cancellation = new CancellationTokenSource();
        activePlayback = cancellation;
        var token = cancellation.Token;
        bool started = false, fallback = false;
        try
        {
            PlaybackStatus?.Invoke(cloud is null ? "工程师正在播报…" : "正在连接腾讯云语音…");
            if (cloud is not null)
            {
                try
                {
                    await TencentSpeech.PlayAsync(cloud, text, device, volume, rate, () => started = true, token);
                }
                catch (Exception) when (!token.IsCancellationRequested && !started && !preview && speakerName is not null)
                {
                    fallback = true;
                    PlaybackStatus?.Invoke("腾讯云暂不可用，正在使用系统声音。");
                }
            }
            if (cloud is null || fallback)
            {
                token.ThrowIfCancellationRequested();
                await PlayLocalAsync(text, speakerName!, volume, device, rate, token);
            }
            if (!token.IsCancellationRequested) PlaybackStatus?.Invoke(fallback ? "已用系统声音完成播报，请测试腾讯云配置。" : "播报完成");
        }
        catch (Exception e)
        {
            if (!token.IsCancellationRequested) PlaybackStatus?.Invoke("播报失败：" +
                (cloud is null || e is IOException or TimeoutException or ArgumentException ? e.Message : "请检查腾讯云配置、网络和输出设备。"));
        }
        finally { if (activePlayback == cancellation) activePlayback = null; }
    }

    private static async Task PlayLocalAsync(string text, string name, int volume, int device, int rate, CancellationToken token)
    {
        using var wave = new MemoryStream();
        using (var synth = new SpeechSynthesizer())
        {
            var generated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            synth.SelectVoice(name);
            synth.Rate = rate * 2;
            synth.Volume = Math.Clamp(volume, 0, 100);
            synth.SetOutputToWaveStream(wave);
            synth.SpeakCompleted += (_, args) =>
            {
                if (args.Error is not null) generated.TrySetException(args.Error);
                else generated.TrySetResult();
            };
            synth.SpeakAsync(text);
            using var stopSynth = token.Register(synth.SpeakAsyncCancelAll);
            await generated.Task;
            token.ThrowIfCancellationRequested();
            synth.SetOutputToNull();
        }
        wave.Position = 0;
        using var reader = new WaveFileReader(wave);
        using var output = new WaveOutEvent { DeviceNumber = device };
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        output.PlaybackStopped += (_, args) =>
        {
            if (args.Exception is not null) ended.TrySetException(args.Exception);
            else ended.TrySetResult();
        };
        output.Init(reader);
        output.Play();
        using var stopPlayer = token.Register(output.Stop);
        await ended.Task;
    }

    public static string ForSpeech(string text) => text.Replace("【测试数据】", "测试数据，")
        .Replace("imp gal/lap", "英制加仑每圈").Replace("imp gal", "英制加仑")
        .Replace("km/h", "公里每小时").Replace("mph", "英里每小时")
        .Replace("psi", "磅每平方英寸").Replace("kPa", "千帕")
        .Replace("°C", "摄氏度").Replace("°F", "华氏度")
        .Replace(" L/lap", " 升每圈").Replace(" L", " 升").Replace(" kg", " 千克").Replace(" lb", " 磅");
    public bool IsSpeaking => activePlayback != null;
    public void StopSpeaking() => activePlayback?.Cancel();
    public void Dispose() { disposed = true; StopSpeaking(); }
}
