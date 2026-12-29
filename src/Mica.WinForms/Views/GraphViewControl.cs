using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text.Json;
using DevExpress.XtraEditors;
using Mica.Domain.Contracts;
using Mica.Domain.Entities;
using Mica.Domain.Enums;
using Mica.WinForms.Infrastructure;

namespace Mica.WinForms.Views;

public sealed record GraphNodeLinkRequest(
    string SourceKind,
    Guid SourceId,
    string SourceLabel,
    string TargetKind,
    Guid TargetId,
    string TargetLabel);

/// <summary>
/// Interactive Obsidian-style relational graph visualizing Spaces, Notes/Tasks, linked Code Files, and semantic edges.
/// </summary>
public sealed class GraphViewControl : XtraUserControl, IWorkspaceView
{
    public enum GraphNodeKind
    {
        Space,
        Note,
        Task,
        FileLink
    }

    private sealed class GraphNode
    {
        public string Key { get; init; } = string.Empty;
        public Guid EntityId { get; init; }
        public GraphNodeKind Kind { get; init; }
        public string Label { get; init; } = string.Empty;
        public string Subtitle { get; init; } = string.Empty;
        public string? FilePath { get; init; }
        public bool IsWarning { get; init; }
        public bool IsDone { get; init; }
        public float X { get; set; }
        public float Y { get; set; }
        public float Radius { get; set; }
        public int Degree { get; set; }
    }

    private sealed record GraphEdge(
        GraphNode From,
        GraphNode To,
        string Label,
        bool IsDashed,
        bool IsAccent);

    private sealed class GraphCanvas : Control
    {
        public GraphCanvas()
        {
            SetStyle(
                ControlStyles.AllPaintingInWmPaint |
                ControlStyles.UserPaint |
                ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.ResizeRedraw,
                true);
        }
    }

    private sealed record SavedNodePos(float X, float Y);

    private static readonly string LayoutFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Mica",
        "graph_layout.json");

    private readonly ToolTip _toolTip = new();
    private readonly Panel _topBar;
    private readonly Panel _topDivider;
    private readonly MicaSegmentHost _floatingToolbar;
    private readonly MicaIconButton _btnScopeToggle;
    private readonly MicaIconButton _btnFilesToggle;
    private readonly MicaIconButton _btnEditLayout;
    private readonly MicaIconButton _btnSaveLayout;
    private readonly MicaIconButton _btnRelayout;
    private readonly TextEdit _txtFilter;
    private readonly LabelControl _lblStats;
    private readonly LabelControl _lblHint;
    private readonly GraphCanvas _canvas;

    private readonly List<GraphNode> _nodes = [];
    private readonly List<GraphEdge> _edges = [];
    private Dictionary<string, SavedNodePos> _savedPositions = [];

    private IReadOnlyList<Space> _spaces = [];
    private IReadOnlyList<SpaceRelation> _spaceRelations = [];
    private IReadOnlyList<WorkspaceItem> _allItems = [];
    private HashSet<Guid> _visibleScopeIds = [];
    private Guid? _selectedItemId;

    private MicaThemeManager? _theme;
    private ILocalizationService? _loc;
    private bool _scopeOnly;
    private bool _showFiles = true;
    private bool _editMode;
    private bool _layoutDirty;

    private float _zoom = 1.0f;
    private PointF _pan = new(0, 0);
    private GraphNode? _hoveredNode;
    private GraphNode? _selectedNode;
    private GraphNode? _draggingNode;
    private readonly Dictionary<GraphNode, RectangleF> _drawnLabelRects = [];
    private bool _isPanning;
    private bool _didPan;
    private bool _hasFittedOnce;
    private Point _lastMouse;
    private Point _mouseDownPoint;
    private RectangleF _btnZoomOutRect;
    private RectangleF _btnZoomInRect;
    private RectangleF _btnZoomFitRect;

    public GraphViewControl()
    {
        Dock = DockStyle.Fill;

        _topBar = new Panel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(16, 6, 16, 6) };
        _topDivider = new Panel { Dock = DockStyle.Top, Height = 1 };

        var leftBar = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false };
        _floatingToolbar = new MicaSegmentHost { Padding = new Padding(4, 3, 4, 3), CornerRadius = 8, Margin = new Padding(0, 0, 12, 0) };
        _btnScopeToggle = new MicaIconButton { Size = new Size(30, 28), Glyph = MicaGlyph.AllItems, IconSize = 16, Margin = new Padding(0, 0, 3, 0) };
        _btnFilesToggle = new MicaIconButton { Size = new Size(30, 28), Glyph = MicaGlyph.FileCode, IconSize = 16, IsActive = true, Margin = new Padding(0, 0, 3, 0) };
        _btnEditLayout = new MicaIconButton { Size = new Size(30, 28), Glyph = MicaGlyph.NewNote, IconSize = 16, Margin = new Padding(0, 0, 3, 0) };
        _btnSaveLayout = new MicaIconButton { Size = new Size(30, 28), Glyph = MicaGlyph.VerifyLinks, IconSize = 16, Visible = false, Margin = new Padding(0, 0, 3, 0) };
        _btnRelayout = new MicaIconButton { Size = new Size(30, 28), Glyph = MicaGlyph.Backlink, IconSize = 16, Margin = new Padding(0, 0, 6, 0) };

        _btnScopeToggle.Click += (_, _) =>
        {
            _scopeOnly = !_scopeOnly;
            UpdateHeaderLabels();
            RebuildGraph(relayout: true);
        };
        _btnFilesToggle.Click += (_, _) =>
        {
            _showFiles = !_showFiles;
            _btnFilesToggle.IsActive = _showFiles;
            UpdateHeaderLabels();
            RebuildGraph(relayout: true);
        };
        _btnEditLayout.Click += (_, _) =>
        {
            _editMode = !_editMode;
            _btnEditLayout.IsActive = _editMode;
            _btnSaveLayout.Visible = _editMode || _layoutDirty;
            UpdateHeaderLabels();
            _canvas.Invalidate();
        };
        _btnSaveLayout.Click += (_, _) =>
        {
            SaveCustomLayout();
            _layoutDirty = false;
            _editMode = false;
            _btnEditLayout.IsActive = false;
            _btnSaveLayout.Visible = false;
            UpdateHeaderLabels();
            _canvas.Invalidate();
        };
        _btnRelayout.Click += (_, _) =>
        {
            _savedPositions.Clear();
            TryDeleteSavedLayoutFile();
            _layoutDirty = false;
            _zoom = 1.0f;
            _pan = new PointF(0, 0);
            RebuildGraph(relayout: true);
        };

        _txtFilter = new TextEdit { Font = new Font("Segoe UI", 8.75f) };
        var filterBox = new MicaRoundedBox(_txtFilter, 6, new Padding(8, 4, 6, 3)) { Size = new Size(180, 28), Margin = new Padding(0) };

        _floatingToolbar.Controls.AddRange([_btnScopeToggle, _btnFilesToggle, _btnEditLayout, _btnSaveLayout, _btnRelayout, filterBox]);
        LoadSavedLayout();

        _lblStats = new LabelControl { Padding = new Padding(2, 9, 0, 0) };
        _lblStats.Appearance.Font = new Font("Segoe UI Semibold", 8.75f);

        leftBar.Controls.AddRange([_floatingToolbar, _lblStats]);

        _lblHint = new LabelControl { Dock = DockStyle.Right, Padding = new Padding(0, 9, 0, 0) };
        _lblHint.Appearance.Font = new Font("Segoe UI", 8.5f);

        _topBar.Controls.Add(leftBar);
        _topBar.Controls.Add(_lblHint);
        _topBar.SizeChanged += (_, _) => _lblHint.Visible = _topBar.Width >= 820;

        _canvas = new GraphCanvas { Dock = DockStyle.Fill, Cursor = Cursors.Hand };
        _txtFilter.TextChanged += (_, _) => _canvas.Invalidate();
        _canvas.Paint += OnCanvasPaint;
        _canvas.MouseDown += OnCanvasMouseDown;
        _canvas.MouseMove += OnCanvasMouseMove;
        _canvas.MouseUp += OnCanvasMouseUp;
        _canvas.MouseWheel += OnCanvasMouseWheel;
        _canvas.DoubleClick += OnCanvasDoubleClick;
        _canvas.TabStop = true;
        _canvas.KeyDown += OnCanvasKeyDown;
        _canvas.Resize += (_, _) =>
        {
            if (!_hasFittedOnce && _canvas.Width > 200 && _canvas.Height > 200 && _nodes.Count > 0)
            {
                FitToCanvas();
                _hasFittedOnce = true;
            }
            _canvas.Invalidate();
        };

        Controls.Add(_canvas);
        Controls.Add(_topDivider);
        Controls.Add(_topBar);
    }

    public WorkspaceViewMode ViewMode => WorkspaceViewMode.Graph;

    public Control AsControl => this;

    public event EventHandler<Guid>? ItemSelected;
    public event EventHandler<Guid>? ItemActivated;
    public event EventHandler<Guid>? SpaceActivated;
    public event EventHandler<string>? FileOpenRequested;
    public event EventHandler<Guid>? ItemDeleteRequested;
    public event EventHandler<Guid>? SpaceDeleteRequested;
    public event EventHandler<Guid>? FileLinkRemoveRequested;
    public event EventHandler<GraphNodeLinkRequest>? QuickLinkRequested;

    public void BindWorkspaceGraph(
        IReadOnlyList<Space> spaces,
        IReadOnlyList<SpaceRelation> spaceRelations,
        IReadOnlyList<WorkspaceItem> allItems,
        IReadOnlyList<WorkspaceItemRow> scopedRows,
        WorkspaceItem? selectedItem)
    {
        _spaces = spaces;
        _spaceRelations = spaceRelations;
        _allItems = allItems;
        _visibleScopeIds = scopedRows.Select(r => r.Id).ToHashSet();
        _selectedItemId = selectedItem?.Id;
        RebuildGraph(relayout: _nodes.Count == 0);
    }

    public void BindItems(IReadOnlyList<WorkspaceItemRow> rows, WorkspaceItem? selectedItem)
    {
        _visibleScopeIds = rows.Select(r => r.Id).ToHashSet();
        _selectedItemId = selectedItem?.Id;
        _canvas.Invalidate();
    }

    public void ApplyTheme(MicaThemeManager theme)
    {
        _theme = theme;
        var p = theme.Current;
        BackColor = p.Canvas;
        _topBar.BackColor = p.Sidebar;
        _topDivider.BackColor = p.Border;
        _canvas.BackColor = p.Canvas;
        _lblStats.Appearance.ForeColor = p.Muted;
        _lblStats.Appearance.Options.UseForeColor = true;
        _lblHint.Appearance.ForeColor = p.Muted;
        _lblHint.Appearance.Options.UseForeColor = true;

        _btnScopeToggle.ApplyTheme(p);
        _btnFilesToggle.ApplyTheme(p);
        _btnEditLayout.ApplyTheme(p);
        _btnSaveLayout.ApplyTheme(p);
        _btnRelayout.ApplyTheme(p);
        _floatingToolbar.ApplyTheme(p);
        theme.StyleTextEdit(_txtFilter, p.Card, framed: true);
        _canvas.Invalidate();
    }

    public void ApplyLocalization(ILocalizationService localization)
    {
        _loc = localization;
        UpdateHeaderLabels();
    }

    private void UpdateHeaderLabels()
    {
        var tr = _loc?.CurrentLanguage == "tr";
        _btnScopeToggle.IsActive = _scopeOnly;
        _btnFilesToggle.IsActive = _showFiles;
        _btnEditLayout.IsActive = _editMode;
        _btnSaveLayout.IsActive = _layoutDirty;

        _toolTip.SetToolTip(_btnScopeToggle, _scopeOnly
            ? (tr ? "Kapsam: Aktif Alan (Tüm çalışma alanı için tıkla)" : "Scope: Active Space (click for All Workspace)")
            : (tr ? "Kapsam: Tüm Çalışma Alanı (Aktif alan için tıkla)" : "Scope: All Workspace (click for Active Space)"));
        _toolTip.SetToolTip(_btnFilesToggle, _showFiles
            ? (tr ? "Bağlı Dosyalar: Açık" : "Linked Files: Visible")
            : (tr ? "Bağlı Dosyalar: Gizli" : "Linked Files: Hidden"));
        _toolTip.SetToolTip(_btnEditLayout, _editMode
            ? (tr ? "Düzenleme Modu: Açık (Düğümleri sürükle ve Kaydet'e bas)" : "Edit Mode: On (Drag nodes and click Save)")
            : (tr ? "Düzenleme Modu (Düğümleri sürükleyip düzeni kaydet)" : "Edit Layout Mode (Drag nodes and save layout)"));
        _toolTip.SetToolTip(_btnSaveLayout, tr ? "Özel Düğüm Düzenini Kaydet" : "Save Custom Node Layout");
        _toolTip.SetToolTip(_btnRelayout, tr ? "Otomatik Yerleşimi Sıfırla" : "Reset Auto Layout");

        _txtFilter.Properties.NullValuePrompt = _loc?.GetString("Graph.FilterPlaceholder") ?? "Filter nodes...";
        _lblHint.Text = _editMode
            ? (tr ? "Düzenleme Modu: Düğümleri istediğin yere sürükle, ardından Kaydet (✓) ikonuna tıkla" : "Edit Mode: Drag nodes to arrange, then click Save (✓)")
            : (tr ? "Sürükle: Taşı/Kaydır  •  Sağ tık: Bağla / Sil  •  Çift tık: Aç" : "Drag: Move/Pan  •  Right-click: Link / Delete  •  Double-click: Open");

        if (_theme is not null)
        {
            _btnScopeToggle.ApplyTheme(_theme.Current);
            _btnFilesToggle.ApplyTheme(_theme.Current);
            _btnEditLayout.ApplyTheme(_theme.Current);
            _btnSaveLayout.ApplyTheme(_theme.Current);
            _btnRelayout.ApplyTheme(_theme.Current);
        }
    }

    private int EstimateNodeCount() => _spaces.Count + _allItems.Count;

    private void RebuildGraph(bool relayout)
    {
        var previousPositions = _nodes.ToDictionary(n => n.Key, n => new PointF(n.X, n.Y));
        _nodes.Clear();
        _edges.Clear();

        var itemsToRender = _scopeOnly && _visibleScopeIds.Count > 0
            ? _allItems.Where(i => _visibleScopeIds.Contains(i.Id)).ToList()
            : _allItems.ToList();

        var spaceNodeMap = new Dictionary<Guid, GraphNode>();
        var itemNodeMap = new Dictionary<Guid, GraphNode>();
        var fileNodeMap = new Dictionary<string, GraphNode>(StringComparer.OrdinalIgnoreCase);

        foreach (var space in _spaces)
        {
            if (_scopeOnly && itemsToRender.Count > 0 && !itemsToRender.Any(i => i.SpaceItems.Any(si => si.SpaceId == space.Id)))
            {
                continue;
            }

            var node = new GraphNode
            {
                Key = $"space:{space.Id}",
                EntityId = space.Id,
                Kind = GraphNodeKind.Space,
                Label = space.Name,
                Subtitle = string.IsNullOrWhiteSpace(space.Description) ? "Space" : space.Description,
                Radius = 21f
            };
            spaceNodeMap[space.Id] = node;
            _nodes.Add(node);
        }

        foreach (var item in itemsToRender)
        {
            var kind = item.IsTaskEnabled ? GraphNodeKind.Task : GraphNodeKind.Note;
            var node = new GraphNode
            {
                Key = $"item:{item.Id}",
                EntityId = item.Id,
                Kind = kind,
                Label = item.Title,
                Subtitle = item.IsTaskEnabled ? $"{item.TaskStatus} · {item.Priority}" : "Note",
                IsDone = item.IsTaskEnabled && item.TaskStatus == WorkTaskStatus.Done,
                Radius = item.IsTaskEnabled ? 15f : 14f
            };
            itemNodeMap[item.Id] = node;
            _nodes.Add(node);

            if (_showFiles)
            {
                foreach (var link in item.FileLinks)
                {
                    var fKey = $"file:{link.OriginalPath}";
                    if (!fileNodeMap.TryGetValue(fKey, out var fileNode))
                    {
                        fileNode = new GraphNode
                        {
                            Key = fKey,
                            EntityId = link.Id,
                            Kind = GraphNodeKind.FileLink,
                            Label = link.DisplayName,
                            Subtitle = link.OriginalPath,
                            FilePath = link.OriginalPath,
                            IsWarning = link.Status == FileLinkStatus.Detached,
                            Radius = 11.5f
                        };
                        fileNodeMap[fKey] = fileNode;
                        _nodes.Add(fileNode);
                    }

                    _edges.Add(new GraphEdge(node, fileNode, link.IsDirectory ? "repo" : "file", IsDashed: true, IsAccent: false));
                }
            }
        }

        foreach (var space in _spaces)
        {
            if (space.ParentSpaceId.HasValue &&
                spaceNodeMap.TryGetValue(space.ParentSpaceId.Value, out var parentNode) &&
                spaceNodeMap.TryGetValue(space.Id, out var childNode))
            {
                _edges.Add(new GraphEdge(parentNode, childNode, "parent", IsDashed: true, IsAccent: false));
            }
        }

        foreach (var sr in _spaceRelations)
        {
            if (spaceNodeMap.TryGetValue(sr.SourceSpaceId, out var src) &&
                spaceNodeMap.TryGetValue(sr.TargetSpaceId, out var dst))
            {
                _edges.Add(new GraphEdge(src, dst, sr.RelationLabel, IsDashed: false, IsAccent: true));
            }
        }

        foreach (var item in itemsToRender)
        {
            if (!itemNodeMap.TryGetValue(item.Id, out var itemNode))
            {
                continue;
            }

            foreach (var si in item.SpaceItems)
            {
                if (spaceNodeMap.TryGetValue(si.SpaceId, out var spaceNode))
                {
                    _edges.Add(new GraphEdge(spaceNode, itemNode, string.Empty, IsDashed: false, IsAccent: false));
                }
            }

            foreach (var rel in item.OutgoingRelations)
            {
                if (itemNodeMap.TryGetValue(rel.TargetItemId, out var targetNode))
                {
                    _edges.Add(new GraphEdge(itemNode, targetNode, rel.RelationLabel, IsDashed: false, IsAccent: true));
                }
            }
        }

        foreach (var edge in _edges)
        {
            edge.From.Degree++;
            edge.To.Degree++;
        }

        // Degree-scaled Obsidian-style node radii while keeping Space/Task/Note/File distinction clear
        foreach (var node in _nodes)
        {
            var baseR = node.Kind switch
            {
                GraphNodeKind.Space => 12.5f,
                GraphNodeKind.FileLink => 8.5f,
                _ => 9.5f
            };
            node.Radius = MathF.Min(20f, baseR + MathF.Sqrt(node.Degree) * 2.1f);
        }

        var hadPrevious = previousPositions.Count > 0;
        var appliedSaved = 0;
        if (_savedPositions.Count > 0)
        {
            foreach (var n in _nodes)
            {
                if (_savedPositions.TryGetValue(n.Key, out var sp))
                {
                    n.X = sp.X;
                    n.Y = sp.Y;
                    appliedSaved++;
                }
            }
        }

        if (!relayout && hadPrevious)
        {
            // Preserve every existing node's exact position and keep current pan/zoom untouched!
            var placed = new List<GraphNode>(_nodes.Count);
            var newlyAdded = new List<GraphNode>();
            foreach (var n in _nodes)
            {
                if (previousPositions.TryGetValue(n.Key, out var pt))
                {
                    n.X = pt.X;
                    n.Y = pt.Y;
                    placed.Add(n);
                }
                else if (_savedPositions.TryGetValue(n.Key, out var sp))
                {
                    n.X = sp.X;
                    n.Y = sp.Y;
                    placed.Add(n);
                }
                else
                {
                    newlyAdded.Add(n);
                }
            }

            // Place any newly added node neatly next to its connected neighbor (or current viewport center)
            var viewCenter = ScreenToWorld(new Point(_canvas.Width / 2, _canvas.Height / 2));
            for (var i = 0; i < newlyAdded.Count; i++)
            {
                var added = newlyAdded[i];
                var anchor = _edges
                    .Where(e => e.From == added || e.To == added)
                    .Select(e => e.From == added ? e.To : e.From)
                    .FirstOrDefault(nb => placed.Contains(nb));

                var baseX = anchor?.X ?? viewCenter.X;
                var baseY = anchor?.Y ?? viewCenter.Y;
                var angle = (i * 1.15) + 0.55;
                added.X = baseX + (float)(Math.Cos(angle) * 115.0);
                added.Y = baseY + (float)(Math.Sin(angle) * 95.0);
                placed.Add(added);
            }
        }
        else if (appliedSaved == _nodes.Count && _nodes.Count > 0)
        {
            if (!_hasFittedOnce || relayout)
            {
                FitToCanvas();
                _hasFittedOnce = true;
            }
        }
        else
        {
            RunForceLayout();
            ApplySavedOverrides();
            FitToCanvas();
            _hasFittedOnce = true;
        }

        _lblStats.Text = _loc?.CurrentLanguage == "tr"
            ? $"{_nodes.Count} düğüm  ·  {_edges.Count} bağ"
            : $"{_nodes.Count} nodes  ·  {_edges.Count} links";

        _canvas.Invalidate();
    }

    private void RunForceLayout()
    {
        if (_nodes.Count == 0)
        {
            return;
        }

        // Seed deterministic positions around generous rings so interconnected clusters never bunch together
        for (var i = 0; i < _nodes.Count; i++)
        {
            var angle = (2.0 * Math.PI * i) / _nodes.Count;
            var ring = _nodes[i].Kind switch
            {
                GraphNodeKind.Space => 300f,
                GraphNodeKind.FileLink => 740f,
                _ => 520f
            };
            _nodes[i].X = (float)(Math.Cos(angle) * ring);
            _nodes[i].Y = (float)(Math.Sin(angle) * ring);
        }

        var dispX = new float[_nodes.Count];
        var dispY = new float[_nodes.Count];
        var indexOf = _nodes.Select((n, idx) => (n, idx)).ToDictionary(x => x.n, x => x.idx);

        for (var iter = 0; iter < 180; iter++)
        {
            Array.Clear(dispX);
            Array.Clear(dispY);

            // Stronger repulsion to give every node generous breathing room
            for (var i = 0; i < _nodes.Count; i++)
            {
                for (var j = i + 1; j < _nodes.Count; j++)
                {
                    var dx = _nodes[i].X - _nodes[j].X;
                    var dy = _nodes[i].Y - _nodes[j].Y;
                    var distSq = dx * dx + dy * dy + 0.01f;
                    var dist = MathF.Sqrt(distSq);
                    var force = 92000f / distSq;
                    var fx = (dx / dist) * force;
                    var fy = (dy / dist) * force;
                    dispX[i] += fx;
                    dispY[i] += fy;
                    dispX[j] -= fx;
                    dispY[j] -= fy;
                }
            }

            // Spring attraction along all nested/semantic edges
            foreach (var edge in _edges)
            {
                if (!indexOf.TryGetValue(edge.From, out var a) || !indexOf.TryGetValue(edge.To, out var b))
                {
                    continue;
                }

                var dx = _nodes[b].X - _nodes[a].X;
                var dy = _nodes[b].Y - _nodes[a].Y;
                var dist = MathF.Sqrt(dx * dx + dy * dy) + 0.01f;
                var targetDist = edge.From.Kind == GraphNodeKind.Space && edge.To.Kind != GraphNodeKind.Space ? 250f : 310f;
                var pull = (dist - targetDist) * 0.045f;
                var fx = (dx / dist) * pull;
                var fy = (dy / dist) * pull;
                dispX[a] += fx;
                dispY[a] += fy;
                dispX[b] -= fx;
                dispY[b] -= fy;
            }

            // Gentle center gravity
            for (var i = 0; i < _nodes.Count; i++)
            {
                dispX[i] -= _nodes[i].X * 0.003f;
                dispY[i] -= _nodes[i].Y * 0.003f;

                var mag = MathF.Sqrt(dispX[i] * dispX[i] + dispY[i] * dispY[i]);
                if (mag > 0.1f)
                {
                    var clamped = MathF.Min(mag, 32f);
                    _nodes[i].X += (dispX[i] / mag) * clamped;
                    _nodes[i].Y += (dispY[i] / mag) * clamped;
                }
            }
        }

        // Post-layout bounding-box separation so neighboring node labels have room and never stack on top of each other
        const float minDx = 154f;
        const float minDy = 56f;
        for (var pass = 0; pass < 45; pass++)
        {
            var moved = false;
            for (var i = 0; i < _nodes.Count; i++)
            {
                for (var j = i + 1; j < _nodes.Count; j++)
                {
                    var dx = _nodes[j].X - _nodes[i].X;
                    var dy = _nodes[j].Y - _nodes[i].Y;
                    var overlapX = minDx - MathF.Abs(dx);
                    var overlapY = minDy - MathF.Abs(dy);
                    if (overlapX > 0f && overlapY > 0f)
                    {
                        moved = true;
                        if (overlapX < overlapY)
                        {
                            var push = (overlapX * 0.52f) * (dx >= 0f ? 1f : -1f);
                            _nodes[i].X -= push;
                            _nodes[j].X += push;
                        }
                        else
                        {
                            var push = (overlapY * 0.52f) * (dy >= 0f ? 1f : -1f);
                            _nodes[i].Y -= push;
                            _nodes[j].Y += push;
                        }
                    }
                }
            }

            if (!moved)
            {
                break;
            }
        }
    }

    private void FitToCanvas()
    {
        if (_nodes.Count == 0 || _canvas.Width < 160 || _canvas.Height < 160)
        {
            return;
        }

        var minX = _nodes.Min(n => n.X - n.Radius - 90f);
        var maxX = _nodes.Max(n => n.X + n.Radius + 90f);
        var minY = _nodes.Min(n => n.Y - n.Radius - 40f);
        var maxY = _nodes.Max(n => n.Y + n.Radius + 50f);

        var spanX = MathF.Max(120f, maxX - minX);
        var spanY = MathF.Max(120f, maxY - minY);
        var fitZoom = MathF.Min((_canvas.Width * 0.88f) / spanX, (_canvas.Height * 0.84f) / spanY);
        _zoom = Math.Clamp(fitZoom, 0.48f, 1.35f);

        var midX = (minX + maxX) * 0.5f;
        var midY = (minY + maxY) * 0.5f;
        _pan = new PointF(-midX * _zoom, -midY * _zoom);
        _hasFittedOnce = true;
    }

    private PointF WorldToScreen(float wx, float wy)
    {
        var cx = _canvas.Width * 0.5f + _pan.X;
        var cy = _canvas.Height * 0.5f + _pan.Y;
        return new PointF(cx + wx * _zoom, cy + wy * _zoom);
    }

    private PointF ScreenToWorld(Point pt)
    {
        var cx = _canvas.Width * 0.5f + _pan.X;
        var cy = _canvas.Height * 0.5f + _pan.Y;
        return new PointF((pt.X - cx) / _zoom, (pt.Y - cy) / _zoom);
    }

    private GraphNode? HitTestNode(Point screenPt)
    {
        // 1. Screen-space circle hit test with generous minimum hit radius (always selectable even when zoomed out)
        GraphNode? bestCircle = null;
        var bestDistSq = float.MaxValue;
        foreach (var n in _nodes)
        {
            var pt = WorldToScreen(n.X, n.Y);
            var r = n.Radius * MathF.Sqrt(_zoom);
            var hitR = MathF.Max(r + 8f, 16f);
            var dx = screenPt.X - pt.X;
            var dy = screenPt.Y - pt.Y;
            var dSq = dx * dx + dy * dy;
            if (dSq <= hitR * hitR && dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestCircle = n;
            }
        }

        if (bestCircle is not null)
        {
            return bestCircle;
        }

        // 2. Fallback: allow clicking directly on any visible node label pill
        foreach (var (node, rect) in _drawnLabelRects)
        {
            if (rect.Contains(screenPt.X, screenPt.Y))
            {
                return node;
            }
        }

        return null;
    }

    private void OnCanvasPaint(object? sender, PaintEventArgs e)
    {
        var p = _theme?.Current ?? MicaPalette.CrystalCharcoalDark;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(p.Canvas);

        // Subtle alignment dot-grid when Graph Edit Mode is active
        if (_editMode)
        {
            using var dotBrush = new SolidBrush(Color.FromArgb(42, p.Accent));
            for (var gx = 20; gx < _canvas.Width; gx += 32)
            {
                for (var gy = 20; gy < _canvas.Height; gy += 32)
                {
                    g.FillRectangle(dotBrush, gx, gy, 2, 2);
                }
            }
        }

        if (_nodes.Count == 0)
        {
            var msg = _loc?.CurrentLanguage == "tr"
                ? "İlişki ağını görmek için notlar, alanlar veya kod dosyaları ekle."
                : "Add spaces, notes, tasks, or linked code files to explore your relational graph.";
            using var emptyFont = new Font("Segoe UI", 10.5f);
            TextRenderer.DrawText(g, msg, emptyFont, _canvas.ClientRectangle, p.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            return;
        }

        var query = _txtFilter.Text.Trim();
        var hasFilter = !string.IsNullOrWhiteSpace(query);
        var filterMatches = new HashSet<GraphNode>();
        if (hasFilter)
        {
            foreach (var n in _nodes)
            {
                if (n.Label.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                    n.Subtitle.Contains(query, StringComparison.OrdinalIgnoreCase))
                {
                    filterMatches.Add(n);
                }
            }
        }

        var activeNode = _hoveredNode
            ?? (_selectedNode is not null && _nodes.Contains(_selectedNode) ? _selectedNode : null)
            ?? _nodes.FirstOrDefault(n => n.Kind is GraphNodeKind.Note or GraphNodeKind.Task && n.EntityId == _selectedItemId);
        var neighborSet = new HashSet<GraphNode>();
        if (activeNode is not null)
        {
            neighborSet.Add(activeNode);
            foreach (var edge in _edges)
            {
                if (edge.From == activeNode) neighborSet.Add(edge.To);
                if (edge.To == activeNode) neighborSet.Add(edge.From);
            }
        }

        // Draw edges
        using var edgeLabelFont = new Font("Segoe UI", 7.75f);
        foreach (var edge in _edges)
        {
            var matchesFilterEdge = !hasFilter || (filterMatches.Contains(edge.From) || filterMatches.Contains(edge.To));
            var isHighlighted = hasFilter
                ? (filterMatches.Contains(edge.From) && filterMatches.Contains(edge.To)) ||
                  (_hoveredNode is not null && (edge.From == _hoveredNode || edge.To == _hoveredNode))
                : activeNode is not null && (edge.From == activeNode || edge.To == activeNode);

            var alpha = hasFilter
                ? (isHighlighted ? 235 : (matchesFilterEdge ? 115 : 28))
                : (activeNode is null ? 130 : (isHighlighted ? 235 : 42));
            var baseCol = edge.IsAccent ? p.Accent : p.Muted;
            var edgeColor = Color.FromArgb(alpha, baseCol);
            using var pen = new Pen(edgeColor, isHighlighted ? 1.8f : 1.1f);
            if (edge.IsDashed)
            {
                pen.DashStyle = DashStyle.Dash;
            }

            var p1 = WorldToScreen(edge.From.X, edge.From.Y);
            var p2 = WorldToScreen(edge.To.X, edge.To.Y);

            if (edge.IsAccent)
            {
                var dx = p2.X - p1.X;
                var dy = p2.Y - p1.Y;
                var dist = MathF.Sqrt(dx * dx + dy * dy);
                if (dist > 4f)
                {
                    var ux = dx / dist;
                    var uy = dy / dist;
                    var targetRadius = edge.To.Radius * MathF.Sqrt(_zoom) + 2f;
                    var tip = new PointF(p2.X - ux * targetRadius, p2.Y - uy * targetRadius);
                    var arrowLen = isHighlighted ? 9.5f : 7.5f;
                    var wing = isHighlighted ? 3.8f : 3.1f;
                    var arrowBase = new PointF(tip.X - ux * arrowLen, tip.Y - uy * arrowLen);
                    var leftWing = new PointF(arrowBase.X - uy * wing, arrowBase.Y + ux * wing);
                    var rightWing = new PointF(arrowBase.X + uy * wing, arrowBase.Y - ux * wing);

                    g.DrawLine(pen, p1, arrowBase);
                    using var arrowBrush = new SolidBrush(edgeColor);
                    g.FillPolygon(arrowBrush, [tip, leftWing, rightWing]);
                }
            }
            else
            {
                g.DrawLine(pen, p1, p2);
            }

            if (!string.IsNullOrWhiteSpace(edge.Label) && isHighlighted)
            {
                var mx = (p1.X + p2.X) * 0.5f;
                var my = (p1.Y + p2.Y) * 0.5f;
                var sz = TextRenderer.MeasureText(edge.Label, edgeLabelFont, Size.Empty, TextFormatFlags.NoPadding);
                var labelRect = new Rectangle((int)(mx - sz.Width * 0.5f), (int)(my - sz.Height * 0.5f) - 2, sz.Width + 4, sz.Height + 2);
                TextRenderer.DrawText(
                    g,
                    edge.Label,
                    edgeLabelFont,
                    labelRect,
                    Color.FromArgb(245, baseCol),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }

        // Pass 1: Draw all node circles cleanly
        var screenPositions = new Dictionary<GraphNode, (PointF Pt, float Radius, bool Dimmed, bool IsSelected)>(_nodes.Count);
        foreach (var node in _nodes)
        {
            var pt = WorldToScreen(node.X, node.Y);
            var r = node.Radius * MathF.Sqrt(_zoom);
            var dimmed = hasFilter
                ? !filterMatches.Contains(node)
                : activeNode is not null && !neighborSet.Contains(node);

            var baseColor = node.Kind switch
            {
                GraphNodeKind.Space => p.Accent,
                GraphNodeKind.Task => node.IsDone ? p.Success : Color.FromArgb(128, 178, 255),
                GraphNodeKind.FileLink => node.IsWarning ? p.Warning : p.Success,
                _ => p.Text
            };

            var fillColor = Color.FromArgb(dimmed ? 55 : 235, baseColor);
            var isSelected = node == activeNode || node == _selectedNode || (_selectedItemId.HasValue && node.EntityId == _selectedItemId.Value);
            screenPositions[node] = (pt, r, dimmed, isSelected);

            if (!dimmed && (isSelected || node.Kind == GraphNodeKind.Space))
            {
                var haloR = r + (isSelected ? 8f : 4.5f);
                using var haloBrush = new SolidBrush(Color.FromArgb(isSelected ? 54 : 28, baseColor));
                g.FillEllipse(haloBrush, pt.X - haloR, pt.Y - haloR, haloR * 2, haloR * 2);
            }

            using (var fill = new SolidBrush(fillColor))
            {
                g.FillEllipse(fill, pt.X - r, pt.Y - r, r * 2, r * 2);
            }

            if (isSelected)
            {
                using var ring = new Pen(p.Text, 1.8f);
                g.DrawEllipse(ring, pt.X - r - 1f, pt.Y - r - 1f, (r + 1f) * 2, (r + 1f) * 2);
            }
        }

        // Pass 2: Draw node labels with priority ordering + screen-space collision avoidance (zero overlapping text!)
        _drawnLabelRects.Clear();
        var placedLabels = new List<RectangleF>(_nodes.Count);
        using var nodeFont = new Font("Segoe UI Semibold", 8.5f);

        var orderedForLabels = _nodes
            .OrderByDescending(n => n == activeNode ? 4 : neighborSet.Contains(n) ? 3 : n.Kind == GraphNodeKind.Space ? 2 : 1)
            .ThenByDescending(n => n.Radius)
            .ToList();

        foreach (var node in orderedForLabels)
        {
            var (pt, r, dimmed, isSelected) = screenPositions[node];
            var mustDraw = node == activeNode || isSelected || (hasFilter && filterMatches.Contains(node));
            var maxW = mustDraw ? 176 : 136;
            var measured = TextRenderer.MeasureText(node.Label, nodeFont, new Size(maxW, 18), TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            var pillW = Math.Clamp(measured.Width + 12, 36, maxW);
            const float pillH = 19f;

            var belowRect = new RectangleF(pt.X - pillW * 0.5f, pt.Y + r + 4f, pillW, pillH);
            var aboveRect = new RectangleF(pt.X - pillW * 0.5f, pt.Y - r - pillH - 4f, pillW, pillH);

            static bool OverlapsAny(RectangleF candidate, List<RectangleF> existing)
            {
                var padded = RectangleF.Inflate(candidate, 3f, 2f);
                for (var i = 0; i < existing.Count; i++)
                {
                    if (padded.IntersectsWith(existing[i]))
                    {
                        return true;
                    }
                }
                return false;
            }

            RectangleF? chosen = null;
            if (!OverlapsAny(belowRect, placedLabels))
            {
                chosen = belowRect;
            }
            else if (!OverlapsAny(aboveRect, placedLabels))
            {
                chosen = aboveRect;
            }
            else if (mustDraw)
            {
                chosen = belowRect;
            }

            if (!chosen.HasValue)
            {
                continue;
            }

            var finalRect = chosen.Value;
            placedLabels.Add(finalRect);
            _drawnLabelRects[node] = finalRect;

            var textColor = dimmed ? Color.FromArgb(110, p.Muted) : (mustDraw ? p.Accent : p.Text);
            TextRenderer.DrawText(
                g,
                node.Label,
                nodeFont,
                Rectangle.Round(finalRect),
                textColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        // Draw subtle legend bottom-left
        DrawLegend(g, p);

        // Draw floating hover info card top-right when hovering a node
        if (_hoveredNode is not null)
        {
            DrawHoverCard(g, p, _hoveredNode);
        }
    }

    private void DrawHoverCard(Graphics g, MicaPalette p, GraphNode node)
    {
        var cardW = 260;
        var cardH = 74;
        var x = Math.Max(12, _canvas.Width - cardW - 14);
        var y = 14;
        var rect = new RectangleF(x, y, cardW, cardH);

        using (var path = RoundedDrawHelper.CreatePath(rect, 8f))
        {
            using var bg = new SolidBrush(Color.FromArgb(240, p.Sidebar));
            using var border = new Pen(p.Accent, 1.2f);
            g.FillPath(bg, path);
            g.DrawPath(border, path);
        }

        using var kindFont = new Font("Segoe UI Semibold", 8f);
        using var titleFont = new Font("Segoe UI Semibold", 9.5f);
        using var subFont = new Font("Segoe UI", 8.25f);

        var tr = _loc?.CurrentLanguage == "tr";
        var kindLabel = tr
            ? node.Kind switch
            {
                GraphNodeKind.Space => "ALAN",
                GraphNodeKind.Task => "GÖREV",
                GraphNodeKind.FileLink => "DOSYA",
                _ => "NOT"
            }
            : node.Kind.ToString().ToUpperInvariant();

        TextRenderer.DrawText(g, kindLabel, kindFont, new Rectangle(x + 12, y + 8, cardW - 24, 16), p.Accent, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, node.Label, titleFont, new Rectangle(x + 12, y + 25, cardW - 24, 20), p.Text, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, node.Subtitle, subFont, new Rectangle(x + 12, y + 46, cardW - 24, 18), p.Muted, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    private void DrawLegend(Graphics g, MicaPalette p)
    {
        var tr = _loc?.CurrentLanguage == "tr";
        var entries = new (string Label, Color Dot)[]
        {
            (tr ? "Alan" : "Space", p.Accent),
            (tr ? "Not" : "Note", p.Text),
            (tr ? "Görev" : "Task", Color.FromArgb(128, 178, 255)),
            (tr ? "Kod / Dosya" : "Code / File", p.Success)
        };

        const int hudW = 170;
        const int hudH = 148;
        var x = Math.Max(14, _canvas.Width - hudW - 18);
        var y = Math.Max(14, _canvas.Height - hudH - 18);
        var cardRect = new RectangleF(x, y, hudW, hudH);

        using (var path = RoundedDrawHelper.CreatePath(cardRect, 10f))
        {
            using var bg = new SolidBrush(Color.FromArgb(228, p.Sidebar));
            using var border = new Pen(p.Border, 1f);
            g.FillPath(bg, path);
            g.DrawPath(border, path);
        }

        using var legendFont = new Font("Segoe UI", 8.25f);
        var rowY = y + 12;
        foreach (var (label, dot) in entries)
        {
            using var b = new SolidBrush(dot);
            g.FillEllipse(b, x + 14, rowY + 4, 8, 8);
            TextRenderer.DrawText(g, label, legendFont, new Point(x + 28, rowY), p.Muted, TextFormatFlags.NoPrefix);
            rowY += 22;
        }

        using (var sep = new Pen(Color.FromArgb(110, p.Border), 1f))
        {
            g.DrawLine(sep, x + 12, rowY + 4, x + hudW - 12, rowY + 4);
        }

        var ctrlY = rowY + 12;
        _btnZoomOutRect = new RectangleF(x + 12, ctrlY, 24, 22);
        var pctRect = new Rectangle(x + 38, ctrlY, 44, 22);
        _btnZoomInRect = new RectangleF(x + 84, ctrlY, 24, 22);
        _btnZoomFitRect = new RectangleF(x + 114, ctrlY, 44, 22);

        var fitLabel = _loc?.CurrentLanguage == "tr" ? "Sığdır" : "Fit";
        using var ctrlFont = new Font("Segoe UI Semibold", 8f);
        foreach (var (btnRect, txt) in new[] { (_btnZoomOutRect, "−"), (_btnZoomInRect, "+"), (_btnZoomFitRect, fitLabel) })
        {
            using var bPath = RoundedDrawHelper.CreatePath(btnRect, 5f);
            using var bFill = new SolidBrush(p.Card);
            using var bPen = new Pen(p.Border, 1f);
            g.FillPath(bFill, bPath);
            g.DrawPath(bPen, bPath);
            TextRenderer.DrawText(g, txt, ctrlFont, Rectangle.Round(btnRect), p.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        TextRenderer.DrawText(g, $"{(int)Math.Round(_zoom * 100)}%", ctrlFont, pctRect, p.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }

    private void OnCanvasMouseDown(object? sender, MouseEventArgs e)
    {
        _canvas.Focus();
        if (e.Button == MouseButtons.Right)
        {
            ShowNodeContextMenu(e.Location);
            return;
        }

        if (e.Button != MouseButtons.Left)
        {
            return;
        }

        if (_btnZoomOutRect.Contains(e.Location))
        {
            _zoom = Math.Clamp(_zoom * 0.86f, 0.45f, 2.2f);
            _canvas.Invalidate();
            return;
        }

        if (_btnZoomInRect.Contains(e.Location))
        {
            _zoom = Math.Clamp(_zoom * 1.15f, 0.45f, 2.2f);
            _canvas.Invalidate();
            return;
        }

        if (_btnZoomFitRect.Contains(e.Location))
        {
            FitToCanvas();
            _canvas.Invalidate();
            return;
        }

        _mouseDownPoint = e.Location;
        _lastMouse = e.Location;
        _draggingNode = HitTestNode(e.Location);
        _isPanning = _draggingNode is null;
        _didPan = false;

        if (_draggingNode is not null)
        {
            _selectedNode = _draggingNode;
            if (_draggingNode.Kind is GraphNodeKind.Note or GraphNodeKind.Task)
            {
                _selectedItemId = _draggingNode.EntityId;
                ItemSelected?.Invoke(this, _draggingNode.EntityId);
            }
            else
            {
                _selectedItemId = null;
            }
            _canvas.Invalidate();
        }
    }

    private void OnCanvasMouseMove(object? sender, MouseEventArgs e)
    {
        if (_draggingNode is not null)
        {
            var wPrev = ScreenToWorld(_lastMouse);
            var wCurr = ScreenToWorld(e.Location);
            _draggingNode.X += wCurr.X - wPrev.X;
            _draggingNode.Y += wCurr.Y - wPrev.Y;
            _lastMouse = e.Location;
            if (_editMode && !_layoutDirty)
            {
                _layoutDirty = true;
                _btnSaveLayout.Visible = true;
                UpdateHeaderLabels();
            }
            _canvas.Invalidate();
            return;
        }

        if (_isPanning)
        {
            if (!_didPan && (Math.Abs(e.X - _mouseDownPoint.X) > 4 || Math.Abs(e.Y - _mouseDownPoint.Y) > 4))
            {
                _didPan = true;
                _canvas.Cursor = Cursors.SizeAll;
            }

            _pan.X += e.X - _lastMouse.X;
            _pan.Y += e.Y - _lastMouse.Y;
            _lastMouse = e.Location;
            _canvas.Invalidate();
            return;
        }

        var hit = HitTestNode(e.Location);
        if (hit != _hoveredNode)
        {
            _hoveredNode = hit;
            _canvas.Invalidate();
        }
    }

    private void OnCanvasMouseUp(object? sender, MouseEventArgs e)
    {
        var wasEmptyClick = _isPanning && !_didPan;
        _draggingNode = null;
        _isPanning = false;
        _didPan = false;
        if (_canvas.Cursor != Cursors.Default)
        {
            _canvas.Cursor = Cursors.Default;
        }

        if (wasEmptyClick && (_selectedNode is not null || _selectedItemId.HasValue))
        {
            _selectedNode = null;
            _selectedItemId = null;
            _canvas.Invalidate();
        }
    }

    private void OnCanvasMouseWheel(object? sender, MouseEventArgs e)
    {
        var factor = e.Delta > 0 ? 1.12f : 0.89f;
        _zoom = Math.Clamp(_zoom * factor, 0.45f, 2.2f);
        _canvas.Invalidate();
    }

    private void OnCanvasDoubleClick(object? sender, EventArgs e)
    {
        var hit = HitTestNode(_mouseDownPoint);
        if (hit is null)
        {
            return;
        }

        switch (hit.Kind)
        {
            case GraphNodeKind.Note:
            case GraphNodeKind.Task:
                ItemActivated?.Invoke(this, hit.EntityId);
                break;
            case GraphNodeKind.Space:
                SpaceActivated?.Invoke(this, hit.EntityId);
                break;
            case GraphNodeKind.FileLink when !string.IsNullOrWhiteSpace(hit.FilePath):
                FileOpenRequested?.Invoke(this, hit.FilePath);
                break;
        }
    }

    private void OnCanvasKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Delete && _selectedNode is not null)
        {
            RequestDeleteNode(_selectedNode);
            e.Handled = true;
        }
    }

    private void ShowNodeContextMenu(Point location)
    {
        var hit = HitTestNode(location);
        if (hit is null)
        {
            return;
        }

        var tr = _loc?.CurrentLanguage == "tr";
        var menu = new ContextMenuStrip();

        // If another node is already active/selected, offer 1-click relational linking!
        var active = _selectedNode is not null && _nodes.Contains(_selectedNode) ? _selectedNode : null;
        if (active is not null && active != hit && CanQuickLink(active.Kind, hit.Kind))
        {
            var linkCaption = (active.Kind, hit.Kind) switch
            {
                (GraphNodeKind.Space, GraphNodeKind.Note or GraphNodeKind.Task) =>
                    tr ? $"'{hit.Label}' → '{active.Label}' Alanına Ekle" : $"Assign '{hit.Label}' to '{active.Label}'",
                (GraphNodeKind.Note or GraphNodeKind.Task, GraphNodeKind.Space) =>
                    tr ? $"'{active.Label}' → '{hit.Label}' Alanına Ekle" : $"Assign '{active.Label}' to '{hit.Label}'",
                _ => tr ? $"İlişki Kur: '{active.Label}' → '{hit.Label}'" : $"Link: '{active.Label}' → '{hit.Label}'"
            };

            menu.Items.Add(linkCaption, null, (_, _) =>
            {
                QuickLinkRequested?.Invoke(this, new GraphNodeLinkRequest(
                    active.Kind.ToString(), active.EntityId, active.Label,
                    hit.Kind.ToString(), hit.EntityId, hit.Label));
            });
            menu.Items.Add(new ToolStripSeparator());
        }

        menu.Items.Add(tr ? $"Aç: {hit.Label}" : $"Open: {hit.Label}", null, (_, _) =>
        {
            switch (hit.Kind)
            {
                case GraphNodeKind.Note:
                case GraphNodeKind.Task:
                    ItemActivated?.Invoke(this, hit.EntityId);
                    break;
                case GraphNodeKind.Space:
                    SpaceActivated?.Invoke(this, hit.EntityId);
                    break;
                case GraphNodeKind.FileLink when !string.IsNullOrWhiteSpace(hit.FilePath):
                    FileOpenRequested?.Invoke(this, hit.FilePath);
                    break;
            }
        });

        var deleteCaption = hit.Kind switch
        {
            GraphNodeKind.FileLink => tr ? "Dosya Referansını Kaldır (Diskten Silinmez)" : "Unlink File Reference (Disk Untouched)",
            GraphNodeKind.Space => tr ? "Alanı Sil (Miras Onayı)..." : "Delete Space (Inheritance)...",
            _ => tr ? "Çöpe Taşı (Düğümü Sil)" : "Move to Trash (Delete Node)"
        };

        menu.Items.Add(deleteCaption, null, (_, _) => RequestDeleteNode(hit));
        menu.Show(_canvas, location);
    }

    private static bool CanQuickLink(GraphNodeKind a, GraphNodeKind b)
    {
        if (a == GraphNodeKind.FileLink || b == GraphNodeKind.FileLink)
        {
            return false;
        }
        return true;
    }

    private void RequestDeleteNode(GraphNode node)
    {
        switch (node.Kind)
        {
            case GraphNodeKind.Note:
            case GraphNodeKind.Task:
                ItemDeleteRequested?.Invoke(this, node.EntityId);
                break;
            case GraphNodeKind.Space:
                SpaceDeleteRequested?.Invoke(this, node.EntityId);
                break;
            case GraphNodeKind.FileLink:
                FileLinkRemoveRequested?.Invoke(this, node.EntityId);
                break;
        }
    }

    private void ApplySavedOverrides()
    {
        foreach (var n in _nodes)
        {
            if (_savedPositions.TryGetValue(n.Key, out var sp))
            {
                n.X = sp.X;
                n.Y = sp.Y;
            }
        }
    }

    private void LoadSavedLayout()
    {
        try
        {
            if (!File.Exists(LayoutFilePath))
            {
                return;
            }

            var json = File.ReadAllText(LayoutFilePath);
            var parsed = JsonSerializer.Deserialize<Dictionary<string, SavedNodePos>>(json);
            if (parsed is not null)
            {
                _savedPositions = parsed;
            }
        }
        catch
        {
            _savedPositions = [];
        }
    }

    private void SaveCustomLayout()
    {
        try
        {
            foreach (var n in _nodes)
            {
                _savedPositions[n.Key] = new SavedNodePos(n.X, n.Y);
            }

            var dir = Path.GetDirectoryName(LayoutFilePath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var json = JsonSerializer.Serialize(_savedPositions, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(LayoutFilePath, json);
        }
        catch
        {
            // Ignore write errors in read-only environments.
        }
    }

    private static void TryDeleteSavedLayoutFile()
    {
        try
        {
            if (File.Exists(LayoutFilePath))
            {
                File.Delete(LayoutFilePath);
            }
        }
        catch
        {
            // Ignore cleanup errors.
        }
    }
}
