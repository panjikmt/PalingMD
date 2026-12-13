using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace PalingMD.Dialogs;

public partial class InsertImageDialog : Window
{
    /// <summary>The Markdown (or &lt;img&gt;) snippet to insert. Null when cancelled.</summary>
    public string Markdown { get; private set; }

    public InsertImageDialog(string initialAlt)
    {
        InitializeComponent();
        AltBox.Text = initialAlt ?? "";
        Loaded += (_, _) => SourceBox.Focus();
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Filter = "Image files|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp;*.svg|All files (*.*)|*.*"
        };
        if (dlg.ShowDialog(this) == true)
        {
            SourceBox.Text = dlg.FileName;
            if (string.IsNullOrWhiteSpace(AltBox.Text))
                AltBox.Text = Path.GetFileNameWithoutExtension(dlg.FileName);
        }
    }

    private void SourceBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        string src = SourceBox.Text.Trim();
        bool isUrl = Regex.IsMatch(src, @"^[a-z][a-z0-9+.\-]*://", RegexOptions.IgnoreCase);
        EmbedCheck.IsEnabled = !isUrl && File.Exists(src);
        UpdateInfo();
    }

    private void EmbedCheck_Changed(object sender, RoutedEventArgs e) => UpdateInfo();

    private void UpdateInfo()
    {
        string src = SourceBox.Text.Trim();
        if (File.Exists(src))
        {
            double kb = new FileInfo(src).Length / 1024.0;
            InfoText.Text = EmbedCheck.IsChecked == true
                ? $"File: {kb:N0} KB → embedded as base64 (~{kb * 4 / 3:N0} KB of text inside the document)"
                : $"File: {kb:N0} KB — the document will reference this path";
        }
        else
        {
            InfoText.Text = "";
        }
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Text = "";
        string src = SourceBox.Text.Trim();
        if (src.Length == 0)
        {
            ErrorText.Text = "Choose an image file or paste a URL first.";
            return;
        }
        try
        {
            if (EmbedCheck.IsChecked == true && File.Exists(src))
                src = BuildDataUri(src);

            string alt = (string.IsNullOrWhiteSpace(AltBox.Text) ? "image" : AltBox.Text.Trim())
                .Replace("[", "").Replace("]", "");
            string title = TitleBox.Text.Trim().Replace("\"", "");
            int.TryParse(WidthBox.Text.Trim(), out int w);
            int.TryParse(HeightBox.Text.Trim(), out int h);

            if (w > 0 || h > 0)
            {
                // explicit size requires raw HTML
                var sb = new StringBuilder("<img src=\"").Append(src).Append("\" alt=\"").Append(alt).Append("\"");
                if (w > 0) sb.Append(" width=\"").Append(w).Append("\"");
                if (h > 0) sb.Append(" height=\"").Append(h).Append("\"");
                if (title.Length > 0) sb.Append(" title=\"").Append(title).Append("\"");
                sb.Append("/>");
                Markdown = sb.ToString();
            }
            else
            {
                Markdown = title.Length == 0
                    ? $"![{alt}]({src})"
                    : $"![{alt}]({src} \"{title}\")";
            }
            DialogResult = true;
        }
        catch (Exception ex)
        {
            ErrorText.Text = "Could not read the image: " + ex.Message;
        }
    }

    private static string BuildDataUri(string path)
    {
        string ext = Path.GetExtension(path).ToLowerInvariant();
        string mime = ext switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".gif" => "image/gif",
            ".bmp" => "image/bmp",
            ".webp" => "image/webp",
            ".svg" => "image/svg+xml",
            _ => "application/octet-stream"
        };
        return $"data:{mime};base64,{Convert.ToBase64String(File.ReadAllBytes(path))}";
    }
}
