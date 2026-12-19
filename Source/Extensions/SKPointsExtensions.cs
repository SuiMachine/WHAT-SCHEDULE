// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using SkiaSharp;
using System.Diagnostics;
using System.Xml.Linq;
using WhatSchedule.Controls;

namespace WhatSchedule.Extensions
{
	public static class SKPointsExtensions
	{
		public static SKPoint Snap(this SKPoint point)
		{
			return new SKPoint(MathF.Round(point.X), MathF.Round(point.Y));
		}

		public static SKPoint SnapPointToGuides(this SKPoint point, PreviewCanvas canvas, Elements.CanvasElement element)
		{
			//10px by scaled
			var snapTolerance = (float)(10f / canvas.Viewport.Scale);
			var document = canvas.Document;
			if (document == null)
				return point;

			Documents.Guide? closestGuideX = null;
			Documents.Guide? closestGuideY = null;
			float closestDistanceX = float.MaxValue;
			float closestDistanceY = float.MaxValue;
			SKPoint pivotOffset = point - element.DocumentPivot; // It's a mess because images and labels are h aving pivot in left-top corner

			foreach (var guide in document.Guides)
			{
				if (guide.IsHorizontal)
				{
					var distance = MathF.Abs(point.Y - guide.Position - pivotOffset.Y);
					if (distance < closestDistanceY)
					{
						closestDistanceY = distance;
						closestGuideY = guide;
					}
				}
				else
				{
					var distance = MathF.Abs(point.X - guide.Position - pivotOffset.X);
					if (distance < closestDistanceX)
					{
						closestDistanceX = distance;
						closestGuideX = guide;
					}
				}
			}

			if (closestGuideX != null)
			{
				if (closestDistanceX < snapTolerance)
					point.X = closestGuideX.Position + pivotOffset.X;
			}

			if (closestGuideY != null)
			{
				if (closestDistanceY < snapTolerance)
					point.Y = closestGuideY.Position + pivotOffset.Y;
			}

			return point;
		}


		public static SKPoint SnapPointUsingBoundsToGuides(this SKPoint point, PreviewCanvas canvas, Elements.CanvasElement element)
		{
			if (element == null)
				return point;

			//10px by scaled
			var snapTolerance = (float)(10f / canvas.Viewport.Scale);
			var document = canvas.Document;
			if (document == null)
				return point;

			SKPoint correctedPoint = point;

			float closestDistanceX = float.MaxValue;
			float closestDistanceY = float.MaxValue;
			SKPoint pivotOffset = point - element.DocumentPivot;
			var bounds = element.DocumentBounds;

			//Document edges act as snap targets alongside the guides, so an item edge can snap to the page border.
			var targetsX = new List<float> { 0, document.Width };
			var targetsY = new List<float> { 0, document.Height };
			foreach (var guide in document.Guides)
			{
				if (guide.IsHorizontal)
					targetsY.Add(guide.Position);
				else
					targetsX.Add(guide.Position);
			}

			foreach (var target in targetsY)
			{
				float distTop = MathF.Abs(bounds.Top - target);
				float distBottom = MathF.Abs(bounds.Bottom - target);

				if (distTop < distBottom)
				{
					if (distTop < snapTolerance && distTop < closestDistanceY)
					{
						closestDistanceY = distTop;
						correctedPoint.Y = target - (bounds.Top - element.DocumentPivot.Y);
					}
				}
				else
				{
					if (distBottom < snapTolerance && distBottom < closestDistanceY)
					{
						closestDistanceY = distBottom;
						correctedPoint.Y = target - (bounds.Bottom - element.DocumentPivot.Y);
					}
				}
			}

			foreach (var target in targetsX)
			{
				float distLeft = MathF.Abs(bounds.Left - target);
				float distRight = MathF.Abs(bounds.Right - target);

				if (distLeft < distRight)
				{
					if (distLeft < snapTolerance && distLeft < closestDistanceX)
					{
						closestDistanceX = distLeft;
						correctedPoint.X = target - (bounds.Left - element.DocumentPivot.X);
					}
				}
				else
				{
					if (distRight < snapTolerance && distRight < closestDistanceX)
					{
						closestDistanceX = distRight;
						correctedPoint.X = target - (bounds.Right - element.DocumentPivot.X);
					}
				}
			}

			if (closestDistanceX < snapTolerance)
				correctedPoint.X += pivotOffset.X;

			if (closestDistanceY < snapTolerance)
				correctedPoint.Y += pivotOffset.Y;

			return correctedPoint;
		}
	}
}
