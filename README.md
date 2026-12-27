# Bifröst · 0.2.0

Pick up where you left off across AI tools. Bifröst keeps project notes and conversations on your Windows PC and prepares a handoff for the chat you choose.

## Local chat in 0.2

Extract the ZIP and run `Bifrost.exe`. Close v0.1 before upgrading. Both versions use the same workspace. Use **Back up** before changing versions. Existing projects and approvals carry over.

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

ChatGPT import reads text from the active conversation branch. It skips attachments, tool records and alternate branches. Unsupported records may be skipped. Large archives load into memory. Entries are ordered by addition to Bifröst, not by original chat date. Handoff limits count characters, not tokens. Search is in memory. A long conversation can exceed the model context limit. Start a new chat with a shorter excerpt if needed. Chat is text-only. Browser capture, automatic synchronization, server authentication and automatic summaries are outside this preview.

## Build from source

Install the .NET 10 SDK. Run from the repository root.

```powershell
dotnet run --project Checks -c Release
dotnet run --project WindowsChecks -c Release  # Windows only
dotnet publish Desktop -c Release -r win-x64 --self-contained true -o out -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true
```

The portable executable is `out/Bifrost.exe`. Run it on Windows. The core checks also run on Linux. The tests use loopback HTTP fixtures for both protocols. WindowsChecks exercises the WPF chat window against those fixtures. Use **Bifröst** in branding and `Bifrost` for filenames and identifiers.
