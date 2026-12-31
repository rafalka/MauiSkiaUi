using System.Runtime.CompilerServices;
using MauiSkiaUi.Rendering;

namespace MauiSkiaUi;

/// <summary>A radio button's place in its group, as screen readers read it ("2 of 4").</summary>
/// <param name="Place">Its place, from 1.</param>
/// <param name="Count">How many radio buttons the group has on the surface.</param>
internal readonly record struct SkUiSemanticsPosition(int Place, int Count);

/// <summary>
/// The children of the node are the items of a virtualized list, a row of them or a carousel's pages: only those near the viewport exist, so
/// radio buttons in more than one of them cannot be counted.
/// </summary>
internal interface ISkUiVirtualizedItems : ISkUiRenderable;

/// <summary>Radio groups: each radio button's place, and for Android the element around a group.</summary>
/// <remarks>
/// A group is counted as the arrow keys go through it: its radio buttons on this surface in drawn order, whether they are enabled or
/// scrolled out of view, but not hidden ones. That takes a walk of the drawn tree, done once per build and only with radio groups in the tree.
/// </remarks>
internal sealed partial class SkUiSemanticsTree
{
    /// <summary>The ids of the elements around groups, by the group's scope and name: kept while the scope lives.</summary>
    private static readonly ConditionalWeakTable<object, Dictionary<string, int>> GroupIds = [];

    private static int GroupIdOf(SkUiFocusGroupKey group)
    {
        var ids = GroupIds.GetOrCreateValue(group.Scope);
        var name = group.Name ?? string.Empty;
        if (!ids.TryGetValue(name, out var id))
            ids[name] = id = NewId();
        return id;
    }

    /// <summary>
    /// Gives <paramref name="radios"/> (the tree's radio buttons that are in a group, in reading order) their places among all of
    /// <paramref name="scope"/>'s, and with <paramref name="addGroups"/> puts an element around each group.
    /// </summary>
    private void PlaceRadioButtons(List<(SkUiSemanticsNode Node, SkUiFocusGroupKey Group)> radios, ISkUiRenderable scope, bool addGroups)
    {
        var counter = new RadioCounter();
        counter.Count(scope, item: null);
        foreach (var (node, _) in radios)
            node.Position = counter.PositionOf(node.Source!);
        if (!addGroups)
            return;
        foreach (var group in radios.Where(static radio => radio.Node.Position is not null).GroupBy(static radio => radio.Group, static radio => radio.Node))
        {
            var members = group.ToList();
            if (AddGroup(members, GroupIdOf(group.Key)))
                continue;
            // Inside or around another group: a reader would count these among that one's.
            foreach (var member in members)
                member.Position = null;
        }
    }

    /// <summary>
    /// Puts an element around <paramref name="members"/>, from the first to the last with what lies between them; returns whether it did: not
    /// around, inside or across another group.
    /// </summary>
    private bool AddGroup(List<SkUiSemanticsNode> members, int id)
    {
        var parent = members[0].Parent!;
        while (!members.TrueForAll(member => IsInside(member, parent)))
            parent = parent.Parent!;
        for (var node = parent; node is not null; node = node.Parent)
            if (node.GroupCount > 0)
                return false;
        var first = parent.Children.FindIndex(child => IsInside(members[0], child));
        var last = parent.Children.FindIndex(child => IsInside(members[^1], child));
        var children = parent.Children.GetRange(first, last - first + 1);
        if (children.Exists(HasGroup))
            return false;
        var element = new SkUiSemanticsNode { Id = id, Parent = parent, GroupCount = members[0].Position!.Value.Count };
        foreach (var child in children)
        {
            child.Parent = element;
            element.Children.Add(child);
            element.Bounds = element.Bounds.IsEmpty ? child.Bounds : element.Bounds.Union(child.Bounds);
        }
        parent.Children.RemoveRange(first, children.Count);
        parent.Children.Insert(first, element);
        _byId[id] = element;
        return true;

        static bool HasGroup(SkUiSemanticsNode node) => node.GroupCount > 0 || node.Children.Exists(HasGroup);
    }

    private static bool IsInside(SkUiSemanticsNode node, SkUiSemanticsNode ancestor)
    {
        for (var current = node; current is not null; current = current.Parent)
            if (ReferenceEquals(current, ancestor))
                return true;
        return false;
    }

    /// <summary>Counts the radio buttons of each group under a node, in drawn order.</summary>
    private sealed class RadioCounter
    {
        private readonly SkUiSemanticsInfo _info = new();
        private readonly List<ISkUiRenderable> _children = [];
        private readonly Dictionary<SkUiFocusGroupKey, Members> _groups = [];
        private readonly Dictionary<ISkUiRenderable, (Members Group, int Place)> _places = new(ReferenceEqualityComparer.Instance);

        private sealed class Members(ISkUiRenderable? item)
        {
            /// <summary>The virtualized item all of them are in; <c>null</c>: none is in one.</summary>
            public ISkUiRenderable? Item { get; } = item;
            public int Count;
            /// <summary>They are in different items (or some in none): items that do not exist now may have more.</summary>
            public bool IsUncertain;
        }

        /// <summary>The place of <paramref name="radio"/>; <c>null</c>: alone in its group, or the group cannot be counted.</summary>
        public SkUiSemanticsPosition? PositionOf(ISkUiRenderable radio) =>
            _places.TryGetValue(radio, out var found) && found.Group is { IsUncertain: false, Count: > 1 and var count }
                ? new SkUiSemanticsPosition(found.Place, count)
                : null;

        public void Count(ISkUiRenderable node, ISkUiRenderable? item)
        {
            // Hidden as in the tree itself (Builder.Visit), but not by being scrolled or clipped away.
            var props = GetProps(node);
            if (props.IsSkipped || (props.Links is not null && props.LinkValues.Opacity <= 0))
                return;
            if (node is ISkUiAccessibleNode accessible)
            {
                _info.Reset();
                accessible.GetSemantics(_info);
                if (_info.ExcludedWithChildren)
                    return;
                if (_info is { Role: SkUiSemanticsRole.RadioButton, IsInAccessibleTree: not false } && node is ISkUiFocusGroupMember { FocusGroup: { } group })
                    Add(node, group, item);
                if (_info.ChildrenHidden)
                    return;
            }
            var start = _children.Count;
            node.GetRenderChildren(_children);
            var end = _children.Count;
            for (var index = start; index < end; index++)
            {
                var child = _children[index];
                Count(child, node is ISkUiVirtualizedItems ? child : item);
            }
            _children.RemoveRange(start, _children.Count - start);
        }

        private void Add(ISkUiRenderable radio, SkUiFocusGroupKey group, ISkUiRenderable? item)
        {
            if (!_groups.TryGetValue(group, out var members))
                _groups[group] = members = new Members(item);
            members.IsUncertain |= !ReferenceEquals(members.Item, item);
            _places[radio] = (members, ++members.Count);
        }
    }
}
