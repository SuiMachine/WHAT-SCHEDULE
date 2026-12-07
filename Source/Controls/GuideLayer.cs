// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using Avalonia;
using Avalonia.Media;
using SkiaSharp;
using WhatSchedule.Documents;

namespace WhatSchedule.Controls;

/// <summary>
/// Creates, picks and draws the user-placed aligning lines stored on the
/// document. View-only behaviour in document coordinates, so guides are
/// never rendered into exported images.
/// </summary>
internal static class GuideLayer
{
	/// <summary>How close the pointer must be to an element edge, in screen pixels, for Shift-dragging to snap the guide to it.</summary>
	private const double SnapDistance = 10;

	public static Guide? CreateFromRuler(Point position, Document document, Rect imageRect, double scale)
	{
		var onHorizontalRuler = position.X >= ThemeDefinition.RulerThickness && position.Y < ThemeDefinition.RulerThickness;
		var onVerticalRuler = position.X < ThemeDefinition.RulerThickness && position.Y >= ThemeDefinition.RulerThickness;
		if (!onHorizontalRuler && !onVerticalRuler)
			return null;

		var point = ScreenToDocument(position, imageRect, scale);
		var guide = new Guide
		{
			IsHorizontal = onHorizontalRuler,
			Position = onHorizontalRuler
				? Math.Clamp(point.Y, 0, document.Height)
				: Math.Clamp(point.X, 0, document.Width),
		};
		document.AddGuide(guide);
		return guide;
	}

	public static Guide? HitTest(Point position, Document document, Rect imageRect, double scale)
	{
		var point = ScreenToDocument(position, imageRect, scale);
		var tolerance = (float)(ThemeDefinition.GuideHitTolerance / scale);
		for (var i = document.Guides.Count - 1; i >= 0; i--)
		{
			var guide = document.Guides[i];
			if (guide.IsHorizontal ? Math.Abs(guide.Position - point.Y) <= tolerance : Math.Abs(guide.Position - point.X) <= tolerance)
				return guide;
		}

		return null;
	}

	public static void Move(Guide guide, Point position, Document document, Rect imageRect, double scale, Avalonia.Input.KeyModifiers keyModifiers)
	{
		var point = ScreenToDocument(position, imageRect, scale);
		var freePosition = guide.IsHorizontal ? Math.Clamp(point.Y, 0, document.Height) : Math.Clamp(point.X, 0, document.Width);

		if (!keyModifiers.HasFlag(Avalonia.Input.KeyModifiers.Shift))
		{
			guide.Position = freePosition;
			return;
		}

		var snapTolerance = (float)(SnapDistance / scale);
		float closestDistance = float.MaxValue;
		Elements.CanvasElement? closestElement = null;

		foreach (var canvasElement in document.RootElements)
		{
			TraverseRootElements(point, canvasElement, guide.IsHorizontal, out var closestCanvasElement, out float dist);

			if (dist < closestDistance)
			{
				closestDistance = dist;
				closestElement = closestCanvasElement;
			}
		}

		if (closestElement != null && closestDistance < snapTolerance)
		{
			var bounds = closestElement.DocumentBounds;
			if (guide.IsHorizontal)
			{
				var edge = Math.Abs(point.Y - bounds.Top) < Math.Abs(point.Y - bounds.Bottom) ? bounds.Top : bounds.Bottom;
				guide.Position = Math.Clamp(edge, 0, document.Height);
			}
			else
			{
				var edge = Math.Abs(point.X - bounds.Left) < Math.Abs(point.X - bounds.Right) ? bounds.Left : bounds.Right;
				guide.Position = Math.Clamp(edge, 0, document.Width);
			}
		}
		else
			guide.Position = freePosition;
	}

	private static void TraverseRootElements(SKPoint point, Elements.CanvasElement? canvasElement, bool isHorizontal, out Elements.CanvasElement? closestCanvasElement, out float closestDistance)
	{
		//Hidden elements are never picked on the canvas, so they are no snap targets either.
		if (canvasElement == null || canvasElement.IsHidden)
		{
			closestCanvasElement = null;
			closestDistance = float.MaxValue;
			return;
		}

		var bounds = canvasElement.DocumentBounds;
		if (isHorizontal)
		{
			var dist1 = Math.Abs(point.Y - bounds.Top);
			var dist2 = Math.Abs(point.Y - bounds.Bottom);
			closestDistance = Math.Min(dist1, dist2);
		}
		else
		{
			var dist1 = Math.Abs(point.X - bounds.Left);
			var dist2 = Math.Abs(point.X - bounds.Right);
			closestDistance = Math.Min(dist1, dist2);
		}

		closestCanvasElement = canvasElement;

		if (canvasElement is Elements.GroupElement groupElement)
		{
			foreach (var child in groupElement.Children)
			{
				TraverseRootElements(point, child, isHorizontal, out var closestChildCanvasElement, out var closestChildDistance);
				if (closestChildDistance < closestDistance)
				{
					closestDistance = closestChildDistance;
					closestCanvasElement = closestChildCanvasElement;
				}
			}
		}
	}

	/// <summary>True when <paramref name="position"/> is back inside the ruler strip the guide came from, meaning the guide should be removed.</summary>
	public static bool IsOverRuler(Guide guide, Point position)
	{
		return guide.IsHorizontal ? position.Y < ThemeDefinition.RulerThickness : position.X < ThemeDefinition.RulerThickness;
	}

	public static void Draw(DrawingContext context, Rect content, Rect imageRect, double scale, Document document)
	{
		if (document.Guides.Count == 0)
			return;

		using var clipState = context.PushClip(content);
		foreach (var guide in document.Guides)
		{
			if (guide.IsHorizontal)
			{
				var y = imageRect.Y + guide.Position * scale;
				context.DrawLine(ThemeDefinition.GuidePen, new Point(content.X, y), new Point(content.Right, y));
			}
			else
			{
				var x = imageRect.X + guide.Position * scale;
				context.DrawLine(ThemeDefinition.GuidePen, new Point(x, content.Y), new Point(x, content.Bottom));
			}
		}
	}

	private static SKPoint ScreenToDocument(Point position, Rect imageRect, double scale)
	{
		return new SKPoint(
			(float)((position.X - imageRect.X) / scale),
			(float)((position.Y - imageRect.Y) / scale));
	}
}
