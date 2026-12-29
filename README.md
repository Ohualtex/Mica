# Mica

> **Modular and Extensible Personal Workspace** — *"This is your space."*

Mica is a Windows desktop and CLI personal workspace built with **C# / .NET 11**, **Windows Forms**, **DevExpress WinForms (`26.1.7`)**, and **Entity Framework Core (SQLite)**. It lets you organize notes, tasks, codebases, and existing files on your computer without forcing rigid OS folder hierarchies or copying your files into a vault.

---

## Core Design Principles & Highlights (`v2.0.4`)

- **Zero-Friction Start & Session Persistence:** Mica opens directly into your workspace and remembers your exact window bounds/maximized state (with multi-monitor safety), left/right sidebar widths and modes, active view/scope, editor mode (`Edit`/`Split`/`Preview`/`Focus`), and open Note & File tabs across restarts (`session.json`).
- **Spaces with Single-Parent Nesting & Safe Inheritance:** Organize items into optional hierarchical **Spaces**. Deleting a parent space previews every impact (child spaces, solely owned items, multi-space shared items, semantic links) and lets child spaces survive and inherit a chosen parent location.
- **Non-Copying Physical File Links (`Detached` Recovery):** Linking a file or project folder stores a reference rather than duplicating disk data. If a file moves or disappears, your notes, tasks, tags, and relations remain intact and the link surfaces as `Detached` with one-click **Relink**.
- **View ≠ Content (4 Polymorphic Views):** Switch seamlessly between:
  - **Zero-Flicker Editor View** (`SplitContainerControl` with `Edit`/`Split`/`Preview`/`Focus`, 1px hairline divider, debounced RTF preview with `WM_SETREDRAW` scroll preservation, `700ms` silent in-place auto-save, Markdown formatting bar, syntax-highlighted code blocks, `[[Wiki-Links]]`, and clickable incoming **Backlinks**)
  - **Table View** (`GridControl` + live search, pixel scrolling, and rounded status/priority pills)
  - **Kanban Board** (`TileView` 4-column drag-and-drop workflow with custom-drawn anti-aliased rounded cards, elevation shadows, priority accent stripes, `Tasks Only` filter, and empty-click deselection)
  - **Interactive Relation Graph** (`GraphViewControl` with interconnected Space/Item/File topology, screen-space hit-testing, collision-free transparent node labels, focus-only relation labels, pan-safe node selection, **Edit Mode** dot-grid, and persistent coordinates in `graph_layout.json`)
- **VS Code Shell, Segmented Context/Activity & Universal File Viewer:** 48px Activity Bar with Lucide-inspired vector icons (`Crystal Charcoal` Light & Dark themes, full Turkish & English localization), 24px Status Bar, inline **Settings**, left **Codebase** and segmented **Context & Activity** timeline sidebars, symmetrical top tab bar, universal center `FileViewerControl` (source code with clickable Symbol Chips + `Ctrl+S`, images, binary/PDF files), and unified **`Ctrl+K`** Quick Switcher.
- **Modern AI v2 Assistant (BYOK) & 3-Tier Sandbox Security Policy:**
  - VS Code Copilot / Cursor-style multi-turn chat stream with auto-growing composer, active note, workspace tasks, and open code file context.
  - One-click **Summarize**, **Rewrite & Polish**, **Extract Kanban Tasks** (with confirmation drawer creating real SQLite tasks), **Suggest Tags & Links**, **Analyze Open Code File**, and **Copy / Insert into Note / New Note** actions.
  - Supports **Google Gemini** (default `gemini-3.5-flash-lite`) and **OpenAI-compatible** providers; API keys are encrypted locally via **Windows DPAPI** (`%LocalAppData%\Mica\secrets.dat`) and never written to SQLite.
  - Configurable **Security Permission Level** in Settings (`ReadOnly`, `WorkspaceScoped`, `SandboxExport`) enforced by `WorkspaceSandboxGuard` to block unauthorized mutations, path traversal (`..`), and executable/script writes.
- **Sandboxed Mica CLI (`mica.exe`):** Standalone command-line tool (`src/Mica.Cli`) with zero WinForms/DevExpress dependency, sharing the exact same SQLite database, DPAPI secrets, `Mica.Services` layer, and Sandbox security policy.
- **Portable Exports (`.md` & `.pdf`):** Export individual items or entire Space scopes to formatted Markdown or Unicode A4 PDF reports via **DevExpress `PrintingSystem`**.

---

## Architecture

Mica follows a Clean Architecture layout inside `Mica.sln` with both Desktop GUI and CLI entry points sharing the same core layers:

```text
Mica.sln
├── installer/            # Inno Setup script (MicaSetup.iss) for Windows Setup.exe builds
├── src/
│   ├── Mica.Domain/      # Core entities, invariants, enums, custom exceptions, repository & service contracts (0 dependencies)
│   ├── Mica.Data/        # EF Core 11 SQLite DbContext (9 tables), Fluent API schema, repositories, Unit of Work
│   ├── Mica.Services/    # Space inheritance, item/task lifecycle, file probing, codebase inspector, Markdown port, EN/TR, DPAPI, BYOK AI v2, WorkspaceSandboxGuard
│   ├── Mica.WinForms/    # DevExpress WinForms desktop shell, Crystal Charcoal v3.1 icons, 4 polymorphic views, universal FileViewer, AI chat, PDF export
│   └── Mica.Cli/         # Sandboxed command-line interface (mica.exe) sharing SQLite, DPAPI secrets, and Services layer
└── tests/
    └── Mica.Tests/       # xUnit unit, in-memory SQLite relational integration, and Sandbox security tests (18/18 passing)
```

### OOP Highlights
- **Abstract Base Classes & Inheritance:** `BaseEntity` (identity, UTC timestamps, soft delete), `AiProviderBase`, `WorkspaceExporterBase`, and `MicaDialogForm` (shared DWM dark/light window chrome inheritance across dialogs).
- **Interfaces & Polymorphism:** `IRepository<T>`, `IUnitOfWork`, `IAiProvider` (`GeminiAiProvider`, `OpenAiCompatibleProvider`), `IWorkspaceExporter` (`MarkdownWorkspaceExporter`, `JsonWorkspaceExporter`), `IWorkspaceView` (`EditorViewControl`, `GridViewControl`, `BoardViewControl`, `GraphViewControl`), `ISecretStore`, `IFileSystemProbe`, `ILocalizationService`.
- **Encapsulation & Custom Exceptions:** Private setters with domain methods (`Space.AssignParent`, `WorkspaceItem.EnableTask`, `FileLink.Relink`) and explicit exceptions (`ValidationException`, `CycleDetectedException`, `DuplicateRelationException`, `EntityNotFoundException`, `AiProviderException`).

---

## Tech Stack

- **Language & Runtime:** C# / .NET 11 (`net11.0`, `net11.0-windows`)
- **Desktop UI & Reporting:** Windows Forms + DevExpress WinForms (`26.1.7`) + DevExpress `PrintingSystem` (A4 PDF export)
- **Database & ORM:** SQLite + Entity Framework Core (`11.0.1`, 9 relational tables)
- **Testing:** xUnit + SQLite `:memory:` integration & Sandbox security tests (`18/18` passing)
- **Security:** Windows DPAPI (`CryptProtectData` / `CryptUnprotectData`) + `WorkspaceSandboxGuard`
- **Packaging & CI Releases:** Automated GitHub Actions (`windows-latest`) self-contained `win-x64` builds producing Inno Setup `Setup.exe`, portable `win-x64.zip`, and `SHA256SUMS.txt` (including both `Mica.WinForms.exe` and `mica.exe`)

---

## Getting Started

### Option 1: Install via Windows Setup (Recommended)
Download **`Mica-v2.0.4-Setup.exe`** (or portable `Mica-v2.0.4-win-x64.zip`) from the [GitHub Releases](https://github.com/Ohualtex/Mica/releases/latest) page. Both `Mica.WinForms.exe` (Desktop) and `mica.exe` (CLI) are included in a self-contained `win-x64` package.

### Option 2: Build & Run from Source
```powershell
dotnet restore
dotnet build
dotnet test

# Run Desktop GUI
dotnet run --project src/Mica.WinForms/Mica.WinForms.csproj

# Run Sandboxed CLI
dotnet run --project src/Mica.Cli/Mica.Cli.csproj -- status
dotnet run --project src/Mica.Cli/Mica.Cli.csproj -- spaces
dotnet run --project src/Mica.Cli/Mica.Cli.csproj -- list --tasks
dotnet run --project src/Mica.Cli/Mica.Cli.csproj -- ai ask "Summarize my high-priority tasks"
```

---

## Local Data & Security

All runtime user data is stored locally under `%LocalAppData%\Mica\`:
- `mica.db` — SQLite workspace database (auto-created via `EnsureCreated()` on first launch)
- `settings.json` — Non-sensitive preferences (language, theme, AI provider/model, Sandbox permission level)
- `session.json` — Window bounds, sidebar layout, active view/scope, editor mode, and open tabs
- `graph_layout.json` — Saved custom node coordinates from Graph Edit Mode
- `secrets.dat` — Windows DPAPI-encrypted API keys (`DataProtectionScope` current user)
- `Sandbox/` — Isolated output directory for `SandboxExport` CLI/AI exports

Never commit API keys, connection strings, or local `.db` files to version control.

---

## Status

Currently at **`v2.0.4`** (Stable). All core desktop modules, 4 polymorphic views (zero-flicker Editor, Table, custom-drawn Kanban Board, interactive Relation Graph), segmented Context & Activity timeline, universal `FileViewerControl`, AI v2 multi-turn assistant with Kanban task extraction and code analysis, 3-tier Sandbox security policy, full session persistence, standalone `mica` CLI, automated test suite (`18/18`), and CI-built self-contained Windows `Setup.exe` + `.zip` releases are complete and verified.
