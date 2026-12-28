// ==UserScript==
// @name         Bifröst
// @namespace    https://github.com/BlackShuck89/Bifrost
// @version      0.4.0
// @description  Review and save ChatGPT text in Bifröst, continue locally and insert approved drafts.
// @match        https://chatgpt.com/*
// @noframes
// @run-at       document-idle
// @sandbox      DOM
// @grant        GM_getValue
// @grant        GM_setValue
// @grant        GM_deleteValue
// @grant        GM_registerMenuCommand
// @grant        GM_xmlhttpRequest
// @connect      127.0.0.1
// @updateURL    https://raw.githubusercontent.com/BlackShuck89/Bifrost/main/Bifrost.user.js
// @downloadURL  https://raw.githubusercontent.com/BlackShuck89/Bifrost/main/Bifrost.user.js
// @supportURL   https://github.com/BlackShuck89/Bifrost/issues
// ==/UserScript==

(() => {
'use strict';
if (window.top !== window.self || location.origin !== 'https://chatgpt.com') return;
const endpoint = 'http://127.0.0.1:47381/v1/bifrost';
const key = 'bifrost.pairing.v1';
const host = document.createElement('div');
const root = host.attachShadow({mode:'closed'});
const el = (tag,parent,text='',cls='') => {
  const node = document.createElement(tag);
  if (text) node.textContent = text;
  if (cls) node.className = cls;
  parent.append(node);
  return node;
};
const css = `
:host { all:initial !important; color-scheme:light; }
* { box-sizing:border-box; }
[hidden] { display:none !important; }
button,select,input,textarea { font:inherit; border:1px solid #ccd6e4; border-radius:8px; background:white; color:#142442; padding:8px; }
button { cursor:pointer; font-weight:600; min-height:34px; }
button:disabled { cursor:default; opacity:.5; }
button:hover:enabled { border-color:#1860bc; box-shadow:0 0 0 1px #1860bc; }
button:focus-visible,select:focus,textarea:focus,input:focus { outline:2px solid #3f9aed; outline-offset:1px; }
.launcher,section { position:fixed; z-index:2147483646; right:16px; font:14px/1.4 system-ui,sans-serif;
 box-shadow:0 8px 36px #0c224135; }
.launcher { top:42%; background:#142442; border:1px solid #576a82; color:white; border-radius:24px;
 font-weight:650; padding:8px 15px; }
.launcher::before { content:''; display:inline-block; margin-right:8px; width:16px; height:8px;
 border:2px solid #77e5cf; border-radius:14px 14px 0 0; }
section { top:50%; transform:translateY(-50%); width:min(398px,calc(100vw - 28px)); max-height:92vh;
 background:#f5f8fb; color:#172842; overflow:auto; border-radius:16px; border:1px solid #586a8230; }
header,.row,.meta { display:flex; align-items:center; gap:8px; }
header { background:#142442; color:white; padding:12px 16px; }
header strong { font-size:19px; }
header span { color:#80ead8; font-size:12px; margin-left:auto; }
header button { padding:5px 10px; background:#2c4060; border:0; color:white; }
main { padding:14px 16px; }
.row { margin:10px 0; }
.row button { flex:auto; }
.meta { justify-content:space-between; font-size:12px; color:#495d76; }
label { display:block; font-size:12px; font-weight:600; }
select,input,textarea { width:100%; display:block; margin:4px 0 8px; font-size:14px; font-weight:400; }
textarea { resize:vertical; min-height:90px; height:min(185px,26vh); line-height:1.5; }
.primary { color:white; background:#185cbb; border-color:#185cbb; }
p { margin:8px 0 0; font-size:13px; color:#345277; overflow-wrap:anywhere; }
.error { color:#a52b23; }
`;
try {
  const sheet = new CSSStyleSheet();
  sheet.replaceSync(css);
  root.adoptedStyleSheets = [sheet];
} catch { el('style',root,css); }
function button(parent,title,fn,cls) {
  const node = el('button',parent,title,cls);
  node.type = 'button';
  node.addEventListener('mousedown',e => e.preventDefault());
  node.addEventListener('click',e => {
    e.stopPropagation();
    if (e.isTrusted && !node.disabled && !busy) run(fn);
  });
  return node;
}
const launcher = button(root,'Bifröst',open,'launcher');
const panel = el('section',root);
panel.hidden = true;
panel.setAttribute('aria-label','Bifröst project handoff');
const header = el('header',panel);
el('strong',header,'Bifröst');
const badge = el('span',header,'Unpaired');
const closeButton = button(header,'Close',close);
const main = el('main',panel);
const setup = el('div',main,'','row');
const pairButton = button(setup,'Pair',pair);
const reconnect = button(setup,'Reconnect',refresh);
const projectLabel = el('label',main,'Destination project');
const projects = el('select',projectLabel);
const sources = el('div',main,'','row');
button(sources,'Capture chat',()=>capture('capture'));
button(sources,'Selected text',()=>capture('selection'));
const pickup = button(sources,'Get draft',getDraft);
const titleLabel = el('label',main,'Private entry title');
const title = el('input',titleLabel);
title.maxLength = 180;
title.placeholder = 'Conversation title';
const preview = el('textarea',main);
preview.setAttribute('aria-label','Review text');
preview.placeholder = 'Capture loaded messages, select a passage or paste text here.';
const details = el('div',main,'','meta');
const count = el('span',details);
const mode = el('span',details);
const saveRow = el('div',main,'','row');
const save = button(saveRow,'Save privately',()=>send('save'));
const resume = button(saveRow,'Continue locally',()=>send('continue'),'primary');
const shareRow = el('div',main,'','row');
button(shareRow,'Clear',clear);
const insert = button(shareRow,'Insert into ChatGPT',insertDraft,'primary');
const status = el('p',main);
status.setAttribute('role','status');
let busy = false, outbound = false, online = false, destination = '', activeUrl = '';
document.documentElement.append(host);
const hidden = () => GM_getValue('bifrost.hide',false);
launcher.hidden = hidden();

function notice(message,error=false) {
  status.textContent = message;
  status.className = error ? 'error' : '';
}
function update() {
  const paired = !!GM_getValue(key,'');
  badge.textContent = online ? 'Connected' : paired ? 'Offline' : 'Unpaired';
  projectLabel.hidden = titleLabel.hidden = saveRow.hidden = sources.hidden = outbound;
  setup.hidden = outbound || online;
  shareRow.hidden = !outbound;
  mode.textContent = outbound ? 'Approved draft' : 'Private capture';
  count.textContent = preview.value.length.toLocaleString()+' characters';
  for (const b of root.querySelectorAll('button')) b.disabled = busy;
  title.readOnly = busy;
  projects.disabled = busy || !online;
  preview.readOnly = busy || outbound;
  reconnect.disabled = busy || !paired;
  pickup.disabled = busy || !online;
  insert.disabled = busy || !outbound || destination !== location.href;
  resume.disabled = save.disabled = busy || outbound || !online || !projects.value ||
    !title.value.trim() || !preview.value.trim() || preview.value.length > 240000;
}
function request(message) {
  const pairing = message.action === 'pair';
  const credential = GM_getValue(key,'');
  if (!pairing && !credential) throw Error('Pair this browser in Bifröst first.');
  const data = JSON.stringify(message);
  if (new TextEncoder().encode(data).length > 950000) throw Error('Shorten the excerpt before sending.');
  return new Promise((resolve,reject)=>{
    const headers = {'Content-Type':'application/json','X-Bifrost-Client':'userscript-v1'};
    if (!pairing) headers.Authorization = 'Bearer '+credential;
    function offline() {
      online = false;
      reject(Error('Open Bifröst on this PC and check Userscript setup. Then reconnect.'));
    }
    const timer = setTimeout(()=>{call?.abort();offline();},16000);
    let call;
    try {
      call = GM_xmlhttpRequest({
        method:'POST',url:endpoint,data,headers,anonymous:true,redirect:'error',
        onerror:()=>{ clearTimeout(timer);offline(); },
        onabort:()=>{ clearTimeout(timer);offline(); },
        onload:res=>{
          clearTimeout(timer);
          if (res.finalUrl && res.finalUrl !== endpoint) return offline();
          if (res.status === 401) {
            online = false;
            reject(Error(pairing ? 'Invalid or expired code. Generate another code in Bifröst.' :
              'Pairing is no longer active. Use Pair to reconnect.'));
            return;
          }
          if (res.status === 413) return reject(Error('This message is too long. Use an excerpt.'));
          if (res.status !== 200) return offline();
          try {
            const json = JSON.parse(res.responseText);
            if (json.error) return reject(Error(json.error));
            resolve(json);
          } catch { offline(); }
        }
      });
    } catch { clearTimeout(timer);offline(); }
  });
}
async function run(fn) {
  if (busy) return;
  try { busy=true; update(); await fn(); }
  catch(err) { notice(err.message || 'Connection failed.',true); }
  finally { busy=false; update(); }
}
async function open() {
  if (!panel.hidden) return;
  activeUrl = location.href;
  panel.hidden = false;
  launcher.hidden = true;
  if (GM_getValue(key,'')) await refresh();
  else notice('In Bifröst, open Userscript setup and generate a code. Then click Pair here.');
}
function clear() {
  outbound = false;
  title.value = preview.value = destination = '';
  notice('Preview cleared.');
}
function close() {
  clear();
  panel.hidden = true;
  launcher.hidden = hidden();
  projects.replaceChildren();
  online = false;
}
async function pair() {
  const code = window.prompt('Enter the one-time code from Bifröst → Userscript setup. Do not enter a password.');
  if (code === null) return;
  if (!/^[0-9a-f]{6}-?[0-9a-f]{6}$/i.test(code.trim())) throw Error('Use the 12-character Bifröst pairing code.');
  const ua = navigator.userAgent;
  const browser = ua.includes('Firefox/') ? 'Firefox' : ua.includes('Edg/') ? 'Edge' :
    ua.includes('OPR/') ? 'Opera' : ua.includes('Chrome/') ? 'Chrome' : 'Browser';
  const result = await request({action:'pair',code:code.trim(),browser});
  if (!/^[0-9A-F]{64}$/.test(result.token)) throw Error('Invalid local pairing response.');
  GM_setValue(key,result.token);
  await refresh();
  notice('Paired. Click Done in Bifröst before saving your first capture.');
}
async function refresh() {
  const data = await request({action:'projects'});
  const previous = projects.value;
  projects.replaceChildren();
  for (const p of data.projects) {
    const option = el('option',projects,p.name+(p.automatic ? ' · Auto-scan on' : ''));
    option.value = p.id;
    option.selected = p.id === data.active;
  }
  if (previous && data.projects.some(p=>p.id === previous)) projects.value = previous;
  online = true;
  notice('Review text before saving. Get draft retrieves a handoff staged on this PC.');
}
function capture(action) {
  const result = bifrostPage(action,activeUrl);
  if (result.error) throw Error(result.error);
  preview.value = result.text;
  title.value = result.title;
  notice(result.text.length > 240000 ? 'Select a shorter passage or trim the preview to 240,000 characters.' :
    result.count ? result.count+' loaded messages. Earlier turns may be missing.' : 'Review the selected passage.');
}
async function send(action) {
  if (location.href !== activeUrl) throw Error('The chat changed. Reopen Bifröst.');
  const result = await request({action,project:projects.value,title:title.value.trim(),text:preview.value});
  if (!result.saved) throw Error('Save was not confirmed.');
  notice(action === 'continue' ? 'Saved privately. Continue in the desktop app.' :
    result.added ? 'Saved privately in '+projects.selectedOptions[0].textContent+'.' : 'This private entry is already saved.');
}
async function getDraft() {
  if (location.href !== activeUrl) throw Error('The chat changed. Reopen Bifröst.');
  if (preview.value && !window.confirm('Replace your preview with the staged handoff?')) return;
  destination = activeUrl;
  const data = await request({action:'draft'});
  if (!data.text || location.href !== destination) throw Error('Chat changed or draft unavailable. Stage it again.');
  outbound = true;
  preview.value = data.text;
  notice('Inserting makes this text available to ChatGPT. You control when to send.');
}
function insertDraft() {
  if (!outbound || !destination || location.href !== destination) throw Error('Chat changed. Insert canceled.');
  const result = bifrostPage('insert',destination,preview.value);
  if (result.error) throw Error(result.error);
  close();
}
for (const input of [projects,preview,title]) input.addEventListener('input',update);
for (const name of ['keydown','keyup','keypress','paste','copy','cut','input','click']) {
  root.addEventListener(name,e=>e.stopPropagation());
}
panel.addEventListener('keydown',e=>{ if (e.isTrusted && e.key==='Escape' && !busy) close(); });
window.addEventListener('pagehide',close);
setInterval(()=>{ if (!panel.hidden && location.href !== activeUrl && !busy) close(); },600);
GM_registerMenuCommand('Open Bifröst',()=>run(open));
GM_registerMenuCommand('Show or hide Bifröst button',()=>{
  GM_setValue('bifrost.hide',!hidden());
  launcher.hidden = hidden() || !panel.hidden;
});
GM_registerMenuCommand('Forget this browser',()=>{
  if (!busy && window.confirm('Forget this pairing? If offline, revoke the browser in Bifröst too.')) run(async()=>{
    try { if (GM_getValue(key,'')) await request({action:'forget'}); }
    finally { GM_deleteValue(key); close(); }
  });
});

// Shared page adapter. Kept in sync by Browser/build.mjs.
// Injected only into the active tab on an explicit button click. No background reads.
function bifrostPage(action, expectedUrl, draft) {
  if (location.origin !== 'https://chatgpt.com' || location.href !== expectedUrl)
    return {error:'Open the intended chat at chatgpt.com and retry.'};
  if (action === 'insert') {
    const box = document.querySelector('#prompt-textarea[contenteditable="true"],textarea#prompt-textarea');
    if (!box || !box.getClientRects().length || box.disabled || box.readOnly)
      return {error:'No editable composer found. Copy the preview manually.'};
    const plain = box.tagName === 'TEXTAREA';
    if ((plain ? box.value : box.textContent).trim() || box.querySelector('img,video,[contenteditable="false"]'))
      return {error:'The composer already contains a draft. Clear it or copy the preview manually.'};
    box.focus();
    if (plain) {
      Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype,'value').set.call(box,draft);
      box.dispatchEvent(new Event('input',{bubbles:true}));
    } else {
      const range = document.createRange();
      range.selectNodeContents(box);
      const selection = window.getSelection();
      selection.removeAllRanges();
      selection.addRange(range);
      document.execCommand('insertText',false,draft);
    }
    if (!(plain ? box.value : box.textContent).trim())
      return {error:'Insertion unavailable. Copy the preview manually.'};
    return {inserted:true};
  }
  const title = document.title.replace(/[\r\n\t]/g,' ').trim().slice(0,180) || 'ChatGPT';
  if (action === 'selection') {
    const text = window.getSelection()?.toString().trim();
    return text ? {title,text} : {error:'Select a passage on the page before opening Bifröst.'};
  }
  const messages = [];
  for (const el of document.querySelectorAll('[data-message-author-role="user"],[data-message-author-role="assistant"]')) {
    if (!el.getClientRects().length || el.closest('[hidden],[aria-hidden="true"]') ||
        el.parentElement?.closest('[data-message-author-role]')) continue;
    const role = el.getAttribute('data-message-author-role');
    const parts = el.querySelectorAll(role === 'assistant' ? '.markdown' : '.whitespace-pre-wrap');
    const text = parts.length ? [...parts].filter(node => node.getClientRects().length)
      .map(node => node.innerText.trim()).join('\n\n').trim() : el.innerText.trim();
    if (text) messages.push((role === 'assistant' ? 'Assistant' : 'User')+'\n'+text);
  }
  return messages.length ? {title,text:messages.join('\n\n'),count:messages.length}
    : {error:'No messages detected. Select text on the page or paste it in the preview.'};
}
})();
