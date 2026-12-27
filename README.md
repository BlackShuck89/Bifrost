# Bifröst · 0.3.0

Move a ChatGPT conversation into a local model and bring selected work back as a draft. Each project keeps its own notes, decisions and sessions. The Windows app also works without a browser extension.

## Browser setup

1. Back up your current workspace, close the older version and extract **the entire ZIP** to a permanent folder on Windows x64. Keep both executables and the browser folders together. Versions 0.1 through 0.3 use the same workspace.
2. Run `Bifrost.exe`. Click **Browser setup → Yes** to register the native host for your Windows user. Leave the desktop app running. Repeat this step after moving or upgrading the folder.
3. Load the matching companion and pin its toolbar button. These are unsigned development builds.

| Desktop browser | Installation |
| --- | --- |
| Firefox 142+ | Open `about:debugging#/runtime/this-firefox`, choose **Load Temporary Add-on** and select `Firefox/manifest.json`. Repeat after restarting Firefox. |
| Chrome | Open `chrome://extensions`, enable Developer mode, choose **Load unpacked** and select the **Chromium** folder. |
| Microsoft Edge | Open `edge://extensions`, enable Developer mode, choose **Load unpacked** and select **Chromium**. |
| Other Chromium browsers | Try **Load unpacked** with **Chromium**. Native host discovery depends on the browser supporting Chrome or Chromium registry keys. |

For removal, use **Browser setup → No** before deleting the folder, then remove the extension in each browser. Registration uses per-user NativeMessagingHosts entries for Mozilla, Google Chrome, Microsoft Edge and Chromium. It writes manifests under `%LOCALAPPDATA%\\Bifrost\\Browser`. No network port is opened for browser communication. A local named pipe connects the companion host to the desktop app.

## From ChatGPT to local chat

- Wait for the answer to finish on `https://chatgpt.com`. Open **Bifröst Companion**, select a project and click **Capture chat**. For a passage, highlight it before opening the popup and click **Selected text**. You can also paste a transcript and enter a title.
- Review the editable text. **Save privately** keeps it as an entry. **Continue locally** also opens the local chat with that text as context. Review your model before sending a prompt. No inference starts on capture.
- Only text loaded in the current page is available. Earlier messages, attachments, rich formatting and alternate branches may be missing. Large captures are limited to 240,000 characters and 950,000 encoded request bytes. Shorten the preview or use file import if needed.
- An identical private title and body reuse the existing entry. Changed captures are separate snapshots. Finish open desktop dialogs before importing.

## Return to ChatGPT

1. In the desktop app, unlock the destination project for cloud handoffs and approve only the entries to share. **Return to ChatGPT → Stage for browser** makes the selected preview available in memory for one pickup within ten minutes. Keep the project selected. To revoke it, choose **Clear draft**.
2. Open the intended ChatGPT conversation. In the popup choose **Get draft**, review the text, then **Insert into ChatGPT**. Check it in the composer before manually sending. Insertion makes the text available to the website. Existing text is left alone. If insertion fails, copy from the preview before closing the popup.
3. Retrieving consumes the draft. Closing the popup discards its preview. Stage again to retry. Clearing the desktop draft cannot revoke text already picked up.

The extension requests active-tab access, script injection and native messaging. It uses no background capture, persistent browser storage or cookie access. The companion requests project names when opened. Draft text crosses into the extension only on explicit pickup. The desktop bridge works independently of the local model server. If disconnected, check the folder location, rerun **Browser setup → Yes**, and click **Reconnect**. Manual import and copy remain available.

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

- Bifröst sends requests only to 127.0.0.1 and disables HTTP redirects and system proxies. Only use trusted servers. A local service can still log or forward data. Bifröst filters known cloud tags and checks Ollama model metadata for remote hosts before sending conversation text.
- Discovery requests model names. When you click **Send**, the selected server receives the reviewed context, all completed turns in this window and your message. Generated text may repeat sensitive notes. Review it before sharing. The last successful server, port and model selections are remembered per project.
- New projects start locked and new entries start private. Editing text or a title clears its approval. Relocking a project clears all its approvals. A cloud preview includes the destination project name and only selected, approved entries from unlocked projects.
- The local preview, clipboard, manual exports and backups can contain private material. Approval is a filter, not automatic redaction. Check your clipboard sync settings and your destination. Save sensitive files outside synced folders.
- The unencrypted workspace lives in `%LOCALAPPDATA%\Bifrost\workspace.json`. A previous snapshot may remain after edits or deletions. Back up all projects with **Back up**. **Restore** replaces the entire workspace and keeps a pre-restore copy in that directory. If startup fails, close Bifröst, preserve the original file and copy a known good backup or `workspace.json.previous` to `workspace.json`.

## Limits in this preview

ChatGPT import reads text from the active conversation branch. It skips attachments, tool records and alternate branches. Unsupported records may be skipped. Large archives load into memory. Entries are ordered by addition to Bifröst, not by original chat date. Handoff limits count characters, not tokens. Search is in memory. A long conversation can exceed the model context limit. Start a new chat with a shorter excerpt if needed. Chat is text-only. Automatic background synchronization, server authentication and automatic summaries are outside this preview.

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

Distribute both executables and both extension folders from `dist` with this README. Run it on Windows. The core checks also run on Linux. The tests use loopback HTTP fixtures for both protocols. WindowsChecks exercises the WPF chat window against those fixtures. Browser/check.cjs tests popup interactions with Playwright on local fixture pages using simulated extension APIs. See .github/workflows/windows.yml for setup. Use **Bifröst** in branding and `Bifrost` for filenames and identifiers.
