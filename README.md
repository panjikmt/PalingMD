# PalingMD

**A fast, offline Markdown editor with live preview, flowcharts, and a table builder.**

PalingMD is a Windows desktop app for writing and reading Markdown — focused on doing one thing well: open a `.md` file, write in the editor, and see the rendered result live right next to it. No accounts, no cloud, no fuss.

![PalingMD — Markdown editor with live preview and the two-mode toolbar](docs/screenshot.png)

## Key Features

- **Live preview** as you type (WebView2/Edge), with editor and preview scrolling in sync
- **Two editor view modes**: Edit, Split (editor + preview), and Preview — press `Ctrl+Shift+P` to cycle
- **Two toolbar modes** you can switch any time from the **Icon Only | Icon + Text** buttons at the top-right of the toolbar, or with the `Ctrl+Shift+L` shortcut:
  - *Icon + Text*: icon with the feature name underneath; hovering shows a short feature description
  - *Icon Only*: icons only; hovering shows the feature name plus its short description
  - Your chosen mode is remembered between sessions
- **Open files by double-clicking them**: double-clicking a `.md` file in File Explorer opens it straight into PalingMD in Preview mode. Files (including images) can also be drag-and-dropped into the window
- **Multiple tabs** with an unsaved-changes indicator, and `Ctrl+Tab` to switch tabs
- **Full formatting** via toolbar or shortcuts: bold, italic, underline, strikethrough, highlight, inline code, code blocks, headings 1–6, bullet / numbered / task lists, and blockquotes — all of them toggle (press again to remove)
- **Smart inserts**:
  - **Flowchart**: a visual editor that produces Mermaid diagrams (click a Mermaid block again to edit it)
  - **Table builder**: create Markdown tables without memorizing the syntax
  - **Link**: to an external URL or to an anchor/heading in the same document
  - **Image**: insert an image, or embed it as base64 so a single `.md` file stays self-contained
  - **Anchor/bookmark**, horizontal rule, and an automatic **table of contents** (`[TOC]`)
- **Find & replace** (`Ctrl+F`), **word wrap**, and **undo/redo**
- **Standalone HTML export** and **print preview** of the rendered document
- **100% offline** — no accounts, no telemetry, no cloud dependencies

## Installation

The easiest way: download the installer from the [**Releases**](https://github.com/panjikmt/PalingMD/releases/tag/v1.0.0) page — the `PalingMD-1.0.0-x64.msi` file — then double-click it and follow the wizard. The app installs to `C:\Program Files\PalingMD\` (administrator/UAC approval required), with a Start Menu shortcut for all users.

> **Requirements:** Windows 10/11 64-bit. The live preview needs the **Microsoft Edge WebView2** runtime (usually already installed on Windows together with Edge). If it isn't present, the editor keeps working normally and the preview shows a message explaining how to install it.
>
> The MSI is not code-signed, so Windows may show a SmartScreen warning — click **More info → Run anyway** to proceed.

Once installed, PalingMD registers itself as the default handler for `.md` files: double-clicking a Markdown file in File Explorer opens it directly in PalingMD (in Preview mode). The association is cleanly removed again when the app is uninstalled.

## Keyboard Shortcuts

The full list is also available inside the app via the **Help (?)** toolbar button.

| Action | Shortcut |
|---|---|
| New document / open file / save | `Ctrl+N` / `Ctrl+O` / `Ctrl+S` |
| Save as… | `Ctrl+Shift+S` |
| Close tab | `Ctrl+W` |
| Next / previous tab | `Ctrl+Tab` / `Ctrl+Shift+Tab` |
| Print preview / Export HTML | `Ctrl+P` / `Ctrl+E` |
| Bold / Italic / Underline | `Ctrl+B` / `Ctrl+I` / `Ctrl+U` |
| Strikethrough / Highlight / Inline code | `Ctrl+Shift+X` / `Ctrl+Shift+H` / `Ctrl+Shift+C` |
| Code block | `Ctrl+Shift+K` |
| Heading 1…6 / Body text | `Ctrl+1`…`Ctrl+6` / `Ctrl+0` |
| Bullet / numbered / task list | `Ctrl+Shift+U` / `Ctrl+Shift+O` / `Ctrl+Shift+Y` |
| Blockquote | `Ctrl+Shift+Q` |
| Link | `Ctrl+K` |
| Image / embed base64 | `Ctrl+Shift+I` |
| Bookmark / anchor | `Ctrl+Shift+A` |
| Horizontal rule | `Ctrl+Shift+R` |
| Table | `Ctrl+T` |
| Flowchart editor (Mermaid) | `Ctrl+Shift+D` |
| Table of contents | `Ctrl+Shift+M` |
| Find / replace | `Ctrl+F` / `Ctrl+H` |
| Cycle Edit → Split → Preview | `Ctrl+Shift+P` |
| **Toggle toolbar Icon Only / Icon + Text** | **`Ctrl+Shift+L`** |
| Undo / Redo | `Ctrl+Z` / `Ctrl+Y` |

## Building from Source

Requires the **.NET 10 SDK** (the project targets `net10.0-windows`, WPF).

```powershell
# Debug / Release build
dotnet build -c Debug
dotnet build -c Release

# Run the built app
.\bin\Release\net10.0-windows\PalingMD.exe
```

### Publishing a single-file EXE

```powershell
dotnet publish -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -o installer\publish-single
```

This produces a single `PalingMD.exe` (~150 MB, .NET runtime bundled) that runs anywhere without installing anything else besides the WebView2 runtime for the preview.

### Building the MSI installer

The installer is built with the **WiX SDK** (project `installer\PalingMD.wixproj`, wizard dialogs from `WixToolset.UI.wixext`). Just run one script — publishing and the MSI build happen automatically:

```powershell
.\installer\Build-Installer.ps1
# Output: installer\PalingMD-1.0.0-x64.msi
```

The first build needs an internet connection for the NuGet restore (WiX SDK + UI extension). Note that WiX v7 requires acceptance of its OSMF EULA, which is handled via `<AcceptEula>wix7</AcceptEula>` in `PalingMD.wixproj`. See https://wixtoolset.org/osmf/ for details.

## Project Structure

| Path | Contents |
|---|---|
| `MainWindow.xaml` / `.xaml.cs` | Main window: toolbar (including the two Icon Only / Icon + Text modes), editor, tabs, status bar, and all app logic |
| `Dialogs\` | Insert-link/image dialogs, table builder, flowchart editor, input dialog, and the Help/shortcuts window |
| `Resources\Preview\` | HTML/CSS/JS assets for the live preview (embedded and served to WebView2) |
| `Resources\Markdown.xshd` | Markdown syntax highlighting for the editor |
| `FileAssociation.cs` | Registers PalingMD as the default `.md` handler (per-user, no admin needed) |
| `SampleContent.cs` | The welcome document shown when the app starts |
| `installer\` | MSI installer sources: `Product.wxs`, `PalingMD.wixproj`, and `Build-Installer.ps1` |

## Tech Stack

- **C# + WPF** (.NET 10) for the desktop UI
- **AvalonEdit** as the text editor component (syntax highlighting, find/replace)
- **Microsoft Edge WebView2** for the rendered live preview (preview assets are embedded in the app — fully offline)
