using System.IO;
using System.Speech.Synthesis;
using DeltaTR.Core;
using DeltaTR.Engineer;
using DeltaTR.Telemetry.ACC;
using DeltaTR.Voice;

namespace DeltaTR.App.Diagnostics;

/// <summary>Opt-in real Chinese TTS -> audio -> ASR -> telemetry -> TTS integration, with no microphone or speaker playback.</summary>
internal static class VoiceSmoke
{
    public static async Task RunAsync(string folder)
    {
        var log = new List<string>();
        using var speech = new WindowsSpeech();
        var sense = new SenseVoiceSpeech();
        if (!sense.Installed || !speech.CanSpeak) throw new InvalidOperationException("语音集成测试需要 SenseVoice 模型和中文合成音色。");
        try { await CheckAudioAsync(folder, log, speech, sense); }
        finally { await sense.UnloadAsync(); }
    }

    private static async Task CheckAudioAsync(string folder, List<string> log, WindowsSpeech speech, SenseVoiceSpeech sense)
    {
        using var synth = new SpeechSynthesizer();
        synth.SelectVoice(synth.GetInstalledVoices().First(v => v.Enabled && v.VoiceInfo.Culture.Name == "zh-CN").VoiceInfo.Name);
        var queries = new TelemetryQueries();
        var format16k = new System.Speech.AudioFormat.SpeechAudioFormatInfo(16000,
            System.Speech.AudioFormat.AudioBitsPerSample.Sixteen, System.Speech.AudioFormat.AudioChannel.Mono);
        byte[] Say(string phrase)
        {
            using var pcm = new MemoryStream();
            synth.SetOutputToAudioStream(pcm, format16k);
            synth.Speak(phrase);
            synth.SetOutputToNull();
            return MicrophoneCapture.PrepareWave(pcm.ToArray(), 100);
        }
        var preview = await sense.PreviewAsync(Say("胎温多少"), "工程师", queries.RecognitionPhrases, CancellationToken.None);
        if (preview.TrimEnd('？', '?') != "胎温多少") throw new InvalidOperationException("Wheel input preview failed: " + preview);
        log.Add("PASS wheel input preview: " + preview);
        var passed = 0;
        foreach (var phrase in new[] { "刹车温度多少", "水温多少", "轮胎温度多少", "现在胎压怎么样", "还剩多少油", "我现在第几", "我领先后车多少秒", "右后胎几度", "下雨吗", "车辆状况", "赛场状况", "排名", "胎温", "前车差多少", "打开音乐", "不要告诉我油量" })
        {
            var result = await sense.RecognizeAsync(Say(phrase), "工程师", queries.RecognitionPhrases, CancellationToken.None);
            if (result.Text is null)
            {
                log.Add($"REFUSED {phrase} -> {result.Message}");
                continue;
            }
            var now = DateTimeOffset.UtcNow;
            var snapshot = SyntheticAdapter.Create(0, 0, now);
            var reply = queries.Answer(result.Text, snapshot, now);
            var expected = queries.Answer(phrase, snapshot, now);
            if (!reply.HasVerifiedData || reply.Text != expected.Text)
                throw new InvalidOperationException($"Wrong command: {phrase} -> {result.Text}");
            using var output = new MemoryStream();
            synth.SetOutputToWaveStream(output); synth.Speak(WindowsSpeech.ForSpeech(reply.Text)); synth.SetOutputToNull();
            if (output.Length < 1000) throw new InvalidOperationException("No TTS waveform");
            passed++;
            log.Add($"PASS {phrase} -> {reply.Text} -> PCM {output.Length} bytes");
        }
        using (var raw = new MemoryStream())
        {
            var format = new System.Speech.AudioFormat.SpeechAudioFormatInfo(16000,
                System.Speech.AudioFormat.AudioBitsPerSample.Sixteen, System.Speech.AudioFormat.AudioChannel.Mono);
            synth.SetOutputToAudioStream(raw, format);
            synth.Speak("当前轮胎温度多少");
            synth.SetOutputToNull();
            var pcm = raw.ToArray();
            var peak = 0;
            for (var i = 0; i + 1 < pcm.Length; i += 2)
            {
                var sample = (short)(BitConverter.ToInt16(pcm, i) / 8);
                peak = Math.Max(peak, Math.Abs((int)sample));
                BitConverter.TryWriteBytes(pcm.AsSpan(i, 2), sample);
            }
            var percent = peak * 100d / 32768;
            // Run the same soft utterance through both effects with a reproducible fan/rumble input.
            var noiseTest = new short[16000 + pcm.Length / 2];
            var rng = new Random(42);
            for (var i = 0; i < noiseTest.Length; i++)
            {
                var voice = i < 16000 ? 0 : BitConverter.ToInt16(pcm, (i - 16000) * 2);
                noiseTest[i] = (short)(voice + 70 * Math.Sin(2 * Math.PI * 60 * i / 16000) + rng.Next(-35, 36));
            }
            var effects = new SpeechInputProcessor(true, true);
            for (var i = 0; i < noiseTest.Length; i += 800)
                effects.Process(noiseTest.AsSpan(i, Math.Min(800, noiseTest.Length - i)));
            var processed = new byte[noiseTest.Length * 2];
            Buffer.BlockCopy(noiseTest, 0, processed, 0, processed.Length);
            var enhanced = await sense.RecognizeAsync(MicrophoneCapture.PrepareWave(processed, 0, normalizeQuietInput: false), "工程师", queries.RecognitionPhrases, CancellationToken.None);
            if (enhanced.Text?.TrimEnd('？', '?') != "当前轮胎温度多少") throw new InvalidOperationException("Processed noisy speech failed: " + enhanced.Message);
            log.Add($"PASS enhanced and denoised soft speech -> {enhanced.Text}");
            var prepared = MicrophoneCapture.PrepareWave(pcm, percent);
            var result = await sense.RecognizeAsync(prepared, "工程师", queries.RecognitionPhrases, CancellationToken.None);
            if (result.Text?.TrimEnd('？', '?') != "当前轮胎温度多少" || !new TelemetryQueries().Answer(result.Text, SyntheticAdapter.Create(0, 0, DateTimeOffset.UtcNow), DateTimeOffset.UtcNow).HasVerifiedData)
                throw new InvalidOperationException("Current tyre temperature question failed: " + result.Message);
            log.Add($"PASS 16 kHz low input {percent:0.0}% -> {result.Text}");
        }

        {
            var library = new TelemetryQueries(new Dictionary<string, string[]> { ["airTemperature"] = ["报告气温"] }, "工程师");
            var heard = await sense.RecognizeAsync(Say("报告气温"), "工程师", library.RecognitionPhrases, CancellationToken.None);
            var now = DateTimeOffset.UtcNow;
            if (heard.Text != "报告气温" || !library.Answer(heard.Text, SyntheticAdapter.Create(0, 0, now), now).EvidenceFields.Contains("airTemperature"))
                throw new InvalidOperationException("Custom spoken alias failed: " + heard.Message);
            log.Add($"PASS custom spoken alias {heard.Text} -> airTemperature");
        }
        foreach (var word in new[] { "工程师", "队长" })
        {
            var result = await sense.RecognizeAsync(Say(word + "，我应该第几圈进站"), word, queries.RecognitionPhrases, CancellationToken.None);
            var question = result.Text is null ? null : AiRadio.AfterWakeWord(result.Text, word);
            log.Add($"WAKE {word} -> {result.Text} {result.Message}");
            await File.WriteAllLinesAsync(Path.Combine(folder, "voice-smoke.log"), log);
            if (question?.TrimEnd('。', '？', '?').Replace(" ", "") != "我应该第几圈进站") throw new InvalidOperationException("Wake recognition failed for " + word);
        }
        await File.WriteAllLinesAsync(Path.Combine(folder, "voice-smoke.log"), log);
        var outputs = AudioDevice.List(false);
        if (outputs.Count > 1)
        {
            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            speech.PlaybackStatus += message =>
            {
                if (message == "播报完成") completion.TrySetResult();
                if (message.Contains("失败")) completion.TrySetException(new InvalidOperationException(message));
            };
            speech.OutputDeviceNumber = outputs[1].Number;
            speech.Speak("测试打断上一句", 0);
            speech.StopSpeaking();
            speech.Speak("收到", 0);
            await completion.Task.WaitAsync(TimeSpan.FromSeconds(10));
            log.Add("PASS muted playback on selected output after interruption");
            await File.WriteAllLinesAsync(Path.Combine(folder, "voice-smoke.log"), log);
        }
        if (passed < 4) throw new InvalidOperationException("Too few speech integration cases passed; inspect voice-smoke.log");
    }
}
