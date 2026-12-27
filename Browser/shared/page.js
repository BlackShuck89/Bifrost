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
