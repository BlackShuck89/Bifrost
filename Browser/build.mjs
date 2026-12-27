import {readFileSync,writeFileSync,mkdirSync,cpSync} from 'node:fs';
import {createHash} from 'node:crypto';
import {resolve,dirname} from 'node:path';
import {fileURLToPath} from 'node:url';
const root = dirname(fileURLToPath(import.meta.url));
const ids = JSON.parse(readFileSync(resolve(root,'identity.json')));
const keyId = createHash('sha256').update(Buffer.from(ids.key,'base64')).digest('hex').slice(0,32)
  .replace(/./g, c => 'abcdefghijklmnop'[parseInt(c,16)]);
if (keyId !== ids.chromium) throw Error('Unexpected Chromium ID');
const protocol = readFileSync(resolve(root,'../Core/NativeProtocol.cs'),'utf8');
for (const id of [ids.firefox,ids.chromium,ids.host]) if (!protocol.includes(id)) throw Error('Native host ID mismatch');
for (const target of ['Chromium','Firefox']) {
  const dir = resolve(root,'../dist',target);
  mkdirSync(dir,{recursive:true});
  cpSync(resolve(root,'shared'),dir,{recursive:true});
  const manifest = {
    manifest_version:3, version:'0.3.1', name:'Bifröst Companion',
    description:'Review a ChatGPT conversation in the active tab, save it privately in Bifröst or insert an approved draft.',
    permissions:['activeTab','scripting','nativeMessaging'],
    action:{default_title:'Bifröst',default_popup:'popup.html'},
    ...(target === 'Firefox' ? {browser_specific_settings:{gecko:{
      id:ids.firefox,strict_min_version:'142.0',data_collection_permissions:{required:['none']}
    }}} : {key:ids.key})
  };
  writeFileSync(resolve(dir,'manifest.json'),JSON.stringify(manifest,null,2)+'\n');
}

const script = readFileSync(resolve(root,'../Bifrost.user.js'),'utf8').replaceAll('\r\n','\n');
const adapter = readFileSync(resolve(root,'shared/page.js'),'utf8').replaceAll('\r\n','\n');
if (!script.includes(adapter)) throw Error('Sync the userscript page adapter with Browser/shared/page.js');
writeFileSync(resolve(root,'../dist/Bifrost.user.js'),script);
