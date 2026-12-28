'use strict';
const api = globalThis.browser ?? globalThis.chrome;
const el = id => document.getElementById(id);
const host = 'io.github.blackshuck89.bifrost';
const preview = el('preview');
const title = el('title');
const projects = el('projects');
let busy = false, outbound = false, destination;
function notice(text,failed=false) {
  el('status').textContent = text;
  el('status').classList.toggle('error',failed);
}
function update() {
  const canSave = projects.value && preview.value.trim() && title.value.trim() && preview.value.length <= 240000;
  for (const b of document.querySelectorAll('button')) b.disabled = busy;
  for (const name of ['save','continue']) el(name).disabled = busy || !canSave || outbound;
  el('count').textContent = preview.value.length.toLocaleString()+' characters';
  el('mode').textContent = outbound ? 'Draft · review before inserting' : 'Private capture';
  el('inbound').hidden = outbound;
  el('outbound').hidden = !outbound;
  title.hidden = el('label').hidden = outbound;
  el('capture').disabled = el('selection').disabled = el('draft').disabled = busy || outbound;
  projects.disabled = outbound || busy;
  preview.readOnly = busy || outbound;
  title.readOnly = busy;
}
async function native(data) {
  if (new TextEncoder().encode(JSON.stringify(data)).length > 950000) throw Error('Select a shorter excerpt.');
  let result;
  try { result = await api.runtime.sendNativeMessage(host,data); }
  catch { throw Error('Connection unavailable. Enable Extension setup in Bifröst and reconnect.'); }
  if (result.error) throw Error(result.error);
  return result;
}
async function tab() {
  const [current] = await api.tabs.query({active:true,currentWindow:true});
  if (!current?.url?.startsWith('https://chatgpt.com/')) throw Error('Open a chatgpt.com tab first.');
  return current;
}
async function onPage(action,target,text='') {
  const [injection] = await api.scripting.executeScript({target:{tabId:target.id},func:bifrostPage,args:[action,target.url,text]});
  if (!injection?.result || injection.result.error) throw Error(injection?.result?.error ?? 'Page unavailable. Try a manual copy.');
  return injection.result;
}
async function run(action) {
  if (busy) return;
  busy = true;
  update();
  try {
    if (action === 'refresh') {
      el('badge').textContent = 'Connecting…';
      projects.replaceChildren();
      const data = await native({action:'projects'});
      for (const p of data.projects) projects.add(new Option(p.name+(p.automatic ? ' · Auto-scan on' : ''),p.id,false,p.id === data.active));
      el('badge').textContent = 'Connected';
      notice('Capture loaded messages or get a handoff staged in the desktop app.');
    } else if (action === 'capture' || action === 'selection') {
      const result = await onPage(action,await tab());
      preview.value = result.text;
      title.value = result.title;
      notice(result.text.length > 240000 ? 'Select a shorter excerpt. The limit is 240,000 characters.' :
        result.count ? result.count+' loaded messages. Earlier turns may be missing. Review the preview.' : 'Review the selected passage.');
    } else if (action === 'save' || action === 'continue') {
      const result = await native({action,project:projects.value,title:title.value.trim(),text:preview.value});
      notice(action === 'continue' ? 'Saved privately. Continue in the Bifröst chat window.' :
        result.added ? 'Saved privately in '+projects.selectedOptions[0].text+'.' : 'An identical private entry already exists.');
    } else if (action === 'draft') {
      destination = await tab();
      const {text} = await native({action:'draft'});
      preview.value = text;
      outbound = true;
      notice('One-time pickup. Inserting exposes the draft to this tab. You decide when to send.');
    } else if (action === 'insert') {
      const current = await tab();
      if (current.id !== destination.id || current.url !== destination.url) throw Error('The target tab changed. Insert canceled.');
      await onPage('insert',destination,preview.value);
      notice('Draft inserted. Review it in ChatGPT before sending.');
    } else if (action === 'reset') {
      preview.value = title.value = '';
      outbound = false;
      notice('Draft cleared.');
    }
  } catch (err) {
    if (action === 'refresh') el('badge').textContent = 'Offline';
    notice(err.message,true);
  } finally { busy = false; update(); }
}
for (const button of document.querySelectorAll('button')) button.addEventListener('click',()=>run(button.id));
for (const control of [preview,title,projects]) control.addEventListener('input',update);
run('refresh');
