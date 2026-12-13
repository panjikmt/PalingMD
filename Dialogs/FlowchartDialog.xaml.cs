using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace PalingMD.Dialogs;

public enum FcShape { StartEnd, Process, Decision, Data }

public class FcNode
{
    public string Id { get; set; }
    public string Label { get; set; } = "";
    public FcShape Shape { get; set; } = FcShape.Process;
    public double X { get; set; }
    public double Y { get; set; }
    public bool IsSelected { get; set; }

    public double W => Shape == FcShape.Decision ? 170 : 150;
    public double H => Shape == FcShape.Decision ? 100 : 50;
    public Point Center => new(X + W / 2, Y + H / 2);

    public string ShapeName => Shape switch
    {
        FcShape.StartEnd => "start / end",
        FcShape.Decision => "decision",
        FcShape.Data => "data (input/output)",
        _ => "process"
    };
}

public class FcEdge
{
    public FcNode From { get; set; }
    public FcNode To { get; set; }
    public string Label { get; set; } = "";
}

/// <summary>
/// Visual flowchart editor. Nodes can be dragged, connected with labelled arrows,
/// and the result is exported as a Mermaid "flowchart" block. When the caller passes
/// an existing ```mermaid block it is parsed back into the canvas for re-editing.
/// </summary>
public partial class FlowchartDialog : Window
{
    public string MermaidBlock { get; private set; }

    private readonly List<FcNode> _nodes = new();
    private readonly List<FcEdge> _edges = new();
    private readonly Dictionary<FcNode, FrameworkElement> _nodeElems = new();
    private readonly Dictionary<FcNode, TextBlock> _nodeLabels = new();
    private readonly List<UIElement> _edgeElems = new();
    private FcNode _selectedNode;
    private FcEdge _selectedEdge;
    private FcNode _connectFrom;
    private FcNode _dragNode;
    private Point _dragOffset;
    private int _idCounter;
    private bool _updatingProps;

    private static readonly Brush NodeIndigo = Frozen(0x4F, 0x46, 0xE5);
    private static readonly Brush NodeGreen = Frozen(0x16, 0xA3, 0x4A);
    private static readonly Brush NodeAmber = Frozen(0xD9, 0x77, 0x06);
    private static readonly Brush NodeTeal = Frozen(0x0F, 0x76, 0x6E);
    private static readonly Brush EdgeBrush = Frozen(0x47, 0x55, 0x69);
    private static readonly Brush SelBrush = Frozen(0x25, 0x63, 0xEB);

    private static readonly Regex NodeRegex = new(
        @"(?<id>[A-Za-z][A-Za-z0-9_]*)\s*(?:\(\[(?<st>[^\]]*)\]\)|\[\[(?<sub>[^\]]*)\]\]|\[(?<p>[^\]]*)\]|\{(?<d>[^}]*)\}|\/(?<io>[^\/]*)\/)",
        RegexOptions.Compiled);

    private static readonly Regex EdgeRegex = new(
        @"(?<from>[A-Za-z][A-Za-z0-9_]*)\s*(?:-{2,3}>|-{3}|-\.->|={2,3}>?)\s*(?:\|(?<lbl>[^|]*)\|)?\s*(?:-{1,2}>)?\s*(?<to>[A-Za-z][A-Za-z0-9_]*)",
        RegexOptions.Compiled);

    public FlowchartDialog(string importMermaid)
    {
        InitializeComponent();
        Board.MouseLeftButtonDown += Board_MouseDown;
        Board.MouseMove += Board_MouseMove;
        Board.MouseLeftButtonUp += Board_MouseUp;

        if (!string.IsNullOrWhiteSpace(importMermaid))
            ImportFromText(importMermaid);
        else
            RebuildBoard();
    }

    private static Brush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    // ================= add / select / delete =================

    private string NextId()
    {
        _idCounter++;
        return _idCounter <= 26 ? ((char)('A' + _idCounter - 1)).ToString() : "N" + _idCounter;
    }

    private FcNode AddNode(FcShape shape, string label)
    {
        var n = new FcNode { Shape = shape, Label = label, Id = NextId() };
        int c = _nodes.Count;
        n.X = 80 + (c % 4) * 230;
        n.Y = 60 + (c / 4) * 150;
        _nodes.Add(n);
        return n;
    }

    private void AddAndSelect(FcShape shape, string label)
    {
        var n = AddNode(shape, label);
        foreach (var o in _nodes) o.IsSelected = false;
        n.IsSelected = true;
        _selectedNode = n;
        _selectedEdge = null;
        RebuildBoard();
        LabelBox.Focus();
        LabelBox.SelectAll();
    }

    private void AddProcess_Click(object sender, RoutedEventArgs e) => AddAndSelect(FcShape.Process, "New step");
    private void AddDecision_Click(object sender, RoutedEventArgs e) => AddAndSelect(FcShape.Decision, "Decide?");
    private void AddStartEnd_Click(object sender, RoutedEventArgs e) => AddAndSelect(FcShape.StartEnd, "Start");
    private void AddData_Click(object sender, RoutedEventArgs e) => AddAndSelect(FcShape.Data, "Input");

    private void Delete_Click(object sender, RoutedEventArgs e) => DeleteSelected();

    private void DeleteSelected()
    {
        if (_selectedNode != null)
        {
            _nodes.Remove(_selectedNode);
            _edges.RemoveAll(x => x.From == _selectedNode || x.To == _selectedNode);
            _selectedNode = null;
            RebuildBoard();
        }
        else if (_selectedEdge != null)
        {
            _edges.Remove(_selectedEdge);
            _selectedEdge = null;
            RebuildBoard();
        }
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        if (_nodes.Count > 0 &&
            MessageBox.Show(this, "Remove all nodes and arrows?", "PalingMD",
                MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK)
            return;
        _nodes.Clear();
        _edges.Clear();
        _selectedNode = null;
        _selectedEdge = null;
        _idCounter = 0;
        RebuildBoard();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            DialogResult = false;
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Delete && Keyboard.FocusedElement is not TextBox)
        {
            DeleteSelected();
            e.Handled = true;
            return;
        }
        base.OnPreviewKeyDown(e);
    }

    // ================= canvas interaction =================

    private void Node_MouseDown(FcNode n, MouseButtonEventArgs e)
    {
        if (ConnectToggle.IsChecked == true)
        {
            if (_connectFrom == null)
            {
                _connectFrom = n;
                Select(n);
            }
            else if (!ReferenceEquals(_connectFrom, n))
            {
                _edges.Add(new FcEdge { From = _connectFrom, To = n });
                _connectFrom = null;
                RebuildBoard();
            }
            e.Handled = true;
            return;
        }

        Select(n);
        var pos = e.GetPosition(Board);
        _dragOffset = new Point(pos.X - n.X, pos.Y - n.Y);
        _dragNode = n;
        Mouse.Capture(Board);
        e.Handled = true;
    }

    private void Board_MouseDown(object sender, MouseButtonEventArgs e)
    {
        // empty canvas click: clear selection / cancel connect
        _connectFrom = null;
        _selectedEdge = null;
        Select(null);
    }

    private void Board_MouseMove(object sender, MouseEventArgs e)
    {
        if (_dragNode == null) return;
        if (e.LeftButton != MouseButtonState.Pressed) { _dragNode = null; return; }
        var pos = e.GetPosition(Board);
        _dragNode.X = Math.Max(0, Math.Min(Board.Width - _dragNode.W, pos.X - _dragOffset.X));
        _dragNode.Y = Math.Max(0, Math.Min(Board.Height - _dragNode.H, pos.Y - _dragOffset.Y));
        if (_nodeElems.TryGetValue(_dragNode, out var el))
        {
            Canvas.SetLeft(el, _dragNode.X);
            Canvas.SetTop(el, _dragNode.Y);
        }
        UpdateEdgesVisual();
    }

    private void Board_MouseUp(object sender, MouseButtonEventArgs e)
    {
        _dragNode = null;
        Mouse.Capture(null);
    }

    private void ConnectToggle_Changed(object sender, RoutedEventArgs e)
    {
        _connectFrom = null;
        UpdateProps();
    }

    private void Select(FcNode node)
    {
        _selectedNode = node;
        _selectedEdge = null;
        foreach (var n in _nodes) n.IsSelected = ReferenceEquals(n, node);
        foreach (var (n, el) in _nodeElems)
        {
            if (el is Grid g && g.Children.Count > 0 && g.Children[0] is Border ring)
                ring.BorderBrush = n.IsSelected ? SelBrush : Brushes.Transparent;
        }
        UpdateEdgesVisual();
        UpdateProps();
    }

    // ================= rendering =================

    private void RebuildBoard()
    {
        Board.Children.Clear();
        _nodeElems.Clear();
        _nodeLabels.Clear();
        _edgeElems.Clear();
        foreach (var e in _edges) DrawEdge(e);
        foreach (var n in _nodes) DrawNode(n);
        UpdateProps();
    }

    private void UpdateEdgesVisual()
    {
        foreach (var el in _edgeElems) Board.Children.Remove(el);
        _edgeElems.Clear();
        foreach (var e in _edges) DrawEdge(e);
    }

    private static Point BorderPoint(FcNode node, Vector dir)
    {
        double dx = Math.Abs(dir.X) < 1e-9 ? double.MaxValue : (node.W / 2 + 3) / Math.Abs(dir.X);
        double dy = Math.Abs(dir.Y) < 1e-9 ? double.MaxValue : (node.H / 2 + 3) / Math.Abs(dir.Y);
        double t = Math.Min(dx, dy);
        var c = node.Center;
        return new Point(c.X + dir.X * t, c.Y + dir.Y * t);
    }

    private void Register(params UIElement[] elements)
    {
        foreach (var el in elements)
        {
            Board.Children.Add(el);
            _edgeElems.Add(el);
        }
    }

    private void DrawEdge(FcEdge edge)
    {
        var a = edge.From.Center;
        var b = edge.To.Center;
        var v = b - a;
        double len = v.Length;
        if (len < 1) return;
        var u = v / len;
        var start = BorderPoint(edge.From, u);
        var end = BorderPoint(edge.To, -u);

        bool selected = ReferenceEquals(edge, _selectedEdge);
        var stroke = selected ? SelBrush : EdgeBrush;

        var line = new Line
        {
            X1 = start.X, Y1 = start.Y, X2 = end.X, Y2 = end.Y,
            Stroke = stroke, StrokeThickness = 2,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        };

        var hit = new Line
        {
            X1 = start.X, Y1 = start.Y, X2 = end.X, Y2 = end.Y,
            Stroke = Brushes.Transparent, StrokeThickness = 14,
            Cursor = Cursors.Hand, Tag = edge
        };
        hit.MouseLeftButtonDown += (s, e) =>
        {
            _connectFrom = null;
            _selectedEdge = edge;
            _selectedNode = null;
            foreach (var n in _nodes) n.IsSelected = false;
            foreach (var (n, el) in _nodeElems)
                if (el is Grid g && g.Children.Count > 0 && g.Children[0] is Border ring)
                    ring.BorderBrush = Brushes.Transparent;
            UpdateEdgesVisual();
            UpdateProps();
            e.Handled = true;
        };

        var back = end - u * 11;
        var perp = new Vector(-u.Y, u.X) * 5.5;
        var head = new Polygon
        {
            Points = { end, back + perp, back - perp },
            Fill = stroke
        };

        Register(line, hit, head);

        if (!string.IsNullOrWhiteSpace(edge.Label))
        {
            var label = new Border
            {
                Background = Brushes.White,
                BorderBrush = Frozen(0xD8, 0xDE, 0xE6),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(5, 1, 5, 1),
                Child = new TextBlock
                {
                    Text = edge.Label,
                    FontSize = 11.5,
                    Foreground = EdgeBrush
                }
            };
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(label, (start.X + end.X) / 2 - label.DesiredSize.Width / 2);
            Canvas.SetTop(label, (start.Y + end.Y) / 2 - label.DesiredSize.Height / 2);
            Register(label);
        }
    }

    private void DrawNode(FcNode n)
    {
        var fill = n.Shape switch
        {
            FcShape.StartEnd => NodeGreen,
            FcShape.Decision => NodeAmber,
            FcShape.Data => NodeTeal,
            _ => NodeIndigo
        };

        UIElement shape = n.Shape switch
        {
            FcShape.Decision => new Polygon
            {
                Points =
                {
                    new Point(n.W / 2, 0), new Point(n.W, n.H / 2),
                    new Point(n.W / 2, n.H), new Point(0, n.H / 2)
                },
                Fill = fill
            },
            FcShape.Data => new Polygon
            {
                Points = { new Point(22, 0), new Point(n.W, 0), new Point(n.W - 22, n.H), new Point(0, n.H) },
                Fill = fill
            },
            _ => new Border
            {
                Background = fill,
                CornerRadius = new CornerRadius(n.Shape == FcShape.StartEnd ? 25 : 8)
            }
        };

        var label = new TextBlock
        {
            Text = n.Label,
            Foreground = Brushes.White,
            FontWeight = FontWeights.SemiBold,
            FontSize = 12.5,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(14, 4, 14, 4)
        };

        var content = new Grid();
        content.Children.Add(shape);
        content.Children.Add(label);

        var ring = new Border
        {
            BorderThickness = new Thickness(2),
            BorderBrush = n.IsSelected ? SelBrush : Brushes.Transparent,
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(2),
            Child = content
        };

        var root = new Grid
        {
            Width = n.W,
            Height = n.H,
            Cursor = Cursors.Hand,
            Tag = n,
            ToolTip = n.Label
        };
        root.Children.Add(ring);
        root.MouseLeftButtonDown += (s, e) => Node_MouseDown(n, e);

        Canvas.SetLeft(root, n.X);
        Canvas.SetTop(root, n.Y);
        Board.Children.Add(root);
        _nodeElems[n] = root;
        _nodeLabels[n] = label;
    }

    // ================= properties panel =================

    private void UpdateProps()
    {
        _updatingProps = true;
        if (_selectedNode != null)
        {
            SelKindText.Text = $"Node {_selectedNode.Id} — {_selectedNode.ShapeName}";
            LabelBox.Text = _selectedNode.Label;
            LabelBox.IsEnabled = true;
        }
        else if (_selectedEdge != null)
        {
            SelKindText.Text = $"Arrow {_selectedEdge.From.Id} → {_selectedEdge.To.Id}";
            LabelBox.Text = _selectedEdge.Label;
            LabelBox.IsEnabled = true;
        }
        else
        {
            SelKindText.Text = ConnectToggle.IsChecked == true
                ? "Connect mode — click the source node, then the target node"
                : "Nothing selected — click a node";
            LabelBox.Text = "";
            LabelBox.IsEnabled = false;
        }
        _updatingProps = false;
    }

    private void LabelBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_updatingProps) return;
        if (_selectedNode != null)
        {
            _selectedNode.Label = LabelBox.Text;
            if (_nodeLabels.TryGetValue(_selectedNode, out var tb)) tb.Text = LabelBox.Text;
            if (_nodeElems.TryGetValue(_selectedNode, out var el)) el.ToolTip = LabelBox.Text;
        }
        else if (_selectedEdge != null)
        {
            _selectedEdge.Label = LabelBox.Text;
            UpdateEdgesVisual();
        }
    }

    // ================= mermaid export / import =================

    private void Insert_Click(object sender, RoutedEventArgs e)
    {
        if (_nodes.Count == 0)
        {
            MessageBox.Show(this, "Add at least one node first.", "PalingMD",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        MermaidBlock = BuildMermaid();
        DialogResult = true;
    }

    private static string CleanLabel(string s)
    {
        s = (s ?? "").Replace("\"", "#quot;").Replace("\r", " ").Replace("\n", " ");
        return Regex.Replace(s, @"[\[\]\{\}\(\)\|/]", " ").Trim();
    }

    private string BuildMermaid()
    {
        var sb = new StringBuilder();
        sb.AppendLine("```mermaid");
        sb.AppendLine("flowchart " + (DirectionBox.SelectedIndex == 1 ? "LR" : "TD"));
        foreach (var n in _nodes)
        {
            string lbl = CleanLabel(n.Label);
            string decl = n.Shape switch
            {
                FcShape.StartEnd => $"{n.Id}([\"{lbl}\"])",
                FcShape.Decision => $"{n.Id}{{\"{lbl}\"}}",
                FcShape.Data => $"{n.Id}[/\"{lbl}\"/]",
                _ => $"{n.Id}[\"{lbl}\"]"
            };
            sb.AppendLine("    " + decl);
        }
        foreach (var e in _edges)
        {
            string lbl = CleanLabel(e.Label);
            sb.AppendLine(lbl.Length == 0
                ? $"    {e.From.Id} --> {e.To.Id}"
                : $"    {e.From.Id} -->|{lbl}| {e.To.Id}");
        }
        sb.Append("```");
        return sb.ToString();
    }

    private FcNode EnsureNode(Dictionary<string, FcNode> map, string id)
    {
        if (!map.TryGetValue(id, out var n))
        {
            n = new FcNode { Id = id, Label = id };
            map[id] = n;
            _nodes.Add(n);
        }
        return n;
    }

    /// <summary>Best-effort import of an existing mermaid flowchart block.</summary>
    private void ImportFromText(string text)
    {
        _nodes.Clear();
        _edges.Clear();
        var map = new Dictionary<string, FcNode>();

        var lines = text.Replace("\r\n", "\n").Split('\n');
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith("```") || line.StartsWith("~~~")) continue;
            if (line.StartsWith("%%")) continue;
            if (line.StartsWith("flowchart", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("graph", StringComparison.OrdinalIgnoreCase))
            {
                if (line.EndsWith("LR", StringComparison.OrdinalIgnoreCase)) DirectionBox.SelectedIndex = 1;
                continue;
            }

            // normalize "A -- label --> B" into "A -->|label| B"
            line = Regex.Replace(line, @"--\s*""?([^""|]+?)""?\s*-->", m => "-->|" + m.Groups[1].Value + "|");

            foreach (Match m in NodeRegex.Matches(line))
            {
                string id = m.Groups["id"].Value;
                string label = m.Groups["p"].Success ? m.Groups["p"].Value
                             : m.Groups["d"].Success ? m.Groups["d"].Value
                             : m.Groups["st"].Success ? m.Groups["st"].Value
                             : m.Groups["io"].Success ? m.Groups["io"].Value
                             : m.Groups["sub"].Success ? m.Groups["sub"].Value
                             : id;
                var shape = m.Groups["d"].Success ? FcShape.Decision
                          : m.Groups["st"].Success ? FcShape.StartEnd
                          : m.Groups["io"].Success ? FcShape.Data
                          : FcShape.Process;
                label = label.Trim().Trim('"');
                if (!map.TryGetValue(id, out var n))
                {
                    n = new FcNode { Id = id, Shape = shape, Label = label };
                    map[id] = n;
                    _nodes.Add(n);
                }
                else
                {
                    n.Label = label;
                    n.Shape = shape;
                }
            }

            foreach (Match m in EdgeRegex.Matches(line))
            {
                var from = EnsureNode(map, m.Groups["from"].Value);
                var to = EnsureNode(map, m.Groups["to"].Value);
                string lbl = m.Groups["lbl"].Success ? m.Groups["lbl"].Value.Trim().Trim('"') : "";
                if (!ReferenceEquals(from, to))
                    _edges.Add(new FcEdge { From = from, To = to, Label = lbl });
            }
        }

        // don't collide with imported ids when adding new nodes
        _idCounter = _nodes
            .Select(n => n.Id)
            .Where(s => s.Length == 1 && s[0] >= 'A' && s[0] <= 'Z')
            .Select(s => s[0] - 'A' + 1)
            .DefaultIfEmpty(0)
            .Max();

        Layout();
        RebuildBoard();
    }

    /// <summary>Simple top-down auto-layout for imported diagrams.</summary>
    private void Layout()
    {
        if (_nodes.Count == 0) return;

        var level = _nodes.ToDictionary(n => n, _ => 0);
        var indeg = _nodes.ToDictionary(n => n, _ => 0);
        foreach (var e in _edges)
            if (indeg.ContainsKey(e.To)) indeg[e.To]++;

        var queue = new Queue<FcNode>(_nodes.Where(n => indeg[n] == 0));
        if (queue.Count == 0) queue.Enqueue(_nodes[0]);
        while (queue.Count > 0)
        {
            var n = queue.Dequeue();
            foreach (var e in _edges.Where(x => ReferenceEquals(x.From, n)))
            {
                if (level.TryGetValue(e.To, out var lv) && lv < level[n] + 1)
                {
                    level[e.To] = level[n] + 1;
                    queue.Enqueue(e.To);
                }
            }
        }

        double y = 50;
        foreach (var g in _nodes.GroupBy(n => level[n]).OrderBy(g => g.Key))
        {
            double x = 60;
            foreach (var n in g)
            {
                n.X = x;
                n.Y = y;
                x += n.W + 70;
            }
            y += 150;
        }
    }
}
