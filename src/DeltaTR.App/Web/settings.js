// Page markup is mounted once per tab. Meter ticks update individual controls without interrupting typing.
const settingsTabs = [
    ['race', '赛事与数据'], ['input', '语音输入'], ['output', '声音输出'],
    ['ai', 'AI 对话'], ['fields', '字段诊断'], ['theme', '主题']
];
const overlayTabs = [['desktop', '桌面悬浮窗'], ['wheel', '方向盘']];
const sections = new WeakMap();

function card(title, contents, extra = '') {
    return `<section class="card ps-card ${extra}"><h2>${title}</h2>${contents}</section>`;
}
function note(key) { return `<p class="ps-note" data-text="${key}"></p>`; }
function button(label, action, extra = '') {
    return `<button type="button" class="btn" data-action="${action}" ${extra}>${label}</button>`;
}
function field(label, control) { return `<label class="ps-field"><span>${label}</span>${control}</label>`; }
function input(label, action, bind, extra = '') {
    return field(label, `<input type="text" data-action="${action}" data-bind="${bind}" autocomplete="off" ${extra}>`);
}
function secret(label, action, present) {
    return `<div class="ps-secret">${field(label, `<input type="password" autocomplete="off" data-secret="${present}" data-action="${action}">`)}
        <button type="button" class="btn" aria-label="清空${label}" data-clear="${action}">清空</button></div>`;
}
function select(label, action, bind, options, id, name, extra = '') {
    return field(label, `<select data-action="${action}" data-bind="${bind}" data-options="${options}"
        data-option-id="${id}" data-option-name="${name}" ${extra}></select>`);
}
function toggle(label, action, bind, extra = '') {
    return `<label class="ps-toggle"><span>${label}</span><input type="checkbox" role="switch"
        data-action="${action}" data-bind="${bind}" ${extra}><i aria-hidden="true"></i></label>`;
}
function slider(label, action, bind, min, max, step = 1, extra = '') {
    return `<label class="ps-range"><span>${label}<output data-readout="${bind}"></output></span>
        <input type="range" data-action="${action}" data-bind="${bind}" min="${min}" max="${max}" step="${step}" ${extra}></label>`;
}
function choice(label, action, value, extra = '') {
    return `<button type="button" data-action="${action}" data-choice="${value}" aria-pressed="false" ${extra}>${label}</button>`;
}

function race() {
    const events = [['yellow','黄旗'],['green','黄旗解除'],['blue','蓝旗'],['position','本车排名变化'],
        ['penalty','本车处罚'],['pit','进出维修区'],['lap','完成一圈'],['session','比赛开始与结束']];
    return `<div class="ps-grid">${card('主动播报',
        select('配置游戏','settings.alertGame','alertGame','games','id','name') +
        `<div class="ps-switches">${events.map(([id,label]) => toggle(label,'settings.alert',`alerts.${id}`,`data-key="${id}"`)).join('')}</div>`)}
        <div class="ps-stack">${card('遥测连接',`<strong class="ps-status" data-text="sourceLabel"></strong>${note('sourceDescription')}
            <div class="ps-actions">${button('重新检测','settings.connect','data-text="connectLabel"')}${button('断开连接','settings.disconnect')}</div>
            <div class="ps-sub" data-show="accFeatures"><h3>ACC 广播端口</h3>${note('broadcastStatus')}
                ${button('启用游戏广播端口','settings.enableBroadcast','title="开启本机 ACC 广播端口 9000，更改后需重启游戏。"')}</div>
            <div class="ps-sub" data-hide="accFeatures"><h3>游戏计时数据</h3>${note('nativeRaceStatus')}</div>`)}
        ${card('显示单位',`<div class="ps-choices">${choice('公制','settings.units','metric')}${choice('英制','settings.units','imperial')}</div>
            <p class="ps-note">胎压使用 psi。公制使用 °C、km/h 和 L，英制使用 °F、mph 和英制加仑。</p>`)}</div></div>`;
}

function audioInput() {
    return `<div class="ps-grid">${card('麦克风',
        select('输入设备','settings.inputDevice','device','devices','number','name','data-value-type="number"') +
        `<div class="ps-meter-row">${button('测试麦克风','settings.testMic','data-text="testMicrophoneLabel" data-enable="canTestMicrophone"')}
        <div class="ps-meter" role="meter" aria-label="麦克风电平" aria-valuemin="0" aria-valuemax="100"><span></span><b></b><i></i></div>
        <output data-meter-reading></output></div>${note('inputMeterStatus')}
        <div class="ps-sub">${slider('输入音量阈值','settings.threshold','inputThreshold',0,100)}
        ${toggle('语音增强','settings.enhance','enhanceVoice')}${toggle('麦克风降噪','settings.noise','reduceNoise')}</div>
        <div class="ps-actions">${button('刷新设备','settings.refreshDevices')}</div>`)}
        <div class="ps-stack">${card('按键讲话',`${toggle('启用全局按键讲话','settings.voiceEnabled','voiceEnabled')}
            <div class="ps-binding"><strong data-text="boundDeviceLabel"></strong><button type="button" class="btn" data-bind-button></button></div>
            ${note('bindingHelp')}<p class="ps-note">按住键盘键或方向盘按钮讲话，松开发送。</p>`)}
        ${card('语音识别',`${note('recognitionDescription')}
            ${note('lastInput')}`)}</div></div>`;
}

function audioOutput() {
    return `<div class="ps-grid">${card('播报设备',
        select('输出设备','settings.outputDevice','device','devices','number','name','data-value-type="number"') +
        toggle('播报工程师回答和赛事提醒','settings.speak','speakReplies') +
        `<div class="ps-sub">${slider('播报音量','settings.volume','volume',0,100)}
            ${slider('输出语速','settings.rate','speechRate',-2,2)}</div>
            <div class="ps-actions">${button('测试播报','settings.testSpeaker')}${button('刷新设备','settings.refreshDevices')}</div>${note('outputDescription')}`)}
        ${card('工程师声音',`${toggle('使用腾讯云语音合成','settings.cloud','useTencentTts')}
            <div data-show="useTencentTts"><p class="ps-note">启用后，将待播报的文字发送到腾讯云。</p>
            ${input('腾讯云 AppID','settings.cloudAppId','tencentAppId')}
            ${select('音色','settings.cloudVoice','tencentVoice','tencentVoices','id','name','data-value-type="number"')}
            ${secret('SecretId','settings.cloudId','hasCloudId')}${secret('SecretKey','settings.cloudKey','hasCloudKey')}</div>
            <p class="ps-note" data-hide="useTencentTts">当前使用 Windows 系统语音。</p>
            <div class="ps-actions">${button('试听音色','settings.testSpeaker')}</div>${note('speechOutputStatus')}`)}</div>`;
}

function ai() {
    return `<div class="ps-grid">${card('呼叫工程师',input('唤醒词','settings.wakeWord','wakeWordEdit','maxlength="24"') +
        `<p class="ps-note">以唤醒词开头可咨询工程师。普通遥测问句在本机回答。</p>`)}
        ${card('服务配置',`${input('API 地址','settings.apiAddress','apiAddress','spellcheck="false"')}
            ${input('模型名称','settings.apiModel','apiModel','spellcheck="false"')}${secret('API 密钥','settings.apiKey','hasKey')}
            <p class="ps-note">使用兼容 Chat Completions 的服务。呼叫工程师时会发送问题、近期 AI 对话及可用遥测。</p>`)}</div>`;
}

function theme() {
    return `<div class="ps-grid">${card('背景主题',`<div class="ps-themes">
        ${choice('<i class="ps-pattern"></i><span>弧线</span>','settings.scene','pattern')}
        ${choice('<i class="ps-photo"></i><span>落日赛道</span>','settings.scene','photo')}</div>`)}
        ${card('明暗外观',`<div class="ps-choices">${choice('浅色','settings.appearance','light')}${choice('深色','settings.appearance','dark')}</div>`)}</div>`;
}

function fieldInspector() {
    return card('遥测字段检查',`<div class="ps-inspector-tools">${input('搜索字段或质量状态','settings.filter','fieldFilter','placeholder="字段名或数据质量" data-live')}
        <div class="ps-actions" data-show="accFeatures">${button('开发核验','settings.calibration')}${button('加载旧核验配置','settings.loadCalibration')}</div></div>
        <div class="ps-table-wrap"><table class="ps-table"><thead><tr><th>遥测字段</th><th>当前值</th><th>单位</th><th>数据质量</th></tr></thead><tbody></tbody></table></div>
        <p class="ps-note ps-empty" data-text="emptyFieldMessage"></p>
        <div class="ps-pages"><span data-total></span><div role="group" aria-label="字段翻页">
            <button class="btn" type="button" data-step="-1" aria-label="上一页字段">上一页</button>
            <output data-page-number></output><button class="btn" type="button" data-step="1" aria-label="下一页字段">下一页</button>
        </div></div>${note('status')}
        <div data-show="showTechnicalDetails">${note('frameInfo')}</div>`);
}

const previewSamples = {
    idle:  { caption:'', text:'' },
    listen:{ caption:'正在收音', text:'松开发送' },
    reply: { caption:'比赛工程师', text:'与前车相差 1.8 秒，上一圈追回了 0.3 秒。' }
};

const displayStyles = [
    {id:'studio', desktop:'瓷白电台'},
    {id:'apex', desktop:'竞速仪表'},
    {id:'glass', desktop:'冰晶涟漪'}
];
function dial() {
    return `<span class="ps-dial" aria-hidden="true"><span class="ps-dial-face"><i class="ps-dial-arc"></i>
        <span class="ps-wave">${'<i></i>'.repeat(7)}</span></span></span>`;
}
function desktopStylePicker() {
    const items = displayStyles.map(style => choice(
        `<span class="ps-style-swatch" data-style="${style.id}">${dial()}</span><span class="ps-style-name">${style.desktop}</span>`,
        'overlay.desktopStyle', style.id));
    return `<div class="ps-style-picker" role="group" aria-label="悬浮窗样式">${items.join('')}</div>`;
}
function desktop() {
    const modes = [['live','实时'], ['idle','待命'], ['listen','收音'], ['reply','回答']];
    return `<div class="ps-overlay-grid"><section class="card ps-card ps-preview-card">
        <header><h2>屏显预览</h2>${button('开启屏显','overlay.toggle','data-text="overlayButtonText"')}</header>
        ${desktopStylePicker()}
        <div class="ps-stage"><div class="ps-assistant">${dial()}
            <div class="ps-bubble"><div class="ps-bubble-bg"></div><div class="ps-bubble-body">
                <small data-caption></small><span data-message></span></div></div>
        </div></div>
        <div class="ps-preview-tools"><span>预览状态</span><div class="ps-choices" role="group" aria-label="预览状态">
            ${modes.map(([key, label]) => `<button type="button" data-preview="${key}" aria-pressed="${key === 'live'}">${label}</button>`).join('')}</div></div>
        <div class="ps-preview-tools"><span>预览背景</span><div class="ps-choices" role="group" aria-label="预览背景">
            <button type="button" data-backdrop="scene" aria-pressed="true">主题背景</button>
            <button type="button" data-backdrop="grid" aria-pressed="false">透明网格</button></div></div></section>
        ${card('悬浮窗外观',`${select('文字位置','overlay.placement','textPlacement','placements','key','label')}
            <div class="ps-sub"><h3>大小</h3>${slider('形象','overlay.avatarSize','avatarSizePercent',50,150,5)}
            ${slider('文字气泡','overlay.bubbleSize','bubbleSizePercent',50,150,5)}</div>
            <div class="ps-sub"><h3>不透明度</h3>${slider('文字','overlay.textOpacity','textOpacityPercent',0,100)}
            ${slider('形象','overlay.avatarOpacity','avatarOpacityPercent',0,100)}
            ${slider('背景','overlay.backdropOpacity','backdropOpacityPercent',0,100)}</div>`)}</div>`;
}

function wheel() {
    return `<div class="ps-grid">${card('MOZA KS Pro',`<p class="ps-note">铜色电平 · 连续声波</p><div class="ps-wheel-preview"><img id="ks-pro-preview" width="780" height="248" alt="KS Pro 语音仪表预览"></div>
        <button type="button" class="ps-preview-play" data-wheel-preview aria-controls="ks-pro-preview" aria-pressed="false">播放动画预览</button>
        <details><summary>AI 对话光效预览</summary><div class="ps-wheel-preview"><img width="780" height="248" src="./assets/ks-pro-ai.png" alt="AI 对话紫白柔波与收音光晕" loading="lazy"></div></details><p class="ps-note" data-text="wheelStatus"></p><div class="ps-actions">${button('开启方向盘屏显','overlay.toggleWheel','data-text="wheelButtonText"')}
        ${button('打开仪表文件夹','overlay.wheelFolder')}</div>
        <p class="ps-note">双击方向盘语音键开启 / 退出 AI 对话，长按讲话，无需唤醒词。AI 模式自动使用紫白柔波。请上传新版仪表以启用光效。</p>`)}
        ${card('连接方式',`<label class="ps-field"><span>方向盘连接</span><select data-action="overlay.bridge" data-bind="usePitHouseBridge"
            data-options="wheelConnectionModes" data-option-id="bridge" data-option-name="label" data-value-type="boolean" data-enable="canChangeWheelMode"></select></label>
        <div data-hide="usePitHouseBridge">${select('方向盘设备','overlay.port','port','wheelPorts','port','name')}
            ${button('刷新设备','overlay.refreshPorts')}</div>
        <div data-show="usePitHouseBridge">
            ${toggle('短按切换画面，长按讲话','overlay.smart','wheelSmartSwitch')}
            ${toggle('赛事提醒与自动化播报时切换画面','overlay.popup','wheelAutoPopup','data-enable="wheelSmartSwitch"')}
            <div class="ps-sub">${input('Pit House 程序','overlay.path','pitHousePath')}${button('选择 Pit House','overlay.choosePitHouse')}</div>
            <div class="ps-actions">${button('安装 / 升级桥接','overlay.installBridge')}${button('恢复 Pit House 原文件','overlay.restoreBridge')}</div>
            <p class="ps-note">适配 Pit House 1.4.2.3 / 1.4.2.7。首次启用智能切换前，请在 Pit House 选好比赛仪表。</p></div>
        ${note('wheelConnectionHelp')}`)}</div>`;
}

const templates = { race, input:audioInput, output:audioOutput, ai, fields:fieldInspector, theme, desktop, wheel };
const lookup = (obj, path) => path.split('.').reduce((v, k) => v?.[k], obj);
function setText(node, value) {
    const text = String(value ?? '');
    if (node.textContent !== text) node.textContent = text;
}
function setOptions(node, list) {
    const id = node.dataset.optionId, name = node.dataset.optionName;
    if (list.length === node.options.length && list.every((x,i) => node.options[i].value === String(x[id]) && node.options[i].textContent === x[name])) return;
    node.replaceChildren(...list.map(x => new Option(x[name], String(x[id]))));
}
function setRows(host, rows) {
    const body = host.querySelector('tbody');
    if (!body) return;
    for (let i = 0; i < rows.length; i++) {
        const item = rows[i];
        const row = body.rows[i] ?? body.insertRow();
        ['name','value','unit','quality'].forEach((key,j) => setText(row.cells[j] ?? row.insertCell(), item[key]));
        if (row.title !== item.detail) row.title = item.detail;
    }
    while (body.rows.length > rows.length) body.deleteRow(-1);
    host.querySelector('.ps-empty').hidden = !!rows.length;
}
function updatePreview(host, state, d) {
    const stage = host.querySelector('.ps-stage');
    const assistant = stage.querySelector('.ps-assistant');
    const sample = previewSamples[state.preview];
    assistant.dataset.phase = sample ? state.preview : d.overlayPhase;
    assistant.dataset.style = d.desktopStyle;
    assistant.dataset.placement = d.textPlacement;
    assistant.dataset.theme = d.lightTheme ? 'light' : 'dark';
    assistant.style.setProperty('--energy', sample ? '.67' : String(Math.sqrt(Math.max(0, Math.min(100, d.audioLevel || 0)) / 100)));
    for (const [name, val] of Object.entries({avatar:d.avatarSizePercent, bubble:d.bubbleSizePercent,
        avatarAlpha:d.avatarOpacityPercent, textAlpha:d.textOpacityPercent, backdropAlpha:d.backdropOpacityPercent}))
        assistant.style.setProperty(`--${name}`, String(val/100));
    const bubble = assistant.querySelector('.ps-bubble');
    bubble.hidden = sample ? !sample.text : !d.bubbleVisible;
    setText(bubble.querySelector('[data-caption]'), sample ? sample.caption : d.overlayCaption);
    setText(bubble.querySelector('[data-message]'), sample ? sample.text : d.bubbleText);
    stage.classList.toggle('photo',d.photoScene);
    stage.dataset.backdrop = state.backdrop;
    host.querySelectorAll('button[data-preview]').forEach(node =>
        node.setAttribute('aria-pressed', String(node.dataset.preview === state.preview)));
    host.querySelectorAll('button[data-backdrop]').forEach(node =>
        node.setAttribute('aria-pressed', String(node.dataset.backdrop === state.backdrop)));
}

function updateWheelPreview(host, state) {
    const image = host.querySelector('#ks-pro-preview');
    const src = './assets/' + (state.wheelPlaying ? 'ks-pro-radio.gif' : 'ks-pro-wave.png');
    if (image.getAttribute('src') !== src) {
        image.src = src;
        image.alt = '铜色电平 · KS Pro 语音仪表预览';
    }
    const play = host.querySelector('[data-wheel-preview]');
    play.setAttribute('aria-pressed', String(state.wheelPlaying));
    setText(play, state.wheelPlaying ? '结束动画预览' : '播放动画预览');
}

function update(host, state, payload) {
    const {body:d, section} = payload;
    host.querySelectorAll('[data-text]').forEach(el => setText(el, d[el.dataset.text]));
    host.querySelectorAll('[data-show]').forEach(el => { el.hidden = !d[el.dataset.show]; });
    host.querySelectorAll('[data-hide]').forEach(el => { el.hidden = !!d[el.dataset.hide]; });
    host.querySelectorAll('[data-enable]').forEach(el => { el.disabled = !d[el.dataset.enable]; });
    host.querySelectorAll('[data-options]').forEach(el => setOptions(el, d[el.dataset.options] ?? []));
    host.querySelectorAll('[data-bind]').forEach(el => {
        const value = lookup(d, el.dataset.bind);
        if (el.type === 'checkbox') el.checked = !!value;
        else if (el.value !== String(value ?? '') && !(el === document.activeElement && (el.type === 'text' || el.matches(':active'))))
            el.value = value ?? '';
        if (el.type === 'range') el.style.setProperty('--ps-pct', ((el.valueAsNumber - Number(el.min)) * 100 / (Number(el.max) - Number(el.min))) + '%');
    });
    host.querySelectorAll('[data-readout]').forEach(el => {
        const name = el.dataset.readout;
        setText(el, name === 'speechRate' ? d.speechRateLabel : `${d[name]}%`);
    });
    host.querySelectorAll('[data-secret]').forEach(el => {
        const exists = !!d[el.dataset.secret];
        el.placeholder = exists ? '已填写 · 输入新值可替换' : '尚未填写';
        const clear = el.closest('.ps-secret').querySelector('[data-clear]');
        clear.disabled = !exists && !el.value;
    });
    host.querySelectorAll('[data-choice]').forEach(el => {
        const selection = { 'settings.scene':d.photoScene?'photo':'pattern', 'settings.appearance':d.lightTheme?'light':'dark',
            'settings.units':d.imperialUnits?'imperial':'metric', 'overlay.desktopStyle':d.desktopStyle };
        el.setAttribute('aria-pressed', String(selection[el.dataset.action] === el.dataset.choice));
    });
    if (section === 'fields') {
        setRows(host, d.rows);
        setText(host.querySelector('[data-total]'), `共 ${d.fieldTotal} 个字段`);
        const pages = host.querySelector('.ps-pages [role=group]');
        pages.hidden = d.fieldPages < 2;
        setText(pages.querySelector('output'), `${d.fieldPage + 1} / ${d.fieldPages}`);
        pages.querySelector('[data-step="-1"]').disabled = d.fieldPage === 0;
        pages.querySelector('[data-step="1"]').disabled = d.fieldPage + 1 >= d.fieldPages;
        if (state.fieldPage !== d.fieldPage || state.fieldFilter !== d.fieldFilter)
            host.querySelector('.ps-table-wrap').scrollTop = 0;
        state.fieldPage = d.fieldPage;
        state.fieldFilter = d.fieldFilter;
    }
    if (section === 'input') {
        const meter = host.querySelector('.ps-meter');
        for (const [name, value] of [['raw',d.audioLevel],['accepted',d.acceptedInputLevel],['threshold',d.inputThreshold]])
            meter.style.setProperty(`--${name}`, `${Math.max(0,Math.min(100,value))}%`);
        meter.setAttribute('aria-valuenow', d.audioLevel.toFixed(1));
        setText(host.querySelector('[data-meter-reading]'), `${d.audioLevel.toFixed(1)}%`);
        setText(host.querySelector('[data-bind-button]'), d.bindButtonLabel);
        state.binding = d.bindingInput;
    } else state.binding = false;
    if (section === 'desktop') {
        state.desktop = d;
        updatePreview(host, state, d);
    } else if (section === 'wheel') {

        updateWheelPreview(host, state);
    }
    const status = host.querySelector('.ps-settings-status');
    if (status) setText(status, payload.settingsStatus);
}

function install(host, state, ui) {
    const send = (action, value, key) => ui.send(action, {value, ...(key ? {key} : {})});
    const sideKeys = {ShiftLeft:0xa0, ShiftRight:0xa1, ControlLeft:0xa2, ControlRight:0xa3, AltLeft:0xa4, AltRight:0xa5};
    host.addEventListener('click', e => {
        const node = e.target.closest('button');
        if (!node || node.disabled) return;
        if (node.hasAttribute('data-tab')) {
            state.tabFocus = node.dataset.tab;
            send(state.page + '.tab', node.dataset.tab);
        } else if (node.hasAttribute('data-step')) {
            send('settings.fieldStep', Number(node.dataset.step));
        } else if (node.hasAttribute('data-bind-button')) {
            state.binding = !state.binding;
            send('settings.bind', state.binding);
        } else if (node.dataset.clear) {
            const field = node.closest('.ps-secret').querySelector('input');
            field.value = '';
            send(node.dataset.clear,'');
        } else if (node.hasAttribute('data-wheel-preview')) {
            state.wheelPlaying = !state.wheelPlaying;
            updateWheelPreview(host, state);
        } else if (node.hasAttribute('data-preview')) {
            state.preview = node.dataset.preview;
            updatePreview(host, state, state.desktop);
        } else if (node.dataset.backdrop) {
            state.backdrop = node.dataset.backdrop;
            host.querySelector('.ps-stage').dataset.backdrop = state.backdrop;
            host.querySelectorAll('button[data-backdrop]').forEach(b => b.setAttribute('aria-pressed', String(b === node)));
        } else if (node.dataset.action) send(node.dataset.action, node.dataset.choice);
    });
    host.addEventListener('input', e => {
        const el = e.target;
        if (el.type === 'range') {
            const n = el.valueAsNumber, v = el.dataset.bind;
            const label = v === 'speechRate' ? ['慢速','稍慢','标准','稍快','快速'][n+2] : `${n}%`;
            setText(el.closest('label').querySelector('output'), label);
            send(el.dataset.action,n);
        } else if (el.hasAttribute('data-live') && !e.isComposing) send(el.dataset.action,el.value);
    });
    host.addEventListener('change', e => {
        const el = e.target;
        if (!el.dataset.action || el.type === 'range' || el.hasAttribute('data-live')) return;
        let value = el.value;
        if (el.type === 'checkbox') value = el.checked;
        if (el.dataset.valueType === 'number') value = Number(el.value);
        if (el.dataset.valueType === 'boolean') value = el.value === 'true';
        // Existing encrypted credentials are never echoed to the document.
        if (el.type === 'password' && !value) return;
        send(el.dataset.action, value, el.dataset.key);
        if (el.type === 'password') el.value = '';
    });
    host.addEventListener('keydown', e => {
        if (state.binding && e.target.hasAttribute('data-bind-button')) {
            e.preventDefault(); e.stopPropagation();
            if (e.repeat) return;
            if (e.key === 'Escape') send('settings.bind',false);
            else {
                const vk = sideKeys[e.code] ?? e.keyCode;
                if (vk >= 8 && vk <= 254 && !e.isComposing) send('settings.bindKey', vk);
            }
            return;
        }
        if (!e.target.hasAttribute('data-tab') || !['ArrowLeft','ArrowRight','Home','End'].includes(e.key)) return;
        const buttons = [...host.querySelectorAll('[data-tab]')];
        let index = buttons.indexOf(e.target);
        index = e.key === 'Home' ? 0 : e.key === 'End' ? buttons.length-1 :
            (index + (e.key === 'ArrowRight'?1:-1) + buttons.length) % buttons.length;
        e.preventDefault(); buttons[index].focus(); buttons[index].click();
    });
    host.addEventListener('focusout', e => {
        if (e.target.hasAttribute('data-bind-button') && state.binding) send('settings.bind',false);
    });
}

export function render(root, page, data, ui) {
    if (!data?.body || !templates[data.section]) return;
    let state = sections.get(root);
    if (!state || state.page !== page || !root.contains(state.host)) {
        const host = document.createElement('div');
        host.className = 'ps-workspace';
        root.replaceChildren(host);
        state = {page, host, section:'', binding:false, backdrop:'scene', preview:'live', tabFocus:''};
        sections.set(root, state);
        const tabs = page === 'overlay' ? overlayTabs : settingsTabs;
        host.innerHTML = `<div class="ps-toolbar"><div class="ps-tabs" role="tablist" aria-label="${page === 'overlay'?'屏显设备':'设置分类'}">${
            tabs.map(([key,label]) => `<button id="ps-tab-${key}" type="button" data-tab="${key}" role="tab" aria-controls="ps-content">${label}</button>`).join('')
        }</div><button class="btn primary" data-save></button></div><div id="ps-content" role="tabpanel"></div>
            ${page === 'settings' ? '<p class="ps-settings-status"></p>' : ''}`;
        install(host, state, ui);
    }
    const {host} = state;
    if (state.section !== data.section) {
        const content = host.querySelector('#ps-content');
        state.section = data.section;
        state.wheelPlaying = false;
        content.innerHTML = templates[data.section]();
        content.setAttribute('aria-labelledby', 'ps-tab-' + data.section);
        host.querySelectorAll('[data-tab]').forEach(button => {
            const active = button.dataset.tab === data.section;
            button.setAttribute('aria-selected', String(active)); button.tabIndex = active ? 0 : -1;
            if (active && state.tabFocus === data.section) button.focus({preventScroll:true});
        });
        state.tabFocus = '';
        const save = host.querySelector('[data-save]');
        save.hidden = !['input','output','ai'].includes(data.section);
        save.dataset.action = data.section === 'output' ? 'settings.saveOutput' : 'settings.save';
        save.textContent = data.section === 'output' ? '保存播报设置' : '保存设置';
    }
    update(host, state, data);
}
