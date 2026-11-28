// Each editor keeps its controls mounted so telemetry updates leave keyboard focus and IME composition intact.
const mounted = new WeakMap();
const previousMarkup = new WeakMap();

function replaceContents(element, markup) {
    if (previousMarkup.get(element) === markup) return;
    element.innerHTML = markup;
    previousMarkup.set(element, markup);
}

function setText(node, text) {
    const value = text ?? '';
    if (node.textContent !== value) node.textContent = value;
}

function setInput(control, value, force = false) {
    if ((force || document.activeElement !== control) && control.value !== value) control.value = value ?? '';
}

function options(select, values, selected, escape) {
    replaceContents(select, values.map(item => `<option value="${escape(item.id)}">${escape(item.name)}</option>`).join(''));
    if (selected != null && select.value !== selected) select.value = selected;
}

const paths = {
    search: '<circle cx="10.5" cy="10.5" r="6.5"/><path d="m16 16 4.5 4.5"/>',
    pin: '<path d="m8 3 9 0-1 6 3 3v2H5v-2l3-3Zm4 11v7"/>',
    flag: '<path d="M5 21V4m0 1c5-5 9 5 15-1v10c-6 6-10-4-15 1"/>',
    clock: '<circle cx="12" cy="12" r="8"/><path d="M12 7v5l3 2"/>',
    pit: '<path d="M3 21h12M5 21V4h8v17M5 10h8m0-2h2l3 4v5a1.5 1.5 0 0 0 3 0V8l-3-3"/>',
    tyres: '<circle cx="12" cy="12" r="8.5"/><circle cx="12" cy="12" r="3.4"/><path d="m7 6 2 2m8 9-2-2m-6 0-2 2m10-11-2 2"/>',
    pace: '<path d="M3 17h3l5-10 3 8 2-4h5"/>',
    chevron: '<path d="m9 5 7 7-7 7"/>',
    up: '<path d="m6 15 6-6 6 6"/>', down: '<path d="m6 9 6 6 6-6"/>', remove: '<path d="m6 6 12 12M18 6 6 18"/>'
};
function icon(name) {
    return `<svg viewBox="0 0 24 24" aria-hidden="true" class="ed-icon">${paths[name]}</svg>`;
}

function parts(root, markup) {
    const wrap = document.createElement('div');
    wrap.className = 'ed-space';
    wrap.innerHTML = markup;
    root.replaceChildren(wrap);
    return Object.fromEntries(Array.from(wrap.querySelectorAll('[data-part]'), el => [el.dataset.part, el]));
}

function onText(control, update) {
    let composing = false;
    let last;
    const emit = () => {
        if (last === control.value) return;
        last = control.value;
        update(control.value);
    };
    control.addEventListener('compositionstart', () => { composing = true; });
    control.addEventListener('compositionend', () => { composing = false; emit(); });
    control.addEventListener('input', e => { if (!composing && !e.isComposing) emit(); });
    // Selecting a different rule/field can replace the value between two edits.
    control.addEventListener('focus', () => { last = control.value; });
}

function vocabulary(root, ui) {
    const { send, escape } = ui;
    const el = parts(root, `
      <div class="ed-grid ed-vocabulary">
        <section class="ed-card card ed-catalog">
          <header><h2>遥测项目</h2><p data-part="summary"></p></header>
          <label class="ed-search">${icon('search')}<input data-part="search" type="search" placeholder="搜索字段或分组" aria-label="搜索字段或分组"></label>
          <div class="ed-fields" data-part="fields" aria-label="遥测字段"></div>
          <div class="ed-page-turn" data-part="pager"><button type="button" class="btn" data-part="prev" aria-label="上一页">‹</button><span data-part="page"></span><button type="button" class="btn" data-part="next" aria-label="下一页">›</button></div>
          <div class="ed-tools ed-pin-tools"><span data-part="count"></span><button type="button" class="btn" data-part="pin">置顶</button><button type="button" class="btn" data-part="unpin">取消置顶</button></div>
        </section>
        <section class="ed-card card ed-detail" data-part="detail">
          <div class="ed-field-meta"><span data-part="group"></span><code data-part="key"></code></div>
          <h2 class="ed-field-title" data-part="title"></h2>
          <p data-part="description"></p><p class="ed-reading" data-part="reading"></p>
          <div class="ed-divider"></div>
          <div class="ed-head"><h3>识别问法</h3><button type="button" class="btn" data-part="edit">编辑问法</button></div>
          <div class="ed-phrases" data-part="chips"></div>
          <label class="ed-control" data-part="editor" hidden>每行一个问法<textarea rows="7" data-part="phrases" aria-label="自定义识别词" spellcheck="false"></textarea></label>
          <div class="ed-actions"><button type="button" class="btn" data-part="reset">恢复默认问法</button><button type="button" class="btn primary" data-part="save">保存词库</button></div>
          <p class="ed-status" data-part="status" role="status"></p>
        </section>
        <section class="ed-card card ed-empty" data-part="empty" hidden><h2>没有匹配的字段</h2><button type="button" class="btn" data-part="clear">清除搜索</button></section>
      </div>`);
    let data, editing = false, anchor = null, displayedKey = null, displayedPage = null, displayedFilter = null;
    let displayedFields, displayedPhrases;
    const checked = new Set();

    function showEditor(edit, phrase) {
        editing = edit;
        el.editor.hidden = !editing;
        el.chips.hidden = editing;
        el.edit.textContent = editing ? '浏览问法' : '编辑问法';
        if (!edit) return;
        el.phrases.focus();
        if (phrase != null) {
            let offset = 0;
            for (const line of el.phrases.value.split('\n')) {
                if (line.trim() === phrase) {
                    const start = offset + line.indexOf(phrase);
                    el.phrases.setSelectionRange(start, start + phrase.length);
                    break;
                }
                offset += line.length + 1;
            }
        }
    }
    function markSelection() {
        for (const row of el.fields.children) {
            const active = row.dataset.key === data.field.key;
            row.querySelector('input').checked = checked.has(row.dataset.key);
            row.querySelector('button').setAttribute('aria-pressed', String(active));
        }
        setText(el.count, checked.size ? `已选 ${checked.size} 项` : '当前字段');
        el.pin.disabled = el.unpin.disabled = data.total === 0;
    }
    function selectRange(key) {
        const keys = data.fields.map(x => x.key);
        const start = keys.indexOf(anchor), end = keys.indexOf(key);
        if (start < 0 || end < 0) { checked.add(key); return; }
        for (const k of keys.slice(Math.min(start,end), Math.max(start,end) + 1)) checked.add(k);
    }
    el.fields.addEventListener('click', e => {
        const row = e.target.closest('[data-key]');
        if (!row) return;
        const key = row.dataset.key;
        if (e.target.matches('input') || e.ctrlKey || e.metaKey || e.shiftKey) {
            if (e.shiftKey) selectRange(key);
            else if (checked.has(key)) checked.delete(key);
            else checked.add(key);
        } else checked.clear();
        if (!e.shiftKey) anchor = key;
        markSelection();
        if (!e.target.matches('input')) send('vocabulary.select', {key});
    });
    onText(el.search, value => { checked.clear(); anchor = null; markSelection(); send('vocabulary.filter', {value}); });
    onText(el.phrases, value => send('vocabulary.edit', {key: data.field.key, value}));
    el.prev.onclick = () => send('vocabulary.page', {index: data.page - 1});
    el.next.onclick = () => send('vocabulary.page', {index: data.page + 1});
    el.edit.onclick = () => showEditor(!editing);
    el.chips.onclick = e => { const button = e.target.closest('button'); if (button) showEditor(true, button.textContent); };
    el.reset.onclick = () => send('vocabulary.reset');
    el.save.onclick = () => send('vocabulary.save');
    el.clear.onclick = () => { el.search.value = ''; checked.clear(); markSelection(); send('vocabulary.filter', {value: ''}); el.search.focus(); };
    const pin = value => send('vocabulary.pin', {keys: checked.size ? [...checked] : [data.field.key], pin: value});
    el.pin.onclick = () => pin(true);
    el.unpin.onclick = () => pin(false);
    return next => {
        const different = displayedKey !== next.field.key;
        const paged = displayedPage !== next.page || displayedFilter !== next.filter;
        data = next;
        displayedKey = data.field.key;
        displayedPage = data.page;
        displayedFilter = data.filter;
        setText(el.summary, data.catalogSummary);
        setInput(el.search, data.filter);
        const changedFields = displayedFields !== data.fields;
        if (changedFields) {
            displayedFields = data.fields;
            el.fields.innerHTML = data.fields.map(f => `<div class="ed-field-row" data-key="${escape(f.key)}">
                <input type="checkbox" aria-label="选择${escape(f.title)}"><button type="button">
                <span>${f.pinned ? icon('pin') : ''}${escape(f.title)}</span><small>${escape(f.group)}</small></button></div>`).join('');
        }
        if (paged) el.fields.scrollTop = 0;
        if (changedFields || different || paged) markSelection();
        setText(el.page, `${data.page+1} / ${data.pages}`);
        el.prev.disabled = data.page <= 0;
        el.next.disabled = data.page + 1 >= data.pages;
        el.pager.hidden = data.pages <= 1;
        el.empty.hidden = data.total > 0;
        el.detail.hidden = !data.total;
        setText(el.group, data.field.group); setText(el.key, data.field.key);
        setText(el.title, data.field.title); setText(el.description, data.field.detail);
        setText(el.reading, data.value); setText(el.status, data.status);
        setInput(el.phrases, data.phrases.replace(/\r\n/g, '\n'), different);
        if (displayedPhrases !== data.phrases) {
            displayedPhrases = data.phrases;
            el.chips.innerHTML = data.phrases.split(/[\r\n]+/).map(s => s.trim()).filter(Boolean)
                .map(s => `<button type="button">${escape(s)}</button>`).join('');
        }
    };
}

function automation(root, ui) {
    const { send, escape } = ui;
    const el = parts(root, `
      <div data-part="library">
        <div class="ed-head ed-lead"><h2>从模板创建</h2><div class="ed-tools"><button type="button" class="btn" data-part="resume" hidden>继续编辑</button><button type="button" class="btn primary" data-part="create">新建规则</button></div></div>
        <div class="ed-templates"><button type="button" data-part="start" class="ed-template ed-start"><span class="ed-art-icon">${icon('flag')}</span><strong>起步播报</strong><span>比赛开始时，报告当前排名。</span></button>
          <button type="button" data-part="intervalTemplate" class="ed-template ed-timed"><span class="ed-art-icon">${icon('clock')}</span><strong>定时赛况</strong><span>每两分钟播报排名，以及与头车、前车的秒差。</span></button></div>
        <section class="ed-card card ed-rule-list"><div class="ed-head"><h2>我的规则</h2><span data-part="count"></span></div>
          <div data-part="rules"></div><p class="ed-reading" data-part="none">此游戏还没有保存的规则。</p></section>
      </div>
      <div data-part="editor" hidden>
        <div class="ed-head ed-lead"><h2>编辑规则</h2><button type="button" class="btn" data-part="back">返回规则库</button></div>
        <section class="ed-card card ed-rule-definition"><label class="ed-control">规则名称<input type="text" data-part="name" maxlength="60" autocomplete="off"></label>
            <label class="ed-switch">启用规则<input type="checkbox" role="switch" data-part="enabled"></label></section>
        <div class="ed-grid ed-workflow">
          <section class="ed-card card"><h3>触发条件</h3><label class="ed-control"><select data-part="trigger" aria-label="触发条件"></select></label>
            <div data-part="intervalSection"><label class="ed-control">间隔（秒）<input type="number" data-part="interval" min="10" max="3600" step="1"></label>
            <p>仅累计有效驾驶时间。</p></div></section>
          <section class="ed-card card"><h3>播报顺序</h3><ol class="ed-sequence" data-part="sequence"></ol>
            <div class="ed-tools ed-add-action"><select data-part="action" aria-label="选择播报动作"></select><button type="button" class="btn" data-part="add">添加</button></div></section>
        </div>
        <div class="ed-actions"><button type="button" class="btn ed-delete" data-part="remove">删除规则</button>
           <button type="button" class="btn" data-part="preview">预览播报文字</button><button type="button" class="btn primary" data-part="save">保存自动化</button></div>
        <div class="ed-confirm" data-part="confirm" hidden><span>删除这条规则？</span><button type="button" class="btn" data-part="cancel">取消</button><button type="button" class="btn ed-delete" data-part="yes">确认删除</button></div>
      </div><p class="ed-status" data-part="status" role="status"></p>`);
    let data, confirmId = null;
    function showEditor(edit = true) {
        el.library.hidden = edit;
        el.editor.hidden = !edit;
        el.resume.hidden = false;
        el.confirm.hidden = true;
        confirmId = null;
    }
    el.back.onclick = () => showEditor(false);
    el.resume.onclick = () => showEditor();
    for (const [key, action] of [['create','new'], ['start','startTemplate'], ['intervalTemplate','intervalTemplate']]) {
        el[key].onclick = () => { send('automation.' + action); showEditor(); };
    }
    el.rules.onclick = e => { const rule = e.target.closest('[data-id]'); if (rule) { send('automation.open', {id: rule.dataset.id}); showEditor(); } };
    onText(el.name, value => send('automation.name', {value}));
    onText(el.interval, value => send('automation.interval', {value}));
    el.enabled.onchange = () => send('automation.enabled', {value: el.enabled.checked});
    el.trigger.onchange = () => send('automation.trigger', {value: el.trigger.value});
    el.add.onclick = () => send('automation.add', {value: el.action.value});
    el.sequence.onclick = e => {
        const button = e.target.closest('button');
        if (!button) return;
        const row = button.closest('li');
        send('automation.' + button.dataset.operation, {index: Number(row.dataset.index), id: row.dataset.id});
    };
    el.preview.onclick = () => send('automation.preview');
    el.save.onclick = () => send('automation.save');
    el.remove.onclick = () => { confirmId = data.selected; el.confirm.hidden = !confirmId; if (confirmId) el.cancel.focus(); };
    el.cancel.onclick = () => { confirmId = null; el.confirm.hidden = true; el.remove.focus(); };
    el.yes.onclick = () => { if (confirmId) send('automation.delete', {id: confirmId}); };
    return next => {
        if (confirmId && next.selected !== confirmId) showEditor(false);
        data = next;
        setText(el.count, `${data.rules.length} 条`);
        el.none.hidden = data.rules.length > 0;
        replaceContents(el.rules, data.rules.map(rule => `<button class="ed-rule" type="button" data-id="${escape(rule.id)}"><span class="ed-rule-dot${rule.enabled ? ' enabled' : ''}"></span><span><strong>${escape(rule.name)}</strong><small>${escape(rule.summary)}</small></span>${icon('chevron')}</button>`).join(''));
        setInput(el.name, data.name); setInput(el.interval, data.interval);
        el.enabled.checked = data.enabled;
        options(el.trigger, data.triggers, data.trigger, escape);
        options(el.action, data.actions, null, escape);
        el.intervalSection.hidden = !data.usesInterval;
        el.remove.hidden = !data.selected;
        const rowButton = (op,label,disabled) => `<button type="button" class="ed-icon-btn" data-operation="${op}" aria-label="${label}" title="${label}" ${disabled ? 'disabled' : ''}>${icon(op)}</button>`;
        replaceContents(el.sequence, data.sequence.map((item,index) => `<li data-index="${index}" data-id="${escape(item.id)}"><span class="ed-step">${index+1}</span><span>${escape(item.name)}</span><div class="ed-row-tools">${rowButton('up','上移',index === 0)}${rowButton('down','下移',index === data.sequence.length-1)}${rowButton('remove','移除',false)}</div></li>`).join(''));
        setText(el.status, data.status);
    };
}

function strategy(root, ui) {
    const { send, escape } = ui;
    const el = parts(root, `
      <div class="ed-head ed-lead"><span data-part="session"></span><div class="tabs ed-tabs" role="group" aria-label="策略组视图">
        <button type="button" data-part="analysisTab" aria-pressed="true">赛事分析</button><button type="button" data-part="profileTab" aria-pressed="false">工程师偏好</button></div></div>
      <div data-part="analysis"><div data-part="cards" class="ed-analyses"></div><div class="ed-card card ed-empty" data-part="none" hidden><h2>未启用分析面板</h2><button type="button" class="btn" data-part="enable">选择展示项目</button></div></div>
      <section data-part="preferences" class="ed-card card ed-preferences" hidden><h2 data-part="title"></h2>
          <div class="ed-grid ed-choice-grid"><label class="ed-control">回复长度<select data-part="length"></select></label><label class="ed-control">策略倾向<select data-part="approach"></select></label></div>
          <label class="ed-control">自定义对话偏好<textarea data-part="instructions" rows="4" maxlength="2000"></textarea></label>
          <fieldset class="ed-checks"><legend>展示分析</legend><div data-part="choices"></div></fieldset>
          <div class="ed-actions"><button type="button" class="btn" data-part="reset">恢复默认</button><button type="button" class="btn primary" data-part="save">保存偏好</button></div>
          <p class="ed-status" data-part="status" role="status"></p></section>`);
    function showPreferences(show) {
        el.analysis.hidden = show;
        el.preferences.hidden = !show;
        el.analysisTab.setAttribute('aria-pressed', String(!show));
        el.profileTab.setAttribute('aria-pressed', String(show));
    }
    el.analysisTab.onclick = () => showPreferences(false);
    el.profileTab.onclick = el.enable.onclick = () => showPreferences(true);
    onText(el.instructions, value => send('strategy.instructions', {value}));
    el.length.onchange = () => send('strategy.length', {value: el.length.value});
    el.approach.onchange = () => send('strategy.approach', {value: el.approach.value});
    el.choices.onchange = e => { if (e.target.matches('input')) send('strategy.shown', {key: e.target.value, value: e.target.checked}); };
    el.cards.onclick = e => { const button = e.target.closest('button'); if (button) send('strategy.run', {key: button.dataset.key}); };
    el.reset.onclick = () => send('strategy.reset');
    el.save.onclick = () => send('strategy.save');
    const cardMap = new Map();
    return data => {
        setText(el.session, data.session);
        setText(el.status, data.status);
        setText(el.title, data.game + ' 的工程师偏好');
        options(el.length, data.lengths, data.length, escape);
        options(el.approach, data.approaches, data.approach, escape);
        setInput(el.instructions, data.instructions);
        replaceContents(el.choices, data.cards.map(card => `<label class="ed-pill"><input type="checkbox" value="${escape(card.key)}">${escape(card.title)}</label>`).join(''));
        for (const card of data.cards) {
            let node = cardMap.get(card.key);
            if (!node) {
                node = document.createElement('section');
                node.className = 'ed-card card ed-analysis-card';
                node.innerHTML = `<header><span class="ed-strategy-icon">${icon(card.key)}</span><h2></h2></header><p data-label="description"></p>
                   <div class="ed-evidence" data-label="evidence"></div><p class="ed-result" data-label="result" aria-live="polite"></p>
                   <small data-label="updatedText"></small><button type="button" class="btn" data-key="${escape(card.key)}">开始分析</button>`;
                cardMap.set(card.key, node);
                el.cards.append(node);
            }
            setText(node.querySelector('h2'), card.title);
            for (const part of node.querySelectorAll('[data-label]')) setText(part, card[part.dataset.label]);
            node.querySelector('button').disabled = !card.canRun;
            node.hidden = !card.shown;
            for (const input of el.choices.querySelectorAll('input')) if (input.value === card.key) input.checked = card.shown;
        }
        el.none.hidden = data.cards.some(card => card.shown);
    };
}

const editors = { vocabulary, automation, strategy };
export function render(root, page, data, ui) {
    let view = mounted.get(root);
    if (!view || view.page !== page) {
        view = {page, update: editors[page](root, ui)};
        mounted.set(root, view);
    }
    view.update(data);
}
