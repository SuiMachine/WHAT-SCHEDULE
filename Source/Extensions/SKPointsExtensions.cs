// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using SkiaSharp;
using WhatSchedule.Controls;

namespace WhatSchedule.Extensions
{
	public static class SKPointsExtensions
	{
		public static SKPoint Snap(this SKPoint point)
		{
			return new SKPoint(MathF.Round(point.X), MathF.Round(point.Y));
		}

		public static SKPoint SnapToGuides(this SKPoint point, PreviewCanvas canvas)
		{
			//10px by scaled
			var snapTolerance = (float)(10f / canvas.Viewport.Scale);
			var document = canvas.Document;
			if(document == null)
				return point;

			Documents.Guide? closestGuideX = null;
			Documents.Guide? closestGuideY = null;
			float closestDistanceX = float.MaxValue;
			float closestDistanceY = float.MaxValue;
			foreach (var guide in document.Guides)
			{
				if (guide.IsHorizontal)
				{
					var distance = MathF.Abs(point.Y - guide.Position);
					if(distance < closestDistanceY)
					{
						closestDistanceY = distance;
						closestGuideY = guide;
					};
				}
				else
				{
					var distance = MathF.Abs(point.X - guide.Position);
					if (distance < closestDistanceX)
					{
						closestDistanceX = distance;
						closestGuideX = guide;
					}
				}
			}

			if (closestGuideX != null)
			{
				if(closestDistanceX < snapTolerance)
					point.X = closestGuideX.Position;
			}

			if (closestGuideY != null)
			{
				if (closestDistanceY < snapTolerance)
					point.Y = closestGuideY.Position;
			}

			return point;
		}
	}
}
