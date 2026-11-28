using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeltaTR.App.ViewModels;
using Microsoft.Web.WebView2.Core;

namespace DeltaTR.App.Diagnostics;

internal static class WebDesktopSmoke
{
    internal static async Task RunAsync(DesktopWindow window, MainViewModel vm, string folder, string settingsFile)
    {
        var report = new List<string>();
        async Task Until(Func<Task<bool>> predicate, string check)
        {
            var timer = Stopwatch.StartNew();
            while (!await predicate())
            {
                if (timer.Elapsed > TimeSpan.FromSeconds(20))
                {
                    if (window.Engine != null)
                    {
                        var summary = await Script("({route:document.querySelector('[data-route]')?.dataset.route,focus:document.activeElement?.outerHTML.slice(0,180),error:document.getElementById('feedback')?.textContent})");
                        File.WriteAllText(Path.Combine(folder, "desktop-state.txt"), $"{summary}\nActive {window.IsActive}, editing {window.EditingText}, route {vm.SelectedPage.Key}, log {vm.RadioLog.Count}, last question {vm.LastQuestion}, notice {vm.Notice}");
                    }
                    throw new InvalidOperationException("Timed out: " + check);
                }
                await Task.Delay(60);
            }
            report.Add(check);
            File.WriteAllLines(Path.Combine(folder, "checks.txt"), report);
        }
        Task<string> Script(string code) => window.Engine!.ExecuteScriptAsync(code);
        Task See(string code, string check) => Until(async () => await Script(code) == "true", check);
        Task Click(string selector) => Script($"document.querySelector({JsonSerializer.Serialize(selector)}).click()");
        async Task Capture(string name)
        {
            await Task.Delay(120);
            using var preview = new MemoryStream();
            await window.Engine!.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, preview);
            preview.Position = 0;
            var page = BitmapFrame.Create(preview, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            var web = window.BrowserArea;
            var bounds = new Rect(web.TranslatePoint(new Point(), window.Frame), web.RenderSize);
            var dpi = VisualTreeHelper.GetDpi(window);
            var snapshot = new RenderTargetBitmap((int)Math.Ceiling(window.Frame.ActualWidth * dpi.DpiScaleX),
                (int)Math.Ceiling(window.Frame.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            var layers = new DrawingVisual();
            using (var draw = layers.RenderOpen())
            {
                draw.DrawRectangle(window.Frame.Background, null, new Rect(window.Frame.RenderSize));
                draw.DrawRectangle(new VisualBrush(window.TitleBar), null, new Rect(window.TitleBar.RenderSize));
                draw.DrawImage(page, bounds);
            }
            snapshot.Render(layers);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(snapshot));
            using var file = File.Create(Path.Combine(folder, name + ".png"));
            png.Save(file);
        }
        async Task Page(string page)
        {
            await Click($".nav-link[data-page={page}]");
            await See($"!!document.querySelector('[data-route={page}][data-mounted=true]')", page + " mounted");
            await See("document.querySelector('#feedback').hidden && document.querySelector('#stage').scrollWidth <= document.querySelector('#stage').clientWidth+2", page + " fits");
            await See("!document.querySelector('#live-status, #work > footer, .page-head button, .page-head #connection')", page + " has no repeated status or reconnect action");
        }
        async Task Tab(string tab)
        {
            await Click($"[data-tab={tab}]");
            await See($"document.querySelector('[data-tab={tab}]').getAttribute('aria-selected')==='true'", tab + " tab active");
        }
        async Task Game(string id)
        {
            await Script($"(()=>{{const s=document.querySelector('#game');s.value={JsonSerializer.Serialize(id)};s.dispatchEvent(new Event('change'));}})()");
            await See($"document.querySelector('#game').value==='{id}' && !!document.querySelector('[data-route=radio][data-mounted=true]') && !document.querySelector('#game').disabled", id + " selected");
        }
        vm.SpeakReplies = false;
        await Until(() => Task.FromResult(window.Bridge.Ready), "WebView2 loaded local application");
        await See("!document.querySelector('#chooser').hidden && [...document.querySelectorAll('.nav-link')].every(b=>b.disabled)", "game selection gates the workspace");
        await Until(() => Task.FromResult(window.TitleMicrophoneStatus.Text == "麦克风已关闭" &&
            window.TitleGameStatus.Text == "未选择游戏"), "native title shows closed microphone and no simulator");
        await Capture("choose-game");
        await Click(".game-card[data-game=ACC]");
        await See("!!document.querySelector('[data-rw=question]') && document.querySelector('[data-rw=track]').textContent!=='等待赛道信息'", "ACC fixture received by the actual radio view");
        await Until(() => Task.FromResult(window.TitleGameStatus.Text == "ACC 测试数据"), "title follows the selected data source");
        await See("!document.querySelector('#live-status, .page-head button, .page-head #connection') && document.querySelector('.rw-console').contains(document.querySelector('[data-rw=form]'))", "radio workspace hosts the composer in its lower console");
        await Capture("radio-first-call");
        await Script("(()=>{const input=document.querySelector('[data-rw=question]');input.focus();input.value='现在车速多少';input.dispatchEvent(new Event('input',{bubbles:true}));document.querySelector('[data-rw=form]').requestSubmit()})()");
        await Until(() => Task.FromResult(vm.RadioLog.Any(x => x.Question == "现在车速多少")), "native radio query");
        // A headless desktop can retain document.activeElement without delivering OS focus.
        // Reproduce the browser focus transition explicitly to check the host's global-key guard.
        await Script("document.querySelector('[data-rw=question]').dispatchEvent(new FocusEvent('focusin',{bubbles:true}))");
        await Until(() => Task.FromResult(window.EditingText), "text editor suppresses the global printable talk key");
        await See("document.querySelector('[data-rw=lastQuestion]').textContent==='现在车速多少' && !!document.querySelector('[data-rw=answer]').textContent", "radio reply returned to the page");
        await Click("[data-rw=primaryQuestions] button");
        await Until(() => Task.FromResult(vm.RadioLog.Count == 2), "quick question starts a second real conversation turn");
        await See("document.querySelector('[data-rw=past]').innerText.includes('现在车速多少') && document.querySelector('[data-rw=lastQuestion]').textContent!== '现在车速多少'", "previous and current turns share the transcript");
        await Capture("radio-light");
        await Click("#rw-log-tab");
        await See("!document.getElementById('rw-log').hidden && document.getElementById('rw-log').innerText.includes('现在车速多少')", "native exchange in history");
        await Click("#theme");
        await See("document.documentElement.dataset.theme==='dark'", "dark appearance");
        await Capture("radio-dark");
        await Click("#theme");
        var normalWidth = window.Width;
        var normalHeight = window.Height;
        window.Width = window.MinWidth;
        window.Height = window.MinHeight;
        await Click("#rw-active-tab");
        await See("innerWidth<=850 && document.querySelector('#stage').scrollWidth<=document.querySelector('#stage').clientWidth+2 && !!document.querySelector('[data-rw=question]').getBoundingClientRect().width", "radio remains usable at minimum window size");
        await Capture("radio-compact");
        window.Width = normalWidth;
        window.Height = normalHeight;
        await Page("overview");
        await Click("[data-rw=customize]");
        await Click("[data-rw=choices] input[value=speed]");
        await Until(() => Task.FromResult(!vm.OverviewPanels["speed"].Shown), "per-game panel visibility");
        await Click("[data-rw=restore]");
        await Click("[data-rw=customize]");
        await Capture("overview");
        await Page("vocabulary");
        await Click("[data-part=fields] input"); await Click("[data-part=pin]");
        await Until(() => Task.FromResult(vm.FilteredVocabulary.Any(row => row.IsPinned)), "pin vocabulary through native preferences");
        await Capture("vocabulary");
        await Page("automation");
        await Click("[data-part=intervalTemplate]");
        await Until(() => Task.FromResult(vm.ActionSequence.Count == 3), "native interval template with three actions");
        await Click("[data-part=save]");
        await Until(() => Task.FromResult(vm.Automations.Count == 1), "persist automation rule");
        await Capture("automation");
        await Page("strategy"); await Capture("strategy");
        await Click("[data-part=profileTab]");
        await Script("(()=>{const t=document.querySelector('[data-part=instructions]');t.value='优先报告秒差';t.dispatchEvent(new Event('input',{bubbles:true}));})()");
        await Click("[data-part=save]");
        await Until(() => Task.FromResult(vm.StrategyInstructions == "优先报告秒差"), "strategy instructions round trip");
        await Page("overlay");
        await vm.StopAsync();
        await Until(() => Task.FromResult(window.TitleGameStatus.Text == "ACC 已断开"), "disconnect changes the native title on the overlay page");
        await See("document.querySelector('.ps-assistant')?.dataset.phase==='offline' && document.querySelector('[data-message]')?.textContent==='未连接'",
            "live overlay preview follows the disconnected simulator");
        await Click("[data-action='overlay.toggle']");
        await Until(() => Task.FromResult(Application.Current.Windows.OfType<RadioOverlay>().Any(w => w.IsVisible && w.Topmost)),
            "web controls open the native topmost overlay");
        var floating = Application.Current.Windows.OfType<RadioOverlay>().Single();
        foreach (var style in new[] { "glass", "studio", "apex" })
        {
            await Click($"[data-action='overlay.desktopStyle'][data-choice='{style}']");
            await Until(() => Task.FromResult(vm.DesktopStyle == style && floating.Surface.Avatar.Appearance == style &&
                vm.WheelStyle == "studio" && vm.OverlayPhase == "offline"), $"live desktop appearance: {style}");
            await See($"document.querySelector('.ps-assistant').dataset.style==='{style}'", $"desktop preview: {style}");
        }
        await Click("[data-preview=idle]");
        await See("document.querySelector('.ps-bubble').hidden && !!document.querySelector('.ps-dial').getBoundingClientRect().width",
            "idle preview leaves only the signal visible");
        await Click("[data-preview=listen]");
        await See("document.querySelector('.ps-assistant').dataset.phase==='listen' && !document.querySelector('.ps-bubble').hidden && document.querySelector('[data-caption]').textContent.includes('收音')",
            "listening preview reveals the capture indicator without acquiring the microphone");
        await Click("[data-preview=reply]");
        await See("document.querySelector('.ps-assistant').dataset.phase==='reply' && document.querySelector('[data-caption]').textContent==='比赛工程师' && document.querySelector('[data-message]').textContent.includes('秒')",
            "preview uses an engineer caption and multiword reply");
        await Script("(()=>{const s=document.querySelector('[data-action=\"overlay.avatarSize\"]');s.value='125';s.dispatchEvent(new Event('input',{bubbles:true}));})()");
        await Until(() => Task.FromResult(vm.AvatarSizePercent == 125 && floating.Surface.Avatar.Width == vm.AvatarSide &&
            vm.OverlayPhase == "offline" && floating.Surface.Message.Text == "未连接" && !vm.IsListening),
            "size control reaches the real overlay while illustrated turns stay in the preview");
        await See("document.querySelector('.ps-assistant').dataset.phase==='reply' && document.querySelector('[data-preview=reply]').getAttribute('aria-pressed')==='true'",
            "preview selection survives a native settings refresh");
        await Capture("overlay-preview");
        await Click("[data-preview=live]");
        await See("document.querySelector('.ps-assistant').dataset.phase==='offline' && document.querySelector('[data-message]').textContent==='未连接'",
            "returning to live replaces the illustrative answer with actual status");
        await Click("[data-action='overlay.toggle']");
        await Until(() => Task.FromResult(!Application.Current.Windows.OfType<RadioOverlay>().Any()), "web controls close the native overlay");
        await vm.StartAsync(ShellSmoke.CreateFixtureAdapter);
        await Tab("wheel");
        await See("document.querySelector('.ps-wheel-preview img')?.naturalWidth===780 && document.querySelector('.ps-wheel-preview img').naturalHeight===248", "packaged wheel preview matches the physical display size");
        await Capture("wheel");
        await Click("[data-wheel-preview]");
        await See("document.querySelector('#ks-pro-preview').currentSrc.endsWith('ks-pro-radio.gif') && document.querySelector('#ks-pro-preview').naturalWidth===780", "wheel animation can be previewed locally");
        await Click("[data-wheel-preview]");
        await See("document.querySelector('#ks-pro-preview').currentSrc.endsWith('ks-pro-wave.png') && document.querySelector('#ks-pro-preview').complete", "wheel animation can be stopped");
        await See("!document.querySelector('[data-action=\"overlay.wheelStyle\"]')", "wheel has no theme picker");
        var savedStyle = Settings.RadioSettings.Load(settingsFile);
        if (savedStyle.DesktopStyle != "apex" || vm.WheelStyle != "studio")
            throw new InvalidOperationException("Desktop preference or fixed copper wheel appearance changed.");
        await Capture("wheel-copper");
        await Page("settings");
        await Tab("race");
        await vm.SubmitQuestionAsync("气温");
        await Click("[data-action='settings.units'][data-choice=imperial]");
        await Until(() => Task.FromResult(vm.ImperialUnits && vm.Answer.Contains("75.2 °F")), "settings convert the current radio reply to Fahrenheit");
        await Click("[data-action='settings.units'][data-choice=metric]");
        await Until(() => Task.FromResult(!vm.ImperialUnits && vm.Answer.Contains("24.0 °C")), "settings restore Celsius in the current radio reply");
        await Tab("input");
        await Click("[data-action='settings.voiceEnabled']");
        await Until(() => Task.FromResult(!vm.VoiceEnabled && !vm.IsMicrophoneOpen && window.TitleMicrophoneStatus.Text == "按键讲话已禁用"),
            "disabling push to talk updates the native microphone indicator");
        await Click("[data-action='settings.voiceEnabled']");
        await Until(() => Task.FromResult(vm.VoiceEnabled && !vm.IsMicrophoneOpen && window.TitleMicrophoneStatus.Text == "麦克风已关闭"),
            "enabling push to talk leaves the device closed until capture begins");
        await Script("(()=>{const s=document.querySelector('[data-action=\"settings.threshold\"]');s.value='17';s.dispatchEvent(new Event('input',{bubbles:true}));})()");
        await Until(() => Task.FromResult(vm.InputThreshold == 17), "microphone threshold round trip");
        await Tab("output"); await Tab("ai"); await Tab("fields");
        // Compare the bounded web page with the full native inspector for the same published frame.
        var expected = vm.Rows;
        var endPage = vm.ReadFieldPage(int.MaxValue, 7);
        if (expected.Count != endPage.Count || !endPage.Rows.SequenceEqual(expected.Skip(endPage.Page * 7)))
            throw new InvalidOperationException("Field inspector lost rows when clamping the last page");
        await Script("(()=>{const f=document.querySelector('[data-action=\"settings.filter\"]');f.value='pressure';f.dispatchEvent(new Event('input',{bubbles:true}));})()");
        await See("document.querySelectorAll('.ps-table tbody tr').length>=4 && [...document.querySelectorAll('.ps-table tbody tr')].every(r=>r.cells[0].textContent.toLowerCase().includes('pressure'))",
            "field inspector filters the full snapshot before paging");
        await Tab("theme");
        await Click("[data-action='settings.scene'][data-choice=photo]");
        await See("document.documentElement.dataset.scene==='photo' && document.querySelector('#feedback').hidden", "photo theme shared with native overlay");
        await Click("[data-action='settings.scene'][data-choice=pattern]");
        await See("document.documentElement.dataset.scene==='pattern'", "return to line pattern");
        await Capture("settings");
        await Game("LMU"); await Game("IRacing");
        await See("document.querySelector('[data-rw=game]').textContent==='iRacing' && document.querySelector('[data-rw=entries]').childElementCount===0", "game switch clears previous conversation");
        await Until(() => Task.FromResult(vm.OverlayPhase == "idle" && vm.SessionCar != ""), "new driving session is established before entering AI");
        vm.ToggleAiConversation();
        await See("document.querySelector('[data-rw=mode]').textContent==='AI 对话已开启' && document.querySelector('[data-rw=talk]').classList.contains('ai-mode')", "double-click handler enters a visible AI mode without opening microphone");
        if (vm.IsMicrophoneOpen || vm.AssistantStyle != "ai") throw new InvalidOperationException("AI mode must arm without recording");
        await vm.SubmitQuestionAsync("我应该第几圈进站");
        if (vm.VoiceStatus != "AI 尚未配置") throw new InvalidOperationException("AI mode must explain missing API");
        vm.ApiAddress = "http://localhost:8080/v1"; vm.ApiModel = "smoke-model";
        vm.SaveSettingsCommand.Execute(null);
        vm.ToggleAiConversation(); // Saving settings deliberately clears the current voice session.
        if (!vm.AiConversation) throw new InvalidOperationException("AI mode did not arm after saving API settings");
        await vm.SubmitQuestionAsync("我应该第几圈进站");
        if (vm.VoiceStatus != "AI 已回复" || !vm.Answer.Contains("每圈油耗")) throw new InvalidOperationException("No-wake AI routing failed");
        vm.ToggleOverlayCommand.Execute(null);
        await Until(() => Task.FromResult(Application.Current.Windows.OfType<RadioOverlay>().Any(w => w.Surface.Avatar.Appearance == "ai")), "AI mode reaches the real floating indicator");
        var aiOverlay = Application.Current.Windows.OfType<RadioOverlay>().Single();
        aiOverlay.UpdateLayout();
        var aiSurface = aiOverlay.Surface;
        var aiImage = new RenderTargetBitmap((int)aiSurface.ActualWidth, (int)aiSurface.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        aiImage.Render(aiSurface);
        var aiPng = new PngBitmapEncoder(); aiPng.Frames.Add(BitmapFrame.Create(aiImage));
        using (var output = File.Create(Path.Combine(folder, "overlay-ai.png"))) aiPng.Save(output);
        vm.ToggleOverlayCommand.Execute(null);
        await Capture("radio-ai");
        vm.ToggleAiConversation();
        await vm.SubmitQuestionAsync("气温多少");
        if (vm.AiConversation || vm.AiVisual || vm.VoiceStatus != "遥测回答已更新") throw new InvalidOperationException("Double-click exit must restore local routing");
        vm.ToggleAiConversation(); vm.ToggleWheelPresentation();
        if (vm.AiConversation) throw new InvalidOperationException("Single press must leave AI mode");
        vm.ToggleAiConversation();
        await Game("ACC");
        if (vm.AiConversation) throw new InvalidOperationException("Game switch must leave AI mode");
        report.Add("AI mode: no wake word, missing API, API reply, double/single exit and game reset");
        window.WindowState = WindowState.Minimized;
        var count = window.Bridge.SentUpdates;
        await Task.Delay(650);
        if (window.Bridge.SentUpdates != count) throw new InvalidOperationException("Hidden page received telemetry updates");
        report.Add("no page updates while minimized");
        window.WindowState = WindowState.Normal;
        await Page("settings");
        await See("document.querySelector('#feedback').hidden", "restored page accepts input");
        File.WriteAllLines(Path.Combine(folder, "checks.txt"), report);
        File.WriteAllText(Path.Combine(folder, "completed.txt"), window.Engine!.Environment.BrowserVersionString);
    }
}
