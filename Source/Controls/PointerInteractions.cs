// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using Avalonia;
using Avalonia.Input;
using SkiaSharp;
using WhatSchedule.Documents;
using WhatSchedule.Elements;
using WhatSchedule.Extensions;

namespace WhatSchedule.Controls;

/// <summary>
/// A single in-progress pointer drag. The canvas picks one from its hit-test
/// chain on pointer press and forwards every move and release to it until the
/// drag ends, so each interaction is self-contained instead of a branch in a
/// shared state machine.
/// </summary>
internal interface IPointerDrag
{
	Cursor Cursor { get; }

	void Move(Point position, PointerEventArgs e);

	void Release(Point position);
}

internal sealed class PanDrag : IPointerDrag
{
	private readonly PreviewCanvas canvas;
	private readonly Point startPosition;
	private readonly double startOffsetX;
	private readonly double startOffsetY;

	public PanDrag(PreviewCanvas canvas, Point position)
	{
		this.canvas = canvas;
		startPosition = position;
		startOffsetX = canvas.Viewport.OffsetX;
		startOffsetY = canvas.Viewport.OffsetY;
	}

	public Cursor Cursor => CanvasCursors.Move;

	public void Move(Point position, PointerEventArgs e)
	{
		var document = canvas.Document;
		if (document is null)
			return;

		canvas.Viewport.MoveTo(
			startOffsetX + position.X - startPosition.X,
			startOffsetY + position.Y - startPosition.Y,
			canvas.ContentRect,
			canvas.DocumentSize);
		canvas.InvalidateVisual();
	}

	public void Release(Point position)
	{
	}
}

internal sealed class ElementMoveDrag : IPointerDrag
{
	private readonly PreviewCanvas canvas;
	private readonly CanvasElement element;
	private readonly Point startPosition;
	private readonly SKPoint startAnchor;
	private readonly CanvasElement.ElementState startState;
	private bool started;

	public ElementMoveDrag(PreviewCanvas canvas, CanvasElement element, Point position)
	{
		this.canvas = canvas;
		this.element = element;
		startPosition = position;
		//The anchor is the element's frame origin in document space; the drag delta is added there and
		//converted into the parent's content space, so elements move correctly inside rotated and scaled groups.
		startAnchor = element.ParentToDocument(element.Position);
		startState = element.CaptureState();
	}

	public Cursor Cursor => CanvasCursors.Move;

	public void Move(Point position, PointerEventArgs e)
	{
		var document = canvas.Document;
		if (document is null)
			return;

		//Accidental-move protection: while the cursor stays within a small radius of the press point, the
		//press is a click that only selects; the move starts once the cursor crosses the radius, in control
		//pixels so the protection is the same at every zoom level.
		if (!started)
		{
			var jitterX = position.X - startPosition.X;
			var jitterY = position.Y - startPosition.Y;
			if (jitterX * jitterX + jitterY * jitterY < ThemeDefinition.MoveStartRadius * ThemeDefinition.MoveStartRadius)
				return;

			started = true;
		}

		var scale = canvas.Viewport.Scale;
		var delta = new SKPoint(
			(float)((position.X - startPosition.X) / scale),
			(float)((position.Y - startPosition.Y) / scale));
		element.Position = element.DocumentToParent(startAnchor + delta);

		//Moves always land on whole document pixels; Control belongs to the crop, which drags the selection's edges.
		element.Position = element.Position.Snap();

		if ((e.KeyModifiers & KeyModifiers.Shift) != 0)
			element.Position = element.Position.SnapPointToGuides(canvas, element);
		else if((e.KeyModifiers & KeyModifiers.Alt) != 0)
			element.Position = element.Position.SnapPointUsingBoundsToGuides(canvas, element);

		document.RaiseChanged();
	}

	public void Release(Point position)
	{
		canvas.Document?.RecordStateChange(element, startState, "Move " + element.Kind);
	}
}

internal sealed class ElementScaleDrag : IPointerDrag
{
	private readonly PreviewCanvas canvas;
	private readonly Corner corner;
	private readonly SKPoint anchor;
	private readonly SKPoint anchorParent;
	private readonly CanvasElement.ScaleState start;
	private readonly CanvasElement.ElementState startState;

	public ElementScaleDrag(PreviewCanvas canvas, Corner corner)
	{
		this.canvas = canvas;
		this.corner = corner;
		var element = canvas.Selection.SelectedElement!;
		anchor = SelectionLayer.GetAnchor(element.ContentBounds, corner);
		anchorParent = element.ToParentSpace(anchor);
		start = element.BeginScale();
		startState = element.CaptureState();
	}

	public Cursor Cursor => CanvasCursors.ForCorner(corner);

	public void Move(Point position, PointerEventArgs e)
	{
		var element = canvas.Selection.SelectedElement;
		var document = canvas.Document;
		if (element is null || document is null)
			return;

		var documentCursor = canvas.Viewport.ScreenToDocument(position, canvas.GetImageRect(document));

		//Scaling happens in the element's unrotated frame: the cursor is rotated into local space,
		//and afterwards the element is shifted so the anchor corner stays pinned at the same point
		//in the parent's space regardless of rotation. Groups take the parent-space cursor instead,
		//because their own scale would feed back into the content-space cursor; they always keep
		//their aspect ratio, so no modifier switches it.
		if (element is GroupElement group)
		{
			var cursorParent = element.DocumentToParent(documentCursor);
			group.ScaleToParent(cursorParent, corner, (GroupElement.GroupScaleState)start);
		}
		else
		{
			element.ScaleTo(element.ToLocal(documentCursor), anchor, start, e);
			var shifted = element.ToParentSpace(anchor);
			if (shifted != anchorParent)
				element.Position += anchorParent - shifted;
		}

		document.RaiseChanged();
	}

	public void Release(Point position)
	{
		if (canvas.Selection.SelectedElement is { } element)
			canvas.Document?.RecordStateChange(element, startState, "Resize " + element.Kind);
	}
}

internal sealed class ElementCropDrag : IPointerDrag
{
	private readonly PreviewCanvas canvas;
	private readonly Edge edge;
	private readonly SKPoint anchor;
	private readonly SKPoint anchorParent;
	private readonly ImageElement.ImageCropState start;
	private readonly CanvasElement.ElementState startState;

	public ElementCropDrag(PreviewCanvas canvas, Edge edge)
	{
		this.canvas = canvas;
		this.edge = edge;
		var element = (ImageElement)canvas.Selection.SelectedElement!;
		anchor = SelectionLayer.GetCropAnchor(element.ContentBounds, edge);
		anchorParent = element.ToParentSpace(anchor);
		start = element.BeginCrop();
		startState = element.CaptureState();
	}

	public Cursor Cursor => CanvasCursors.ForEdge(edge);

	public void Move(Point position, PointerEventArgs e)
	{
		var element = canvas.Selection.SelectedElement as ImageElement;
		var document = canvas.Document;
		if (element is null || document is null)
			return;

		//Like scaling, cropping happens in the element's unrotated frame, and the fixed
		//opposite edge is pinned at the same point in the parent's space regardless of rotation.
		var documentCursor = canvas.Viewport.ScreenToDocument(position, canvas.GetImageRect(document));
		element.CropTo(element.ToLocal(documentCursor), edge, start);

		var shifted = element.ToParentSpace(anchor);
		if (shifted != anchorParent)
			element.Position += anchorParent - shifted;

		document.RaiseChanged();
	}

	public void Release(Point position)
	{
		if (canvas.Selection.SelectedElement is { } element)
			canvas.Document?.RecordStateChange(element, startState, "Crop " + element.Kind);
	}
}

internal sealed class ElementRotateDrag : IPointerDrag
{
	private readonly PreviewCanvas canvas;
	private readonly CanvasElement element;
	private readonly SKPoint pivot;
	private readonly float startRotation;
	private readonly CanvasElement.ElementState startState;
	private float lastAngle;

	public ElementRotateDrag(PreviewCanvas canvas, Point position)
	{
		this.canvas = canvas;
		element = canvas.Selection.SelectedElement!;
		pivot = element.DocumentPivot;
		startRotation = element.Rotation;
		lastAngle = AngleTo(position);
		startState = element.CaptureState();
	}

	public Cursor Cursor => CanvasCursors.Rotate;

	public void Move(Point position, PointerEventArgs e)
	{
		var document = canvas.Document;
		if (document is null)
			return;

		//The rotation follows the cursor's angle around the center, accumulated per move
		//so drags crossing the -180/180 degree line stay continuous. Shift snaps to steps.
		var angle = AngleTo(position);
		var delta = (angle - lastAngle + 540) % 360 - 180;
		lastAngle = angle;

		var rotation = element.Rotation + delta;
		if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
			rotation = (float)(Math.Round(rotation / ThemeDefinition.RotationSnap) * ThemeDefinition.RotationSnap);

		element.Rotation = rotation;
		document.RaiseChanged();
	}

	public void Release(Point position)
	{
		canvas.Document?.RecordStateChange(element, startState, "Rotate " + element.Kind);
	}

	/// <summary>The angle from the element's rotation pivot to <paramref name="position"/>, in degrees.</summary>
	private float AngleTo(Point position)
	{
		var document = canvas.Document!;
		var point = canvas.Viewport.ScreenToDocument(position, canvas.GetImageRect(document));
		return (float)(Math.Atan2(point.Y - pivot.Y, point.X - pivot.X) * 180 / Math.PI);
	}
}

/// <summary>
/// Places the selected element's rotation anchor where the pointer stands, in the element's own frame. The element
/// itself never moves — only what its rotation goes around does — and the whole drag records as one undo entry,
/// like a move does.
/// </summary>
internal sealed class AnchorDrag : IPointerDrag
{
	/// <summary>How close the pointer must be to a guide, or to one of the box's reference points, in screen pixels, for Alt or Shift to snap the anchor onto it.</summary>
	private const double SnapDistance = 10;

	private readonly PreviewCanvas canvas;
	private readonly CanvasElement element;
	private readonly SKPoint startPosition;
	private readonly SKPoint? startAnchor;
	private readonly CanvasElement.ElementState startState;

	public AnchorDrag(PreviewCanvas canvas, CanvasElement element)
	{
		this.canvas = canvas;
		this.element = element;
		startPosition = element.Position;
		startAnchor = element.Anchor;
		startState = element.CaptureState();
	}

	public Cursor Cursor => CanvasCursors.Anchor;

	public void Move(Point position, PointerEventArgs e)
	{
		var document = canvas.Document;
		if (document is null)
			return;

		//Every step starts from the element as it was when the drag began, so the anchor follows the pointer exactly
		//even though placing it shifts the element's own frame to keep the element itself in place.
		element.Position = startPosition;
		element.Anchor = startAnchor;

		var point = canvas.Viewport.ScreenToDocument(position, canvas.GetImageRect(document));
		element.MoveAnchor(Snap(point, e.KeyModifiers, canvas.Viewport.Scale));
		document.RaiseChanged();
	}

	public void Release(Point position)
	{
		canvas.Document?.RecordStateChange(element, startState, "Anchor " + element.Kind);
	}

	/// <summary>The anchor to place for a pointer at <paramref name="documentPoint"/>: the point read into the element's
	/// own frame, snapped onto the closest guide while Alt is held, or onto the closest of the box's corners, edge
	/// midpoints and center while Shift is — each within a small screen distance.</summary>
	private SKPoint Snap(SKPoint documentPoint, KeyModifiers keyModifiers, double scale)
	{
		var tolerance = (float)(SnapDistance / scale);

		//Guides are document-space lines, so the pointer is snapped there before it is read into the element's own
		//frame: the pivot then lands on the guide whatever the element's own rotation and scaling are.
		if (keyModifiers.HasFlag(KeyModifiers.Alt))
			return element.ToAnchorSpace(SnapToGuides(documentPoint, tolerance));

		var anchor = element.ToAnchorSpace(documentPoint);
		if (!keyModifiers.HasFlag(KeyModifiers.Shift))
			return anchor;

		var box = element.AnchorBounds;
		return new SKPoint(
			Nearest(anchor.X, [box.Left, box.MidX, box.Right], tolerance),
			Nearest(anchor.Y, [box.Top, box.MidY, box.Bottom], tolerance));
	}

	/// <summary><paramref name="point"/>, in document pixels, with each axis moved onto the closest guide within
	/// <paramref name="tolerance"/> and left where it is when no guide is that close.</summary>
	private SKPoint SnapToGuides(SKPoint point, float tolerance)
	{
		if (canvas.Document is not { } document)
			return point;

		var snapped = point;
		var closestX = tolerance;
		var closestY = tolerance;
		foreach (var guide in document.Guides)
		{
			if (guide.IsHorizontal)
			{
				var distance = MathF.Abs(point.Y - guide.Position);
				if (distance <= closestY)
				{
					closestY = distance;
					snapped.Y = guide.Position;
				}
			}
			else
			{
				var distance = MathF.Abs(point.X - guide.Position);
				if (distance <= closestX)
				{
					closestX = distance;
					snapped.X = guide.Position;
				}
			}
		}

		return snapped;
	}

	/// <summary><paramref name="value"/> moved onto the closest of <paramref name="candidates"/> within <paramref name="tolerance"/>, or kept as it is.</summary>
	private static float Nearest(float value, float[] candidates, float tolerance)
	{
		var nearest = value;
		var nearestDistance = tolerance;
		foreach (var candidate in candidates)
		{
			var distance = MathF.Abs(value - candidate);
			if (distance <= nearestDistance)
			{
				nearest = candidate;
				nearestDistance = distance;
			}
		}

		return nearest;
	}
}

internal sealed class GuideDrag : IPointerDrag
{
	private readonly PreviewCanvas canvas;
	private readonly Guide guide;

	public GuideDrag(PreviewCanvas canvas, Guide guide)
	{
		this.canvas = canvas;
		this.guide = guide;
	}

	public Cursor Cursor => guide.IsHorizontal ? CanvasCursors.HorizontalGuide : CanvasCursors.VerticalGuide;

	public void Move(Point position, PointerEventArgs e)
	{
		var document = canvas.Document;
		if (document is null)
			return;

		GuideLayer.Move(guide, position, document, canvas.GetImageRect(document), canvas.Viewport.Scale, e.KeyModifiers);
		canvas.InvalidateVisual();
	}

	public void Release(Point position)
	{
		//Dropping the guide back onto its ruler removes it.
		if (GuideLayer.IsOverRuler(guide, position) && canvas.Document is { } document)
		{
			document.RemoveGuide(guide);
			canvas.InvalidateVisual();
		}
	}
}

/// <summary>
/// Moves the edited group's vector mask: the polygon follows the cursor by the same delta the cursor
/// travels in the group's content space. The editing session records the whole edit as one undo entry
/// when the mode is left, so the drag records nothing of its own.
/// </summary>
internal sealed class MaskMoveDrag : IPointerDrag
{
	private readonly PreviewCanvas canvas;
	private readonly GroupElement group;
	private readonly SKPoint[] startVertices;
	private readonly SKPoint startCursor;

	public MaskMoveDrag(PreviewCanvas canvas, GroupElement group, SKPoint documentCursor)
	{
		this.canvas = canvas;
		this.group = group;
		startVertices = group.Mask?.ToArray() ?? [];
		startCursor = group.ToLocal(documentCursor);
	}

	public Cursor Cursor => CanvasCursors.Move;

	public void Move(Point position, PointerEventArgs e)
	{
		var document = canvas.Document;
		if (document is null || group.Mask is not { } vertices)
			return;

		var cursor = group.ToLocal(canvas.Viewport.ScreenToDocument(position, canvas.GetImageRect(document))).Snap();

		var delta = cursor - startCursor;
		for (var i = 0; i < vertices.Count; i++)
			vertices[i] = startVertices[i] + delta;
		document.RaiseChanged();
	}

	public void Release(Point position)
	{
	}
}

/// <summary>
/// Drags one vertex of the edited group's vector mask to the cursor in the group's content space, which
/// also absorbs the vertex a double-click on an edge just inserted: that insertion hands its index here.
/// Like the mask move drag, this records nothing — the editing session owns the undo entry.
/// </summary>
internal sealed class MaskVertexDrag : IPointerDrag
{
	private readonly PreviewCanvas canvas;
	private readonly GroupElement group;
	private readonly int index;

	public MaskVertexDrag(PreviewCanvas canvas, int index)
	{
		this.canvas = canvas;
		group = canvas.MaskEditGroup!;
		this.index = index;
	}

	public Cursor Cursor => CanvasCursors.Move;

	public void Move(Point position, PointerEventArgs e)
	{
		var document = canvas.Document;
		if (document is null || group.Mask is not { } vertices || index >= vertices.Count)
			return;

		vertices[index] = group.ToLocal(canvas.Viewport.ScreenToDocument(position, canvas.GetImageRect(document))).Snap();
		document.RaiseChanged();
	}

	public void Release(Point position)
	{
	}
}
