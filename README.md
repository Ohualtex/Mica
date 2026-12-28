# Mica

> **Modular and Extensible Personal Workspace** — *"This is your space."*

Mica is a Windows desktop personal workspace built with **C#**, **Windows Forms**, **DevExpress**, and **Entity Framework Core (SQLite)**. It lets you organize notes, tasks, ideas, and existing files/folders on your computer without being forced into rigid operating-system folder hierarchies or copying your files into a vault.

---

## Core Design Principles

- **Zero-Friction Start:** Mica opens directly into your workspace—no mandatory setup wizard or forced folder structure. You can create a standalone note or link an existing file immediately.
- **Spaces with Single-Parent Nesting & Safe Inheritance:** Organize items into optional hierarchical **Spaces**. Deleting a parent space previews every impact (child spaces, solely owned items, multi-space shared items, semantic links) and lets child spaces survive and inherit a chosen parent location.
- **Non-Copying Physical File Links (`Detached` Recovery):** Linking a file or folder stores a reference rather than duplicating disk data. If a file moves or disappears on disk, your notes, tasks, tags, and relations remain intact and the link surfaces as `Detached` with a one-click **Relink** flow.
- **View ≠ Content (4 Polymorphic Views):** Switch between **Editor View** (resizable `SplitContainerControl` with `Edit`/`Split`/`Preview`/`Focus`, quick Markdown toolbar, syntax-highlighted fenced code blocks, live word/line counter, `700ms` auto-save, and clickable incoming **Backlinks**), **Table View (`GridControl` + live search)** with rounded status/priority pills, **Responsive Kanban Board (`TileView`)** (drag-and-drop status changes, `Tasks Only` filter, 4-column workflow that scales across full-screen monitors), and interactive **Obsidian-Style Relation Graph (`GraphViewControl`)** (full interconnected Space/Item/File topology, degree-scaled glowing nodes, auto-fit layout, floating Legend & Zoom HUD) over the same underlying items without duplicating data.
- **VS Code × Obsidian Bridge:** Link local project folders without copying files, inspect source trees cleanly inside the **Codebase Explorer** (`.git`/`bin`/`obj`/`node_modules`/`screenshot` filtered out), read syntax-highlighted code previews, jump to extracted class/method/enum **Symbol Chips**, launch **VS Code**, create file-linked tasks, connect notes via `[[Wiki-Links]]` + **Backlinks**, and jump anywhere via unified **`Ctrl+K`** (Items, Spaces, Source Files, Symbols).
- **Crystal Charcoal UI, 4-Tab Inspector & Bilingual Support (`EN` / `TR`):** Follows Windows Dark/Light mode (`DWM` synced title bar via `MicaDialogForm`, custom GDI+ `1.75px` `MicaIcons`, `MicaButton`, `MicaTogglePill`, `MicaRoundedBox` with focus rings, `MicaCardPanel`, hover-glow `MicaSplitter`, thin Fluent/Dark scrollbars, and a 4-tab underline Right Inspector for Context, Codebase, AI, and custom-drawn Activity Log) with English/Turkish runtime switching and theme selection in **Settings**, plus a **Load Sample Workspace** quick-start.
- **Portable Exports (`.md` & `.pdf`):** Export individual items or entire Space scopes to formatted Markdown or Unicode A4 PDF reports (`DevExpress PrintingSystem`).
- **BYOK AI Assistant (Bring Your Own Key):** Supports user-supplied API keys for **Google Gemini** (default `gemini-3.5-flash-lite`) or **OpenAI-compatible** endpoints (`Summarize`, `Suggest Tags`, `Dev Plan`, workspace Q&A). Keys are encrypted locally using **Windows DPAPI** (`%LocalAppData%\Mica\secrets.dat`) and never written to SQLite; suggested tags require explicit user confirmation.

---

## Architecture

Mica follows a 4-layer Clean Architecture layout inside `Mica.sln`:

```text
Mica.sln
├── installer/            # Inno Setup script (MicaSetup.iss) for Windows Setup.exe builds
├── src/
│   ├── Mica.Domain/      # Core entities, invariants, custom exceptions, repository & service contracts (0 dependencies)
│   ├── Mica.Data/        # EF Core 11 SQLite DbContext, Fluent API schema, generic/specialized repositories, Unit of Work
│   ├── Mica.Services/    # Space inheritance, item/task lifecycle, file probing, codebase inspector, Markdown port, EN/TR, DPAPI + BYOK AI
│   └── Mica.WinForms/    # DevExpress WinForms desktop shell, Crystal Charcoal controls, 4 polymorphic views, PDF export, Context/Codebase/AI inspector
└── tests/
    └── Mica.Tests/       # xUnit unit and in-memory SQLite relational integration tests
```

### OOP Highlights
- **Abstract Base Classes & Inheritance:** `BaseEntity` (identity, UTC timestamps, soft delete), `AiProviderBase`, `WorkspaceExporterBase`, and `MicaDialogForm` (shared DWM dark/light window chrome inheritance across dialogs).
- **Interfaces & Polymorphism:** `IRepository<T>`, `IUnitOfWork`, `IAiProvider` (`GeminiAiProvider`, `OpenAiCompatibleProvider`), `IWorkspaceExporter` (`MarkdownWorkspaceExporter`, `JsonWorkspaceExporter`), `IWorkspaceView` (`EditorViewControl`, `GridViewControl`, `BoardViewControl`, `GraphViewControl`), `ISecretStore`, `IFileSystemProbe`, `ILocalizationService`.
- **Encapsulation & Custom Exceptions:** Private setters with domain methods (`Space.AssignParent`, `WorkspaceItem.EnableTask`, `FileLink.Relink`) and explicit exceptions (`ValidationException`, `CycleDetectedException`, `DuplicateRelationException`, `EntityNotFoundException`, `AiProviderException`).

---

## Tech Stack

- **Language & Runtime:** C# / .NET 11 (`net11.0`, `net11.0-windows`)
- **UI Framework:** Windows Forms + DevExpress WinForms (`26.1.7`) + DevExpress `PrintingSystem` (PDF export)
- **Database & ORM:** SQLite + Entity Framework Core (`11.0.1`)
- **Testing:** xUnit + SQLite `:memory:` integration tests (`15` passing tests)
- **Packaging & CI:** GitHub Actions (`win-x64` self-contained `.zip`, Inno Setup `Setup.exe`, and `SHA256SUMS.txt`)
- **Secret Storage:** Windows DPAPI (`crypt32.dll` `CryptProtectData` / `CryptUnprotectData`)

---

## Getting Started

### Prerequisites
- Windows 10 / 11
- [.NET 11 SDK](https://dotnet.microsoft.com/) (or Visual Studio 2026)
- DevExpress WinForms (`26.1.7` via NuGet) — for trial/licensed builds without evaluation popups, place your `DevExpress_License.txt` in `%AppData%\DevExpress\`.

### Build & Run Tests
```powershell
dotnet restore
dotnet build
dotnet test
```

### Run the Desktop Application
```powershell
dotnet run --project src/Mica.WinForms/Mica.WinForms.csproj
```

---

## Local Data & Security

All runtime user data is stored locally under `%LocalAppData%\Mica\`:
- `mica.db` — SQLite workspace database (auto-created via `EnsureCreated()` on first launch)
- `settings.json` — Non-sensitive UI preferences (language, theme skin, AI provider/model selection)
- `secrets.dat` — Windows DPAPI-encrypted API keys (`DataProtectionScope` current user)

Never commit API keys, connection strings, or local `.db` files to version control.

---

## Status

Currently at **`v0.5.0`** (Pre-release). The layered architecture, SQLite persistence, Crystal Charcoal WinForms UI (4 polymorphic views with Kanban drag-drop & interactive filtered Graph), Editor productivity & Obsidian Backlinks, Codebase Explorer with clickable symbol jumps + unified `Ctrl+K`, PDF/Markdown export, DPAPI BYOK AI assistant, automated test suite (`15/15`), and GitHub Actions Windows installer/archive releases (`Setup.exe` + `.zip`) are active and verified. Remaining pre-submission milestones include final DevExpress license placement, watermark-free screenshots, and the final project report PDF.
