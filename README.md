# Bifröst · 0.4.0

Move a ChatGPT conversation into a local model and bring selected work back as a draft. Each project keeps its own notes, decisions and sessions. Use a local model to turn conversations into editable, source-linked memories. The Windows app works on its own or with the Tampermonkey userscript.

## Quick start · Windows x64

1. In your previous version, use **Back up** and close Bifröst. Extract the ZIP and run `Bifrost.exe`. Bifröst 0.4 opens the existing 0.1–0.3.1 workspace with automatic scans off. Older apps may discard new metadata when saving. Keep a separate backup before downgrading. If you already paired your browser, update the userscript and keep your existing pairing.
2. Install [Tampermonkey](https://www.tampermonkey.net/) in Firefox, Chrome or Edge. In a Chromium browser, enable **Allow User Scripts** in the extension settings if requested.
3. [Install Bifrost.user.js from GitHub](https://raw.githubusercontent.com/BlackShuck89/Bifrost/main/Bifrost.user.js). Alternatively, import the bundled file from the Tampermonkey dashboard. The script declares GitHub update URLs. The manager controls update timing and permissions.
4. In Bifröst, choose **Userscript setup → New pairing code**. Keep this window open. On [ChatGPT](https://chatgpt.com/), reload the tab and click **Bifröst → Pair**. Enter the code in the browser prompt and allow the request to 127.0.0.1. Only enter a code you requested in the desktop app.
5. When the desktop app lists your browser, click **Done**. Keep Bifröst running. Repeat with a new code for each browser profile. The old Bifröst extension and native host are optional.

## New in 0.4 · Memory inbox

1. Start Ollama or llama.cpp with a local chat model that supports structured JSON. Select a project and open **Memory inbox**. Pick the server, port and model. Use **Refresh models** after changing the port. These settings are independent of your chat model.
2. Choose an entry and click **Scan entry** to try it. **Scan unprocessed** includes older notes, imports, excerpts and failed scans in this project. It skips linked notes and memories you have already kept. Both actions also save the displayed settings.
3. Compare each suggestion with its source passage. Edit the text and category as needed. Choose **Keep privately** or **Dismiss**. A revision creates a new entry. It never replaces an earlier decision. Use **Open source** for the full entry or **View source** from a saved memory.
4. To scan future imports, new browser captures and completed local chats, check the automatic scan option and click **Save settings**. Repeat for each project you want to include. The browser project picker shows **Auto-scan on** as of its last refresh. Chat transcripts enter the queue when you close the chat. Notes you type by hand require a manual scan.
5. In **Continue locally** or **Return to ChatGPT**, use **Toggle saved memories** to select or clear eligible memories from this project. Review the full selection, including any preselected transcript. Each kept memory needs separate cloud approval. The handoff includes its title and text. Source passages and model details stay in the workspace unless you include them yourself.

### What gets processed

Bifröst recognizes the User/Assistant headers in its browser captures and ChatGPT imports, and the speaker headings in its local chat transcripts. For these formats it scans the user turns. Plain text, selections and unfamiliar formats are scanned as written, including any assistant replies. Heading detection can be fooled by quoted transcripts or headings inside messages. When an answer contains a detail you want to retain, capture the passage separately.

Each scan sends text, including private content, to the chosen loopback server. Use a trusted local server. There is no automatic secret removal. The model receives overlapping chunks of up to 6,000 characters and can propose up to 12 items per chunk. It labels them **Fact**, **Decision**, **Revision**, **Task** or **Question**. Bifröst retrieves each numbered passage from the source itself. A real passage does not guarantee a correct interpretation. Check for unsupported claims, missing context, outdated decisions or sensitive details. Similar wording can still yield duplicates. Pending items stay outside search and handoffs.

Scans run one at a time and continue when you close the inbox. **Stop scans** cancels the active and waiting scans for this project. Closing Bifröst drops unfinished work. Use **Scan unprocessed** to catch up. If a scan fails, select its entry to see the error. Check the server and model, increase the model context size, or scan a shorter excerpt. An interrupted scan adds no partial suggestions.

Editing source text clears its pending suggestions and review history. Kept memories retain the original quote. Deleting the source removes the attached quote and link from the active workspace while keeping the saved memory itself. Backups include the inbox, quotes and model preferences. Restoring a backup turns automatic scans off.

## Continue a conversation

- **From ChatGPT** — Open Bifröst on the right edge of the page. Check the destination project and choose **Capture chat**, or highlight a passage and choose **Selected text**. You can also type a title and paste your own text. Review it and choose **Save privately** or **Continue locally**. The latter opens local chat with the capture as context. Chat generation begins when you send a prompt. Projects with automatic scans enabled also process new captures, after you close the chat if you chose **Continue locally**.
- **Back to ChatGPT** — In the desktop app, unlock the project for cloud handoffs. Approve the entries you want to share. Choose **Return to ChatGPT → Stage for browser** and keep the same project selected. In the intended chat, open Bifröst and click **Get draft**. Check the preview, then choose **Insert into ChatGPT**. Insertion exposes the text to the site. You send it yourself.
- A staged draft is available for one pickup within ten minutes. **Clear draft** cancels a pending pickup. It cannot recall a copy already retrieved. If the composer already contains text, the userscript leaves it alone. Copy manually if insertion fails. Closing the panel or navigating away clears its preview.
- Capture reads only text currently loaded in the page. Earlier messages, attachments, formatting and alternate branches may be missing. Captures are limited to 240,000 characters and 950,000 encoded request bytes. Use a shorter excerpt or import the export file for longer conversations. Matching private entries with the same title and text are reused.
- Use Tampermonkey’s menu to open the panel, hide or restore the floating button, or forget the browser. If the connection fails, check that Bifröst is running and that no other program is using port 47381, then select **Reconnect**. Close any desktop dialogs before saving.

## Pairing and privacy

The userscript runs on the top-level chatgpt.com page. It does not capture in the background or use ChatGPT cookies. The panel requests project names and automatic scan flags when opened after pairing. A paired client can list project names, save new private text, start a local chat from that text and retrieve a handoff you stage. It cannot query arbitrary note bodies. All paired browsers and the optional legacy companion share a single staged handoff. Only pair trusted profiles on a trusted PC.

The userscript connection is off by default. Generating a code starts an HTTP listener on `127.0.0.1:47381` only. The code expires after three minutes, five failed attempts, a successful exchange or closing setup. Paired browsers reconnect across restarts. Tampermonkey stores a credential in its script storage. The desktop stores a verifier, label and pairing date under `%LOCALAPPDATA%\Bifrost\userscript-browsers.json`, separate from project backups. Keep script storage and any exports of it private. This local connection assumes you trust software on your PC.

In **Userscript setup**, select a browser to revoke it, or choose **Disable and revoke all**. To uninstall, revoke first and remove the script in Tampermonkey. Removing the script alone leaves the desktop registration in place. The legacy extension is controlled separately.

## Optional legacy extension

Use this only if you prefer the v0.3 toolbar popup. Keep both executables and the two browser folders together. Click **Extension setup → Yes** and load the browser package below. Repeat registration if you move the app. To remove an old v0.3 registration when switching to the userscript, click **Extension setup → No** and remove the old add-on in each browser.

| Desktop browser | Installation |
| --- | --- |
| Firefox 142+ | Open `about:debugging#/runtime/this-firefox`, choose **Load Temporary Add-on** and select `Firefox/manifest.json`. Repeat after restarting Firefox. |
| Chrome or Edge | Open `chrome://extensions` or `edge://extensions`, enable Developer mode, choose **Load unpacked** and select the **Chromium** folder. |

The legacy companion uses per-user NativeMessagingHosts entries and a local Windows named pipe. It uses no HTTP port. It is independent of the userscript. You only need one integration.

## Local chat

Start a local model server separately. Bifröst does not install models or launch servers.

| Server | Default address | Getting ready |
| --- | --- | --- |
| Ollama | 127.0.0.1 port 11434 | Start the Ollama app with a local chat model installed. |
| llama.cpp | 127.0.0.1 port 8080 | Run `llama-server.exe -m "C:\Models\model.gguf" --host 127.0.0.1 --port 8080` with your own chat model path. |

Use **Blank chat** to test a connection without project notes. Pick a server. Bifröst lists its models automatically. For another port, enter it and click **Refresh models**. If discovery fails, verify that the server is running and allows local requests without an API key.

## First handoff

1. Launch `Bifrost.exe` on Windows x64. Rename **First project** or create a project. Use **Subproject** to group related work.
2. Choose **Import chat** for a ChatGPT export ZIP, conversations JSON, a JSON object with a messages array, Markdown or plain text. You can also paste into **+ Entry**. If the export contains multiple chats, check the ones to import.
3. For a long chat, select a passage and click **Excerpt**. Without a selection this creates a separate note with the last 6,000 characters. The original stays intact.
4. Choose **+ Checkpoint** to record goals, decisions and the next step. Open **Continue locally**, check the entries you need and review the preview. Select **Open local chat** or copy the handoff for another app.
5. Check the server and model. Type a message and press **Ctrl+Enter**. Responses stream into the window. Change models between turns to continue with the same history. **Stop** leaves the draft available to retry. Incomplete responses are excluded from saved history.
6. Close the chat to review the private transcript. Each completed turn is saved as part of one new entry for that session. The original project notes remain separate. To continue later, select the transcript and any relevant notes in **Continue locally**.
7. To return to ChatGPT, clear **Keep this project local only**, approve the entries you want to share, then choose **Return to ChatGPT**. Review, copy and paste into ChatGPT yourself. Use **Excerpt** first to share just a passage.

Each project remembers its selected entry. **Global notes** is a starter project. Use **Manage references** to explicitly link its notes or other projects’ entries. Links follow the source entry. Parent projects and subprojects do not automatically inherit each other’s contents. **Search all projects** searches every local project, including private notes.

## What stays private

- The desktop model client sends requests only to 127.0.0.1 and disables HTTP redirects and system proxies. Only use trusted servers. A local service can still log or forward data. Bifröst filters known cloud tags and checks Ollama model metadata for remote hosts before sending conversation text.
- Discovery requests model names. When you click **Send**, the selected server receives the reviewed context, all completed turns in this window and your message. Generated text may repeat sensitive notes. Review it before sharing. The last successful server, port and model selections are remembered per project.
- New projects start locked and new entries start private. Editing text or a title clears its approval. Relocking a project clears all its approvals. A cloud preview includes the destination project name and only selected, approved entries from unlocked projects.
- The local preview, clipboard, manual exports and backups can contain private material. Approval does not redact text. Check your clipboard sync settings and your destination. Save sensitive files outside synced folders.
- The unencrypted workspace lives in `%LOCALAPPDATA%\Bifrost\workspace.json`. A previous snapshot may remain after edits or deletions. Back up all projects with **Back up**. **Restore** replaces the entire workspace and keeps a pre-restore copy in that directory. If startup fails, close Bifröst, preserve the original file and copy a known good backup or `workspace.json.previous` to `workspace.json`.

## Limits in this preview

ChatGPT import reads text from the active conversation branch. It skips attachments, tool records and alternate branches. Unsupported records may be skipped. Large archives load into memory. Entries are ordered by addition to Bifröst, not by original chat date. Handoff limits count characters, not tokens. Search is in memory. A long conversation can exceed the model context limit. Start a new chat with a shorter excerpt if needed. Chat is text-only. Automatic background synchronization, model server authentication and automatic summaries are outside this preview.

## Build from source

Install the .NET 10 SDK and Node.js 24. Run from the repository root.

```powershell
node Browser/build.mjs
dotnet publish Host -c Release -r win-x64 --self-contained true -o dist -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true
dotnet run --project Checks -c Release
$env:BIFROST_TEST_HOST = (Resolve-Path ./dist/BifrostHost.exe).Path
dotnet run --project WindowsChecks -c Release  # Windows only
dotnet publish Desktop -c Release -r win-x64 --self-contained true -o dist -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true
```

Distribute `dist/Bifrost.exe` and `dist/Bifrost.user.js` with this README. For the optional extension, also include `BifrostHost.exe` and both browser folders. The core checks also run on Linux. The tests use loopback HTTP fixtures for both protocols. WindowsChecks exercises the WPF chat and memory review windows against those fixtures. For an optional live test with fictional data, run `dotnet run --project Checks -c Release -- --live-extraction LlamaCpp 8080 model-name` using your model ID, or substitute `Ollama 11434 model-name`. Browser/check.cjs tests popup interactions with Playwright on local fixture pages using simulated extension APIs. Browser/check-userscript.cjs exercises the userscript against the actual local HTTP endpoint with a temporary workspace, a simulated Tampermonkey API and sample chat pages. See .github/workflows/windows.yml for setup. Use **Bifröst** in branding and `Bifrost` for filenames and identifiers.
