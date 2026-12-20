// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using SkiaSharp;
using WhatSchedule.Elements;

namespace WhatSchedule.Documents;

/// <summary>
/// Contains information about main document on top of which we render.
/// If a function ends with Tracked, it means the changes are written in history for undo, although there might be a method or two that have it as argument
/// </summary>
public sealed class Document
{
	private readonly List<CanvasElement> rootElements = new();
	private readonly List<Guide> guides = new();
	private readonly Dictionary<string, DocumentAsset> assets = new();

	/// <summary>Raised whenever the document content changes and needs re-rendering.</summary>
	public event Action? Changed;

	public DocumentHistory History { get; } = new();

	public ScheduleWeek Week { get; set; } = new();

	public Dictionary<string, string> Variables { get; set; } = new(ScheduleVariables.NameComparer);

	public string? BackgroundAssetId { get; set; }

	public SKBitmap? Background => BackgroundAssetId is { } id && assets.TryGetValue(id, out var asset) ? asset.Bitmap : null;

	public int Width => Background?.Width ?? 0;

	public int Height => Background?.Height ?? 0;

	public IReadOnlyDictionary<string, DocumentAsset> Assets => assets;

	public IReadOnlyList<CanvasElement> RootElements => rootElements;

	public IReadOnlyList<Guide> Guides => guides;

	public IReadOnlyList<CanvasElement> SiblingsOf(CanvasElement element) => element.Parent?.Children ?? rootElements;

	public bool ContainsElement(CanvasElement element)
	{
		if (element.Parent is { } parent)
			return parent.IndexOfChild(element) >= 0 && ContainsElement(parent);

		return rootElements.Contains(element);
	}

	public void Add(CanvasElement element, bool recordUndo)
	{
		Insert(null, element, rootElements.Count);
		if(recordUndo)
			History.Push(new ElementCollectionAction(null, element, rootElements.Count - 1, added: true));
	}

	/// <summary>Adds several elements to the document root in order and records the whole addition as one undo step.</summary>
	public void AddRangeTracked(IReadOnlyList<CanvasElement> elements, string description)
	{
		if (elements.Count == 0)
			return;

		var index = rootElements.Count;
		var actions = new List<IHistoryAction>(elements.Count);
		foreach (var element in elements)
		{
			Insert(null, element, rootElements.Count);
			actions.Add(new ElementCollectionAction(null, element, index, added: true));
			index++;
		}

		History.Push(new CompositeAction(description, actions));
	}

	/// <summary>Removes an element (with everything inside it) and records the removal in the undo history. Returns false when the element is not in the document.</summary>
	public bool RemoveTracked(CanvasElement element)
	{
		var parent = element.Parent;
		var index = IndexOf(element);
		if (index < 0)
			return false;

		RemoveFrom(element);
		History.Push(new ElementCollectionAction(parent, element, index, added: false));
		RaiseChanged();
		return true;
	}

	public string AddAsset(SKBitmap bitmap, string name)
	{
		var id = Guid.NewGuid().ToString("N");
		assets.Add(id, new DocumentAsset(id, name, bitmap));
		RaiseChanged();
		return id;
	}

	public string SetBackgroundAsset(SKBitmap bitmap, string name)
	{
		var id = AddAsset(bitmap, name);
		BackgroundAssetId = id;
		RaiseChanged();
		return id;
	}

	internal void RestoreAsset(string id, string name, SKBitmap bitmap) => assets.Add(id, new DocumentAsset(id, name, bitmap));

	public int CountAssetReferences(string id)
	{
		var count = BackgroundAssetId == id ? 1 : 0;
		foreach (var element in rootElements)
			count += CountAssetReferences(element, id);
		return count;
	}

	private static int CountAssetReferences(CanvasElement element, string id)
	{
		var count = element is ImageElement image && image.AssetId == id ? 1 : 0;
		if (element is GroupElement group)
			foreach (var child in group.Children)
				count += CountAssetReferences(child, id);
		return count;
	}

	/// <summary>Registers a copy of the asset <paramref name="id"/> names under a fresh id and returns the new id, or null when the asset is unknown.</summary>
	public string? DuplicateAsset(string id)
	{
		if (!assets.TryGetValue(id, out var asset))
			return null;
		return AddAsset(asset.Bitmap.Copy(), asset.Name + " copy");
	}

	public bool RenameAssetTracked(string id, string name)
	{
		if (!assets.TryGetValue(id, out var asset) || asset.Name == name)
			return false;

		var old = asset.Name;
		asset.Name = name;
		History.Push(new AssetRenamedAction(asset, old, name));
		RaiseChanged();
		return true;
	}

	public bool RemoveAssetTracked(string id)
	{
		if (!assets.TryGetValue(id, out var asset) || CountAssetReferences(id) > 0)
			return false;

		assets.Remove(id);
		History.Push(new AssetRemovedAction(asset));
		RaiseChanged();
		return true;
	}

	/// <summary>Removes the asset <paramref name="id"/> names without recording it, e.g. when redoing a removal; returns false when it is unknown or still referenced.</summary>
	internal bool RemoveAsset(string id)
	{
		if (!assets.ContainsKey(id) || CountAssetReferences(id) > 0)
			return false;

		assets.Remove(id);
		RaiseChanged();
		return true;
	}

	/// <summary>
	/// Moves an element in the layering order of its container and records the move in the undo history.
	/// A positive <paramref name="offset"/> moves it towards the front (drawn on top); returns false when it cannot move.
	/// </summary>
	public bool ReorderTracked(CanvasElement element, int offset)
	{
		var index = IndexOf(element);
		var target = index + offset;
		if (index < 0 || target < 0 || target >= SiblingsOf(element).Count)
			return false;

		MoveTo(element, target);
		History.Push(new ElementReorderAction(element, index, target));
		RaiseChanged();
		return true;
	}

	/// <summary>
	/// Moves an element to an absolute position in the layering order of its container and records the move
	/// in the undo history. The <paramref name="index"/> is the element's position among its siblings after
	/// the move; moving an element to its own index changes nothing.
	/// </summary>
	public bool ReorderToTracked(CanvasElement element, int index)
	{
		var current = IndexOf(element);
		if (current < 0)
			return false;

		index = Math.Clamp(index, 0, SiblingsOf(element).Count - 1);
		if (index == current)
			return false;

		MoveTo(element, index);
		History.Push(new ElementReorderAction(element, current, index));
		RaiseChanged();
		return true;
	}

	/// <summary>
	/// Moves <paramref name="element"/> into <paramref name="newParent"/> (or out of every group to the document
	/// root when null) at <paramref name="index"/> among its new siblings, converting its local position and
	/// rotation so it keeps its place on the canvas; records the move in the undo history.
	/// </summary>
	public void ReparentTracked(CanvasElement element, GroupElement? newParent, int index, string description)
	{
		var oldParent = element.Parent;
		var oldIndex = IndexOf(element);
		if (oldIndex < 0 || ReferenceEquals(oldParent, newParent))
			return;

		var oldPosition = element.Position;
		var oldRotation = element.Rotation;
		var stateBefore = element.CaptureState();

		Reparent(element, newParent, index);

		//An element joining a group grows the group's box, so the group's content is rebased to keep
		//the box centered on the content origin, where the group pivots its rotation. The shift is
		//recorded so the move's undo reverts the rebase of the children left behind.
		SKPoint rebaseDelta = SKPoint.Empty;
		SKPoint groupPositionBefore = default;
		SKPoint groupPositionAfter = default;
		if (newParent is { } group)
		{
			groupPositionBefore = group.Position;
			rebaseDelta = group.RebaseToContentBounds();
			groupPositionAfter = group.Position;
		}

		History.Push(new ElementReparentAction(element, new ElementParentage(oldParent, oldIndex, oldPosition, oldRotation), new ElementParentage(newParent, index, element.Position, element.Rotation), description, stateBefore, element.CaptureState(), newParent, groupPositionBefore, groupPositionAfter, rebaseDelta));
		RaiseChanged();
	}

	/// <summary>
	/// Creates a group holding <paramref name="first"/> and <paramref name="second"/> in place of
	/// <paramref name="second"/>'s slot in the hierarchy, keeping both elements visually where they
	/// are, and records the whole creation as one undo step.
	/// </summary>
	public void CreateGroupTracked(CanvasElement first, CanvasElement second)
	{
		var container = second.Parent;
		var firstOld = CaptureParentage(first);
		var secondOld = CaptureParentage(second);

		//The group starts as an identity transform, so the children's new local values are their
		//document-space placement; afterwards the content is rebased so the group's frame starts at its origin.
		var group = new GroupElement();
		Insert(container, group, IndexOf(second));
		Reparent(first, group, 0);
		Reparent(second, group, 1);
		group.RebaseToContentBounds();

		History.Push(new GroupCreationAction(group, first, second, container, IndexOf(group), firstOld, secondOld, CaptureParentage(first), CaptureParentage(second), "Group " + first.Kind + " and " + second.Kind));
		RaiseChanged();
	}

	/// <summary>Renames <paramref name="element"/> and records the rename in the undo history; a null name falls back to the element's kind.</summary>
	public void RenameTracked(CanvasElement element, string? name)
	{
		if (element.Name == name)
			return;

		var old = element.Name;
		element.Name = name;
		History.Push(new ElementRenameAction(element, old, name));
		RaiseChanged();
	}

	/// <summary>
	/// Toggles <paramref name="tag"/> on <paramref name="element"/> and records the change in the undo history:
	/// a tag the element already carries is removed, any other tag replaces the element's single tag.
	/// </summary>
	public void ToggleTagTracked(CanvasElement element, ScheduleTag tag)
	{
		ScheduleTag? after = element.Tag == tag ? null : tag;
		if (element.Tag == after)
			return;

		var before = element.Tag;
		element.Tag = after;
		History.Push(new ElementTagAction(element, before, after));
		RaiseChanged();
	}

	/// <summary>Sets <paramref name="element"/>'s lock and records the change in the undo history; a locked element
	/// refuses to be moved, scaled, rotated or cropped directly on the canvas.</summary>
	public void SetLockTracked(CanvasElement element, bool locked)
	{
		if (element.IsLocked == locked)
			return;

		element.IsLocked = locked;
		History.Push(new ElementLockAction(element, !locked, locked));
		RaiseChanged();
	}

	/// <summary>Sets <paramref name="element"/>'s visibility and records the change in the undo history; a hidden
	/// element is not drawn into the document and cannot be picked on the canvas, but still travels with its group.</summary>
	public void SetHiddenTracked(CanvasElement element, bool hidden)
	{
		if (element.IsHidden == hidden)
			return;

		element.IsHidden = hidden;
		History.Push(new ElementHiddenAction(element, !hidden, hidden));
		RaiseChanged();
	}

	/// <summary>Records an element state change in the undo history, skipping it when the state did not actually change.</summary>
	public void RecordStateChange(CanvasElement element, CanvasElement.ElementState before, string description)
	{
		var after = element.CaptureState();
		if (after.Equals(before))
			return;

		History.Push(new ElementStateAction(element, before, after, description));
	}

	public void RaiseChanged() => Changed?.Invoke();

	/// <summary>Puts <paramref name="element"/> into <paramref name="parent"/> (the root when null) at <paramref name="index"/>, recorded by undo actions.</summary>
	internal void Insert(GroupElement? parent, CanvasElement element, int index)
	{
		if (parent is null)
		{
			element.Parent = null;
			rootElements.Insert(index, element);
		}
		else
		{
			parent.InsertChild(element, index);
		}

		AssignDocument(element);
		RaiseChanged();
	}

	/// <summary>Points the element and everything inside it at this document, so text can resolve the document's variables while rendered.</summary>
	private void AssignDocument(CanvasElement element)
	{
		element.Document = this;
		if (element is GroupElement group)
			foreach (var child in group.Children)
				AssignDocument(child);
	}

	/// <summary>Removes the element at <paramref name="index"/> from <paramref name="parent"/> (the root when null), recorded by undo actions.</summary>
	internal void RemoveAt(GroupElement? parent, int index)
	{
		if (parent is null)
			rootElements.RemoveAt(index);
		else
			parent.RemoveChild(parent.Children[index]);

		RaiseChanged();
	}

	/// <summary>The index of <paramref name="element"/> among its siblings, or -1 when it is not in its container.</summary>
	internal int IndexOf(CanvasElement element) => element.Parent is { } parent ? parent.IndexOfChild(element) : rootElements.IndexOf(element);

	/// <summary>Restores <paramref name="element"/> into <paramref name="parent"/> at <paramref name="index"/> with the given local transform; the undo/redo of reparenting and grouping.</summary>
	internal void RestoreParentage(CanvasElement element, GroupElement? parent, int index, SKPoint position, float rotation)
	{
		RemoveFrom(element);
		element.Position = position;
		element.Rotation = rotation;
		Insert(parent, element, index);
		RaiseChanged();
	}

	internal void MoveTo(CanvasElement element, int index)
	{
		var parent = element.Parent;
		var current = IndexOf(element);
		if (current < 0 || index < 0 || index >= SiblingsOf(element).Count || index == current)
			return;

		RemoveFrom(element);
		Insert(parent, element, index);
		RaiseChanged();
	}

	/// <summary>Moves <paramref name="element"/> into <paramref name="newParent"/> at <paramref name="index"/>, converting its local transform so it keeps its visual place and size; the pivot, not the position, carries the transform.</summary>
	private void Reparent(CanvasElement element, GroupElement? newParent, int index)
	{
		//A leaf rotates around its box center, so converting the box corner pointwise would shift the
		//element whenever the old or the new parent chain is rotated. The pivot is converted instead,
		//carrying the whole transform with it, and the position is rebuilt from its fixed offset.
		var anchor = element.PivotInParent;
		var offset = anchor - element.Position;
		var documentAnchor = element.ParentToDocument(anchor);
		var documentRotation = element.Rotation + element.ParentRotation;

		//The chains' scale difference is baked into the element's own extent — font and box for labels,
		//frame for images, content scale for groups — so it keeps its rendered size in the new container.
		var oldScale = CanvasElement.AncestorScale(element.Parent);
		var newScale = CanvasElement.AncestorScale(newParent);
		var factor = new SKPoint(oldScale.X / newScale.X, oldScale.Y / newScale.Y);
		element.BakeScale(factor);

		RemoveFrom(element);
		element.Rotation = documentRotation - CanvasElement.AncestorRotation(newParent);
		var anchorNew = CanvasElement.AncestorFromDocument(newParent, documentAnchor);
		element.Position = anchorNew - new SKPoint(offset.X * factor.X, offset.Y * factor.Y);
		Insert(newParent, element, index);
	}

	private void RemoveFrom(CanvasElement element)
	{
		if (element.Parent is { } parent)
			parent.RemoveChild(element);
		else
			rootElements.Remove(element);
	}

	/// <summary>Where <paramref name="element"/> currently sits in the hierarchy and what local transform it carries there.</summary>
	private ElementParentage CaptureParentage(CanvasElement element) => new(element.Parent, IndexOf(element), element.Position, element.Rotation);

	public void AddGuide(Guide guide)
	{
		guides.Add(guide);
		RaiseChanged();
	}

	public bool RemoveGuide(Guide guide)
	{
		if (!guides.Remove(guide))
			return false;

		RaiseChanged();
		return true;
	}

	internal void PrepareNewWithBackground(SKBitmap bitmap)
	{
		rootElements.Clear();
		guides.Clear();
		assets.Clear();
		History.Clear();
		BackgroundAssetId = AddAsset(bitmap, "Background");
		RaiseChanged();
	}
}
