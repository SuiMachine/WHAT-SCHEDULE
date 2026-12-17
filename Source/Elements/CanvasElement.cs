// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

// If there is a class that has too many summeries - it's this one
// But it is an abstract base class, so I am willing to accept it - Sui
using Avalonia.Input;
using SkiaSharp;
using WhatSchedule.Documents;

namespace WhatSchedule.Elements;

/// <summary>
/// Base class for everything rendered in the canvas
/// </summary>
public abstract class CanvasElement
{
	/// <summary>The group this element lives in, or null when it sits at the document root.</summary>
	public GroupElement? Parent { get; internal set; }

	/// <summary>The document the element sits in, so it can resolve variable references while rendered; null until the element is inserted into one.</summary>
	public Document? Document { get; internal set; }

	/// <summary>The position of the element's top-left corner in the parent's content space, before rotation; document space at the root.</summary>
	public SKPoint Position { get; set; }

	/// <summary>Local rotation of the element, duh! In degrees, clockwise, around the rotation pivot.</summary>
	public float Rotation { get; set; }

	/// <summary>Current size of the element's bounding box in content pixels.</summary>
	public abstract SKSize Size { get; }

	/// <summary>The element's kind as shown to the user, e.g. in the undo history.</summary>
	public abstract string Kind { get; }

	/// <summary>The user-given name shown in the hierarchy list, or null to fall back to <see cref="Kind"/>.</summary>
	public string? Name { get; set; }

	/// <summary>The single schedule tag assigned to this element, or null when it has none; toggling is enforced by <see cref="WhatSchedule.Documents.Document.ToggleTagTracked"/>.</summary>
	public ScheduleTag? Tag { get; set; }

	/// <summary>Whether the element refuses to be moved, scaled, rotated or cropped directly on the canvas; a group
	/// still carries its locked children with its own transform, and the hierarchy view's row menu sets the lock.</summary>
	public bool IsLocked { get; set; }

	/// <summary>Whether the element is kept out of the document: it is not drawn, not rendered into exports
	/// and not picked on the canvas, but still listed in the hierarchy view, whose row menu toggles it.
	/// A hidden group hides everything inside it; its contents keep their place and return when it shows again.</summary>
	public bool IsHidden { get; set; }

	/// <summary>The element's name as shown in the hierarchy list; the user-given name, the kind by default.</summary>
	public virtual string DisplayName => Name ?? Kind;

	/// <summary>The unrotated box of the element in its own content space: leaves place their box at <see cref="Position"/>, groups enclose their children.</summary>
	public virtual SKRect ContentBounds => SKRect.Create(Position, Size);

	/// <summary>The element's unrotated frame in the parent's content space, i.e. where the element's own rotation is applied around.</summary>
	public SKRect Bounds => SKRect.Create(Position, Size);

	/// <summary>
	/// Where the element rotates around, in its own frame: measured from the box's top-left corner for labels and
	/// images, and from the content origin for groups, whose children live in that space. Null rotates around the
	/// default, the center of the box for labels and images and the content origin for groups.
	/// </summary>
	public SKPoint? Anchor { get; set; }

	/// <summary>The origin of the element's own frame, in the same space as <see cref="ContentBounds"/>: a leaf's box starts at its position, a group's content space is its own frame already.</summary>
	protected virtual SKPoint FrameOrigin => Position;

	/// <summary>The rotation anchor used while none is placed, in the element's own frame: the center of the box.</summary>
	protected virtual SKPoint DefaultAnchor => new(Size.Width / 2, Size.Height / 2);

	/// <summary>The point the element rotates around, in its own frame: the anchor placed on it, or the default while none is.</summary>
	public SKPoint RotationAnchor => Anchor ?? DefaultAnchor;

	/// <summary>The point the element rotates around, in its content space.</summary>
	protected SKPoint Pivot => FrameOrigin + RotationAnchor;

	/// <summary>
	/// Moves the element's rotation anchor to <paramref name="anchor"/> — or back to the default when null — without
	/// moving the element itself: the position absorbs the shift the new pivot would otherwise introduce, so only
	/// what a rotation goes around changes and the element stays exactly where it is drawn.
	/// </summary>
	public virtual void MoveAnchor(SKPoint? anchor)
	{
		var pivotShift = RotationAnchor - (anchor ?? DefaultAnchor);
		Anchor = anchor;
		//A rotation around another pivot translates what is drawn by (I - R) times the pivot's shift, so the box
		//is moved by that same amount to cancel it. An unrotated element has nothing to cancel.
		Position += pivotShift - RotateVector(pivotShift, Rotation);
	}

	/// <summary>The rotation pivot mapped into the parent's content space: the pivot that carries the element's transform, which reparenting converts so a rotated parent chain cannot shift the element.</summary>
	internal SKPoint PivotInParent => ToParentSpace(Pivot);

	/// <summary>The product of the ancestor chain's scale factors starting at <paramref name="parent"/>, per axis.</summary>
	internal static SKPoint AncestorScale(GroupElement? parent)
	{
		var scale = new SKPoint(1f, 1f);
		for (var ancestor = parent; ancestor is not null; ancestor = ancestor.Parent)
			scale = new SKPoint(scale.X * ancestor.ScaleX, scale.Y * ancestor.ScaleY);

		return scale;
	}

	/// <summary>
	/// Multiplies the element's own extent by the per-axis <paramref name="factor"/>: font and box for labels,
	/// frame for images, content scale for groups. Reparenting bakes the difference between the old and the
	/// new parent chain's scales this way, so the element keeps its rendered size when it changes containers.
	/// </summary>
	internal virtual void BakeScale(SKPoint factor) { }

	/// <summary>
	/// Scales the anchor with the element's own extent, so it stays the same distance from the box's content
	/// when the element changes containers. Groups leave theirs alone: baking their scale doesn't move the
	/// content an anchor is pinned to.
	/// </summary>
	protected void BakeAnchor(SKPoint factor)
	{
		if (Anchor is { } anchor)
			Anchor = new SKPoint(anchor.X * factor.X, anchor.Y * factor.Y);
	}

	/// <summary>Maps <paramref name="point"/> from the element's content space into the parent's content space, applying only the element's own rotation (and scale for groups).</summary>
	public virtual SKPoint ToParentSpace(SKPoint point) => Rotate(point, Pivot, Rotation);

	/// <summary>Maps <paramref name="point"/> from the parent's content space into the element's content space; the inverse of <see cref="ToParentSpace"/>.</summary>
	public virtual SKPoint ToContentSpace(SKPoint point) => Rotate(point, Pivot, -Rotation);

	/// <summary>Maps <paramref name="point"/> from the parent's content space into document space, through every ancestor's transform.</summary>
	public SKPoint ParentToDocument(SKPoint point) => AncestorToDocument(Parent, point);

	/// <summary>Maps <paramref name="point"/> from document space into the parent's content space, undoing every ancestor's transform.</summary>
	public SKPoint DocumentToParent(SKPoint point) => AncestorFromDocument(Parent, point);

	/// <summary>The total rotation of every ancestor group, in degrees; the element's visual rotation is this plus <see cref="Rotation"/>.</summary>
	public float ParentRotation => AncestorRotation(Parent);

	/// <summary>Transforms <paramref name="point"/> from document space into the element's unrotated local space.</summary>
	public SKPoint ToLocal(SKPoint point) => ToContentSpace(DocumentToParent(point));

	/// <summary>Transforms <paramref name="point"/> from the element's unrotated local space into document space.</summary>
	public SKPoint ToDocument(SKPoint point) => ParentToDocument(ToParentSpace(point));

	/// <summary>Maps <paramref name="point"/> from document space into the element's own frame, the space <see cref="Anchor"/> is measured in.</summary>
	public SKPoint ToAnchorSpace(SKPoint point) => ToLocal(point) - FrameOrigin;

	/// <summary>The element's box in its own frame, i.e. <see cref="ContentBounds"/> relative to its own origin; the region an anchor is naturally placed in.</summary>
	public SKRect AnchorBounds => SKRect.Create(
		ContentBounds.Left - FrameOrigin.X,
		ContentBounds.Top - FrameOrigin.Y,
		ContentBounds.Width,
		ContentBounds.Height);

	/// <summary>The corners of the element's visual bounds in document space, i.e. its content box through its own and every ancestor's transform.</summary>
	public SKPoint[] DocumentCorners()
	{
		var bounds = ContentBounds;
		return new[]
		{
			ToDocument(new SKPoint(bounds.Left, bounds.Top)),
			ToDocument(new SKPoint(bounds.Right, bounds.Top)),
			ToDocument(new SKPoint(bounds.Right, bounds.Bottom)),
			ToDocument(new SKPoint(bounds.Left, bounds.Bottom)),
		};
	}

	/// <summary>The smallest document-space rectangle enclosing the element's visual bounds.</summary>
	public SKRect DocumentBounds
	{
		get
		{
			var corners = DocumentCorners();
			var left = corners[0].X;
			var top = corners[0].Y;
			var right = corners[0].X;
			var bottom = corners[0].Y;
			for (var i = 1; i < corners.Length; i++)
			{
				left = Math.Min(left, corners[i].X);
				top = Math.Min(top, corners[i].Y);
				right = Math.Max(right, corners[i].X);
				bottom = Math.Max(bottom, corners[i].Y);
			}

			return SKRect.Create(left, top, right - left, bottom - top);
		}
	}

	/// <summary>The point the element rotates around, in document space.</summary>
	public SKPoint DocumentPivot => ToDocument(Pivot);

	/// <summary>Maps <paramref name="point"/> from the content space of <paramref name="parent"/> into document space through the whole ancestor chain.</summary>
	internal static SKPoint AncestorToDocument(GroupElement? parent, SKPoint point)
	{
		for (var ancestor = parent; ancestor is not null; ancestor = ancestor.Parent)
			point = ancestor.ToParentSpace(point);

		return point;
	}

	/// <summary>Maps <paramref name="point"/> from document space into the content space of <paramref name="parent"/>, undoing the whole ancestor chain.</summary>
	internal static SKPoint AncestorFromDocument(GroupElement? parent, SKPoint point)
	{
		var chain = new List<GroupElement>();
		for (var ancestor = parent; ancestor is not null; ancestor = ancestor.Parent)
			chain.Add(ancestor);

		for (var i = chain.Count - 1; i >= 0; i--)
			point = chain[i].ToContentSpace(point);

		return point;
	}

	/// <summary>The total rotation of the ancestor chain starting at <paramref name="parent"/>, in degrees.</summary>
	internal static float AncestorRotation(GroupElement? parent)
	{
		var sum = 0f;
		for (var ancestor = parent; ancestor is not null; ancestor = ancestor.Parent)
			sum += ancestor.Rotation;

		return sum;
	}

	/// <summary>Rotates <paramref name="point"/> around <paramref name="center"/> by <paramref name="degrees"/> (clockwise, y-down).</summary>
	internal static SKPoint Rotate(SKPoint point, SKPoint center, float degrees) => center + RotateVector(point - center, degrees);

	/// <summary>Rotates <paramref name="vector"/> by <paramref name="degrees"/> (clockwise, y-down) around the origin.</summary>
	internal static SKPoint RotateVector(SKPoint vector, float degrees)
	{
		if (degrees == 0)
			return vector;

		var radians = (float)(degrees * Math.PI / 180);
		var cos = (float)Math.Cos(radians);
		var sin = (float)Math.Sin(radians);
		return new SKPoint(vector.X * cos - vector.Y * sin, vector.X * sin + vector.Y * cos);
	}

	/// <summary>Whether <paramref name="point"/> (in document pixels) lies inside the rotated element.</summary>
	public virtual bool Contains(SKPoint point)
	{
		var local = ToLocal(point);
		return ContentBounds.Contains(local.X, local.Y);
	}

	/// <summary>Draws the element onto the document; the canvas state is the element's parent content space. The display <paramref name="filter"/> hides the element (see <see cref="PassesFilter"/>).</summary>
	public abstract void Draw(SKCanvas canvas, TagFilter? filter);

	/// <summary>Whether the element is displayed under the display <paramref name="filter"/>: unfiltered and untagged elements always show; a tagged element unless the filter hides its activity on its day.</summary>
	internal bool PassesFilter(TagFilter? filter)
	{
		if (filter is null || Tag is not { } tag)
			return true;

		return !filter.IsHidden(tag);
	}

	/// <summary>The filter the element's children render under: none when the element carries a tag itself, since a tagged container claims its whole content for that tag's variant.</summary>
	internal TagFilter? ChildFilter(TagFilter? filter) => Tag is null ? filter : null;

	/// <summary>Whether the element is displayed under the activity <paramref name="filter"/>: a hidden element is
	/// never drawn and never picked on the canvas, and neither is a group's content while the group stays hidden.</summary>
	internal bool IsDisplayed(TagFilter? filter) => !IsHidden && PassesFilter(filter);

	/// <summary>
	/// State of an element captured when a scale drag starts, so every drag step can be
	/// applied relative to the element as it was when the drag began.
	/// </summary>
	public abstract record ScaleState;

	/// <summary>Captures the element's current state to pass to <see cref="ScaleTo"/> during a scale drag.</summary>
	public abstract ScaleState BeginScale();

	/// <summary>An immutable snapshot of an element's mutable state, captured by <see cref="CaptureState"/>.</summary>
	public abstract record ElementState;

	/// <summary>Captures the element's current state so <see cref="RestoreState"/> can put it back later (undo/redo).</summary>
	public abstract ElementState CaptureState();

	/// <summary>Restores a state previously captured by <see cref="CaptureState"/>.</summary>
	public abstract void RestoreState(ElementState state);

	/// <summary>Creates a deep copy of the element with the same state, e.g. for the copy/paste clipboard.</summary>
	public abstract CanvasElement Clone();

	/// <summary>
	/// Resizes the element so that <paramref name="anchor"/>, the corner opposite the grabbed
	/// handle, stays fixed while the drag cursor is at <paramref name="cursor"/>. Both points
	/// are in the element's content space and <paramref name="state"/> is the snapshot from <see cref="BeginScale"/>.
	/// Groups scale through <see cref="GroupElement.ScaleToParent"/> instead, because their live scale
	/// would feed back into the content-space cursor.
	/// </summary>
	public abstract void ScaleTo(SKPoint cursor, SKPoint anchor, ScaleState state, PointerEventArgs pointerEvent);

	/// <summary>
	/// Adds this element's type-specific rows to the inspector: font and styling for labels,
	/// size and aspect ratio for images. Position and layering rows are handled by the panel.
	/// </summary>
	public abstract void BuildInspectorRows(IInspectorBuilder builder);

	/// <summary>
	/// JSON shape of a canvas element saved in a document: <see cref="Kind"/> picks the concrete
	/// storage class nested in the element subclasses when loading, and every shape carries the
	/// element's local position and rotation. Groups nest their children recursively.
	/// </summary>
	public abstract class ElementData
	{
		/// <summary>The discriminator naming the element type this shape stores.</summary>
		public abstract string Kind { get; }

		/// <summary>The user-given hierarchy name, or null when the element shows its kind.</summary>
		public string? Name { get; set; }

		/// <summary>The element's schedule tag in its serialized form, e.g. "Monday:Streaming"; null when it has none. Stays a list so files saved by older versions load unchanged.</summary>
		public List<string>? Tags { get; set; }

		/// <summary>Whether the element is locked against direct canvas manipulation; null (absent) when it is not, so files saved by older versions load unchanged.</summary>
		public bool? IsLocked { get; set; }

		/// <summary>Whether the element is kept out of the document; null (absent) when it shows, so files saved by older versions load unchanged.</summary>
		public bool? IsHidden { get; set; }

		/// <summary>The element's local position in its parent's content space.</summary>
		public PointData Position { get; set; } = new();

		/// <summary>The element's local rotation in degrees, clockwise.</summary>
		public float Rotation { get; set; }

		/// <summary>The rotation anchor in the element's own frame; null (absent) when it rotates around its default, so files saved by older versions load unchanged.</summary>
		public PointData? Anchor { get; set; }
	}

	/// <summary>JSON shape of a document-pixel coordinate pair.</summary>
	public sealed class PointData
	{
		public float X { get; set; }

		public float Y { get; set; }
	}
}
