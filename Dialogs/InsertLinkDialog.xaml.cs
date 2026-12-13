using System.Collections.Generic;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace PalingMD.Dialogs;

/// <summary>A heading or bookmark anchor found in the live preview.</summary>
public class AnchorItem
{
    [JsonPropertyName("tag")] public string Tag { get; set; }
    [JsonPropertyName("text")] public string Text { get; set; }
    [JsonPropertyName("id")] public string Id { get; set; }

    public override string ToString()
        => $"{Tag}  ·  {(Text ?? "").Trim()}   (#{Id})";
}

public partial class InsertLinkDialog : Window
{
    public string LinkText { get; private set; }
    public string Url { get; private set; }
    public string LinkTitle { get; private set; }
    public bool AnchorMode { get; private set; }
    public string AnchorId { get; private set; }

    private readonly List<AnchorItem> _anchors;

    public InsertLinkDialog(List<AnchorItem> anchors, string initialText)
    {
        InitializeComponent();
        _anchors = anchors ?? new List<AnchorItem>();
        LinkTextBox.Text = initialText ?? "";
        AnchorCombo.ItemsSource = _anchors;
        if (_anchors.Count == 0)
            AnchorCombo.IsEnabled = false;
        else
            AnchorCombo.SelectedIndex = 0;
        Loaded += (_, _) => { LinkTextBox.SelectAll(); LinkTextBox.Focus(); };
    }

    private void Mode_Changed(object sender, RoutedEventArgs e) => UpdatePanels();

    private void UpdatePanels()
    {
        bool url = UrlRadio.IsChecked == true;
        UrlPanel.IsEnabled = url;
        AnchorCombo.IsEnabled = !url && _anchors.Count > 0;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Text = "";
        LinkText = LinkTextBox.Text.Trim();
        LinkTitle = TitleBox.Text.Trim();
        AnchorMode = AnchorRadio.IsChecked == true;

        if (AnchorMode)
        {
            if (AnchorCombo.SelectedItem is not AnchorItem item)
            {
                ErrorText.Text = "No anchor selected — add headings or bookmarks to the document first.";
                return;
            }
            AnchorId = item.Id;
            if (string.IsNullOrWhiteSpace(LinkText)) LinkText = item.Text ?? item.Id;
        }
        else
        {
            Url = UrlBox.Text.Trim();
            if (Url.Length == 0)
            {
                ErrorText.Text = "Please enter a web address.";
                return;
            }
            if (!Url.Contains("://") && !Url.StartsWith("mailto:", System.StringComparison.OrdinalIgnoreCase))
                Url = "https://" + Url;
            if (string.IsNullOrWhiteSpace(LinkText)) LinkText = Url;
        }
        DialogResult = true;
    }
}
