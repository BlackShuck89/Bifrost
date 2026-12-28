// Mock only Tampermonkey's browser APIs and the page. Use Bifröst's real loopback
// server with a temporary workspace on a dynamically assigned test port.
const { chromium,firefox } = require('playwright');
const { spawn } = require('node:child_process');
const { createInterface } = require('node:readline');
const { once } = require('node:events');
const { readFileSync } = require('node:fs');
const { resolve } = require('node:path');
const assert = require('node:assert/strict');
const script = readFileSync(resolve(__dirname,'../dist/Bifrost.user.js'),'utf8');
const hostUrl = 'http://127.0.0.1:47381/v1/bifrost';
const project = 'First project';

async function test(engine) {
  const host = spawn('dotnet',['Checks/bin/Release/net10.0/Checks.dll','--script-fixture'],{stdio:['pipe','pipe','inherit']});
  let browser;
  try {
    const lines = createInterface({input:host.stdout});
    const [first] = await once(lines,'line',{signal:AbortSignal.timeout(15000)});
    const {url,code} = JSON.parse(first);
    assert.equal(new URL(url).hostname,'127.0.0.1');
    browser = await engine.launch(process.env.BIFROST_CHROMIUM && engine===chromium ?
      {executablePath:process.env.BIFROST_CHROMIUM,args:['--disable-gpu']} : {});
    const page = await browser.newPage();
    page.setDefaultTimeout(7000);
    const calls = [], errors = [];
    page.on('pageerror',e=>errors.push(e.message));
    let refused = false;
    await page.exposeFunction('transport',async request=>{
      const data = JSON.parse(request.data);
      assert.equal(request.url,hostUrl);
      assert.equal(request.anonymous,true);
      assert.equal(request.redirect,'error');
      if (data.action !== 'pair') assert.match(request.headers.Authorization,/^Bearer [A-F\d]{64}$/);
      calls.push(data);
      if (refused) return {status:401,responseText:''};
      const result = await fetch(new URL('/v1/bifrost',url),{method:request.method,headers:request.headers,body:request.data});
      return {status:result.status,responseText:await result.text(),finalUrl:hostUrl};
    });
    await page.route('**/*',route=>route.fulfill({contentType:'text/html',body:`
      <meta charset="UTF-8"><title>Bifröst test</title>
      <div data-message-author-role="user"><div class="whitespace-pre-wrap">Start</div></div>
      <div hidden data-message-author-role="assistant">hidden</div>
      <div data-message-author-role="assistant"><div class="markdown">Reply</div><button>Copy</button></div>
      <div data-message-author-role="tool">ignored</div>
      <div id="prompt-textarea" contenteditable="true">Existing draft</div>
      <button id="submit">Submit</button>
    `}));
    await page.goto('https://chatgpt.com/c/fixture');
    await page.evaluate(()=>{
      const values = new Map();
      window.sent = 0;
      document.querySelector('#submit').onclick = ()=>sent++;
      const commands = new Map();
      window.GM_registerMenuCommand = (name,fn)=>commands.set(name,fn);
      window.GM_setValue = (k,v)=>values.set(k,v);
      window.GM_getValue = (k,d)=>values.get(k) ?? d;
      window.GM_deleteValue = k=>values.delete(k);
      window.GM_xmlhttpRequest = req=>{
        const {onload,onerror,onabort,...opts} = req;
        window.transport(opts).then(onload,onerror);
        return {abort:onabort};
      };
      // Retain a handle for assertions without changing the closed shadow root.
      const attach = Element.prototype.attachShadow;
      Element.prototype.attachShadow = function(init) {
        window.testRoot = attach.call(this,init);
        return window.testRoot;
      };
    });
    await page.addScriptTag({content:script});
    async function click(label) {
      await page.waitForFunction(label=>[...testRoot.querySelectorAll('button')].some(b=>b.textContent === label && !b.disabled && b.getClientRects().length),label);
      const [x,y] = await page.evaluate(label=>{
        const el = [...testRoot.querySelectorAll('button')].find(b=>b.textContent === label);
        const r = el.getBoundingClientRect();
        return [r.left+r.width/2,r.top+r.height/2];
      },label);
      await page.mouse.click(x,y);
    }
    const notice = text=>page.waitForFunction(text=>testRoot.querySelector('[role=status]').textContent.includes(text),text);
    assert.equal(await page.evaluate(()=>testRoot.mode),'closed');
    assert.equal(calls.length,0);
    await click('Bifröst');
    page.once('dialog',d=>d.accept(code));
    await click('Pair');
    await notice('Paired.');
    assert.equal(await page.evaluate(()=>testRoot.querySelector('select').selectedOptions[0].textContent),project);
    assert.equal(await page.evaluate(()=>testRoot.querySelector('select').options[0].textContent),'Global notes · Auto-scan on');
    assert.deepEqual(calls.map(c=>c.action),['pair','projects']);
    await click('Capture chat');
    assert.equal(await page.evaluate(()=>testRoot.querySelector('textarea').value),'User\nStart\n\nAssistant\nReply');
    await page.evaluate(()=>[...testRoot.querySelectorAll('button')].find(b=>b.textContent==='Save privately').click());
    assert.equal(calls.length,2);
    await click('Save privately');
    await notice('Saved privately');
    await click('Continue locally');
    await notice('Continue in the desktop');
    assert.equal(calls.at(-1).text,'User\nStart\n\nAssistant\nReply');
    await page.evaluate(()=>{
      const range = document.createRange();
      range.selectNodeContents(document.querySelector('.markdown'));
      getSelection().removeAllRanges();
      getSelection().addRange(range);
    });
    await click('Selected text');
    await notice('selected passage');
    assert.equal(await page.evaluate(()=>testRoot.querySelector('textarea').value),'Reply');
    page.once('dialog',d=>d.accept());
    await click('Get draft');
    await notice('Inserting');
    await click('Insert into ChatGPT');
    await notice('already contains');
    assert.equal(await page.textContent('#prompt-textarea'),'Existing draft');
    await page.fill('#prompt-textarea','');
    await click('Insert into ChatGPT');
    assert.match(await page.textContent('#prompt-textarea'),/A staged Bifröst draft/);
    assert.equal(await page.evaluate(()=>sent),0);
    await click('Bifröst');
    await notice('Review text');
    await page.evaluate(()=>history.pushState({},'', '/c/another'));
    await page.waitForFunction(()=>testRoot.querySelector('section').hidden);
    refused = true;
    await click('Bifröst');
    await notice('no longer active');
    assert.deepEqual(errors,[]);
    console.log('PASS '+engine.name()+' userscript to loopback API, pairing, capture, selection, continuation, draft review, navigation and disconnection');
  } finally {
    host.stdin.end('stop\n');
    if (browser) await browser.close();
  }
}
(async()=>{await test(chromium);if (!process.env.BIFROST_CHROMIUM) await test(firefox)})()
  .catch(err=>{console.error(err);process.exitCode=1});
