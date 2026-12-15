using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;
using ICSharpCode.AvalonEdit.Search;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;
using PalingMD.Dialogs;

namespace PalingMD;

public partial class MainWindow : Window
{
    private const string AssetOrigin = "https://palingmd.assets";

    private readonly ObservableCollection<DocumentTab> _tabs = new();
    private DocumentTab _current;
    private bool _suppressDirty;
    private bool _previewReady;
    private bool _previewFailed;
    private string _pendingRender;
    private string _exportPath;
    private readonly DispatcherTimer _renderTimer;
    private SearchPanel _searchPanel;
    private ScrollViewer _editorScroll;
    private Stream _lastResourceStream;
    private bool _headingGuard;
    private bool _iconOnlyToolbar;

    public MainWindow()
    {
        InitializeComponent();

        // ---- editor ----
        Editor.Options.ConvertTabsToSpaces = true;
        Editor.Options.IndentationSize = 4;
        Editor.Options.EnableEmailHyperlinks = false;
        Editor.Options.EnableHyperlinks = false;
        LoadMarkdownHighlighting();
        _searchPanel = SearchPanel.Install(Editor.TextArea);
        Editor.TextChanged += Editor_TextChanged;

        // ---- live preview (debounced so typing stays smooth) ----
        _renderTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        _renderTimer.Tick += (s, e) => { _renderTimer.Stop(); RenderPreview(); };

        DocTabs.ItemsSource = _tabs;

        // Restore the toolbar mode chosen last time (default: Icon + Text)
        // and set the matching tooltips.
        ApplyToolbarMode(LoadToolbarMode(), save: false);

        // Register PalingMD as the default handler for .md files (HKCU, best effort).
        FileAssociation.EnsureRegistered();

        // When launched from File Explorer (double-click a .md), open the passed file
        // instead of the default untitled document.
        var args = Environment.GetCommandLineArgs();
        string openFile = null;
        for (int i = 1; i < args.Length; i++)
        {
            var a = args[i];
            if (a.Length > 0 && (a[0] == '-' || a[0] == '/')) continue;
            if (File.Exists(a)) { openFile = a; break; }
        }

        if (openFile != null)
        {
            try { NewDocument(File.ReadAllText(openFile), openFile); }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not open " + openFile + ":\n" + ex.Message, "PalingMD",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                NewDocument(SampleContent.Welcome);
            }
        }
        else
        {
            NewDocument(SampleContent.Welcome);
        }

        // Initial view depends on how the app was launched:
        // double-clicking a .md in File Explorer passes the file path as a
        // command-line argument (openFile != null) -> start in Preview, so the
        // rendered document is what the user sees first.
        // Launching PalingMD.exe manually (no file argument) -> start in Split.
        SetView(openFile != null ? 2 : 1);

        _ = InitializePreviewAsync();
    }

    // =====================================================================
    //  PREVIEW (WebView2 + embedded assets)
    // =====================================================================

    private async Task InitializePreviewAsync()
    {
        try
        {
            var cache = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "PalingMD", "WebView2");
            Directory.CreateDirectory(cache);
            var env = await CoreWebView2Environment.CreateAsync(null, cache);
            await Preview.EnsureCoreWebView2Async(env);

            var core = Preview.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = true;
            core.Settings.AreDevToolsEnabled = false;
            core.AddWebResourceRequestedFilter(AssetOrigin + "/*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += OnWebResourceRequested;
            core.WebMessageReceived += OnWebMessageReceived;
            core.NewWindowRequested += (s, e) =>
            {
                e.Handled = true;
                OpenExternal(e.Uri);
            };
            core.Navigate(AssetOrigin + "/preview.html");
        }
        catch (Exception)
        {
            _previewFailed = true;
            PreviewError.Visibility = Visibility.Visible;
        }
    }

    private void OnWebResourceRequested(object sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        try
        {
            var uri = new Uri(e.Request.Uri);
            var file = uri.AbsolutePath.Trim('/');
            var stream = PreviewAssets.Open(file, out var mime);
            if (stream == null)
            {
                var nf = new MemoryStream(Encoding.UTF8.GetBytes("Not found: " + file));
                _lastResourceStream = nf;
                e.Response = Preview.CoreWebView2.Environment.CreateWebResourceResponse(nf, 404, "Not Found", "Content-Type: text/plain");
                return;
            }
            _lastResourceStream = stream;
            e.Response = Preview.CoreWebView2.Environment.CreateWebResourceResponse(stream, 200, "OK", "Content-Type: " + mime);
        }
        catch
        {
            // never let a resource handler crash the app
        }
    }

    private void OnWebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var root = doc.RootElement;
            var type = root.TryGetProperty("type", out var t) ? t.GetString() : null;
            switch (type)
            {
                case "ready":
                    _previewReady = true;
                    if (_pendingRender != null)
                    {
                        var text = _pendingRender;
                        _pendingRender = null;
                        PostRender(text);
                    }
                    break;
                case "openExternal":
                    if (root.TryGetProperty("url", out var u)) OpenExternal(u.GetString());
                    break;
                case "exportResult":
                    if (root.TryGetProperty("html", out var h) && _exportPath != null)
                    {
                        File.WriteAllText(_exportPath, h.GetString(), new UTF8Encoding(false));
                        Dispatcher.BeginInvoke(() =>
                            MessageBox.Show(this, "Exported:\n" + _exportPath, "PalingMD",
                                MessageBoxButton.OK, MessageBoxImage.Information));
                    }
                    break;
            }
        }
        catch
        {
            // ignore malformed messages
        }
    }

    private void RenderPreview()
    {
        if (_previewFailed) return;
        var text = Editor.Document.Text;
        if (!_previewReady) { _pendingRender = text; return; }
        PostRender(text);
    }

    private void PostRender(string text)
    {
        try
        {
            Preview.CoreWebView2?.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "render", text }));
        }
        catch { }
    }

    private void OpenExternal(string url)
    {
        if (string.IsNullOrEmpty(url)) return;
        try
        {
            if (Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
                (uri.Scheme == "http" || uri.Scheme == "https" || uri.Scheme == "mailto"))
            {
                Process.Start(new ProcessStartInfo { FileName = uri.AbsoluteUri, UseShellExecute = true });
            }
        }
        catch { }
    }

    // =====================================================================
    //  TABS / DOCUMENTS
    // =====================================================================

    private DocumentTab NewDocument(string content = "", string filePath = null)
    {
        _suppressDirty = true;
        var tab = new DocumentTab { FilePath = filePath };
        if (!string.IsNullOrEmpty(content)) tab.Document.Text = content;
        _tabs.Add(tab);
        DocTabs.SelectedItem = tab;
        _suppressDirty = false;
        tab.IsDirty = false;
        UpdateStatus();
        UpdateTitle();
        return tab;
    }

    private void DocTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var tab = DocTabs.SelectedItem as DocumentTab;
        if (ReferenceEquals(tab, _current)) return;

        if (_current != null)
        {
            _current.CaretOffset = Editor.CaretOffset;
            _current.VerticalOffset = Editor.VerticalOffset;
        }

        _suppressDirty = true;
        _current = tab;
        if (tab != null)
        {
            Editor.Document = tab.Document;
            Editor.CaretOffset = tab.CaretOffset;
            Editor.ScrollToVerticalOffset(tab.VerticalOffset);
            Editor.TextArea.Caret.BringCaretToView();
        }
        _suppressDirty = false;

        _renderTimer.Stop();
        RenderPreview();
        UpdateStatus();
        UpdateTitle();
    }

    private void TabClose_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.DataContext is DocumentTab tab)
            CloseTab(tab);
    }

    private void CloseTab(DocumentTab tab)
    {
        if (tab.IsDirty)
        {
            var res = MessageBox.Show(this,
                $"'{tab.FileName}' has unsaved changes.\n\nSave before closing?",
                "PalingMD", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);
            if (res == MessageBoxResult.Cancel) return;
            if (res == MessageBoxResult.Yes && !SaveTab(tab)) return;
        }
        _tabs.Remove(tab);
        if (_tabs.Count == 0) NewDocument();
    }

    private void SelectNextTab(int delta)
    {
        if (_tabs.Count < 2) return;
        int idx = _tabs.IndexOf(_current);
        idx = ((idx + delta) % _tabs.Count + _tabs.Count) % _tabs.Count;
        DocTabs.SelectedItem = _tabs[idx];
    }

    // =====================================================================
    //  FILE OPERATIONS
    // =====================================================================

    private void NewDocument_Click(object sender, RoutedEventArgs e) => NewDocument();

    private void OpenFiles_Click(object sender, RoutedEventArgs e) => OpenFiles();

    private void OpenFiles()
    {
        var dlg = new OpenFileDialog
        {
            Multiselect = true,
            Filter = "Markdown documents (*.md;*.markdown;*.mdown;*.mkd;*.txt)|*.md;*.markdown;*.mdown;*.mkd;*.txt|All files (*.*)|*.*"
        };
        if (dlg.ShowDialog(this) == true)
        {
            foreach (var f in dlg.FileNames)
            {
                try { NewDocument(File.ReadAllText(f), f); }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Could not open " + f + ":\n" + ex.Message, "PalingMD",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
        Editor.Focus();
    }

    private void Save_Click(object sender, RoutedEventArgs e) => SaveTab(_current);

    private void SaveAs_Click(object sender, RoutedEventArgs e) => SaveTabAs(_current);

    private bool SaveTab(DocumentTab tab)
    {
        if (tab == null) return false;
        if (tab.FilePath == null) return SaveTabAs(tab);
        try
        {
            string text = ReferenceEquals(tab, _current) ? Editor.Text : tab.Document.Text;
            File.WriteAllText(tab.FilePath, text, new UTF8Encoding(false));
            tab.IsDirty = false;
            UpdateStatus();
            UpdateTitle();
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not save " + tab.FilePath + ":\n" + ex.Message, "PalingMD",
                MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    private bool SaveTabAs(DocumentTab tab)
    {
        if (tab == null) return false;
        var dlg = new SaveFileDialog
        {
            FileName = tab.FileName,
            Filter = "Markdown (*.md)|*.md|Markdown - other extensions (*.markdown;*.mdown;*.mkd)|*.markdown;*.mdown;*.mkd|Plain text (*.txt)|*.txt|All files (*.*)|*.*"
        };
        if (dlg.ShowDialog(this) != true) return false;
        tab.FilePath = dlg.FileName;
        return SaveTab(tab);
    }

    private void ExportHtml_Click(object sender, RoutedEventArgs e) => ExportHtml();

    private void ExportHtml()
    {
        if (Preview.CoreWebView2 == null || !_previewReady)
        {
            MessageBox.Show(this, "The preview is still loading - please try again in a moment.",
                "PalingMD", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (_current == null) return;
        var dlg = new SaveFileDialog
        {
            Filter = "HTML document (*.html)|*.html",
            FileName = Path.ChangeExtension(_current.FileName, ".html")
        };
        if (dlg.ShowDialog(this) != true) return;
        _exportPath = dlg.FileName;
        Preview.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(
            new { type = "exportHtml", text = Editor.Text, title = _current.FileName }));
    }

    private void Print_Click(object sender, RoutedEventArgs e)
    {
        try { Preview.CoreWebView2?.ShowPrintUI(); }
        catch { MessageBox.Show(this, "Printing is unavailable.", "PalingMD", MessageBoxButton.OK, MessageBoxImage.Information); }
    }

    // =====================================================================
    //  STATUS BAR / TITLE
    // =====================================================================

    private void UpdateStatus()
    {
        if (_current == null)
        {
            StatusPath.Text = "";
            StatusSaved.Text = "Saved";
            StatusDot.Fill = new SolidColorBrush(Color.FromRgb(0x1A, 0x7F, 0x37));
            return;
        }
        StatusPath.Text = _current.FilePath ?? _current.FileName + "   (not saved yet)";
        bool dirty = _current.IsDirty;
        StatusSaved.Text = dirty ? "Edited" : "Saved";
        StatusDot.Fill = new SolidColorBrush(
            dirty ? Color.FromRgb(0xBF, 0x87, 0x00) : Color.FromRgb(0x1A, 0x7F, 0x37));
    }

    private void UpdateTitle()
    {
        Title = _current == null ? "PalingMD"
            : _current.IsDirty ? $"PalingMD — {_current.FileName} •"
            : $"PalingMD — {_current.FileName}";
    }

    // =====================================================================
    //  EDITING / FORMATTING
    // =====================================================================

    private void Editor_TextChanged(object sender, EventArgs e)
    {
        if (_suppressDirty || _current == null) return;
        if (!_current.IsDirty)
        {
            _current.IsDirty = true;
            UpdateStatus();
            UpdateTitle();
        }
        _renderTimer.Stop();
        _renderTimer.Start();
    }

    private void Undo_Click(object sender, RoutedEventArgs e) => Editor.Undo();
    private void Redo_Click(object sender, RoutedEventArgs e) => Editor.Redo();

    private void Bold_Click(object sender, RoutedEventArgs e) => ApplyWrap("**", "**");
    private void Italic_Click(object sender, RoutedEventArgs e) => ApplyWrap("*", "*");
    private void Underline_Click(object sender, RoutedEventArgs e) => ApplyWrap("<u>", "</u>");
    private void Strike_Click(object sender, RoutedEventArgs e) => ApplyWrap("~~", "~~");
    private void Highlight_Click(object sender, RoutedEventArgs e) => ApplyWrap("==", "==");
    private void InlineCode_Click(object sender, RoutedEventArgs e) => ApplyWrap("`", "`");

    private void CodeBlock_Click(object sender, RoutedEventArgs e) => InsertCodeBlock();
    private void BulletList_Click(object sender, RoutedEventArgs e) => ToggleBulletList();
    private void NumberedList_Click(object sender, RoutedEventArgs e) => ToggleNumberedList();
    private void TaskList_Click(object sender, RoutedEventArgs e) => ToggleTaskList();
    private void Quote_Click(object sender, RoutedEventArgs e) => ToggleQuote();
    private void Hr_Click(object sender, RoutedEventArgs e) => InsertBlockMd("---");
    private void Toc_Click(object sender, RoutedEventArgs e) => InsertBlockMd("[TOC]");

    /// <summary>Wrap/unwrap the selection with markers (Ctrl+B etc.).</summary>
    private void ApplyWrap(string before, string after)
    {
        var doc = Editor.Document;
        var sel = Editor.TextArea.Selection;
        if (sel.IsEmpty)
        {
            int off = Editor.CaretOffset;
            doc.Insert(off, before + after);
            Editor.CaretOffset = off + before.Length;
            Editor.TextArea.Caret.BringCaretToView();
            return;
        }
        int start = Editor.SelectionStart;
        string text = sel.GetText();
        if (text.Length >= before.Length + after.Length &&
            text.StartsWith(before) && text.EndsWith(after))
        {
            // already wrapped -> unwrap (toggle behaviour)
            string inner = text.Substring(before.Length, text.Length - before.Length - after.Length);
            doc.Replace(start, Editor.SelectionLength, inner);
            Editor.Select(start, inner.Length);
        }
        else
        {
            doc.Replace(start, Editor.SelectionLength, before + text + after);
            Editor.Select(start + before.Length, text.Length);
        }
        Editor.TextArea.Caret.BringCaretToView();
    }

    /// <summary>Apply a transform to every selected line (list markers, headings, quotes).</summary>
    private void ApplyLineTransform(Func<string, string> transform)
    {
        var doc = Editor.Document;
        var sel = Editor.TextArea.Selection;
        int caret = Editor.CaretOffset;
        int startOffset = sel.IsEmpty ? caret : Editor.SelectionStart;
        int endOffset = startOffset + (sel.IsEmpty ? 0 : Editor.SelectionLength);

        var firstLine = doc.GetLineByOffset(startOffset);
        var lastLine = doc.GetLineByOffset(Math.Max(startOffset, endOffset - 1));
        int first = firstLine.LineNumber, last = lastLine.LineNumber;

        doc.BeginUpdate();
        for (int ln = last; ln >= first; ln--)
        {
            var line = doc.GetLineByNumber(ln);
            string text = doc.GetText(line.Offset, line.Length);
            string newText = transform(text);
            if (newText != text) doc.Replace(line.Offset, line.Length, newText);
        }
        doc.EndUpdate();

        var newFirst = doc.GetLineByNumber(first);
        var newLast = doc.GetLineByNumber(last);
        Editor.Select(newFirst.Offset, newLast.Offset + newLast.Length - newFirst.Offset);
        Editor.TextArea.Caret.BringCaretToView();
    }

    private void ApplyHeading(int level) // 0 = body text
    {
        ApplyLineTransform(line =>
        {
            var m = Regex.Match(line, @"^(\s*)(#{1,6})\s+(.*)$");
            string indent = m.Success ? m.Groups[1].Value : Regex.Match(line, @"^(\s*)").Groups[1].Value;
            string rest = m.Success ? m.Groups[3].Value : line.TrimStart();
            int current = m.Success ? m.Groups[2].Value.Length : 0;
            if (current == level) return indent + rest; // pressing again removes it
            return level == 0 ? indent + rest : indent + new string('#', level) + " " + rest;
        });
    }

    private static string LeadingWs(string line) => Regex.Match(line, @"^\s*").Value;

    private void ToggleBulletList()
    {
        ApplyLineTransform(line =>
        {
            if (string.IsNullOrWhiteSpace(line)) return line;
            var ws = LeadingWs(line);
            var m = Regex.Match(line, @"^\s*[-*+]\s+(.*)$");
            if (m.Success) return ws + m.Groups[1].Value;
            var mAny = Regex.Match(line, @"^\s*(?:[-*+]\s+\[[ xX]\]\s*|\d+\.\s+)(.*)$");
            if (mAny.Success) return ws + "- " + mAny.Groups[1].Value;
            return ws + "- " + line.TrimStart();
        });
    }

    private void ToggleNumberedList()
    {
        ApplyLineTransform(line =>
        {
            if (string.IsNullOrWhiteSpace(line)) return line;
            var ws = LeadingWs(line);
            var m = Regex.Match(line, @"^\s*\d+\.\s+(.*)$");
            if (m.Success) return ws + m.Groups[1].Value;
            var mAny = Regex.Match(line, @"^\s*(?:[-*+]\s+(?:\[[ xX]\]\s*)?)(.*)$");
            if (mAny.Success) return ws + "1. " + mAny.Groups[1].Value;
            return ws + "1. " + line.TrimStart();
        });
    }

    private void ToggleTaskList()
    {
        ApplyLineTransform(line =>
        {
            if (string.IsNullOrWhiteSpace(line)) return line;
            var ws = LeadingWs(line);
            var m = Regex.Match(line, @"^\s*[-*+]\s+\[[ xX]\]\s+(.*)$");
            if (m.Success) return ws + "- " + m.Groups[1].Value;
            var mAny = Regex.Match(line, @"^\s*(?:[-*+]\s+|\d+\.\s+)(.*)$");
            if (mAny.Success) return ws + "- [ ] " + mAny.Groups[1].Value;
            return ws + "- [ ] " + line.TrimStart();
        });
    }

    private void ToggleQuote()
    {
        ApplyLineTransform(line =>
        {
            var m = Regex.Match(line, @"^(\s*)>\s?(.*)$");
            if (m.Success) return m.Groups[1].Value + m.Groups[2].Value;
            if (string.IsNullOrWhiteSpace(line)) return line;
            return LeadingWs(line) + "> " + line.TrimStart();
        });
    }

    private void InsertCodeBlock()
    {
        var doc = Editor.Document;
        var sel = Editor.TextArea.Selection;
        if (!sel.IsEmpty)
        {
            string text = sel.GetText();
            int start = Editor.SelectionStart;
            doc.Replace(start, Editor.SelectionLength, "```\n" + text + "\n```");
            Editor.Select(start + 4, text.Length);
            Editor.TextArea.Caret.BringCaretToView();
            return;
        }
        int off = Editor.CaretOffset;
        doc.Insert(off, "```\n\n```");
        Editor.CaretOffset = off + 4;
        Editor.TextArea.Caret.BringCaretToView();
    }

    /// <summary>Replace the selection (or insert at the caret) with text.</summary>
    private void InsertOrReplace(string text)
    {
        var doc = Editor.Document;
        var sel = Editor.TextArea.Selection;
        if (!sel.IsEmpty) doc.Replace(Editor.SelectionStart, Editor.SelectionLength, text);
        else doc.Insert(Editor.CaretOffset, text);
        Editor.TextArea.Caret.BringCaretToView();
    }

    /// <summary>Insert a block (table, mermaid, HR...) on its own lines.</summary>
    private void InsertBlockMd(string block)
    {
        var line = Editor.Document.GetLineByOffset(Editor.CaretOffset);
        string lineText = Editor.Document.GetText(line.Offset, line.Length);
        bool lineEmpty = string.IsNullOrWhiteSpace(lineText);
        bool atStart = Editor.CaretOffset == line.Offset;
        string prefix = (lineEmpty && atStart) ? "" : "\n\n";
        int at = Editor.CaretOffset;
        Editor.Document.Insert(at, prefix + block + "\n");
        Editor.CaretOffset = at + prefix.Length + block.Length + 1;
        Editor.TextArea.Caret.BringCaretToView();
    }

    private void HeadingBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_headingGuard) return;
        int idx = HeadingBox.SelectedIndex;
        if (idx < 0) return;
        _headingGuard = true;
        try
        {
            ApplyHeading(idx);
            HeadingBox.SelectedIndex = -1;
        }
        finally { _headingGuard = false; }
        Editor.Focus();
    }

    // =====================================================================
    //  INSERT DIALOGS
    // =====================================================================

    private async void Link_Click(object sender, RoutedEventArgs e)
    {
        var anchors = await GetAnchorsAsync();
        string initial = Editor.TextArea.Selection.IsEmpty ? "" : Editor.TextArea.Selection.GetText();
        var dlg = new InsertLinkDialog(anchors, initial) { Owner = this };
        if (dlg.ShowDialog() == true)
        {
            string target = dlg.AnchorMode ? "#" + dlg.AnchorId : dlg.Url;
            string label = string.IsNullOrWhiteSpace(dlg.LinkText) ? target : dlg.LinkText;
            string md = string.IsNullOrWhiteSpace(dlg.LinkTitle)
                ? $"[{label}]({target})"
                : $"[{label}]({target} \"{dlg.LinkTitle.Replace("\"", "")}\")";
            var sel = Editor.TextArea.Selection;
            int start = sel.IsEmpty ? Editor.CaretOffset : Editor.SelectionStart;
            if (!sel.IsEmpty) Editor.Document.Replace(start, Editor.SelectionLength, md);
            else Editor.Document.Insert(start, md);
            Editor.Select(start + 1, label.Length);
            Editor.TextArea.Caret.BringCaretToView();
        }
        Editor.Focus();
    }

    private async Task<List<AnchorItem>> GetAnchorsAsync()
    {
        var list = new List<AnchorItem>();
        try
        {
            if (Preview.CoreWebView2 != null)
            {
                const string script =
                    "JSON.stringify(Array.from(document.querySelectorAll('#content h1[id],#content h2[id],#content h3[id],#content h4[id],#content h5[id],#content h6[id],#content a[id]'))" +
                    ".map(function(e){return {tag:e.tagName,text:(e.textContent||'').trim().slice(0,90),id:e.id}}))";
                var raw = await Preview.CoreWebView2.ExecuteScriptAsync(script);
                var inner = JsonSerializer.Deserialize<string>(raw);
                if (!string.IsNullOrEmpty(inner))
                {
                    var opts = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
                    list = JsonSerializer.Deserialize<List<AnchorItem>>(inner, opts) ?? new List<AnchorItem>();
                }
            }
        }
        catch { }
        return list;
    }

    private void Image_Click(object sender, RoutedEventArgs e)
    {
        string initialAlt = Editor.TextArea.Selection.IsEmpty ? "" : Editor.TextArea.Selection.GetText();
        var dlg = new InsertImageDialog(initialAlt) { Owner = this };
        if (dlg.ShowDialog() == true && !string.IsNullOrEmpty(dlg.Markdown))
            InsertOrReplace(dlg.Markdown);
        Editor.Focus();
    }

    private void Anchor_Click(object sender, RoutedEventArgs e)
    {
        string suggested = "";
        var sel = Editor.TextArea.Selection;
        if (!sel.IsEmpty)
        {
            suggested = Regex.Replace(sel.GetText().Trim().ToLowerInvariant(), @"[^\w\- ]", "")
                .Replace(' ', '-');
            if (suggested.Length > 40) suggested = suggested[..40].Trim('-');
        }
        var dlg = InputDialog.Show(this, "Insert bookmark (anchor)",
            "Bookmark id — headings and links can jump here:", suggested,
            "Use it from the Link dialog ('Anchor in this document') or with a link like [go](#id).");
        if (string.IsNullOrWhiteSpace(dlg)) return;
        string id = dlg.Trim();
        if (!Regex.IsMatch(id, @"^[A-Za-z][\w\-\.]*$"))
        {
            MessageBox.Show(this, "Bookmark ids must start with a letter and contain only letters, digits, '-' or '_'.",
                "PalingMD", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        InsertOrReplace($"<a id=\"{id}\"></a>");
        Editor.Focus();
    }

    private void Table_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new TableBuilderDialog { Owner = this };
        if (dlg.ShowDialog() == true && !string.IsNullOrEmpty(dlg.Markdown))
            InsertBlockMd(dlg.Markdown);
        Editor.Focus();
    }

    private void Flowchart_Click(object sender, RoutedEventArgs e)
    {
        var block = FindMermaidAroundCaret();
        var dlg = new FlowchartDialog(block?.Text) { Owner = this };
        if (dlg.ShowDialog() == true && !string.IsNullOrEmpty(dlg.MermaidBlock))
        {
            if (block != null) Editor.Document.Replace(block.Value.Start, block.Value.Length, dlg.MermaidBlock);
            else InsertBlockMd(dlg.MermaidBlock);
        }
        Editor.Focus();
    }

    private (int Start, int Length, string Text)? FindMermaidAroundCaret()
    {
        var doc = Editor.Document;
        int caret = Editor.CaretOffset;
        var line = doc.GetLineByOffset(caret);

        DocumentLine fenceStart = null;
        for (var l = line; l != null; l = l.PreviousLine)
        {
            string t = doc.GetText(l.Offset, l.Length).Trim();
            if (t.StartsWith("```mermaid", StringComparison.OrdinalIgnoreCase) ||
                t.StartsWith("~~~mermaid", StringComparison.OrdinalIgnoreCase))
            {
                fenceStart = l;
                break;
            }
            if (t.StartsWith("```") || t.StartsWith("~~~")) break;
            if (caret - l.Offset > 100_000) break;
        }
        if (fenceStart == null) return null;

        for (var l = fenceStart.NextLine; l != null; l = l.NextLine)
        {
            string t = doc.GetText(l.Offset, l.Length).Trim();
            if (t == "```" || t == "~~~")
            {
                int start = fenceStart.Offset;
                int end = l.EndOffset;
                return (start, end - start, doc.GetText(start, end - start));
            }
        }
        return null;
    }

    // =====================================================================
    //  VIEW / FIND / HELP
    // =====================================================================

    // =====================================================================
    //  TOOLBAR MODE (Icon Only / Icon + Text)
    // =====================================================================
    // A toolbar item is any ButtonBase in the toolbar panels whose Tag holds
    // its short description and whose content is a vertical StackPanel
    // { icon, label }. Icon Only collapses the label and makes the tooltip
    // "feature name" + description; Icon + Text shows the label under the
    // icon and the tooltip is just the description. The mode switcher
    // radios have neither a Tag nor that content shape, so they (and the
    // heading ComboBox, which always shows text) are left untouched.

    private void ToolbarMode_Click(object sender, RoutedEventArgs e)
        => ApplyToolbarMode(ReferenceEquals(sender, ToolbarIconOnly), save: true);

    private void ToggleToolbarMode() => ApplyToolbarMode(!_iconOnlyToolbar, save: true);

    private void ApplyToolbarMode(bool iconOnly, bool save)
    {
        _iconOnlyToolbar = iconOnly;
        ToolbarIconOnly.IsChecked = iconOnly;
        ToolbarIconText.IsChecked = !iconOnly;

        foreach (var (item, name, description, label) in ToolbarItems())
        {
            label.Visibility = iconOnly ? Visibility.Collapsed : Visibility.Visible;
            item.Padding = iconOnly ? new Thickness(9, 8, 9, 8) : new Thickness(7, 4, 7, 4);
            item.MinWidth = iconOnly ? 42 : 52;
            item.ToolTip = iconOnly ? IconOnlyToolTip(name, description) : description;
        }
        if (save) SaveToolbarMode(iconOnly);
    }

    /// <summary>Rich tooltip for Icon Only mode: bold feature name over its short description.</summary>
    private static ToolTip IconOnlyToolTip(string name, string description)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = name, FontWeight = FontWeights.Bold, FontSize = 13 });
        panel.Children.Add(new TextBlock
        {
            Text = description,
            Margin = new Thickness(0, 2, 0, 0),
            MaxWidth = 280,
            TextWrapping = TextWrapping.Wrap
        });
        return new ToolTip { Content = panel };
    }

    private IEnumerable<(ButtonBase Item, string Name, string Description, TextBlock Label)> ToolbarItems()
    {
        foreach (var root in new DependencyObject[] { ToolbarPanel, ToolbarRightPanel })
        foreach (var el in Descendants(root))
        {
            if (!(el is ButtonBase item)) continue;
            if (!(item.Tag is string description) || string.IsNullOrWhiteSpace(description)) continue;
            if (!(item.Content is StackPanel panel) || panel.Children.Count < 2) continue;
            if (!(panel.Children[1] is TextBlock label)) continue;
            yield return (item, label.Text, description, label);
        }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var descendant in Descendants(child))
                yield return descendant;
        }
    }

    // Persisted next to the WebView2 cache: %LocalAppData%\PalingMD\toolbar-mode.txt
    private static string ToolbarModePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "PalingMD", "toolbar-mode.txt");

    private bool LoadToolbarMode()
    {
        try
        {
            return File.Exists(ToolbarModePath) &&
                   File.ReadAllText(ToolbarModePath).Trim() == "icon";
        }
        catch { return false; }
    }

    private static void SaveToolbarMode(bool iconOnly)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ToolbarModePath));
            File.WriteAllText(ToolbarModePath, iconOnly ? "icon" : "text");
        }
        catch { /* remembering the mode is best-effort */ }
    }

    private void Find_Click(object sender, RoutedEventArgs e)
    {
        Editor.Focus();
        _searchPanel?.Open();
    }

    private void WrapCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (Editor == null) return;
        Editor.WordWrap = WrapCheck.IsChecked == true;
    }

    private void View_Click(object sender, RoutedEventArgs e)
    {
        if (ReferenceEquals(sender, ViewEdit)) SetView(0);
        else if (ReferenceEquals(sender, ViewPreview)) SetView(2);
        else SetView(1);
    }

    private void CycleView()
    {
        int mode = ReferenceEquals(ViewEdit, null) ? 1 : 0;
        if (ViewSplit.IsChecked == true) mode = 1;
        else if (ViewPreview.IsChecked == true) mode = 2;
        else mode = 0;
        int next = (mode + 1) % 3;
        SetView(next);
    }

    /// <param name="mode">0 = editor only, 1 = split, 2 = preview only.</param>
    private void SetView(int mode)
    {
        // Keep the toolbar radio buttons in sync with the actual layout,
        // whoever requested the mode (button click, Ctrl+Shift+P, startup).
        if (mode == 0) ViewEdit.IsChecked = true;
        else if (mode == 1) ViewSplit.IsChecked = true;
        else ViewPreview.IsChecked = true;

        switch (mode)
        {
            case 0:
                EditorCol.Width = new GridLength(1, GridUnitType.Star);
                PreviewCol.Width = new GridLength(0);
                MainSplitter.Visibility = Visibility.Collapsed;
                Editor.Focus();
                break;
            case 2:
                EditorCol.Width = new GridLength(0);
                PreviewCol.Width = new GridLength(1, GridUnitType.Star);
                MainSplitter.Visibility = Visibility.Collapsed;
                break;
            default:
                EditorCol.Width = new GridLength(1, GridUnitType.Star);
                PreviewCol.Width = new GridLength(1.1, GridUnitType.Star);
                MainSplitter.Visibility = Visibility.Visible;
                break;
        }
    }

    private void Help_Click(object sender, RoutedEventArgs e)
        => new HelpWindow { Owner = this }.ShowDialog();

    // =====================================================================
    //  KEYBOARD SHORTCUTS
    // =====================================================================

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Handled) return;

        var mod = Keyboard.Modifiers;
        bool ctrl = (mod & ModifierKeys.Control) == ModifierKeys.Control;
        if (!ctrl) return;
        bool shift = (mod & ModifierKeys.Shift) == ModifierKeys.Shift;

        switch (e.Key)
        {
            // ---- file ----
            case Key.N: NewDocument(); e.Handled = true; break;
            case Key.O: if (shift) ToggleNumberedList(); else OpenFiles(); e.Handled = true; break;
            case Key.S: if (shift) SaveTabAs(_current); else SaveTab(_current); e.Handled = true; break;
            case Key.W: if (_current != null) CloseTab(_current); e.Handled = true; break;
            case Key.P: if (shift) CycleView(); else { try { Preview.CoreWebView2?.ShowPrintUI(); } catch { } } e.Handled = true; break;
            case Key.E: ExportHtml(); e.Handled = true; break;
            case Key.Tab:
                SelectNextTab(shift ? -1 : +1);
                e.Handled = true;
                break;

            // ---- inline formatting ----
            case Key.B: ApplyWrap("**", "**"); e.Handled = true; break;
            case Key.I: if (shift) { Image_Click(this, e); } else ApplyWrap("*", "*"); e.Handled = true; break;
            case Key.U: if (shift) ToggleBulletList(); else ApplyWrap("<u>", "</u>"); e.Handled = true; break;
            case Key.X: if (shift) { ApplyWrap("~~", "~~"); e.Handled = true; } break; // plain Ctrl+X = cut
            case Key.H: if (shift) { ApplyWrap("==", "=="); } else { Editor.Focus(); _searchPanel?.Open(); } e.Handled = true; break;
            case Key.C: if (shift) { ApplyWrap("`", "`"); e.Handled = true; } break; // plain Ctrl+C = copy
            case Key.K: if (shift) InsertCodeBlock(); else Link_Click(this, e); e.Handled = true; break;

            // ---- block formatting ----
            case Key.Q: if (shift) { ToggleQuote(); e.Handled = true; } break;
            case Key.Y: if (shift) { ToggleTaskList(); e.Handled = true; } break;
            case Key.T: if (shift) { Table_Click(this, e); } else Table_Click(this, e); e.Handled = true; break;
            case Key.D: if (shift) { Flowchart_Click(this, e); e.Handled = true; } break;
            case Key.A: if (shift) { Anchor_Click(this, e); e.Handled = true; } break;
            case Key.R: if (shift) { InsertBlockMd("---"); e.Handled = true; } break;
            case Key.M: if (shift) { InsertBlockMd("[TOC]"); e.Handled = true; } break;
            case Key.F: Editor.Focus(); _searchPanel?.Open(); e.Handled = true; break;
            case Key.L: if (shift) { ToggleToolbarMode(); e.Handled = true; } break; // Ctrl+Shift+L: Icon Only <-> Icon + Text

            // ---- headings (Ctrl+1..6, Ctrl+0 = body) ----
            case Key.D1: if (!shift) { ApplyHeading(1); e.Handled = true; } break;
            case Key.D2: if (!shift) { ApplyHeading(2); e.Handled = true; } break;
            case Key.D3: if (!shift) { ApplyHeading(3); e.Handled = true; } break;
            case Key.D4: if (!shift) { ApplyHeading(4); e.Handled = true; } break;
            case Key.D5: if (!shift) { ApplyHeading(5); e.Handled = true; } break;
            case Key.D6: if (!shift) { ApplyHeading(6); e.Handled = true; } break;
            case Key.D0: if (!shift) { ApplyHeading(0); e.Handled = true; } break;
        }
    }

    // =====================================================================
    //  DRAG & DROP
    // =====================================================================

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        try
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                var files = (string[])e.Data.GetData(DataFormats.FileDrop);
                foreach (var f in files)
                {
                    var ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext is ".md" or ".markdown" or ".mdown" or ".mkd" or ".txt")
                    {
                        NewDocument(File.ReadAllText(f), f);
                    }
                    else if (ext is ".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp" or ".webp" or ".svg")
                    {
                        string name = Path.GetFileNameWithoutExtension(f);
                        string src = f.Replace('\\', '/');
                        string md = src.Contains(' ') ? $"![{name}](<{src}>)" : $"![{name}]({src})";
                        InsertOrReplace(md);
                    }
                }
            }
            else if (e.Data.GetDataPresent(DataFormats.Text))
            {
                InsertOrReplace((string)e.Data.GetData(DataFormats.Text));
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Drop failed:\n" + ex.Message, "PalingMD",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        Editor.Focus();
    }

    // =====================================================================
    //  WINDOW LIFECYCLE
    // =====================================================================

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        _editorScroll = FindDescendant<ScrollViewer>(Editor);
        if (_editorScroll != null) _editorScroll.ScrollChanged += EditorScrollChanged;
        // In Preview-only mode (launched by double-clicking a file) the editor
        // column is hidden, so don't steal focus to it.
        if (ViewPreview.IsChecked != true)
        {
            Editor.Focus();
            Editor.TextArea.Caret.BringCaretToView();
        }
    }

    private void EditorScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (_editorScroll == null) return;
        double max = _editorScroll.ExtentHeight - _editorScroll.ViewportHeight;
        if (max <= 0) return;
        double ratio = _editorScroll.VerticalOffset / max;
        if (double.IsNaN(ratio)) return;
        try
        {
            if (_previewReady)
                Preview.CoreWebView2?.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "scroll", ratio }));
        }
        catch { }
    }

    private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
    {
        foreach (var tab in _tabs.Where(t => t.IsDirty).ToList())
        {
            var res = MessageBox.Show(this,
                $"'{tab.FileName}' has unsaved changes.\n\nSave before closing PalingMD?",
                "PalingMD", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);
            if (res == MessageBoxResult.Cancel) { e.Cancel = true; return; }
            if (res == MessageBoxResult.Yes && !SaveTab(tab)) { e.Cancel = true; return; }
        }
    }

    // =====================================================================
    //  HELPERS
    // =====================================================================

    private void LoadMarkdownHighlighting()
    {
        try
        {
            using var stream = typeof(MainWindow).Assembly
                .GetManifestResourceStream("PalingMD.Resources.Markdown.xshd");
            if (stream == null) return;
            using var reader = new XmlTextReader(stream);
            Editor.SyntaxHighlighting = HighlightingLoader.Load(reader, HighlightingManager.Instance);
        }
        catch { /* highlighting is optional */ }
    }

    private static T FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        if (root == null) return null;
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T typed) return typed;
            var result = FindDescendant<T>(child);
            if (result != null) return result;
        }
        return null;
    }
}

/// <summary>Serves the embedded preview assets (html/js/css) to WebView2.</summary>
internal static class PreviewAssets
{
    private static readonly Dictionary<string, string> Mime = new()
    {
        [".html"] = "text/html; charset=utf-8",
        [".js"] = "text/javascript; charset=utf-8",
        [".css"] = "text/css; charset=utf-8",
        [".png"] = "image/png",
        [".svg"] = "image/svg+xml",
    };

    public static Stream Open(string file, out string mime)
    {
        var ext = Path.GetExtension(file).ToLowerInvariant();
        mime = Mime.TryGetValue(ext, out var m) ? m : "application/octet-stream";
        var name = "PalingMD.Resources.Preview." + file.Replace('/', '.');
        return typeof(PreviewAssets).Assembly.GetManifestResourceStream(name);
    }
}
