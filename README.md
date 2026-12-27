# Bifröst

**Pick up where you left off, across AI tools.**

Bifröst is a planned Windows desktop app for moving work between ChatGPT and local language models. Each project keeps its own conversations, decisions, and unfinished tasks.

## First milestone · v0.1

The first test is a round trip between two tools without losing track of the work.

1. Choose a project and import a conversation.
2. Preview a handoff containing the current goal, relevant decisions, recent messages, and next step.
3. Copy it into a local model and continue working.
4. Bring the new decisions back into Bifröst and review what to share with ChatGPT.

Switching projects should restore the last session for each one. Shared references should be opt-in, and local-only material should stay out of cloud handoffs.

## Development status

Planning stage. No executable is available yet. The proposed stack is C# and WPF, with Markdown and JSON for portable project data and SQLite for search.

Use **Bifröst** in the interface and documentation and `Bifrost` for code identifiers and filenames.
