using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace PalingMD.Dialogs;

public partial class HelpWindow : Window
{
    private sealed record Row(string Action, string Keys, string Weight, Brush Color);

    public HelpWindow()
    {
        InitializeComponent();

        Brush head = new SolidColorBrush(Color.FromRgb(0x05, 0x50, 0xAE));
        Brush body = new SolidColorBrush(Color.FromRgb(0x24, 0x29, 0x2F));

        Row Group(string name) => new(name, "", "Bold", head);
        Row K(string action, string keys) => new("      " + action, keys, "Normal", body);

        var rows = new List<Row>
        {
            Group("File"),
            K("New document", "Ctrl+N"),
            K("Open file (or drag & drop)", "Ctrl+O"),
            K("Save", "Ctrl+S"),
            K("Save as…", "Ctrl+Shift+S"),
            K("Close tab", "Ctrl+W"),
            K("Next / previous tab", "Ctrl+Tab / Ctrl+Shift+Tab"),
            K("Print preview", "Ctrl+P"),
            K("Export as HTML", "Ctrl+E"),

            Group("Inline formatting"),
            K("Bold", "Ctrl+B"),
            K("Italic", "Ctrl+I"),
            K("Underline", "Ctrl+U"),
            K("Strikethrough", "Ctrl+Shift+X"),
            K("Highlight (==)", "Ctrl+Shift+H"),
            K("Inline code", "Ctrl+Shift+C"),
            K("Code block (```)", "Ctrl+Shift+K"),

            Group("Blocks"),
            K("Heading 1 … 6", "Ctrl+1 … Ctrl+6"),
            K("Body text (remove heading)", "Ctrl+0"),
            K("Bullet list (toggle)", "Ctrl+Shift+U"),
            K("Numbered list (toggle)", "Ctrl+Shift+O"),
            K("Task list (toggle)", "Ctrl+Shift+Y"),
            K("Blockquote (toggle)", "Ctrl+Shift+Q"),

            Group("Insert"),
            K("Link", "Ctrl+K"),
            K("Image / embed base64 image", "Ctrl+Shift+I"),
            K("Bookmark / anchor", "Ctrl+Shift+A"),
            K("Horizontal rule", "Ctrl+Shift+R"),
            K("Table builder", "Ctrl+T"),
            K("Flowchart editor (Mermaid)", "Ctrl+Shift+D"),
            K("Table of contents", "Ctrl+Shift+M"),

            Group("View & tools"),
            K("Find / replace", "Ctrl+F / Ctrl+H"),
            K("Cycle Edit → Split → Preview", "Ctrl+Shift+P"),
            K("Toggle toolbar Icon Only / Icon + Text", "Ctrl+Shift+L"),
            K("Undo / redo", "Ctrl+Z / Ctrl+Y"),
        };

        List.ItemsSource = rows;
    }
}
