using Mica.Domain.Exceptions;

namespace Mica.Domain.Entities;

/// <summary>
/// Optional organizational space that supports single-parent nesting and semantic links.
/// </summary>
public class Space : BaseEntity
{
    protected Space()
    {
        Name = string.Empty;
    }

    public Space(
        string name,
        Guid? parentSpaceId = null,
        string? description = null,
        string? colorHex = null,
        string? iconKey = null)
    {
        Name = RequireNonEmpty(name, nameof(Name), 120);
        Description = NormalizeOptional(description, 1000);
        ColorHex = NormalizeOptional(colorHex, 16);
        IconKey = NormalizeOptional(iconKey, 64);
        AssignParent(parentSpaceId);
    }

    public string Name { get; private set; }

    public string? Description { get; private set; }

    public string? ColorHex { get; private set; }

    public string? IconKey { get; private set; }

    public Guid? ParentSpaceId { get; private set; }

    public Space? ParentSpace { get; private set; }

    public ICollection<Space> Children { get; private set; } = new List<Space>();

    public ICollection<SpaceItem> SpaceItems { get; private set; } = new List<SpaceItem>();

    public ICollection<SpaceRelation> OutgoingRelations { get; private set; } = new List<SpaceRelation>();

    public ICollection<SpaceRelation> IncomingRelations { get; private set; } = new List<SpaceRelation>();

    public void Rename(string newName)
    {
        Name = RequireNonEmpty(newName, nameof(Name), 120);
        Touch();
    }

    public void UpdateAppearance(string? description, string? colorHex, string? iconKey)
    {
        Description = NormalizeOptional(description, 1000);
        ColorHex = NormalizeOptional(colorHex, 16);
        IconKey = NormalizeOptional(iconKey, 64);
        Touch();
    }

    public void AssignParent(Guid? parentSpaceId)
    {
        if (parentSpaceId.HasValue && parentSpaceId.Value == Id)
        {
            throw new CycleDetectedException("A space cannot be its own parent.");
        }

        ParentSpaceId = parentSpaceId;
        Touch();
    }
}
