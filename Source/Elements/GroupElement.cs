// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using Avalonia.Input;
using SkiaSharp;
using WhatSchedule.Controls;

namespace WhatSchedule.Elements;

/// <summary>
/// A container of other elements transformed together: the children live in the group's own
/// content space, and the group places that space into its parent with its local position,
/// rotation and scale. The group's bounds enclose its children, and its rotation and scale
/// pivot around the content origin, so moving one child never shifts its siblings.
/// </summary>
public sealed class GroupElement : CanvasElement
{
	/// <summary>The smallest scale a group can be dragged down to, so it can never collapse to nothing.</summary>
	private const float MinScale = 0.05f;

	private readonly List<CanvasElement> children = new();

	/// <summary>The group's kind as shown to the user, e.g. in the undo history.</summary>
	public override string Kind => GroupElementData.KindName;

	/// <summary>The elements in the group, in rendering order, bottom first.</summary>
	public IReadOnlyList<CanvasElement> Children => children;

	/// <summary>Horizontal scale of the group's content, 1 being the children's natural size.</summary>
	public float ScaleX { get; set; } = 1f;

	/// <summary>Vertical scale of the group's content, 1 being the children's natural size.</summary>
	public float ScaleY { get; set; } = 1f;

	/// <summary>The group's vector mask: the polygon's vertices in the group's content space, closed into a
	/// loop, its children clipped to it when rendered; null or fewer than three vertices show everything.
	/// It scales and rotates with the group, since it lives in the content space.</summary>
	public List<SKPoint>? Mask { get; set; }

	/// <summary>The group's extent in its own content space, i.e. the union of the children's boxes.</summary>
	public override SKSize Size => ContentBounds.Size;

	/// <summary>The union of the children's boxes mapped into the group's content space; the group's frame always encloses what it shows.</summary>
	public override SKRect ContentBounds
	{
		get
		{
			if (children.Count == 0)
				return SKRect.Create(0, 0, 0, 0);

			var result = default(SKRect);
			for (var i = 0; i < children.Count; i++)
			{
				var box = children[i].ContentBounds;
				var corners = new[]
				{
					children[i].ToParentSpace(new SKPoint(box.Left, box.Top)),
					children[i].ToParentSpace(new SKPoint(box.Right, box.Top)),
					children[i].ToParentSpace(new SKPoint(box.Right, box.Bottom)),
					children[i].ToParentSpace(new SKPoint(box.Left, box.Bottom)),
				};
				var left = Math.Min(Math.Min(corners[0].X, corners[1].X), Math.Min(corners[2].X, corners[3].X));
				var top = Math.Min(Math.Min(corners[0].Y, corners[1].Y), Math.Min(corners[2].Y, corners[3].Y));
				var right = Math.Max(Math.Max(corners[0].X, corners[1].X), Math.Max(corners[2].X, corners[3].X));
				var bottom = Math.Max(Math.Max(corners[0].Y, corners[1].Y), Math.Max(corners[2].Y, corners[3].Y));
				var childBounds = SKRect.Create(left, top, right - left, bottom - top);
				result = i == 0 ? childBounds : new SKRect(
					Math.Min(result.Left, childBounds.Left),
					Math.Min(result.Top, childBounds.Top),
					Math.Max(result.Right, childBounds.Right),
					Math.Max(result.Bottom, childBounds.Bottom));
			}

			return result;
		}
	}

	/// <summary>A group's content space is its own frame, so an anchor is measured from the content origin, which <see cref="RebaseToContentBounds"/> keeps at the center of the bounds.</summary>
	protected override SKPoint FrameOrigin => SKPoint.Empty;

	/// <summary>Until an anchor is placed the group rotates around its content origin, which <see cref="RebaseToContentBounds"/> keeps at the center of the bounds.</summary>
	protected override SKPoint DefaultAnchor => SKPoint.Empty;

	/// <summary>Places the group's content space into its parent: the content scales and rotates around its anchor, and the anchor lands on the local position.</summary>
	public override SKPoint ToParentSpace(SKPoint point) =>
		Position + RotateVector(new SKPoint((point.X - Pivot.X) * ScaleX, (point.Y - Pivot.Y) * ScaleY), Rotation);

	/// <summary>The inverse of <see cref="ToParentSpace"/>.</summary>
	public override SKPoint ToContentSpace(SKPoint point)
	{
		var rotated = RotateVector(point - Position, -Rotation);
		return new SKPoint(
			Pivot.X + (ScaleX != 0 ? rotated.X / ScaleX : rotated.X),
			Pivot.Y + (ScaleY != 0 ? rotated.Y / ScaleY : rotated.Y));
	}

	/// <summary>
	/// Moves the group's rotation anchor without moving the content: the local position absorbs the shift, since the
	/// content is placed by anchoring it at the anchor, so only what a rotation goes around changes.
	/// </summary>
	public override void MoveAnchor(SKPoint? anchor)
	{
		var shift = (anchor ?? DefaultAnchor) - RotationAnchor;
		Anchor = anchor;
		Position += RotateVector(new SKPoint(shift.X * ScaleX, shift.Y * ScaleY), Rotation);
	}

	/// <summary>Draws the children inside the group's transform, clipped to the vector mask polygon when one is
	/// set; the canvas state is the parent's content space. Only displayed children are drawn: hidden ones and
	/// those failing the display filter stay out.</summary>
	public override void Draw(SKCanvas canvas, TagFilter? filter)
	{
		var count = canvas.Save();
		canvas.Translate(Position.X, Position.Y);
		canvas.RotateDegrees(Rotation);
		canvas.Scale(ScaleX, ScaleY);
		canvas.Translate(-Pivot.X, -Pivot.Y);
		if (Mask is { Count: >= 3 } vertices)
		{
			using var clip = new SKPath();
			clip.MoveTo(vertices[0]);
			for (var i = 1; i < vertices.Count; i++)
				clip.LineTo(vertices[i]);
			clip.Close();
			canvas.ClipPath(clip, antialias: true);
		}
		var childFilter = ChildFilter(filter);
		foreach (var child in children)
			if (child.IsDisplayed(childFilter))
				child.Draw(canvas, childFilter);
		canvas.RestoreToCount(count);
	}

	public override ScaleState BeginScale() => new GroupScaleState(ContentBounds, Position, Rotation, ScaleX, ScaleY, Pivot);

	/// <summary>Scales the group's content: the content space grows, so the children keep their coordinates and render larger.</summary>
	internal override void BakeScale(SKPoint factor)
	{
		ScaleX *= factor.X;
		ScaleY *= factor.Y;
	}

	/// <summary>Groups cannot scale from a content-space cursor; the scale drag drives <see cref="ScaleToParent"/> instead.</summary>
	public override void ScaleTo(SKPoint cursor, SKPoint anchor, ScaleState state, PointerEventArgs pointerEvent) =>
		throw new NotSupportedException("Groups are scaled through ScaleToParent.");

	/// <summary>
	/// Scales the group so the grabbed corner follows <paramref name="cursor"/> (in the parent's content space)
	/// while the opposite corner, captured in <paramref name="start"/>, stays pinned in place. The aspect ratio
	/// is always preserved: both axes scale by the larger factor, since a group's content is a composition.
	/// </summary>
	internal void ScaleToParent(SKPoint cursor, Corner corner, GroupScaleState start)
	{
		var anchor = SelectionLayer.GetAnchor(start.Bounds, corner);
		var grabbed = SelectionLayer.GetCorner(start.Bounds, corner);
		var anchorParent = start.Position + RotateVector(new SKPoint((anchor.X - start.Pivot.X) * start.ScaleX, (anchor.Y - start.Pivot.Y) * start.ScaleY), start.Rotation);

		//The cursor is brought into the group's unrotated axes so each axis scales independently of the group's rotation.
		var offset = RotateVector(cursor - anchorParent, -start.Rotation);
		var scaleX = grabbed.X != anchor.X ? Math.Abs(offset.X / (grabbed.X - anchor.X)) : start.ScaleX;
		var scaleY = grabbed.Y != anchor.Y ? Math.Abs(offset.Y / (grabbed.Y - anchor.Y)) : start.ScaleY;
		scaleX = scaleY = Math.Max(scaleX, scaleY);

		ScaleX = Math.Max(MinScale, scaleX);
		ScaleY = Math.Max(MinScale, scaleY);

		//The pinned anchor decides where the content's own anchor lands in the parent's space.
		Position = anchorParent - RotateVector(new SKPoint((anchor.X - Pivot.X) * ScaleX, (anchor.Y - Pivot.Y) * ScaleY), Rotation);
	}

	/// <summary>
	/// Shifts the whole content so the bounding box is centered on the content origin, so nothing moves on screen;
	/// returns the applied content-space shift, which is empty when the box is already centered. An anchor placed
	/// in the content space moves with the content it is pinned to; without one the group keeps rotating around the
	/// content origin, which the position compensates for.
	/// </summary>
	internal SKPoint RebaseToContentBounds()
	{
		var bounds = ContentBounds;
		var delta = new SKPoint(bounds.MidX, bounds.MidY);
		if (delta.X == 0 && delta.Y == 0)
			return SKPoint.Empty;

		foreach (var child in children)
			child.Position -= delta;

		//The mask lives in the same content space as the children, so the rebase shifts it with them.
		if (Mask is { } vertices)
			for (var i = 0; i < vertices.Count; i++)
				vertices[i] -= delta;

		if (Anchor is { } anchor)
			Anchor = anchor - delta;
		else
			Position += RotateVector(new SKPoint(delta.X * ScaleX, delta.Y * ScaleY), Rotation);

		return delta;
	}

	/// <summary>Puts <paramref name="child"/> into the group at <paramref name="index"/> of the rendering order, bottom first.</summary>
	internal void InsertChild(CanvasElement child, int index)
	{
		children.Insert(index, child);
		child.Parent = this;
	}

	/// <summary>Takes <paramref name="child"/> out of the group.</summary>
	internal void RemoveChild(CanvasElement child)
	{
		children.Remove(child);
		child.Parent = null;
	}

	/// <summary>The index of <paramref name="child"/> in the group, or -1 when it is not in it.</summary>
	internal int IndexOfChild(CanvasElement child) => children.IndexOf(child);

	public override ElementState CaptureState() => new GroupElementState(Position, Rotation, ScaleX, ScaleY, Mask?.ToArray(), Anchor);

	public override void RestoreState(ElementState state)
	{
		if (state is not GroupElementState snapshot)
			return;

		Position = snapshot.Position;
		Rotation = snapshot.Rotation;
		Anchor = snapshot.Anchor;
		ScaleX = snapshot.ScaleX;
		ScaleY = snapshot.ScaleY;
		//The snapshot's array is copied, so later mask edits never rewrite what undo restores from.
		Mask = snapshot.Mask?.ToList();
	}

	/// <summary>Creates a deep copy of the group by restoring its own state and cloning every child into it.</summary>
	public override CanvasElement Clone()
	{
		var clone = new GroupElement();
		clone.RestoreState(CaptureState());
		clone.Tag = Tag;
		clone.IsLocked = IsLocked;
		clone.IsHidden = IsHidden;
		foreach (var child in children)
			clone.InsertChild(child.Clone(), clone.children.Count);

		return clone;
	}

	/// <summary>The group's own rows: the scale factors of its content and its vector mask. Position and layering are handled by the panel.</summary>
	public override void BuildInspectorRows(IInspectorBuilder builder)
	{
		builder.AddSection("Scale");
		builder.AddNumber("Scale X", () => ScaleX, value => ScaleX = Math.Max(MinScale, value));
		builder.AddNumber("Scale Y", () => ScaleY, value => ScaleY = Math.Max(MinScale, value));
		builder.AddSection("Vector Mask");
		builder.AddVectorMaskEditor(this);
	}

	/// <summary>The group's frame and transform captured when a scale drag starts, so every drag step is applied relative to the group as it was.</summary>
	public sealed record GroupScaleState(SKRect Bounds, SKPoint Position, float Rotation, float ScaleX, float ScaleY, SKPoint Pivot) : ScaleState;

	/// <summary>Points compare by reference in records, so the undo history never compares mask snapshots for equality.</summary>
	public sealed record GroupElementState(SKPoint Position, float Rotation, float ScaleX, float ScaleY, SKPoint[]? Mask, SKPoint? Anchor) : ElementState;

	public sealed class GroupElementData : ElementData
	{
		public const string KindName = "Group";

		public override string Kind => KindName;

		public float ScaleX { get; set; } = 1f;

		public float ScaleY { get; set; } = 1f;

		/// <summary>The vector mask's vertices in the group's content space, closing into a loop; null when the group has no mask, so files saved by older versions load unchanged.</summary>
		public List<CanvasElement.PointData>? Mask { get; set; }

		/// <summary>The group's child elements, nested recursively, in rendering order bottom first.</summary>
		public List<ElementData> Children { get; set; } = new();
	}
}
