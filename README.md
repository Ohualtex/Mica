# Mica

> **Modular and Extensible Personal Workspace** — *"This is your space."*

Mica is a Windows desktop personal workspace built with **C#**, **Windows Forms**, **DevExpress**, and **Entity Framework Core (SQLite)**. It lets you organize notes, tasks, ideas, and existing files/folders on your computer without being forced into rigid operating-system folder hierarchies or copying your files into a vault.

---

## Core Design Principles

- **Zero-Friction Start:** Mica opens directly into your workspace—no mandatory setup wizard or forced folder structure. You can create a standalone note or link an existing file immediately.
- **Spaces with Single-Parent Nesting & Safe Inheritance:** Organize items into optional hierarchical **Spaces**. Deleting a parent space previews every impact (child spaces, solely owned items, multi-space shared items, semantic links) and lets child spaces survive and inherit a chosen parent location.
- **Non-Copying Physical File Links (`Detached` Recovery):** Linking a file or folder stores a reference rather than duplicating disk data. If a file moves or disappears on disk, your notes, tasks, tags, and relations remain intact and the link surfaces as `Detached` with a one-click **Relink** flow.
- **View ≠ Content:** Switch between **Editor View**, **Table View (`GridControl`)**, and **Task Board (`TileView`)** over the same underlying items without duplicating data.
- **BYOK AI Assistant (Bring Your Own Key):** Supports user-supplied API keys for **Google Gemini** or **OpenAI-compatible** endpoints. Keys are encrypted locally using **Windows DPAPI** (`%LocalAppData%\Mica\secrets.dat`) and are never committed or written to the SQLite database. AI suggestions (such as tags) require explicit user approval before persistence.
- **Bilingual UI (`EN` / `TR`):** Defaults to English with instant runtime switching to Turkish from Settings.

---

## Architecture

Mica follows a 4-layer Clean Architecture layout inside `Mica.sln`:

```text
Mica.sln
├── src/
│   ├── Mica.Domain/      # Core entities, invariants, custom exceptions, repository & service contracts (0 dependencies)
│   ├── Mica.Data/        # EF Core 11 SQLite DbContext, Fluent API schema, generic/specialized repositories, Unit of Work
│   ├── Mica.Services/    # Space inheritance, item/task lifecycle, file probing, Markdown port, EN/TR localization, DPAPI + BYOK AI
│   └── Mica.WinForms/    # DevExpress WinForms desktop shell, polymorphic views, dialogs, Context & AI inspector
└── tests/
    └── Mica.Tests/       # xUnit unit and in-memory SQLite relational integration tests
```

### OOP Highlights
- **Abstract Base Classes & Inheritance:** `BaseEntity` (identity, UTC timestamps, soft delete), `AiProviderBase`, `WorkspaceExporterBase`.
- **Interfaces & Polymorphism:** `IRepository<T>`, `IUnitOfWork`, `IAiProvider` (`GeminiAiProvider`, `OpenAiCompatibleProvider`), `IWorkspaceExporter` (`MarkdownWorkspaceExporter`, `JsonWorkspaceExporter`), `IWorkspaceView` (`EditorViewControl`, `GridViewControl`, `BoardViewControl`), `ISecretStore`, `IFileSystemProbe`, `ILocalizationService`.
- **Encapsulation & Custom Exceptions:** Private setters with domain methods (`Space.AssignParent`, `WorkspaceItem.EnableTask`, `FileLink.Relink`) and explicit exceptions (`ValidationException`, `CycleDetectedException`, `DuplicateRelationException`, `EntityNotFoundException`, `AiProviderException`).

---

## Tech Stack

- **Language & Runtime:** C# / .NET 11 (`net11.0`, `net11.0-windows`)
- **UI Framework:** Windows Forms + DevExpress WinForms (`26.1.7`)
- **Database & ORM:** SQLite + Entity Framework Core (`11.0.1`)
- **Testing:** xUnit + SQLite `:memory:` integration tests (`11` passing tests)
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

## Status & Ongoing Roadmap

The core domain, SQLite data layer, service layer, automated test suite, and initial DevExpress WinForms shell are functional. Active next steps include:
- Major UI/UX visual overhaul (Fluent/modern layout, cleaner typography, spacing, icons, and refined Markdown/inspector experience)
- Richer Space semantic graphs and drag-and-drop organization
- Course report documentation & live demo polish
