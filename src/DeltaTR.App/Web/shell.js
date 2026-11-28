import {render as radio} from './radio.js';
import {render as editors} from './editors.js';
import {render as settings} from './settings.js';

const route = {radio, overview:radio, vocabulary:editors, strategy:editors, automation:editors, settings, overlay:settings};
const el = id => document.getElementById(id);
let state = {page:'', game:''}, pageData = {}, root = null;
let navBuilt = false, editing = false;
const host = window.chrome.webview;
function send(action,args = {}) { host.postMessage({action, args, game:state.game, page:state.page}); }
const escape = value => String(value ?? '').replace(/[&<>"']/g, c => ({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
const ui = Object.freeze({send, escape});
function glyph(pathData) {
  return '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="' + escape(pathData) + '"/></svg>';
}
const names = {ACC:'Assetto Corsa Competizione', LMU:'Le Mans Ultimate', IRacing:'iRacing'};
function buildNav(data) {
  const picker = el('game');
  picker.add(new Option('请选择游戏',''));
  for (const game of data.games) {
    picker.add(new Option(game.name,game.id));
    const button = document.createElement('button');
    button.type='button';
    button.className='game-card'; button.dataset.game=game.id;
    const caption = document.createElement('span');
    caption.textContent=game.name;
    if(game.id==='ACC'){const full=document.createElement('small');full.textContent=names.ACC;caption.append(full);}
    const arrow=document.createElement('span');arrow.className='game-arrow';arrow.ariaHidden='true';arrow.textContent='↗';
    button.append(caption,arrow);button.onclick=()=>send('shell.game',{id:game.id});el('game-cards').append(button);
  }
  for (const page of data.navigation) {
    const button=document.createElement('button');button.type='button';button.className='nav-link';button.dataset.page=page.key;
    button.innerHTML=glyph(page.icon)+'<span>'+escape(page.title)+'</span>';
    button.onclick=()=>send('shell.page',{key:page.key});el('navigation').append(button);
  }
  picker.onchange=()=>send('shell.game',{id:picker.value});
  el('theme').onclick=()=>send('shell.theme');
  navBuilt=true;
}
function setText(node, text) { if(node.textContent!==text) node.textContent=text; }
function shell(data) {
  if(!navBuilt) buildNav(data);
  const changed = data.page!==state.page || data.game!==state.game;
  state=data;
  document.documentElement.dataset.theme=data.lightTheme?'light':'dark';
  document.documentElement.dataset.scene=data.photoScene?'photo':'pattern';
  const theme=el('theme'), label=data.lightTheme?'切换为深色':'切换为浅色';
  if(theme.title!==label){
    theme.title=label;theme.setAttribute('aria-label',label);
    theme.innerHTML=glyph(data.lightTheme?'M20.5 14A8.7 8.7 0 0 1 10 3.4 8.9 8.9 0 1 0 20.5 14Z':'M12 2v2m0 16v2M2 12h2m16 0h2M5 5l1.5 1.5M17.5 17.5 19 19M5 19l1.5-1.5M17.5 6.5 19 5M16.5 12a4.5 4.5 0 1 0-9 0 4.5 4.5 0 0 0 9 0Z')+
      '<span>'+(data.lightTheme?'深色外观':'浅色外观')+'</span>';
  }
  el('desktop').hidden=false;el('chooser').hidden=data.hasGame;el('work').hidden=!data.hasGame;
  const picker=el('game');picker.value=data.game;picker.disabled=!data.canSelectGame;
  for(const button of el('game-cards').children)button.disabled=!data.canSelectGame;
  setText(el('chooseHint'),data.canSelectGame?'进入驾驶会话后，无线电将自动接收游戏遥测。':'正在连接模拟器…');
  for(const button of el('navigation').children){
    button.disabled=!data.hasGame;
    if(button.dataset.page===data.page) button.setAttribute('aria-current','page');
    else button.removeAttribute('aria-current');
  }
  const nav=data.navigation.find(item=>item.key===data.page);
  setText(el('title'),data.page==='radio'?'车队无线电':nav?.title??'');
  if(changed || !root){
    root=document.createElement('div');root.dataset.route=data.page;
    el('page-slot').replaceChildren(root);el('stage').scrollTop=0;pageData={};editing=false;
  }
}
let dismiss;
function showFeedback(message){
  const feedback=el('feedback');feedback.textContent=message;feedback.hidden=false;
  clearTimeout(dismiss);dismiss=setTimeout(()=>feedback.hidden=true,6000);
}
host.addEventListener('message',({data})=>{
  if(data.type==='shell') shell(data.state);
  else if(data.type==='feedback') showFeedback(data.message);
  else if(data.type==='page' && data.page===state.page && data.game===state.game){
    Object.assign(pageData,data.changes);
    for(const key of data.removed)delete pageData[key];
    route[data.page](root,data.page,pageData,ui);
    root.dataset.mounted='true';
  }
});
function syncFocus(force=false){
  const current=document.activeElement;
  const next=!!current?.matches('textarea,input:not([type=button],[type=submit],[type=checkbox],[type=radio],[type=range],[type=file]),[contenteditable=true]');
  if(editing!==next || force){editing=next;send('shell.focus',{editing});}
}
document.addEventListener('focusin',()=>syncFocus());
document.addEventListener('focusout',()=>queueMicrotask(()=>syncFocus()));
window.addEventListener('blur',()=>{editing=false;send('shell.focus',{editing:false});});
window.addEventListener('focus',()=>syncFocus(true));
document.addEventListener('visibilitychange',()=>{if(!document.hidden) syncFocus(true);});
window.addEventListener('error',event=>showFeedback('界面显示异常：'+event.message));
send('shell.ready');
