const pages = new WeakMap();

const symbols = {
    location: '<path d="M19 10c0 5-7 11-7 11S5 15 5 10a7 7 0 0 1 14 0Z"/><circle cx="12" cy="10" r="2.4"/>',
    car: '<path d="m4 12 2.3-4.3c.4-.8 1-1.1 1.8-1.2l5.5-.5c1.2-.1 2.2.3 3.2 1.3l2.7 2.8 1.6.7c.6.3.9.7.9 1.4v2.7h-2M5 15H2v-2.5l2-.5ZM8.5 15h6.6"/><circle cx="6.7" cy="15.1" r="1.8"/><circle cx="17" cy="15.1" r="1.8"/>',
    engineer: '<path d="M4 12v-1a8 8 0 0 1 16 0v4M4 11H3a1 1 0 0 0-1 1v3a2 2 0 0 0 2 2h2v-6Zm16 0h1a1 1 0 0 1 1 1v3a2 2 0 0 1-2 2h-2v-6Zm0 6c-.6 2.4-2.4 3.5-5.3 3.5h-2.4"/>',
    weather: '<path d="M10 14.5V5a2.5 2.5 0 0 1 5 0v9.5a4.3 4.3 0 1 1-5 0Z"/><path d="M12.5 8v8m5-9h2m-2 4h1"/><circle cx="12.5" cy="17.5" r="1"/>',
    mic: '<rect x="9" y="2" width="6" height="13" rx="3"/><path d="M5 11a7 7 0 0 0 14 0m-7 7v4m-4 0h8"/>',
    send: '<path d="m5 12 7-7 7 7m-7-7v15"/>',
    mute: '<path d="m11 5-5 4H3v6h3l5 4zM16 9l5 6m0-6-5 6"/>',
    tune: '<path d="M3 7h4m6 0h8M3 17h9m6 0h3"/><circle cx="10" cy="7" r="3"/><circle cx="15" cy="17" r="3"/>'
};
function icon(name) {
    return '<svg class="rw-icon" aria-hidden="true" viewBox="0 0 24 24">' + symbols[name] + '</svg>';
}
function contours() {
    const path = 'M179 339 C202 235 425 316 403 192 C391 128 420 121 509 147 C608 175 676 90 669 -7';
    let lines = '';
    for (let i = -3; i < 12; i++) {
        lines += '<path class="' + (i === 3 ? 'rw-line accent-line' : 'rw-line') + '" transform="translate(' + i*9 + ' ' + i*4 + ')" d="' + path + '"/>';
        lines += '<path class="rw-line light-line" transform="translate(' + (i*9+1.8) + ' ' + (i*4+1.8) + ')" d="' + path + '"/>';
    }
    return '<svg class="rw-contours" viewBox="0 0 640 300" preserveAspectRatio="xMidYMid slice" aria-hidden="true">' + lines + '</svg>';
}
function text(node, value) {
    const next = value == null ? '' : String(value);
    if (node.textContent !== next) node.textContent = next;
}
// Each top-level value keeps its identity until the bridge sends a change.
function htmlFragment(state, id, value, write, mode) {
    const previous = state.cache[id];
    if (previous && previous.value === value && previous.mode === mode) return;
    state.cache[id] = {value, mode};
    write(state.el[id], value);
}
function indexElements(root) {
    return Object.fromEntries(Array.from(root.querySelectorAll('[data-rw]'), el => [el.dataset.rw, el]));
}
function tabPair(parent, select) {
    const choices = Array.from(parent.querySelectorAll('[role=tab]'));
    function activate(index) {
        choices.forEach((choice,i) => {
            choice.setAttribute('aria-selected', String(i === index));
            choice.tabIndex = i === index ? 0 : -1;
        });
        select(index);
    }
    choices.forEach((choice,i) => {
        choice.onclick = () => activate(i);
        choice.onkeydown = event => {
            const next = {ArrowLeft:1-i, ArrowRight:1-i, Home:0, End:1}[event.key];
            if (next === undefined) return;
            event.preventDefault(); activate(next); choices[next].focus();
        };
    });
    activate(0);
}
function mountRadio(root, ui) {
    root.innerHTML = '<div class="rw rw-radio"><div class="rw-desk">' +
        '<div class="rw-race"><section class="rw-track card" data-rw="hero" aria-label="赛道与车辆">' + contours() +
        '<div class="rw-location">' + icon('location') + '<span data-rw="game"></span></div>' +
        '<h2 class="rw-track-name" data-rw="track"></h2><div class="rw-car">' + icon('car') + '<span data-rw="car"></span></div></section>' +
        '<section class="rw-weather card"><h3>赛道天气</h3><div class="rw-climate">' + icon('weather') +
        '<strong data-rw="air"></strong></div><p class="rw-note">气温<span data-rw="conditions"></span></p>' +
        '<div class="rw-road"><span>路面温度</span><b data-rw="road"></b></div></section>' +
        '<section class="rw-opponents card"><div class="rw-section-title"><h3>对手名单</h3><span data-rw="count"></span></div>' +
        '<ul class="rw-roster" data-rw="roster"></ul><p class="rw-note rw-roster-status" data-rw="rosterStatus"></p></section></div>' +
        '<section class="rw-chat card" aria-label="比赛工程师"><header class="rw-chat-head"><div class="rw-channel"><span class="rw-engineer">' + icon('engineer') +
        '</span><h2>比赛工程师</h2></div><div class="rw-tabs" role="tablist" aria-label="通话视图" data-rw="tabs">' +
        '<button type="button" id="rw-active-tab" role="tab" aria-controls="rw-active">通话</button><button type="button" id="rw-log-tab" role="tab" aria-controls="rw-log">记录</button></div></header>' +
        '<div class="rw-transcript" role="tabpanel" id="rw-active" tabindex="0" aria-labelledby="rw-active-tab" data-rw="current">' +
        '<ol class="rw-past" data-rw="past" aria-label="此前的通话"></ol>' +
        '<div class="rw-driver" data-rw="driver"><small>车手 <time data-rw="time"></time></small><p data-rw="lastQuestion"></p></div>' +
        '<div class="rw-response"><span data-rw="answerLabel"></span><p data-rw="answer" aria-live="polite"></p></div>' +
        '<p class="rw-alert" data-rw="alert"></p><div data-rw="starters"></div></div>' +
        '<div class="rw-history" role="tabpanel" id="rw-log" tabindex="0" aria-labelledby="rw-log-tab" data-rw="history" hidden><ol data-rw="entries"></ol><p class="rw-note" data-rw="emptyLog">暂无通话记录</p></div></section>' +
        '<section class="rw-console card" aria-label="无线电输入"><div class="rw-console-head"><h3>呼叫工程师</h3>' +
        '<details class="rw-help" data-rw="help"><summary data-rw="mode">AI 唤醒词</summary><p data-rw="wake"></p></details></div>' +
        '<div class="rw-controls"><button class="rw-talk" type="button" data-rw="talk">' + icon('mic') + '<span data-rw="talkText"></span>' +
        '<meter min="0" max="100" value="0" aria-label="输入电平" data-rw="meter" hidden></meter></button>' +
        '<form class="rw-compose" data-rw="form"><input data-rw="question" type="text" placeholder="输入问题，按回车发送" aria-label="无线电文本问题" autocomplete="off">' +
        '<button data-rw="send" type="submit" aria-label="发送问题" title="发送问题">' + icon('send') + '</button></form>' +
        '<button type="button" class="rw-silence" data-rw="silence" title="停止播报" aria-label="停止播报">' + icon('mute') + '</button></div>' +
        '<p class="rw-feedback" data-rw="voice" role="status" hidden></p>' +
        '<div data-rw="shortcuts"><div class="rw-quick" data-rw="quick"><span>快捷提问</span><div data-rw="primaryQuestions"></div>' +
        '<details data-rw="more"><summary>更多提问</summary><div data-rw="otherQuestions"></div></details></div></div></section></div></div>';
    const el = indexElements(root);
    const state = {el, cache:{}, held:null, composing:false};
    tabPair(el.tabs, index => {
        el.current.hidden = index !== 0;
        el.history.hidden = index === 0;
        placeQuestions(state);
        if (index === 0) el.current.scrollTop = state.shortConversation ? 0 : el.current.scrollHeight;
    });
    function query(question) {
        if (!question.trim()) return;
        el.question.value = question;
        el.more.open = false;
        el.tabs.firstElementChild.click();
        ui.send('radio.query', {text:question});
    }
    el.quick.onclick = event => {
        const button = event.target.closest('button[data-question]');
        if (button) query(button.dataset.question);
    };
    el.question.oncompositionstart = () => { state.composing = true; };
    el.question.oncompositionend = () => { state.composing = false; ui.send('radio.draft', {text:el.question.value}); };
    el.question.oninput = () => { if (!state.composing) ui.send('radio.draft', {text:el.question.value}); };
    el.question.onkeydown = event => {
        if (event.key === 'Enter' && (state.composing || event.isComposing || event.keyCode === 229)) event.preventDefault();
    };
    el.form.onsubmit = event => { event.preventDefault(); if (!state.composing) query(el.question.value); };
    el.silence.onclick = () => ui.send('radio.silence');
    function startHold(source) {
        if (state.held !== null || el.talk.disabled) return;
        state.held = source;
        window.addEventListener('blur', cancelHold);
        ui.send('radio.talkStart');
    }
    function release(source, cancel = false) {
        if (state.held !== source) return;
        state.held = null;
        window.removeEventListener('blur', cancelHold);
        ui.send(cancel ? 'radio.talkCancel' : 'radio.talkEnd');
    }
    function cancelHold() {
        if (state.held !== null) release(state.held, true);
    }
    el.talk.onpointerdown = event => {
        if (state.held !== null || event.button !== 0) return;
        el.talk.setPointerCapture(event.pointerId);
        startHold(event.pointerId);
    };
    el.talk.onpointerup = event => release(event.pointerId);
    el.talk.onpointercancel = el.talk.onlostpointercapture = event => release(event.pointerId, true);
    el.talk.onkeydown = event => {
        if (event.key !== ' ' && event.key !== 'Enter') return;
        event.preventDefault();
        if (!event.repeat) startHold(event.key);
    };
    el.talk.onkeyup = event => {
        if (event.key !== ' ' && event.key !== 'Enter') return;
        event.preventDefault(); release(event.key);
    };
    el.talk.onblur = cancelHold;
    return state;
}
function fillQuestions(container, questions) {
    const nodes = questions.map(question => {
        const button = document.createElement('button');
        button.type = 'button'; button.dataset.question = question; button.textContent = question;
        return button;
    });
    container.replaceChildren(...nodes);
}
function placeQuestions(state) {
    const {el} = state;
    const destination = state.shortConversation && !el.current.hidden ? el.starters : el.shortcuts;
    if (el.quick.parentNode !== destination) destination.append(el.quick);
}
function updateRadio(state, d, ui) {
    const {el} = state;
    const turnChanged = state.question !== d.lastQuestion || state.reply !== d.answer || state.log !== d.radioLog || state.alert !== d.lastRaceAlert;
    const followTurn = turnChanged && !el.current.hidden &&
        (state.shortConversation || el.current.scrollHeight - el.current.scrollTop - el.current.clientHeight < 12);
    state.question = d.lastQuestion; state.reply = d.answer; state.log = d.radioLog; state.alert = d.lastRaceAlert;
    el.hero.classList.toggle('rw-photo', d.photoScene);
    text(el.game,d.gameName); text(el.track,d.sessionTrack); text(el.car,d.sessionCar);
    el.track.title = d.sessionTrack; el.car.title = d.sessionCar; el.hero.title = d.sourceDescription;
    el.track.classList.toggle('rw-waiting', d.sessionTrack === '等待赛道信息');
    text(el.air,d.air); text(el.road,d.road); text(el.conditions,d.conditions ? ' · ' + d.conditions : '');
    const opponents = d.opponents || [];
    text(el.count,opponents.length ? d.rosterStatus : '');
    text(el.rosterStatus,opponents.length ? '' : d.rosterStatus);
    el.rosterStatus.hidden = !!opponents.length;
    htmlFragment(state, 'roster', opponents, (node,names) => {
        node.innerHTML = names.map(name => '<li>' + ui.escape(name) + '</li>').join('');
    });
    text(el.lastQuestion,d.lastQuestion); text(el.answer,d.answer); text(el.answerLabel,d.radioAnswerLabel);
    el.driver.hidden = !d.lastQuestion || d.lastQuestion === '等待你的呼叫';
    const entries = d.radioLog || [];
    const logged = entries[0]?.question === d.lastQuestion;
    state.shortConversation = entries.length === 0 || (logged && entries.length === 1);
    placeQuestions(state);
    text(el.time,logged ? entries[0].time : '');
    htmlFragment(state, 'past', entries, (node,rows) => {
        node.innerHTML = rows.slice(logged ? 1 : 0).reverse().map(row => '<li><div class="rw-driver"><small>车手 <time>' + ui.escape(row.time) +
            '</time></small><p>' + ui.escape(row.question) + '</p></div><div class="rw-response"><span>比赛工程师</span><p>' +
            ui.escape(row.reply) + '</p></div></li>').join('');
    }, logged);
    el.alert.hidden = !d.lastRaceAlert; text(el.alert,d.lastRaceAlert);
    el.emptyLog.hidden = entries.length > 0;
    htmlFragment(state, 'entries', entries, (node,rows) => {
        node.innerHTML = rows.map(row => '<li><time>' + ui.escape(row.time) + '</time><strong>' + ui.escape(row.question) +
            '</strong><p>' + ui.escape(row.reply) + '</p></li>').join('');
    });
    const questions = d.quickQuestions || [];
    el.quick.hidden = questions.length === 0;
    htmlFragment(state,'primaryQuestions',questions,(node,items) => fillQuestions(node,items.slice(0,3)));
    htmlFragment(state,'otherQuestions',questions,(node,items) => fillQuestions(node,items.slice(3)));
    el.more.hidden = questions.length <= 3;
    text(el.mode,d.aiConversation ? 'AI 对话已开启' : 'AI 唤醒词 / 双击');
    el.talk.classList.toggle('ai-mode', !!d.aiConversation);
    text(el.wake,d.aiConversation ? '无需唤醒词，长按讲话、松开发送。双击方向盘语音键退出。' : d.wakeHint + ' 也可双击方向盘语音键进入 AI 对话。'); el.help.hidden = false;
    const voice = (d.voiceStatus || '').trim();
    const routine = /^(?:待命|正在聆听|正在测试麦克风|按键讲话已关闭|遥测回答已更新|AI 已回复|播报已停止|播报完成)/.test(voice) || voice === d.talkLabel;
    el.voice.hidden = !voice || routine;
    text(el.voice,el.voice.hidden ? '' : voice);
    text(el.talkText,d.talkLabel);
    el.talk.disabled = !d.canTalk && state.held === null;
    el.talk.classList.toggle('rw-listening',d.isListening);
    el.talk.title = d.talkHint; el.meter.value = d.audioLevel || 0; el.meter.hidden = !d.isListening;
    if (followTurn && !state.shortConversation) el.current.scrollTop = el.current.scrollHeight;
    if (state.lastDraft !== d.question) {
        if (document.activeElement !== el.question && !state.composing) el.question.value = d.question ?? '';
        state.lastDraft = d.question;
    }
}

const wheelNames = {FL:'左前', FR:'右前', RL:'左后', RR:'右后'};
function wheelDiagram() {
    return '<svg viewBox="0 0 66 136" class="rw-wheel-car" role="img" aria-label="四轮位置示意"><g fill="var(--soft)" stroke="var(--dim)" stroke-width="1.2">' +
        '<path d="M12 23q1-15 11-18 9-4 20 0 10 3 11 18l3 28-2 36 2 21q1 15-9 20-15 6-30 0-10-5-9-20l2-21-2-36z"/>' +
        '<path d="M16 44q17-11 34 0l-6 18q-11-5-22 0Zm6 44q11 4 22 0l5 16q-16 6-32 0Z"/></g>' +
        ['7,26','54,26','7,94','54,94'].map((xy,i) => {
            const [x,y] = xy.split(',');
            return '<rect x="' + x + '" y="' + y + '" width="6" height="21" rx="3" class="rw-wheel-' + i + '"/>';
        }).join('') + '</svg>';
}
function mountOverview(root, ui) {
    const panel = (name, content, moreClass = '') => '<section class="card rw-panel ' + moreClass + '" data-panel="' + name + '">' + content + '</section>';
    const metric = (key,label) => panel(key,'<h3>' + label + '</h3><strong class="rw-metric" data-rw="' + key +
        '"></strong><p class="rw-note" data-rw="' + key + 'Quality"></p>');
    root.innerHTML = '<div class="rw rw-overview"><div class="rw-overview-head"><div><h2 data-rw="track"></h2><p class="rw-note" data-rw="car"></p></div>' +
        '<button type="button" class="btn" data-rw="customize" aria-expanded="false" aria-controls="rw-layout">' + icon('tune') + '<span>自定义面板</span></button></div>' +
        '<section class="rw-layout card" id="rw-layout" data-rw="layout" hidden><div class="rw-section-title"><h3 data-rw="choicesTitle"></h3>' +
        '<button type="button" class="rw-link" data-rw="restore">恢复默认</button></div><div data-rw="choices"></div></section>' +
        '<div class="rw-metrics" data-rw="metrics">' + metric('speed','车速') + metric('fuel','剩余燃油') + metric('position','当前排名') + '</div>' +
        '<div class="rw-details">' + panel('trend','<div class="rw-section-title"><h3>遥测走势</h3><div class="rw-tabs" role="tablist" aria-label="走势类型" data-rw="traceTabs">' +
        '<button type="button" role="tab" aria-controls="rw-chart">车速</button><button type="button" role="tab" aria-controls="rw-chart">四轮温度</button></div></div>' +
        '<p class="rw-chart-legend"><span>最近一分钟</span><span data-rw="legend"></span></p><div id="rw-chart" role="tabpanel" data-rw="chart"></div>') +
        panel('wheels','<h3>轮胎读数</h3><p class="rw-note" data-rw="wheelDescription"></p><div class="rw-wheel-block">' + wheelDiagram() + '<ul data-rw="wheels"></ul></div>') +
        panel('brief','<div class="rw-section-title"><h3>赛况简报</h3><button type="button" class="rw-link" data-rw="radio">进入无线电 ↗</button></div><p class="rw-brief" data-rw="brief"></p>') +
        panel('source','<div class="rw-section-title"><h3>连接状态</h3><button type="button" class="rw-link" data-rw="disconnect">断开连接</button></div><strong data-rw="source"></strong>' +
        '<p class="rw-note" data-rw="sourceDescription"></p><p class="rw-note" data-rw="status"></p>') +
        '</div><p class="rw-empty" data-rw="empty" hidden>所有面板均已隐藏。点击「自定义面板」选择要显示的数据。</p></div>';
    const el = indexElements(root);
    const state = {el, cache:{}, panels:{}, thermal:false};
    for (const tile of root.querySelectorAll('[data-panel]')) state.panels[tile.dataset.panel] = tile;
    el.customize.onclick = () => {
        el.layout.hidden = !el.layout.hidden;
        el.customize.setAttribute('aria-expanded',String(!el.layout.hidden));
        text(el.customize.lastElementChild,el.layout.hidden ? '自定义面板' : '完成');
    };
    el.restore.onclick = () => ui.send('overview.restore');
    el.choices.onchange = event => {
        const field = event.target;
        if (field.type === 'checkbox') ui.send('overview.panel', {key:field.value, shown:field.checked});
    };
    el.radio.onclick = () => ui.send('overview.radio');
    el.disconnect.onclick = () => ui.send('overview.disconnect');
    tabPair(el.traceTabs, index => {
        state.thermal = index === 1;
        if (state.data) updateChart(state);
    });
    return state;
}
function traceGraphic(rows, thermal) {
    // Render in a fixed coordinate space; null samples and acquisition gaps break the line.
    const width = 320, left = 34, top = 12, right = width - 10, bottom = 150;
    const channels = thermal ? 4 : 1;
    const valueAt = (row,i) => thermal ? row.tyres?.[i] : row.speed;
    const values = [];
    for (const row of rows) {
        for (let i=0;i<channels;i++) {
            const value = valueAt(row,i);
            if (Number.isFinite(value)) values.push(value);
        }
    }
    const min = values.length && thermal ? Math.floor((Math.min(...values)-1)/5)*5 : 0;
    const max = values.length ? Math.max(min+5, Math.ceil((Math.max(...values)+1)/5)*5) : 1;
    const end = rows.at(-1)?.at ?? 0;
    const duration = rows.length > 1 ? Math.min(60,Math.max(2,Math.ceil((end-rows[0].at)/1000))) : 60;
    let result = '<svg viewBox="0 0 320 178" role="img" aria-label="' + (thermal ? '四轮温度' : '车速') + '走势">';
    for (let i=0;i<3;i++) {
        const y = top + (bottom-top)*i/2;
        result += '<path class="rw-gridline" d="M' + left + ' ' + y + 'H' + right + '"/>';
        if (values.length) result += '<text x="2" y="' + (y+4) + '">' + (max-(max-min)*i/2) + '</text>';
    }
    result += '<text x="' + left + '" y="171">−' + duration + ' s</text><text x="' + ((right+left)/2) + '" y="171" text-anchor="middle">−' + (duration/2) +
        ' s</text><text x="' + right + '" y="171" text-anchor="end">现在</text>';
    for (let i=0;i<channels;i++) {
        let path = '', previous = null, last = null;
        let isolated = '';
        const point = p => '<circle class="rw-wheel-' + i + '" cx="' + p.x + '" cy="' + p.y + '" r="2"/>';
        for (const row of rows) {
            const value = valueAt(row,i);
            if (!Number.isFinite(value)) {
                if (previous?.alone) isolated += point(previous);
                previous = null; continue;
            }
            const x = (right-(right-left)*(end-row.at)/(duration*1000)).toFixed(2);
            const y = (top+(bottom-top)*(max-value)/(max-min)).toFixed(2);
            const connected = previous && row.at-previous.at <= 2500;
            if (!connected && previous?.alone) isolated += point(previous);
            path += (connected ? 'L' : 'M') + x + ' ' + y;
            previous = last = {x,y,at:row.at,alone:!connected};
        }
        if (path) result += '<path class="rw-trace rw-trace-' + i + '" d="' + path + '"/>' + isolated + (last ? point(last) : '');
    }
    if (!values.length) result += '<text x="172" y="74" text-anchor="middle">等待有效采样</text>';
    return result + '</svg>';
}
function updateChart(state) {
    const d = state.data, {el} = state;
    if (state.panels.trend.hidden) return;
    htmlFragment(state,'chart',d.trace,(node, rows) => { node.innerHTML = traceGraphic(rows ?? [],state.thermal); },state.thermal);
    htmlFragment(state,'legend',state.thermal ? d.thermalUnit : d.speedUnit,(node,unit) => {
        node.replaceChildren();
        if (state.thermal) {
            for (const [i,key] of ['FL','FR','RL','RR'].entries()) {
                const item = document.createElement('b'); item.className = 'rw-legend-' + i; item.textContent = key;
                node.append(item);
            }
        }
        node.append(document.createTextNode(unit));
    },state.thermal);
    el.traceTabs.lastElementChild.title = d.thermalTraceTitle;
}
function updateOverview(state, d, ui) {
    const {el} = state; state.data = d;
    text(el.track,d.sessionTrack); text(el.car,d.sessionCar);
    text(el.choicesTitle,d.gameName + ' 的显示面板');
    const panels = d.panels ?? [];
    htmlFragment(state,'choices',panels,(node,items) => {
        // Keep the focused checkbox when only a panel's visibility changes.
        if (node.children.length === items.length && items.every((p,i) =>
            node.children[i].firstElementChild.value === p.key && node.children[i].textContent === p.label)) return;
        node.innerHTML = items.map(p => '<label><input type="checkbox" value="' + ui.escape(p.key) + '">' + ui.escape(p.label) + '</label>').join('');
    });
    panels.forEach((panel,index) => {
        el.choices.children[index].firstElementChild.checked = panel.shown;
        if (state.panels[panel.key]) state.panels[panel.key].hidden = !panel.shown;
    });
    el.metrics.hidden = !panels.some(p => ['speed','fuel','position'].includes(p.key) && p.shown);
    el.empty.hidden = panels.some(p => p.shown);
    for (const key of ['speed','fuel','position','speedQuality','fuelQuality','wheelDescription']) text(el[key],d[key]);
    text(el.brief,d.raceBrief); text(el.source,d.sourceLabel); text(el.sourceDescription,d.sourceDescription);
    text(el.status,d.status === d.sourceDescription ? '' : d.status);
    htmlFragment(state,'wheels',d.wheels || [],(node,wheels) => {
        node.innerHTML = wheels.map(w => '<li><b>' + ui.escape(wheelNames[w.name] || w.name) + '</b><div><strong>' +
            ui.escape(w.values) + '</strong><small>' + ui.escape(w.nativeValues) + '</small><small>' + ui.escape(w.quality) + '</small></div></li>').join('');
    });
    updateChart(state);
}

export function render(root, page, data, ui) {
    let state = pages.get(root);
    if (!state || state.page !== page) {
        state = page === 'radio' ? mountRadio(root,ui) : mountOverview(root,ui);
        state.page = page;
        pages.set(root,state);
    }
    if (page === 'radio') updateRadio(state,data,ui); else updateOverview(state,data,ui);
}
