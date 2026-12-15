using System.Drawing;
using DevExpress.XtraEditors;
using Mica.Domain.Contracts;
using Mica.Domain.Entities;
using Mica.Domain.Enums;

namespace Mica.WinForms.Dialogs;

/// <summary>
/// Clean DevExpress dialog for creating or renaming a Space.
/// </summary>
public sealed class SpaceEditDialog : XtraForm
{
    private readonly TextEdit _txtName;
    private readonly MemoEdit _txtDescription;

    public SpaceEditDialog(
        ILocalizationService loc,
        string? initialName = null,
        string? initialDescription = null,
        bool isRename = false)
    {
        Text = loc.GetString(isRename ? "SpaceDialog.RenameTitle" : "SpaceDialog.NewTitle");
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(420, 225);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(14),
            ColumnCount = 1,
            RowCount = 5
        };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var lblName = new LabelControl { Text = loc.GetString("SpaceDialog.Name") };
        _txtName = new TextEdit { Dock = DockStyle.Fill, Text = initialName ?? string.Empty, Margin = new Padding(0, 4, 0, 10) };

        var lblDesc = new LabelControl { Text = loc.GetString("SpaceDialog.Description") };
        _txtDescription = new MemoEdit { Dock = DockStyle.Fill, Text = initialDescription ?? string.Empty, Margin = new Padding(0, 4, 0, 10) };

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft
        };
        var btnOk = new SimpleButton { Text = loc.GetString("Action.Confirm"), Size = new Size(95, 30) };
        var btnCancel = new SimpleButton { Text = loc.GetString("Action.Cancel"), Size = new Size(95, 30), DialogResult = DialogResult.Cancel };

        btnOk.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(_txtName.Text))
            {
                XtraMessageBox.Show(this, "Space name cannot be empty.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            DialogResult = DialogResult.OK;
            Close();
        };

        buttons.Controls.Add(btnOk);
        buttons.Controls.Add(btnCancel);

        layout.Controls.Add(lblName, 0, 0);
        layout.Controls.Add(_txtName, 0, 1);
        layout.Controls.Add(lblDesc, 0, 2);
        layout.Controls.Add(_txtDescription, 0, 3);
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
public sealed class DeleteSpaceDialog : XtraForm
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
        ILocalizationService loc)
    {
        _preview = preview;

        Text = loc.GetString("DeleteSpace.Title");
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(540, 430);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16),
            ColumnCount = 1,
            RowCount = 9
        };

        var lblHeader = new LabelControl
        {
            AutoSizeMode = LabelAutoSizeMode.Vertical,
            Dock = DockStyle.Fill,
            Text = $"{preview.SpaceName} — {loc.GetString("DeleteSpace.Warning")}"
        };
        lblHeader.Appearance.Font = new Font("Segoe UI Semibold", 10f);

        var lblSummary = new LabelControl
        {
            AutoSizeMode = LabelAutoSizeMode.Vertical,
            Dock = DockStyle.Fill,
            Padding = new Padding(0, 4, 0, 8),
            Text = $"• Direct child spaces: {preview.DirectChildSpaces.Count}\n" +
                   $"• Solely owned items: {preview.SolelyOwnedItems.Count}\n" +
                   $"• Multi-space shared items (other memberships preserved): {preview.SharedItems.Count}\n" +
                   $"• Semantic space links to remove: {preview.SemanticRelations.Count}"
        };

        var rootChoice = new SpaceChoice(null, loc.GetString("DeleteSpace.RootOption"));
        var targetChoices = new List<SpaceChoice> { rootChoice };
        targetChoices.AddRange(candidateTargetSpaces.Select(s => new SpaceChoice(s.Id, s.Name)));

        _cmbChildrenTarget = CreateReadOnlyCombo(targetChoices);
        _cmbChildrenTarget.SelectedItem = targetChoices.FirstOrDefault(c => c.Id == preview.DefaultTargetParentId) ?? rootChoice;

        var orphanActions = new[]
        {
            new EnumChoice<OrphanItemAction>(OrphanItemAction.KeepUnassigned, loc.GetString("DeleteSpace.OrphanKeep")),
            new EnumChoice<OrphanItemAction>(OrphanItemAction.MoveToTargetSpace, loc.GetString("DeleteSpace.OrphanMove")),
            new EnumChoice<OrphanItemAction>(OrphanItemAction.MoveToTrash, loc.GetString("DeleteSpace.OrphanTrash"))
        };
        _cmbOrphanAction = CreateReadOnlyCombo(orphanActions);
        _cmbOrphanAction.SelectedIndex = 0;

        var spaceOnlyChoices = candidateTargetSpaces.Select(s => new SpaceChoice(s.Id, s.Name)).ToList();
        _cmbOrphanTarget = CreateReadOnlyCombo(spaceOnlyChoices);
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
        _cmbSharedAction = CreateReadOnlyCombo(sharedActions);
        _cmbSharedAction.SelectedIndex = 0;

        _cmbSharedTarget = CreateReadOnlyCombo(spaceOnlyChoices);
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
            Padding = new Padding(0, 10, 0, 0)
        };
        var btnConfirm = new SimpleButton { Text = loc.GetString("Action.Confirm"), Size = new Size(110, 32) };
        var btnCancel = new SimpleButton { Text = loc.GetString("Action.Cancel"), Size = new Size(100, 32), DialogResult = DialogResult.Cancel };
        btnConfirm.Click += (_, _) =>
        {
            var orphanAct = (_cmbOrphanAction.SelectedItem as EnumChoice<OrphanItemAction>)!.Value;
            if (orphanAct == OrphanItemAction.MoveToTargetSpace && _cmbOrphanTarget.SelectedItem is not SpaceChoice)
            {
                XtraMessageBox.Show(this, "No target space available to move orphan items.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var sharedAct = (_cmbSharedAction.SelectedItem as EnumChoice<SharedItemAction>)!.Value;
            if (sharedAct == SharedItemAction.ReassignToTargetSpace && _cmbSharedTarget.SelectedItem is not SpaceChoice)
            {
                XtraMessageBox.Show(this, "No target space available to reassign shared items.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            DialogResult = DialogResult.OK;
            Close();
        };

        buttons.Controls.Add(btnConfirm);
        buttons.Controls.Add(btnCancel);

        root.Controls.Add(lblHeader, 0, 0);
        root.Controls.Add(lblSummary, 0, 1);
        root.Controls.Add(new LabelControl { Text = loc.GetString("DeleteSpace.ChildrenTarget"), Margin = new Padding(0, 6, 0, 2) }, 0, 2);
        root.Controls.Add(_cmbChildrenTarget, 0, 3);
        root.Controls.Add(new LabelControl { Text = loc.GetString("DeleteSpace.OrphanRule"), Margin = new Padding(0, 8, 0, 2) }, 0, 4);
        root.Controls.Add(BuildTwoColRow(_cmbOrphanAction, _cmbOrphanTarget), 0, 5);
        root.Controls.Add(new LabelControl { Text = loc.GetString("DeleteSpace.SharedRule"), Margin = new Padding(0, 8, 0, 2) }, 0, 6);
        root.Controls.Add(BuildTwoColRow(_cmbSharedAction, _cmbSharedTarget), 0, 7);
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
        var sharedAction = (_cmbSharedAction.SelectedItem as SharedItemAction?) ?? (_cmbSharedAction.SelectedItem as EnumChoice<SharedItemAction>)!.Value;
        var sharedTarget = (_cmbSharedTarget.SelectedItem as SpaceChoice)?.Id;

        return new SpaceDeletePlan(
            _preview.SpaceId,
            childTarget,
            orphanAction,
            orphanAction == OrphanItemAction.MoveToTargetSpace ? orphanTarget : null,
            sharedAction,
            sharedAction == SharedItemAction.ReassignToTargetSpace ? sharedTarget : null);
    }

    private static ComboBoxEdit CreateReadOnlyCombo<T>(IEnumerable<T> items)
    {
        var combo = new ComboBoxEdit { Dock = DockStyle.Fill };
        combo.Properties.TextEditStyle = DevExpress.XtraEditors.Controls.TextEditStyles.DisableTextEditor;
        foreach (var item in items)
        {
            combo.Properties.Items.Add(item!);
        }

        return combo;
    }

    private static TableLayoutPanel BuildTwoColRow(Control left, Control right)
    {
        var row = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, RowCount = 1 };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60f));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40f));
        row.Controls.Add(left, 0, 0);
        row.Controls.Add(right, 1, 0);
        return row;
    }
}

/// <summary>
/// Dialog for linking two workspace items with a named semantic relation.
/// </summary>
public sealed class LinkRelationDialog : XtraForm
{
    private sealed record ItemChoice(Guid Id, string Title)
    {
        public override string ToString() => Title;
    }

    private readonly ComboBoxEdit _cmbTarget;
    private readonly TextEdit _txtLabel;

    public LinkRelationDialog(IReadOnlyList<WorkspaceItem> candidates, ILocalizationService loc)
    {
        Text = loc.GetString("RelationDialog.Title");
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(420, 200);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(14), ColumnCount = 1, RowCount = 5 };
        _cmbTarget = new ComboBoxEdit { Dock = DockStyle.Fill };
        _cmbTarget.Properties.TextEditStyle = DevExpress.XtraEditors.Controls.TextEditStyles.DisableTextEditor;
        foreach (var item in candidates)
        {
            _cmbTarget.Properties.Items.Add(new ItemChoice(item.Id, item.Title));
        }

        if (_cmbTarget.Properties.Items.Count > 0)
        {
            _cmbTarget.SelectedIndex = 0;
        }

        _txtLabel = new TextEdit { Dock = DockStyle.Fill, Text = "related" };

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 10, 0, 0) };
        var btnOk = new SimpleButton { Text = loc.GetString("Action.Confirm"), Size = new Size(95, 30) };
        var btnCancel = new SimpleButton { Text = loc.GetString("Action.Cancel"), Size = new Size(95, 30), DialogResult = DialogResult.Cancel };
        btnOk.Click += (_, _) =>
        {
            if (_cmbTarget.SelectedItem is not ItemChoice || string.IsNullOrWhiteSpace(_txtLabel.Text))
            {
                XtraMessageBox.Show(this, "Select a target item and enter a relation label.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            DialogResult = DialogResult.OK;
            Close();
        };
        buttons.Controls.Add(btnOk);
        buttons.Controls.Add(btnCancel);

        layout.Controls.Add(new LabelControl { Text = loc.GetString("RelationDialog.Target") }, 0, 0);
        layout.Controls.Add(_cmbTarget, 0, 1);
        layout.Controls.Add(new LabelControl { Text = loc.GetString("RelationDialog.Label"), Margin = new Padding(0, 8, 0, 2) }, 0, 2);
        layout.Controls.Add(_txtLabel, 0, 3);
        layout.Controls.Add(buttons, 0, 4);

        Controls.Add(layout);
        AcceptButton = btnOk;
        CancelButton = btnCancel;
    }

    public Guid TargetItemId => (_cmbTarget.SelectedItem as ItemChoice)!.Id;

    public string RelationLabel => _txtLabel.Text.Trim();
}
