// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using SkiaSharp;
using WhatSchedule.Documents;

namespace WhatSchedule.Elements;

public sealed class TiledImageElement : ImageElement
{
	public const float MinTileScale = 0.1f;
	public const float MaxTileScale = 10f;
	public float TileScale { get; set; } = 1f;

	public override bool UseCroppingOnSizeChange => false;
	public override bool AllowForCropping => false;

	public TiledImageElement(Document document, string assetId, SKPoint position) : base(document, assetId, position)
	{
	}

	public override string Kind => TiledImageElementData.KindName;

	protected override void DrawContent(SKCanvas canvas, SKRect bounds, SKPaint paint)
	{
		var scale = Math.Clamp(TileScale, MinTileScale, MaxTileScale);
		var tileWidth = Bitmap.Width * scale;
		var tileHeight = Bitmap.Height * scale;
		if (tileWidth <= 0 || tileHeight <= 0)
			return;

		//The tiles along the right and bottom edges are clipped to the box, not squashed to fit it.
		for (var y = bounds.Top; y < bounds.Bottom; y += tileHeight)
		{
			for (var x = bounds.Left; x < bounds.Right; x += tileWidth)
			{
				var right = Math.Min(x + tileWidth, bounds.Right);
				var bottom = Math.Min(y + tileHeight, bounds.Bottom);
				var source = new SKRect(0, 0, (right - x) / scale, (bottom - y) / scale);
				canvas.DrawBitmap(Bitmap, source, SKRect.Create(x, y, right - x, bottom - y), paint);
			}
		}
	}

	internal override void RetargetAsset(string assetId)
	{
		AssetId = assetId;
		Crop = new SKRect(0, 0, Bitmap.Width, Bitmap.Height);
	}

	public override ElementState CaptureState() => new TiledImageElementState(base.CaptureState(), TileScale);

	public override void RestoreState(ElementState state)
	{
		if (state is not TiledImageElementState snapshot)
		{
			base.RestoreState(state);
			return;
		}

		base.RestoreState(snapshot.Image);
		TileScale = snapshot.TileScale;
	}

	public override CanvasElement Clone()
	{
		if (Document is not { } document)
			throw new InvalidOperationException("An image element outside a document cannot be cloned.");

		var clone = new TiledImageElement(document, AssetId, SKPoint.Empty);
		clone.RestoreState(CaptureState());
		clone.Tag = Tag;
		clone.IsLocked = IsLocked;
		clone.IsHidden = IsHidden;
		return clone;
	}

	public override void BuildInspectorRows(IInspectorBuilder builder)
	{
		builder.AddSection("Tiled");
		//The tile scale sizes the drawn tiles only; the bitmap itself stays untouched.
		builder.AddNumber("Tile scale", () => TileScale, value => TileScale = value, MinTileScale, MaxTileScale, stepSize: 0.1f);

		BuildImageRows(builder);
		BuildSizeRows(builder);
		BuildAppearanceRows(builder);
		BuildShadowRows(builder);
		BuildTintRows(builder);
	}

	public sealed record TiledImageElementState(ElementState Image, float TileScale) : ElementState;

	public sealed class TiledImageElementData : ImageElementData
	{
		public new const string KindName = "Tiled";
		public override string Kind => KindName;
		public float? TileScale { get; set; }
	}
}
