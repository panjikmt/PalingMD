# PalingMD

**Editor Markdown offline yang cepat, dengan live preview, flowchart, dan table builder.**

PalingMD adalah aplikasi desktop Windows untuk menulis dan membaca Markdown — fokus ke satu hal dan dikerjakan dengan benar: buka file `.md`, tulis di editor, lihat hasilnya ter-render secara langsung di sampingnya. Tanpa akun, tanpa cloud, tanpa ribet.

![PalingMD — editor Markdown dengan live preview dan toolbar dua mode](docs/screenshot.png)

## Fitur Utama

- **Live preview** saat mengetik (WebView2/Edge), dengan scroll editor dan preview yang tersinkron
- **Dua mode tampilan editor**: Edit, Split (editor + preview), dan Preview — `Ctrl+Shift+P` untuk berganti
- **Toolbar dua mode** yang bisa diganti kapan saja dari tombol **Icon Only | Icon + Text** di kanan atas, atau shortcut `Ctrl+Shift+L`:
  - *Icon + Text*: ikon dengan nama fitur di bawahnya; hover menampilkan deskripsi singkat fitur
  - *Icon Only*: hanya ikon; hover menampilkan nama fitur + deskripsi singkatnya
  - Pilihan mode diingat antar sesi
- **Buka file secepat double-click**: double-click file `.md` di File Explorer membuka langsung di PalingMD dalam mode Preview. File juga bisa di-drag & drop ke jendela (termasuk file gambar)
- **Multi-tab** dengan indikator perubahan yang belum disimpan, `Ctrl+Tab` untuk berpindah tab
- **Formatting lengkap** lewat toolbar atau shortcut: bold, italic, underline, strikethrough, highlight, inline code, code block, heading 1–6, bullet / numbered / task list, dan blockquote — semuanya toggle (tekan lagi untuk melepas)
- **Insert cerdas**:
  - **Flowchart**: editor visual yang menghasilkan diagram Mermaid (klik lagi pada blok Mermaid untuk mengeditnya)
  - **Table builder**: buat tabel Markdown tanpa menghafal sintaksnya
  - **Link**: ke URL eksternal atau ke anchor/heading dalam dokumen yang sama
  - **Image**: sisipkan gambar, atau embed sebagai base64 agar satu file `.md` mandiri
  - **Anchor/bookmark**, horizontal rule, dan **table of contents** otomatis (`[TOC]`)
- **Find & replace** (`Ctrl+F`), **word wrap**, dan **undo/redo**
- **Export HTML** mandiri dan **print preview** dari hasil render
- **100% offline** — tidak ada telemetri, tidak ada ketergantungan cloud

## Instalasi

Cara termudah: unduh installer dari halaman [**Releases**](https://github.com/panjikmt/PalingMD/releases/tag/v1.0.0) — file `PalingMD-1.0.0-x64.msi` — lalu double-click dan ikuti wizard-nya. Aplikasi terpasang di `C:\Program Files\PalingMD\` (butuh persetujuan UAC/admin), dengan shortcut di Start Menu untuk semua user.

> **Persyaratan:** Windows 10/11 64-bit. Fitur live preview membutuhkan runtime **Microsoft Edge WebView2** (biasanya sudah terinstall di Windows bersama Edge). Bila belum ada, editor tetap berfungsi penuh dan preview menampilkan pesan untuk memasangnya.
>
> MSI belum di-code-signing, sehingga Windows mungkin menampilkan peringatan SmartScreen — klik **More info → Run anyway** untuk melanjutkan.

Setelah terinstall, PalingMD otomatis menjadi handler default file `.md`: double-click file Markdown di File Explorer membukanya langsung di PalingMD (dalam mode Preview). Asosiasi ini dibersihkan kembali dengan benar saat aplikasi di-uninstall.

## Shortcut Keyboard

Daftar lengkap juga tersedia di dalam aplikasi melalui tombol **Help (?)** di toolbar.

| Aksi | Shortcut |
|---|---|
| Dokumen baru / buka file / simpan | `Ctrl+N` / `Ctrl+O` / `Ctrl+S` |
| Simpan sebagai… | `Ctrl+Shift+S` |
| Tutup tab | `Ctrl+W` |
| Tab berikutnya / sebelumnya | `Ctrl+Tab` / `Ctrl+Shift+Tab` |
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
| Tabel | `Ctrl+T` |
| Flowchart editor (Mermaid) | `Ctrl+Shift+D` |
| Table of contents | `Ctrl+Shift+M` |
| Find / replace | `Ctrl+F` / `Ctrl+H` |
| Cycle Edit → Split → Preview | `Ctrl+Shift+P` |
| **Toggle toolbar Icon Only / Icon + Text** | **`Ctrl+Shift+L`** |
| Undo / Redo | `Ctrl+Z` / `Ctrl+Y` |

## Build dari Source

Butuh **.NET 10 SDK** ( proyek menargetkan `net10.0-windows`, WPF).

```powershell
# Build Debug / Release
dotnet build -c Debug
dotnet build -c Release

# Jalankan hasil build
.\bin\Release\net10.0-windows\PalingMD.exe
```

### Publish single-file EXE

```powershell
dotnet publish -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -o installer\publish-single
```

Hasilnya satu file `PalingMD.exe` (±150 MB, .NET runtime ikut terbawa) yang bisa langsung dijalankan tanpa instalasi apa pun selain WebView2 runtime untuk preview.

### Build installer MSI

Installer dibangun dengan **WiX SDK** (project `installer\PalingMD.wixproj`, dialog wizard dari `WixToolset.UI.wixext`). Cukup jalankan satu skrip — publish dan build MSI dilakukan otomatis:

```powershell
.\installer\Build-Installer.ps1
# Hasil: installer\PalingMD-1.0.0-x64.msi
```

Build pertama membutuhkan koneksi internet untuk NuGet restore (WiX SDK + UI extension). Catatan: WiX v7 mensyaratkan penerimaan OSMF EULA, yang sudah diatur lewat `<AcceptEula>wix7</AcceptEula>` di dalam `PalingMD.wixproj`. Lihat https://wixtoolset.org/osmf/ untuk detailnya.

## Struktur Proyek

| Path | Isi |
|---|---|
| `MainWindow.xaml` / `.xaml.cs` | Jendela utama: toolbar (termasuk dua mode Icon Only / Icon + Text), editor, tab, status bar, dan seluruh logika aplikasi |
| `Dialogs\` | Dialog insert link/gambar, table builder, flowchart editor, input, dan jendela Help/shortcut |
| `Resources\Preview\` | Aset HTML/CSS/JS untuk live preview (di-embed dan disajikan ke WebView2) |
| `Resources\Markdown.xshd` | Syntax highlighting Markdown untuk editor |
| `FileAssociation.cs` | Mendaftarkan PalingMD sebagai handler default `.md` (HKCU, tanpa admin) |
| `SampleContent.cs` | Dokumen selamat datang yang tampil saat aplikasi dibuka pertama kali |
| `installer\` | Sumber installer MSI: `Product.wxs`, `PalingMD.wixproj`, dan `Build-Installer.ps1` |

## Teknologi

- **C# + WPF** (.NET 10) untuk UI desktop
- **AvalonEdit** sebagai komponen editor teks (syntax highlighting, find/replace)
- **Microsoft Edge WebView2** untuk live preview yang ter-render (aset preview di-embed ke dalam aplikasi — benar-benar offline)
