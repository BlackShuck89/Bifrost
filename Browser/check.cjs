// Run after build.mjs. Browser APIs and the ChatGPT page are isolated fixtures.
const { chromium,firefox }=require('playwright');
const assert=require('node:assert/strict');
const fs=require('node:fs');
const path=require('node:path');
async function test(engine,target) {
  const root=path.resolve(__dirname,'../dist',target);
  const manifest=JSON.parse(fs.readFileSync(path.join(root,'manifest.json')));
  assert.deepEqual(manifest.permissions,['activeTab','scripting','nativeMessaging']);
  const browser=await engine.launch(process.env.BIFROST_CHROMIUM && engine===chromium
    ? {executablePath:process.env.BIFROST_CHROMIUM,args:['--disable-gpu']} : {});
  try {
    const page=await browser.newPage();
    page.setDefaultTimeout(5000);
    await page.route('**/*',route=>route.fulfill({contentType:'text/html',body:`
      <title>Bifröst test</title>
      <div data-message-author-role="user"><div class="whitespace-pre-wrap">Start</div></div>
      <div hidden data-message-author-role="assistant">hidden</div>
      <div data-message-author-role="assistant"><div class="markdown">Reply</div><button>Copy</button></div>
      <div data-message-author-role="tool">ignored</div>
      <div id="prompt-textarea" contenteditable="true">Existing draft</div>
      <button id="submit">submit</button>
    `}));
    await page.goto('https://chatgpt.com/c/example');
    await page.evaluate(()=>{window.sent=0; document.querySelector('#submit').onclick=()=>window.sent++});
    const popup=await browser.newPage();
    popup.on("pageerror",console.error);popup.on("console",x=>console.log(x.text()));
    popup.setDefaultTimeout(5000);
    await popup.exposeFunction('execute',async args=>page.evaluate(args=>bifrostPage(...args),args));
    await page.addScriptTag({path:path.join(root,'page.js')});
    await popup.addInitScript((firefox)=>{
      window.requests=[];
      window.mockUrl='https://chatgpt.com/c/example';
      const api={
        runtime:{sendNativeMessage:async (host,msg)=>{
          requests.push(msg);
          if(msg.action==='projects') return {projects:[{id:'a',name:'One'},{id:'b',name:'Two',automatic:true}],active:'b'};
          if(msg.action==='draft') return {text:'Reviewed draft'};
          return {saved:true,added:true};
        }},
        tabs:{query:async()=>[{id:7,url:mockUrl}]},
        scripting:{executeScript:async ({args})=>[{result:await window.execute(args)}]}
      };
      if(firefox) window.browser=api;
      else Object.assign(window.chrome ??= {},api);
    },target==='Firefox');
    await popup.goto('file://'+path.join(root,'popup.html').replaceAll('\\','/'));
    await popup.waitForFunction(()=>document.querySelector('#badge').textContent==='Connected');
    assert.equal(await popup.inputValue('#projects'),'b');
    assert.equal(await popup.textContent('#projects option:checked'),'Two · Auto-scan on');
    await popup.click('#capture');
    await popup.waitForFunction(()=>document.querySelector('#preview').value.includes('Reply'));
    assert.equal(await popup.inputValue('#preview'),'User\nStart\n\nAssistant\nReply');
    assert.equal(await popup.evaluate(()=>requests.length),1);
    await popup.click('#save');
    await popup.click('#continue');
    assert.deepEqual(await popup.evaluate(()=>requests.slice(1).map(m=>[m.action,m.project])),[['save','b'],['continue','b']]);
    await popup.click('#draft');
    await popup.click('#insert');
    await popup.waitForFunction(()=>document.querySelector('#status').textContent.includes('already'));
    assert.equal(await page.textContent('#prompt-textarea'),'Existing draft');
    await page.fill('#prompt-textarea','');
    await popup.evaluate(()=>window.mockUrl='https://chatgpt.com/c/different');
    await popup.click('#insert');
    await popup.waitForFunction(()=>document.querySelector('#status').textContent.includes('changed'));
    assert.equal(await page.textContent('#prompt-textarea'),'');
    await popup.evaluate(()=>window.mockUrl='https://chatgpt.com/c/example');
    await popup.click('#insert');
    await popup.waitForFunction(()=>document.querySelector('#status').textContent.includes('inserted'));
    assert.equal(await page.textContent('#prompt-textarea'),'Reviewed draft');
    assert.equal(await page.evaluate(()=>sent),0);
    await page.goto('https://example.org/');
    await page.addScriptTag({path:path.join(root,'page.js')});
    assert.ok(await page.evaluate(()=>bifrostPage('capture',location.href).error));
    console.log('PASS '+target+' popup, capture, project selection, draft safeguards and site restriction');
  } finally { await browser.close(); }
}
(async()=>{await test(chromium,'Chromium');if(!process.env.BIFROST_CHROMIUM)await test(firefox,'Firefox')})()
  .catch(e=>{console.error(e);process.exitCode=1});
