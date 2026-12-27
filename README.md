# Bifröst · 0.1.0

Pick up where you left off across AI tools. Bifröst keeps project notes and conversations on your Windows PC and prepares a handoff for the chat you choose.

## First handoff

1. Launch `Bifrost.exe` on Windows x64. Rename **First project** or create a project. Use **Subproject** to group related work.
2. Choose **Import chat** for a ChatGPT export ZIP, conversations JSON, a JSON object with a messages array, Markdown or plain text. You can also paste into **+ Entry**. If the export contains multiple chats, check the ones to import.
3. For a long chat, select a passage and click **Excerpt**. Without a selection this creates a separate note with the last 6,000 characters. The original stays intact.
4. Choose **+ Checkpoint** to record goals, decisions and the next step. Open **Continue locally**, check the entries you need, review the preview and copy or save it. Paste it into your local chat.
5. Back in Bifröst, paste the result into a new entry. To return to ChatGPT, clear **Keep this project local only**, approve the entries you want to share, then choose **Return to ChatGPT**. Review, copy and paste into ChatGPT yourself.

Each project remembers its selected entry. **Global notes** is a starter project. Use **Manage references** to explicitly link its notes or other projects’ entries. Links follow the source entry. Parent projects and subprojects do not automatically inherit each other’s contents. **Search all projects** searches every local project, including private notes.

## What stays private

- No account, API key, model installation or network connection is needed. Bifröst does not read your browser or send messages. Transfers in 0.1 are manual.
- New projects start locked and new entries start private. Editing text or a title clears its approval. Relocking a project clears all its approvals. A cloud preview includes the destination project name and only selected, approved entries from unlocked projects.
- The local preview, clipboard, manual exports and backups can contain private material. Approval is a filter, not automatic redaction. Check your clipboard sync settings and your destination. Save sensitive files outside synced folders.
- The unencrypted workspace lives in `%LOCALAPPDATA%\Bifrost\workspace.json`. A previous snapshot may remain after edits or deletions. Back up all projects with **Back up**. **Restore** replaces the entire workspace and keeps a pre-restore copy in that directory. If startup fails, close Bifröst, preserve the original file and copy a known good backup or `workspace.json.previous` to `workspace.json`.

## Limits in this preview

ChatGPT import reads text from the active conversation branch. It skips attachments, tool records and alternate branches. Unsupported records may be skipped. Large archives load into memory. Entries are ordered by addition to Bifröst, not by original chat date. Handoff limits count characters, not tokens. Search is in memory. There is no automatic synchronization, automatic summarization, browser extension or direct model integration yet.

## Build from source

Install the .NET 10 SDK. Run from the repository root.

```powershell
dotnet run --project Checks -c Release
dotnet publish Desktop -c Release -r win-x64 --self-contained true -o out -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true
```

The portable executable is `out/Bifrost.exe`. Run it on Windows. The core checks also run on Linux. Use **Bifröst** in branding and `Bifrost` for filenames and identifiers.
