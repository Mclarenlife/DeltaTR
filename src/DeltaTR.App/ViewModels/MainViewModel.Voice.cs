using System.Windows.Input;
using System.Windows.Threading;
using DeltaTR.Voice;
using DeltaTR.Engineer;

namespace DeltaTR.App.ViewModels;

public sealed partial class MainViewModel
{
    private readonly WindowsSpeech speech = new();
    private readonly SenseVoiceSpeech senseVoice = new();
    private bool CanRecognize => senseVoice.Installed;
    private CancellationTokenSource? wheelPreview;
    private DateTimeOffset nextWheelPreview;
    private int captureGeneration;
    private readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer voiceTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private CancellationTokenSource? aiStop;
    private readonly List<RadioMessage> conversation = [];
    private string? conversationSession;
    private string? liveQuestion;
    private (string Wheel, string? Session, Core.RacingGame? Game, DateTimeOffset Until)? clarification;
    private string? liveQuestionSession;
    // Tentative display text only. It never enters the query/AI path before final recognition.
    private string wheelInputText = "";
    private string wheelInputError = "";
    private bool aiConversation, aiReply;
    public bool AiConversation => aiConversation;
    public bool AiVisual => bubbleTurn != BubbleTurn.Alert && (aiConversation || aiReply && bubbleTurn == BubbleTurn.Reply);
    public string AssistantStyle => AiVisual ? "ai" : DesktopStyle;

    internal void ToggleAiConversation()
    {
        if (!HasGame || closing || processing || IsListening) return;
        if (aiConversation) { ExitAiConversation(); return; }
        CancelVoice();
        aiConversation = true;
        VoiceStatus = "AI 对话已开启 · 长按讲话，无需唤醒词";
        screenPresentation.BeginVoice(); screenTurn++;
        NotifyAiMode(); UpdateWheelScreen();
    }

    internal void ExitAiConversation()
    {
        if (!aiConversation) return;
        CancelVoice();
        UpdateWheelScreen();
    }

    private void NotifyAiMode()
    {
        Changed(nameof(AiConversation)); Changed(nameof(AiVisual)); Changed(nameof(AssistantStyle));
        Changed(nameof(TalkHint)); Changed(nameof(OverlayCaption));
    }

    private MicrophoneCapture? microphone;
    private MicrophoneCapture? levelMonitor;
    public ICommand TestMicrophoneCommand { get; private set; } = null!;
    public string TestMicrophoneLabel => levelMonitor is null ? "测试麦克风" : "停止测试";
    public bool CanTestMicrophone => HasGame && !closing && !processing && !IsListening;
    private CancellationTokenSource? recognitionStop;
    private bool closing, processing, voiceEnabled = true, speakReplies = true;
    private int generation;
    private double audioLevel;
    private DateTimeOffset captureStarted;
    private string lastQuestion = "等待你的呼叫", voiceStatus = "待命";

    public ICommand SilenceCommand { get; private set; } = null!;
    public ICommand TestSpeakerCommand { get; private set; } = null!;
    public string LastQuestion { get => lastQuestion; private set { lastQuestion = value; Changed(); } }
    public string VoiceStatus { get => voiceStatus; private set { voiceStatus = value; Changed(); Changed(nameof(BubbleText)); } }
    public bool IsListening => microphone is not null;
    public bool IsMicrophoneOpen => IsListening || levelMonitor is not null;
    public string MicrophoneStatusLabel => IsListening ? "麦克风收音中" : levelMonitor is not null ? "麦克风测试中" :
        VoiceEnabled ? "麦克风已关闭" : "按键讲话已禁用";
    internal int CaptureVersion => generation;
    public string TalkLabel => IsListening ? "正在聆听 · 松开发送" : processing ? "正在识别…" : $"按住讲话  ·  {SelectedTalkKey.Name}";
    public bool CanTalk => HasGame && voiceEnabled && CanRecognize && !processing && !closing;
    public double AudioLevel
    {
        get => audioLevel;
        internal set { audioLevel = value; Changed(); RefreshInputMeter(); }
    }
    public double AcceptedInputLevel => MicrophoneCapture.MeetsInputThreshold(AudioLevel, InputThreshold) ? AudioLevel : 0;
    public string InputMeterStatus => levelMonitor is null && !IsListening
        ? "点击测试麦克风查看输入，竖线表示阈值"
        : AcceptedInputLevel > 0 ? "当前输入已达阈值" : AudioLevel > 0 ? "当前输入低于阈值" : "等待声音输入";
    private void RefreshInputMeter()
    {
        Changed(nameof(AcceptedInputLevel));
        Changed(nameof(InputMeterStatus));
    }
    public bool VoiceEnabled
    {
        get => voiceEnabled;
        set
        {
            if (voiceEnabled == value) return;
            voiceEnabled = value;
            Changed();
            if (!value) CancelVoice();
            else { Changed(nameof(CanTalk)); Changed(nameof(MicrophoneStatusLabel)); }
        }
    }
    public bool SpeakReplies { get => speakReplies; set { speakReplies = value; Changed(); if (!value) speech.StopSpeaking(); } }
    public int Volume { get; set; } = 80;
    public string RecognitionDescription => senseVoice.Installed
        ? "SenseVoice · 本机中文识别 · 支持自定义词库与唤醒词"
        : "缺少 SenseVoice 模型，请使用完整发布目录。";
    public string OutputDescription => speech.CloudVoice is { } cloud
        ? "腾讯云 · " + TencentVoices.First(v => v.Id == cloud.Voice).Name : speech.OutputDescription;

    private string radioAnswerLabel = "比赛工程师";
    public string RadioAnswerLabel
    {
        get => radioAnswerLabel;
        private set { if (radioAnswerLabel != value) { radioAnswerLabel = value; Changed(); } }
    }

    private EngineerReply? RefreshLocalAnswer(Core.RaceSnapshot? snapshot, DateTimeOffset now)
    {
        if (liveQuestion is null)
        {
            RadioAnswerLabel = "比赛工程师";
            return null;
        }
        if (snapshot?.SessionId != liveQuestionSession)
        {
            liveQuestion = null;
            RadioAnswerLabel = "比赛工程师";
            Answer = "驾驶会话已变化，请重新提问。";
            return null;
        }
        var reply = Queries.Answer(liveQuestion, snapshot, now);
        RadioAnswerLabel = reply.HasVerifiedData && snapshot is not null && reply.EvidenceFields.Length > 0
            ? $"遥测更新于 {reply.EvidenceFields.Min(key => snapshot.Reading(key)!.ObservedAt).ToLocalTime():HH:mm:ss}"
            : "比赛工程师";
        if (Answer != reply.Text) Answer = reply.Text;
        return reply;
    }

    private void InitializeVoice()
    {
        TestMicrophoneCommand = GameCommand(() =>
        {
            if (levelMonitor is not null) StopMicrophoneTest();
            else if (CanTestMicrophone) StartMicrophoneTest();
            return Task.CompletedTask;
        }, error =>
        {
            StopMicrophoneTest();
            LastInput = "麦克风测试失败：" + error.Message;
        });
        SilenceCommand = GameCommand(() => { raceAlerts.ClearPending(); automation.ClearPending(); speech.StopSpeaking(); VoiceStatus = "播报已停止"; return Task.CompletedTask; }, e => VoiceStatus = e.Message);
        TestSpeakerCommand = GameCommand(() =>
        {
            if (!IsListening && !processing)
                speech.Preview("无线电检查。前方黄旗，减速。你目前第四，和前车相差零点三秒。", Volume, DraftSpeechOutput(), SpeechRate);
            return Task.CompletedTask;
        }, e => OutputStatus(e.Message));
        speech.PlaybackStatus += text => dispatcher.BeginInvoke(() =>
        {
            if (!closing && !IsListening && !processing) { VoiceStatus = text; OutputStatus(text); }
        });
        if (!CanRecognize) VoiceStatus = RecognitionDescription;
        voiceTimer.Tick += async (_, _) =>
        {
            if (microphone is { } capture && (capture.HasEnded || DateTimeOffset.UtcNow - captureStarted > TimeSpan.FromSeconds(15)))
                await EndTalkAsync();
            else if (microphone is { } listening && IsAnyWheelScreenRunning && wheelPreview is null && captureGeneration == generation &&
                     DateTimeOffset.UtcNow >= nextWheelPreview)
                await PreviewWheelInputAsync(listening);
        };
        voiceTimer.Start();
    }

    public void BeginTalk()
    {
        if (!CanTalk || IsListening) return;
        aiReply = false;
        StopMicrophoneTest();
        SetBubbleTurn(BubbleTurn.Listening);
        captureGeneration = ++generation;
        wheelInputText = ""; wheelInputError = "";
        aiStop?.Cancel();
        speech.StopSpeaking();
        try
        {
            var capture = new MicrophoneCapture(SelectedInput?.Number ?? -1); microphone = capture;
            capture.SetProcessing(EnhanceVoice, ReduceNoise);
            capture.LevelChanged += level => dispatcher.BeginInvoke(() => { if (microphone == capture) AudioLevel = level; });
            capture.Start(); captureStarted = DateTimeOffset.UtcNow;
            nextWheelPreview = captureStarted.AddMilliseconds(800);
            VoiceStatus = "正在聆听 · 最长 15 秒";
            UpdateWheelScreen();
        }
        catch (Exception e) { microphone?.Dispose(); microphone = null; VoiceStatus = "无法开始语音输入：" + e.Message; wheelInputError = VoiceStatus; hideAfter = DateTimeOffset.UtcNow + ReadingTime; }
        VoiceChanged();
    }

    private async Task PreviewWheelInputAsync(MicrophoneCapture capture)
    {
        // A single pending decode bounds memory even when loading the model takes several ticks.
        nextWheelPreview = DateTimeOffset.UtcNow.AddSeconds(1);
        var wave = capture.CreatePreviewWave(InputThreshold);
        if (wave is null) return;
        using var stop = new CancellationTokenSource();
        wheelPreview = stop;
        try
        {
            var text = await senseVoice.PreviewAsync(wave, activeSettings.WakeWord, Queries.RecognitionPhrases, stop.Token, AiConversation);
            if (stop.IsCancellationRequested || microphone != capture || captureGeneration != generation || closing || !IsAnyWheelScreenRunning || text.Length == 0) return;
            wheelInputText = text;
            Changed(nameof(BubbleText));
            UpdateWheelScreen();
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (Exception e) { System.Diagnostics.Trace.TraceWarning("方向盘输入预览：" + e.Message); }
        finally { wheelPreview = null; }
    }

    public async Task EndTalkAsync()
    {
        var capture = microphone;
        if (capture is null) return;
        var inputInterrupted = capture.HasEnded;
        var wakeWord = activeSettings.WakeWord;
        var vocabulary = Queries.RecognitionPhrases;
        wheelPreview?.Cancel();
        microphone = null; processing = true; AudioLevel = 0; VoiceStatus = "正在识别…"; VoiceChanged();
        UpdateWheelScreen();
        var turn = ++generation;
        using var cancellation = new CancellationTokenSource(); recognitionStop = cancellation;
        try
        {
            byte[] wave;
            using (capture)
            {
                await capture.StopRecordingAsync();
                cancellation.Token.ThrowIfCancellationRequested();
                if (inputInterrupted) throw new System.IO.IOException("麦克风采集意外中断。");
                LastInput = $"峰值 {capture.PeakPercent:0.0}% · 时长 {capture.CapturedMilliseconds / 1000d:0.0} 秒";
                if (capture.CapturedMilliseconds < 120 || !MicrophoneCapture.MeetsInputThreshold(capture.PeakPercent, InputThreshold))
                {
                    VoiceStatus = capture.CapturedMilliseconds < 120 ? "讲话时间太短，请按住后说完整问题。"
                        : $"输入峰值 {capture.PeakPercent:0.0}%（阈值 {InputThreshold}%），请检查麦克风或降低阈值。";
                    LastInput += " · " + VoiceStatus;
                    wheelInputError = VoiceStatus;
                    return;
                }
                if (!capture.HasSustainedInput(InputThreshold))
                {
                    VoiceStatus = "只检测到短促声音，请按住后讲话。";
                    LastInput += " · " + VoiceStatus;
                    wheelInputError = VoiceStatus;
                    return;
                }
                wave = capture.CreateRecordedWave();
            }
            var result = await senseVoice.RecognizeAsync(wave, wakeWord, vocabulary, cancellation.Token, AiConversation);
            if (closing || turn != generation) return;
            LastInput += " · " + result.DisplayMessage;
            if (result.Text is null) { VoiceStatus = result.Message; wheelInputError = result.Message; }
            else
            {
                wheelInputText = result.Text;
                UpdateWheelScreen();
                if (IsAnyWheelScreenRunning) await Task.Delay(650, cancellation.Token);
                if (closing || turn != generation) return;
                processing = false; VoiceChanged();
                Question = result.Text; await SubmitQuestionAsync(result.Text);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { if (!closing && turn == generation) { VoiceStatus = "语音失败，请检查设备后重试：" + e.Message; wheelInputError = VoiceStatus; } }
        finally
        {
            if (recognitionStop == cancellation)
            {
                if (bubbleTurn == BubbleTurn.Listening) hideAfter = DateTimeOffset.UtcNow + ReadingTime;
                recognitionStop = null;
                processing = false;
                VoiceChanged();
            }
        }
    }

    public void CancelVoice()
    {
        aiConversation = aiReply = false;
        NotifyAiMode();
        clarification = null;
        StopMicrophoneTest();
        SetBubbleTurn(BubbleTurn.Idle);
        generation++; recognitionStop?.Cancel();
        wheelInputText = ""; wheelInputError = "";
        aiStop?.Cancel(); conversation.Clear(); conversationSession = null;
        var capture = microphone; microphone = null; capture?.Dispose();
        wheelPreview?.Cancel();
        speech.StopSpeaking(); AudioLevel = 0; VoiceStatus = !CanRecognize ? RecognitionDescription : VoiceEnabled ? "待命 · 麦克风已关闭" : "按键讲话已关闭"; VoiceChanged();
    }

    private void VoiceChanged()
    {
        Changed(nameof(InputMeterStatus)); Changed(nameof(IsListening)); Changed(nameof(TalkLabel));
        Changed(nameof(CanTalk)); Changed(nameof(CanTestMicrophone));
        NotifyMicrophoneStatus();
        UpdateBubble();
    }

    private void NotifyMicrophoneStatus()
    {
        Changed(nameof(IsMicrophoneOpen));
        Changed(nameof(MicrophoneStatusLabel));
    }

    private void StartMicrophoneTest()
    {
        var monitor = new MicrophoneCapture(SelectedInput?.Number ?? -1, levelOnly: true);
        levelMonitor = monitor;
        monitor.SetProcessing(EnhanceVoice, ReduceNoise);
        monitor.LevelChanged += level => dispatcher.BeginInvoke(() =>
        {
            if (levelMonitor == monitor) AudioLevel = level;
        });
        monitor.MonitorEnded += error => dispatcher.BeginInvoke(() =>
        {
            if (levelMonitor != monitor) return;
            StopMicrophoneTest();
            if (error is not null) LastInput = "麦克风连接中断：" + error.Message;
        });
        monitor.Start();
        NotifyMicrophoneStatus();
        Changed(nameof(InputMeterStatus));
        LastInput = $"正在测试「{SelectedInput?.Name}」，请讲话并观察电平。";
        VoiceStatus = "正在测试麦克风";
        Changed(nameof(TestMicrophoneLabel));
    }

    internal void StopMicrophoneTest()
    {
        if (levelMonitor is not { } monitor) return;
        levelMonitor = null;
        monitor.Dispose();
        NotifyMicrophoneStatus();
        AudioLevel = 0;
        LastInput = $"麦克风测试已结束 · 峰值 {monitor.PeakPercent:0.0}%";
        if (VoiceStatus == "正在测试麦克风") VoiceStatus = "待命 · 麦克风已关闭";
        Changed(nameof(TestMicrophoneLabel));
    }
    internal async Task SubmitQuestionAsync(string text)
    {
        if (!HasGame || string.IsNullOrWhiteSpace(text) || closing) return;
        aiStop?.Cancel();
        var turn = ++generation;
        wheelInputError = "";
        speech.StopSpeaking();
        SetBubbleTurn(BubbleTurn.Reply);
        LastQuestion = text.Trim();
        var native = stopped ? null : store.Latest;
        strategyTelemetry.Observe(native, DateTimeOffset.UtcNow);
        var snapshot = Core.DisplayUnits.ForReading(native, ImperialUnits);
        liveQuestion = null;
        RadioAnswerLabel = "比赛工程师";
        var questionForAi = AiRadio.AfterWakeWord(text, activeSettings.WakeWord) ?? (AiConversation ? text.Trim() : null);
        aiReply = questionForAi is not null;
        NotifyAiMode();
        var pending = clarification;
        clarification = null;
        if (questionForAi is null)
        {
            var now = DateTimeOffset.UtcNow;
            liveQuestion = text;
            if (pending is { } prompt && prompt.Game == SelectedGame.Id && prompt.Session == snapshot?.SessionId && now <= prompt.Until)
                liveQuestion = Queries.CompleteWheelQuestion(prompt.Wheel, text);
            liveQuestionSession = snapshot?.SessionId;
            var reply = RefreshLocalAnswer(snapshot, now);
            if (reply?.WheelToClarify is { } wheel)
                clarification = (wheel, snapshot?.SessionId, SelectedGame.Id, now.AddSeconds(20));
            VoiceStatus = clarification.HasValue ? "等待确认胎温或胎压" : "遥测回答已更新";
        }
        else if (questionForAi.Length == 0)
        {
            Answer = $"收到，请说“{activeSettings.WakeWord}”并接上你的问题。";
            VoiceStatus = "等待 AI 问题";
        }
        else if (activeSettings.Address.Length == 0 || activeSettings.Model.Length == 0)
        {
            Answer = "已收到 AI 呼叫，请先在设置中填写 API 地址、模型并保存。";
            VoiceStatus = "AI 尚未配置";
        }
        else
        {
            using var cancellation = new CancellationTokenSource();
            aiStop = cancellation;
            UpdateBubble();
            if (conversationSession != snapshot?.SessionId) conversation.Clear();
            conversationSession = snapshot?.SessionId;
            VoiceStatus = "AI 正在回答…";
            Answer = "正在等待工程师回复…";
            try
            {
                var reply = await AiRadio.AskAsync(AiRadio.Endpoint(activeSettings.Address), activeSettings.Model, activeKey,
                    questionForAi, snapshot, conversation, cancellation.Token, chatClient, CurrentStrategy, strategyTelemetry.Laps.ToArray());
                if (closing || turn != generation || cancellation.IsCancellationRequested) return;
                if (snapshot?.SessionId != store.Latest?.SessionId || snapshot?.Phase != store.Latest?.Phase)
                {
                    Answer = "驾驶会话已变化，请重新提问。";
                    VoiceStatus = "会话已变化";
                    return;
                }
                conversation.Add(new("user", questionForAi));
                conversation.Add(new("assistant", reply));
                if (conversation.Count > 6) conversation.RemoveRange(0, 2);
                Answer = (IsTestFeed ? "【测试数据】" : "") + reply;
                VoiceStatus = "AI 已回复";
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return; }
            catch (Exception e)
            {
                if (turn != generation || closing) return;
                Answer = e is OperationCanceledException ? "AI 请求超时，请重试。" : "AI 请求失败：" + e.Message;
                VoiceStatus = "AI 未能回答";
            }
            finally
            {
                if (aiStop == cancellation) { aiStop = null; UpdateBubble(); }
            }
        }
        LogExchange();
        hideAfter = DateTimeOffset.UtcNow + MessageReadingTime(Answer);
        if (SpeakReplies) speech.Speak(Answer, Volume);
    }
}
