using System.IO;
using System.Speech.Synthesis;
using DeltaTR.Engineer;
using DeltaTR.Hardware.Moza;
using DeltaTR.Telemetry.ACC;
using DeltaTR.Voice;

namespace DeltaTR.App.Diagnostics;

/// <summary>Explicit synthetic-audio screen check. Does not open a microphone or speaker.</summary>
internal static class WaveSmoke
{
    public static async Task RunAsync(string folder, bool aiCheck = false)
    {
        var log = Path.Combine(folder, "wave-smoke.log");
        void Record(string text) => File.AppendAllText(log, DateTimeOffset.Now.ToString("O") + " " + text + Environment.NewLine);
        await using var bridge = new PitHouseBridge();
        var sense = new SenseVoiceSpeech();
        using var synth = new SpeechSynthesizer();
        synth.SelectVoice(synth.GetInstalledVoices().First(v => v.Enabled && v.VoiceInfo.Culture.Name == "zh-CN").VoiceInfo.Name);
        var queries = new TelemetryQueries();
        bridge.Start(BridgeSettings.LoadOrCreate());
        WheelMessage current = new("idle", "");
        using var heartbeatStop = new CancellationTokenSource();
        var heartbeat = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
            try
            {
                while (await timer.WaitForNextTickAsync(heartbeatStop.Token))
                {
                    var message = Volatile.Read(ref current);
                    bridge.Update(message, "radio", message.Turn + 1);
                }
            }
            catch (OperationCanceledException) when (heartbeatStop.IsCancellationRequested) { }
        });
        try
        {
            for (int cycle = 0; cycle < (aiCheck ? 2 : 6); cycle++)
            {
                bool ai = aiCheck && cycle == 1;
                string style = ai ? "ai" : "studio";
                void Show(string state, string text) => Volatile.Write(ref current, new(state, text, cycle, style));
                Record("Style: " + style);
                Show("idle", "");
                await Task.Delay(5000);
                if (!bridge.Status.StartsWith("Pit House 已接收", StringComparison.Ordinal))
                    throw new IOException("Bridge not acknowledged: " + bridge.Status);
                if (bridge.IsRadioVisible != true || bridge.ScreenStatus != "radio")
                    throw new IOException("Radio dashboard did not become visible: " + bridge.ScreenStatus);
                string phrase = ai ? "我应该第几圈进站" : new[] { "当前轮胎温度多少", "还剩多少油", "排名" }[cycle % 3];
                using var pcm = new MemoryStream();
                synth.SetOutputToAudioStream(pcm, new(16000, System.Speech.AudioFormat.AudioBitsPerSample.Sixteen,
                    System.Speech.AudioFormat.AudioChannel.Mono));
                synth.Speak(phrase); synth.SetOutputToNull();
                var bytes = pcm.ToArray();
                Show("listen", "测试输入，请观察光晕");
                var wave = MicrophoneCapture.PrepareWave(bytes, 100);
                var preview = await sense.PreviewAsync(wave, "工程师", queries.RecognitionPhrases, CancellationToken.None, ai);
                if (preview.Length == 0) throw new InvalidOperationException("Missing input preview");
                Show("listen", preview);
                Record("Preview before release: " + preview);
                await Task.Delay(3000);
                var final = await sense.RecognizeAsync(wave, "工程师", queries.RecognitionPhrases, CancellationToken.None, ai);
                if (final.Text is null) throw new InvalidOperationException(final.Message);
                Show("think", final.Text);
                await Task.Delay(2000);
                var now = DateTimeOffset.UtcNow;
                var snapshot = SyntheticAdapter.Create(cycle, 0, now);
                string answer;
                if (ai)
                {
                    using var client = new System.Net.Http.HttpClient(new SmokeChatHandler());
                    answer = "【AI 测试】" + await AiRadio.AskAsync(AiRadio.Endpoint("http://localhost:8080/v1"), "smoke-model", "", final.Text, snapshot, [], CancellationToken.None, client);
                }
                else
                {
                    var reply = queries.Answer(final.Text, snapshot, now);
                    if (!reply.HasVerifiedData) throw new InvalidOperationException("No synthetic telemetry answer");
                    answer = reply.Text;
                }
                Show("reply", answer);
                Record(final.Text + " => " + answer);
                await Task.Delay(WheelScreen.ReadingDuration(answer));
            }
            Record("PASS: " + (aiCheck ? "copper and AI silk" : "copper") + " screen; synthetic audio preview -> confirmed input -> reply. Physical rendering needs user confirmation.");
        }
        finally
        {
            heartbeatStop.Cancel();
            await heartbeat;
            await bridge.StopAsync();
            await sense.UnloadAsync();
        }
    }
}
