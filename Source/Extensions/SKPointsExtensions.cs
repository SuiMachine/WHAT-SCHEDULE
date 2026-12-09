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


		public static SKPoint SnapPointUsindBoundsToGuides(this SKPoint point, PreviewCanvas canvas, Elements.CanvasElement element)
		{
			if(element == null)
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

			foreach (var guide in document.Guides)
			{
				if (guide.IsHorizontal)
				{
					float distTop = MathF.Abs(bounds.Top - guide.Position);
					float distBottom = MathF.Abs(bounds.Bottom - guide.Position);

					if(distTop < distBottom)
					{
						if(distTop < snapTolerance && distTop < closestDistanceY)
						{
							closestDistanceY = distTop;
							correctedPoint.Y = guide.Position - (element.DocumentBounds.Top - element.DocumentPivot.Y);
						}
					}
					else
					{
						if (distBottom < snapTolerance && distBottom < closestDistanceY)
						{
							closestDistanceY = distBottom;
							correctedPoint.Y = guide.Position - (element.DocumentBounds.Bottom - element.DocumentPivot.Y);
						}
					}
				}
				else
				{
					float distLeft = MathF.Abs(bounds.Left - guide.Position);
					float distRight = MathF.Abs(bounds.Right - guide.Position);

					if(distLeft < distRight)
					{
						if(distLeft < snapTolerance && distLeft < closestDistanceX)
						{
							closestDistanceX = distLeft;
							correctedPoint.X = guide.Position - (element.DocumentBounds.Left - element.DocumentPivot.X);
						}
					}
					else
					{
						if (distRight < snapTolerance && distRight < closestDistanceX)
						{
							closestDistanceX = distRight;
							correctedPoint.X = guide.Position - (element.DocumentBounds.Right - element.DocumentPivot.X);
						}
					}
				}
			}

			if (closestDistanceX < snapTolerance)
				correctedPoint.X += pivotOffset.X;

			if(closestDistanceY < snapTolerance)
				correctedPoint.Y += pivotOffset.Y;

			return correctedPoint;
		}
	}
}
