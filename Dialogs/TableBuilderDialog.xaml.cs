using System;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace PalingMD.Dialogs;

public partial class TableBuilderDialog : Window
{
    private string[,] _cells = new string[3, 3];
    public string Markdown { get; private set; }

    public TableBuilderDialog()
    {
        InitializeComponent();
        for (int i = 1; i <= 20; i++) RowsBox.Items.Add(i);
        for (int i = 1; i <= 10; i++) ColsBox.Items.Add(i);
        RowsBox.SelectedIndex = 2;
        ColsBox.SelectedIndex = 2;
        RebuildCells();
    }

    private void Dims_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (RowsBox.SelectedIndex < 0 || ColsBox.SelectedIndex < 0) return;
        RebuildCells();
    }

    private void RebuildCells()
    {
        int rows = RowsBox.SelectedIndex + 1;
        int cols = ColsBox.SelectedIndex + 1;

        // preserve what was typed when resizing
        var old = _cells;
        _cells = new string[rows, cols];
        for (int r = 0; r < Math.Min(rows, old.GetLength(0)); r++)
            for (int c = 0; c < Math.Min(cols, old.GetLength(1)); c++)
                _cells[r, c] = old[r, c] ?? "";

        CellsGrid.Children.Clear();
        CellsGrid.ColumnDefinitions.Clear();
        CellsGrid.RowDefinitions.Clear();
        for (int c = 0; c < cols; c++)
            CellsGrid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(1, GridUnitType.Star),
                MinWidth = 96
            });
        for (int r = 0; r < rows; r++)
            CellsGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(34) });

        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < cols; c++)
            {
                var box = new TextBox
                {
                    Margin = new Thickness(2),
                    Padding = new Thickness(4, 2, 4, 2),
                    Text = _cells[r, c],
                    Tag = (r, c)
                };
                if (r == 0)
                {
                    box.FontWeight = FontWeights.SemiBold;
                    box.ToolTip = "Header cell";
                }
                box.TextChanged += (s, e2) =>
                {
                    var (rr, cc) = ((int, int))((TextBox)s).Tag;
                    _cells[rr, cc] = ((TextBox)s).Text;
                };
                Grid.SetRow(box, r);
                Grid.SetColumn(box, c);
                CellsGrid.Children.Add(box);
            }
        }
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        int rows = RowsBox.SelectedIndex + 1;
        int cols = ColsBox.SelectedIndex + 1;
        int align = AlignBox.SelectedIndex; // 0 default, 1 left, 2 center, 3 right

        string Cell(string s)
            => " " + (s ?? "").Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ").Trim() + " ";
        string Sep()
            => align switch { 1 => ":---", 2 => ":---:", 3 => "---:", _ => "---" };

        var sb = new StringBuilder();
        for (int r = 0; r < rows; r++)
        {
            sb.Append('|');
            for (int c = 0; c < cols; c++) sb.Append(Cell(_cells[r, c])).Append('|');
            sb.Append('\n');
            if (r == 0)
            {
                sb.Append('|');
                for (int c = 0; c < cols; c++) sb.Append(' ').Append(Sep()).Append(' ').Append('|');
                sb.Append('\n');
            }
        }
        Markdown = sb.ToString().TrimEnd();
        DialogResult = true;
    }
}
