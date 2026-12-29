using System.Drawing;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using Mica.Domain.Contracts;
using Mica.Domain.Entities;
using Mica.Domain.Enums;
using Mica.WinForms.Infrastructure;

namespace Mica.WinForms.Dialogs;

/// <summary>
/// Clean DevExpress dialog for creating or renaming a Space, styled in Crystal Charcoal with rounded controls and dark scrollbars.
/// </summary>
public sealed class SpaceEditDialog : MicaDialogForm
{
    private readonly TextEdit _txtName;
    private readonly RichTextBox _txtDescription;

    public SpaceEditDialog(
        ILocalizationService loc,
        MicaThemeManager theme,
        string? initialName = null,
        string? initialDescription = null,
        bool isRename = false)
        : base(theme, useSidebarBackground: true)
    {
        var p = theme.Current;
        Text = loc.GetString(isRename ? "SpaceDialog.RenameTitle" : "SpaceDialog.NewTitle");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(450, 270);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(20),
            ColumnCount = 1,
            RowCount = 5,
            BackColor = p.Sidebar
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var lblName = CreateMutedLabel(loc.GetString("SpaceDialog.Name"), p.Muted);
        _txtName = new TextEdit { Dock = DockStyle.Fill, Text = initialName ?? string.Empty };
        var nameBox = new MicaRoundedBox(_txtName, 6, new Padding(9, 4, 8, 4))
        {
            Dock = DockStyle.Fill,
            Height = 32,
            Margin = new Padding(0, 4, 0, 12)
        };
        theme.StyleTextEdit(_txtName, p.Card);

        var lblDesc = CreateMutedLabel(loc.GetString("SpaceDialog.Description"), p.Muted);
        _txtDescription = new RichTextBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = System.Windows.Forms.BorderStyle.None,
            DetectUrls = false,
            WordWrap = true,
            Font = new Font("Segoe UI", 9.25f),
            ScrollBars = RichTextBoxScrollBars.Vertical,
            Text = initialDescription ?? string.Empty
        };
        var descBox = new MicaRoundedBox(_txtDescription, 6, new Padding(9, 6, 6, 6))
        {
            Dock = DockStyle.Fill,
            FillOverride = p.Card,
            Margin = new Padding(0, 4, 0, 14)
        };
        descBox.ApplyTheme(p);
        theme.StyleRichTextBox(_txtDescription, p.Card);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            Margin = new Padding(0)
        };
        var btnOk = new MicaButton
        {
            Text = loc.GetString("Action.Confirm"),
            Size = new Size(108, 32),
            Kind = MicaButtonKind.Primary,
            CornerRadius = 6,
            Margin = new Padding(8, 0, 0, 0)
        };
        var btnCancel = new MicaButton
        {
            Text = loc.GetString("Action.Cancel"),
            Size = new Size(92, 32),
            Kind = MicaButtonKind.Secondary,
            CornerRadius = 6,
            DialogResult = DialogResult.Cancel,
            Margin = new Padding(0)
        };
        btnOk.ApplyTheme(p);
        btnCancel.ApplyTheme(p);

        btnOk.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(_txtName.Text))
            {
                MicaDialogs.ShowWarning(this, Text, loc.CurrentLanguage == "tr" ? "Alan adı boş olamaz." : "Space name cannot be empty.");
                return;
            }

            DialogResult = DialogResult.OK;
            Close();
        };

        buttons.Controls.Add(btnOk);
        buttons.Controls.Add(btnCancel);

        layout.Controls.Add(lblName, 0, 0);
        layout.Controls.Add(nameBox, 0, 1);
        layout.Controls.Add(lblDesc, 0, 2);
        layout.Controls.Add(descBox, 0, 3);
        layout.Controls.Add(buttons, 0, 4);

        Controls.Add(layout);
        AcceptButton = btnOk;
        CancelButton = btnCancel;
    }

    public string SpaceName => _txtName.Text.Trim();

    public string? SpaceDescription => string.IsNullOrWhiteSpace(_txtDescription.Text) ? null : _txtDescription.Text.Trim();
}

/// <summary>
/// Transparent impact-preview dialog allowing the user to choose inheritance rules before deleting a space.
/// </summary>
public sealed class DeleteSpaceDialog : MicaDialogForm
{
    private sealed record SpaceChoice(Guid? Id, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record EnumChoice<T>(T Value, string Label)
    {
        public override string ToString() => Label;
    }

    private readonly SpaceDeletePreview _preview;
    private readonly ComboBoxEdit _cmbChildrenTarget;
    private readonly ComboBoxEdit _cmbOrphanAction;
    private readonly ComboBoxEdit _cmbOrphanTarget;
    private readonly ComboBoxEdit _cmbSharedAction;
    private readonly ComboBoxEdit _cmbSharedTarget;

    public DeleteSpaceDialog(
        SpaceDeletePreview preview,
        IReadOnlyList<Space> candidateTargetSpaces,
        ILocalizationService loc,
        MicaThemeManager theme)
        : base(theme, useSidebarBackground: true)
    {
        _preview = preview;
        var p = theme.Current;
        var safeCandidates = candidateTargetSpaces
            .Where(s => s.Id != preview.SpaceId)
            .OrderBy(s => s.Name)
            .ToList();

        Text = loc.GetString("DeleteSpace.Title");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(580, 490);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(20),
            ColumnCount = 1,
            RowCount = 9,
            BackColor = p.Sidebar
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        var lblHeader = new LabelControl
        {
            AutoSizeMode = LabelAutoSizeMode.Vertical,
            Dock = DockStyle.Fill,
            Text = $"{preview.SpaceName} — {loc.GetString("DeleteSpace.Warning")}"
        };
        lblHeader.Appearance.Font = new Font("Segoe UI Semibold", 10.5f);
        lblHeader.Appearance.ForeColor = p.Text;
        lblHeader.Appearance.Options.UseForeColor = true;

        var impactFill = p.IsDark
            ? Color.FromArgb(46, 39, 30)
            : Color.FromArgb(255, 248, 236);
        var impactCard = new MicaCardPanel
        {
            Dock = DockStyle.Fill,
            Height = 104,
            MinimumSize = new Size(0, 104),
            CornerRadius = 8,
            FillOverride = impactFill,
            BorderOverride = Color.FromArgb(145, p.Warning),
            Padding = new Padding(14, 10, 14, 10),
            Margin = new Padding(0, 10, 0, 12)
        };
        impactCard.ApplyTheme(p);

        var tr = loc.CurrentLanguage == "tr";
        var lblSummary = new LabelControl
        {
            AutoSizeMode = LabelAutoSizeMode.Vertical,
            Dock = DockStyle.Fill,
            Text = tr
                ? $"• Mirasla taşınacak doğrudan alt alanlar: {preview.DirectChildSpaces.Count}\n" +
                  $"• Yalnızca bu alana bağlı öğeler: {preview.SolelyOwnedItems.Count}\n" +
                  $"• Başka alanlara da üye öğeler (diğer bağlar korunur): {preview.SharedItems.Count}\n" +
                  $"• Kaldırılacak anlamsal alan bağlantıları: {preview.SemanticRelations.Count}"
                : $"• Direct child spaces to inherit: {preview.DirectChildSpaces.Count}\n" +
                  $"• Solely owned items: {preview.SolelyOwnedItems.Count}\n" +
                  $"• Multi-space shared items (other memberships preserved): {preview.SharedItems.Count}\n" +
                  $"• Semantic space links to remove: {preview.SemanticRelations.Count}"
        };
        lblSummary.Appearance.ForeColor = p.Text;
        lblSummary.Appearance.Options.UseForeColor = true;
        impactCard.Controls.Add(lblSummary);

        var rootChoice = new SpaceChoice(null, loc.GetString("DeleteSpace.RootOption"));
        var targetChoices = new List<SpaceChoice> { rootChoice };
        targetChoices.AddRange(safeCandidates.Select(s => new SpaceChoice(s.Id, s.Name)));

        var (childrenBox, childrenCombo) = CreateRoundedCombo(targetChoices, theme);
        _cmbChildrenTarget = childrenCombo;
        _cmbChildrenTarget.SelectedItem = targetChoices.FirstOrDefault(c => c.Id == preview.DefaultTargetParentId) ?? rootChoice;

        var orphanActions = new[]
        {
            new EnumChoice<OrphanItemAction>(OrphanItemAction.KeepUnassigned, loc.GetString("DeleteSpace.OrphanKeep")),
            new EnumChoice<OrphanItemAction>(OrphanItemAction.MoveToTargetSpace, loc.GetString("DeleteSpace.OrphanMove")),
            new EnumChoice<OrphanItemAction>(OrphanItemAction.MoveToTrash, loc.GetString("DeleteSpace.OrphanTrash"))
        };
        var (orphanActionBox, orphanActionCombo) = CreateRoundedCombo(orphanActions, theme);
        _cmbOrphanAction = orphanActionCombo;
        _cmbOrphanAction.SelectedIndex = 0;

        var spaceOnlyChoices = safeCandidates.Select(s => new SpaceChoice(s.Id, s.Name)).ToList();
        var (orphanTargetBox, orphanTargetCombo) = CreateRoundedCombo(spaceOnlyChoices, theme);
        _cmbOrphanTarget = orphanTargetCombo;
        _cmbOrphanTarget.SelectedIndex = spaceOnlyChoices.Count > 0 ? 0 : -1;
        _cmbOrphanTarget.Enabled = false;
        _cmbOrphanAction.SelectedIndexChanged += (_, _) =>
        {
            var selected = (_cmbOrphanAction.SelectedItem as EnumChoice<OrphanItemAction>)?.Value;
            _cmbOrphanTarget.Enabled = selected == OrphanItemAction.MoveToTargetSpace && spaceOnlyChoices.Count > 0;
        };

        var sharedActions = new[]
        {
            new EnumChoice<SharedItemAction>(SharedItemAction.UnlinkFromDeletedSpace, loc.GetString("DeleteSpace.SharedUnlink")),
            new EnumChoice<SharedItemAction>(SharedItemAction.ReassignToTargetSpace, loc.GetString("DeleteSpace.SharedReassign"))
        };
        var (sharedActionBox, sharedActionCombo) = CreateRoundedCombo(sharedActions, theme);
        _cmbSharedAction = sharedActionCombo;
        _cmbSharedAction.SelectedIndex = 0;

        var (sharedTargetBox, sharedTargetCombo) = CreateRoundedCombo(spaceOnlyChoices, theme);
        _cmbSharedTarget = sharedTargetCombo;
        _cmbSharedTarget.SelectedIndex = spaceOnlyChoices.Count > 0 ? 0 : -1;
        _cmbSharedTarget.Enabled = false;
        _cmbSharedAction.SelectedIndexChanged += (_, _) =>
        {
            var selected = (_cmbSharedAction.SelectedItem as EnumChoice<SharedItemAction>)?.Value;
            _cmbSharedTarget.Enabled = selected == SharedItemAction.ReassignToTargetSpace && spaceOnlyChoices.Count > 0;
        };

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(0, 14, 0, 0)
        };
        var btnConfirm = new MicaButton
        {
            Text = loc.GetString("Action.Confirm"),
            Size = new Size(130, 32),
            Kind = MicaButtonKind.Danger,
            CornerRadius = 6,
            Margin = new Padding(8, 0, 0, 0)
        };
        var btnCancel = new MicaButton
        {
            Text = loc.GetString("Action.Cancel"),
            Size = new Size(96, 32),
            Kind = MicaButtonKind.Secondary,
            CornerRadius = 6,
            DialogResult = DialogResult.Cancel,
            Margin = new Padding(0)
        };
        btnConfirm.ApplyTheme(p);
        btnCancel.ApplyTheme(p);

        btnConfirm.Click += (_, _) =>
        {
            var orphanAct = (_cmbOrphanAction.SelectedItem as EnumChoice<OrphanItemAction>)!.Value;
            if (orphanAct == OrphanItemAction.MoveToTargetSpace && _cmbOrphanTarget.SelectedItem is not SpaceChoice)
            {
                MicaDialogs.ShowWarning(this, Text, tr ? "Tekil öğeleri taşımak için uygun hedef alan bulunamadı." : "No target space available to move orphan items.");
                return;
            }

            var sharedAct = (_cmbSharedAction.SelectedItem as EnumChoice<SharedItemAction>)!.Value;
            if (sharedAct == SharedItemAction.ReassignToTargetSpace && _cmbSharedTarget.SelectedItem is not SpaceChoice)
            {
                MicaDialogs.ShowWarning(this, Text, tr ? "Paylaşılan öğeleri aktarmak için uygun hedef alan bulunamadı." : "No target space available to reassign shared items.");
                return;
            }

            DialogResult = DialogResult.OK;
            Close();
        };

        buttons.Controls.Add(btnConfirm);
        buttons.Controls.Add(btnCancel);

        root.Controls.Add(lblHeader, 0, 0);
        root.Controls.Add(impactCard, 0, 1);
        root.Controls.Add(CreateFieldLabel(loc.GetString("DeleteSpace.ChildrenTarget"), p.Muted, 4), 0, 2);
        root.Controls.Add(childrenBox, 0, 3);
        root.Controls.Add(CreateFieldLabel(loc.GetString("DeleteSpace.OrphanRule"), p.Muted, 10), 0, 4);
        root.Controls.Add(BuildTwoColRow(orphanActionBox, orphanTargetBox), 0, 5);
        root.Controls.Add(CreateFieldLabel(loc.GetString("DeleteSpace.SharedRule"), p.Muted, 10), 0, 6);
        root.Controls.Add(BuildTwoColRow(sharedActionBox, sharedTargetBox), 0, 7);
        root.Controls.Add(buttons, 0, 8);

        Controls.Add(root);
        AcceptButton = btnConfirm;
        CancelButton = btnCancel;
    }

    public SpaceDeletePlan BuildPlan()
    {
        var childTarget = (_cmbChildrenTarget.SelectedItem as SpaceChoice)?.Id;
        var orphanAction = (_cmbOrphanAction.SelectedItem as EnumChoice<OrphanItemAction>)!.Value;
        var orphanTarget = (_cmbOrphanTarget.SelectedItem as SpaceChoice)?.Id;
        var sharedAction = (_cmbSharedAction.SelectedItem as EnumChoice<SharedItemAction>)!.Value;
        var sharedTarget = (_cmbSharedTarget.SelectedItem as SpaceChoice)?.Id;

        return new SpaceDeletePlan(
            _preview.SpaceId,
            childTarget,
            orphanAction,
            orphanAction == OrphanItemAction.MoveToTargetSpace ? orphanTarget : null,
            sharedAction,
            sharedAction == SharedItemAction.ReassignToTargetSpace ? sharedTarget : null);
    }

    private static LabelControl CreateFieldLabel(string text, Color foreColor, int topPad)
    {
        var lbl = new LabelControl { Text = text, Margin = new Padding(0, topPad, 0, 4) };
        lbl.Appearance.ForeColor = foreColor;
        lbl.Appearance.Options.UseForeColor = true;
        return lbl;
    }

    private static (MicaRoundedBox Box, ComboBoxEdit Combo) CreateRoundedCombo<T>(IEnumerable<T> items, MicaThemeManager theme)
    {
        var combo = new ComboBoxEdit { Dock = DockStyle.Fill };
        combo.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        var box = new MicaRoundedBox(combo, 6, new Padding(8, 4, 6, 3)) { Dock = DockStyle.Fill, Height = 32 };
        theme.StyleComboBox(combo, theme.Current.Card);
        foreach (var item in items)
        {
            combo.Properties.Items.Add(item!);
        }

        return (box, combo);
    }

    private static TableLayoutPanel BuildTwoColRow(Control left, Control right)
    {
        left.Margin = new Padding(0, 0, 6, 0);
        right.Margin = new Padding(6, 0, 0, 0);
        var row = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1 };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60f));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40f));
        row.Controls.Add(left, 0, 0);
        row.Controls.Add(right, 1, 0);
        return row;
    }
}

/// <summary>
/// Generic Crystal Charcoal dialog for linking two items or two spaces with a semantic relation label.
/// </summary>
public sealed class LinkRelationDialog : MicaDialogForm
{
    private sealed record TargetChoice(Guid Id, string Name)
    {
        public override string ToString() => Name;
    }

    private readonly ComboBoxEdit _cmbTarget;
    private readonly TextEdit _txtLabel;

    public LinkRelationDialog(
        IReadOnlyList<(Guid Id, string Name)> candidates,
        string dialogTitle,
        string targetCaption,
        ILocalizationService loc,
        MicaThemeManager theme)
        : base(theme, useSidebarBackground: true)
    {
        var p = theme.Current;
        Text = dialogTitle;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(440, 232);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(20),
            ColumnCount = 1,
            RowCount = 5,
            BackColor = p.Sidebar
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        _cmbTarget = new ComboBoxEdit { Dock = DockStyle.Fill };
        _cmbTarget.Properties.TextEditStyle = TextEditStyles.DisableTextEditor;
        var targetBox = new MicaRoundedBox(_cmbTarget, 6, new Padding(8, 4, 6, 3)) { Dock = DockStyle.Fill, Height = 32, Margin = new Padding(0, 4, 0, 0) };
        theme.StyleComboBox(_cmbTarget, p.Card);
        foreach (var (id, name) in candidates)
        {
            _cmbTarget.Properties.Items.Add(new TargetChoice(id, name));
        }

        if (_cmbTarget.Properties.Items.Count > 0)
        {
            _cmbTarget.SelectedIndex = 0;
        }

        _txtLabel = new TextEdit { Dock = DockStyle.Fill, Text = "related" };
        var labelBox = new MicaRoundedBox(_txtLabel, 6, new Padding(9, 4, 8, 4)) { Dock = DockStyle.Fill, Height = 32, Margin = new Padding(0, 4, 0, 0) };
        theme.StyleTextEdit(_txtLabel, p.Card);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(0, 14, 0, 0)
        };
        var btnOk = new MicaButton
        {
            Text = loc.GetString("Action.Confirm"),
            Size = new Size(104, 32),
            Kind = MicaButtonKind.Primary,
            CornerRadius = 6,
            Margin = new Padding(8, 0, 0, 0)
        };
        var btnCancel = new MicaButton
        {
            Text = loc.GetString("Action.Cancel"),
            Size = new Size(92, 32),
            Kind = MicaButtonKind.Secondary,
            CornerRadius = 6,
            DialogResult = DialogResult.Cancel,
            Margin = new Padding(0)
        };
        btnOk.ApplyTheme(p);
        btnCancel.ApplyTheme(p);

        btnOk.Click += (_, _) =>
        {
            if (_cmbTarget.SelectedItem is not TargetChoice || string.IsNullOrWhiteSpace(_txtLabel.Text))
            {
                MicaDialogs.ShowWarning(this, Text, loc.CurrentLanguage == "tr" ? "Bir hedef seçin ve ilişki etiketi girin." : "Select a target and enter a relation label.");
                return;
            }

            DialogResult = DialogResult.OK;
            Close();
        };
        buttons.Controls.Add(btnOk);
        buttons.Controls.Add(btnCancel);

        var lblTarget = new LabelControl { Text = targetCaption };
        lblTarget.Appearance.ForeColor = p.Muted;
        lblTarget.Appearance.Options.UseForeColor = true;

        var lblRel = new LabelControl { Text = loc.GetString("RelationDialog.Label"), Margin = new Padding(0, 12, 0, 0) };
        lblRel.Appearance.ForeColor = p.Muted;
        lblRel.Appearance.Options.UseForeColor = true;

        layout.Controls.Add(lblTarget, 0, 0);
        layout.Controls.Add(targetBox, 0, 1);
        layout.Controls.Add(lblRel, 0, 2);
        layout.Controls.Add(labelBox, 0, 3);
        layout.Controls.Add(buttons, 0, 4);

        Controls.Add(layout);
        AcceptButton = btnOk;
        CancelButton = btnCancel;
    }

    public Guid TargetId => (_cmbTarget.SelectedItem as TargetChoice)!.Id;

    public string RelationLabel => _txtLabel.Text.Trim();
}
