// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using SkiaSharp;
using WhatSchedule.Documents;

namespace WhatSchedule.Elements;

public sealed class NineSliceImageElement : ImageElement
{
	public const float MinChunkScale = 0.1f;
	public const float MaxChunkScale = 10f;

	public float SliceLeft { get; set; }
	public float SliceTop { get; set; }
	public float SliceRight { get; set; }
	public float SliceBottom { get; set; }

	public float ChunkScale { get; set; } = 1f;

	public NineSliceImageElement(Document document, string assetId, SKPoint position) : base(document, assetId, position)
	{
	}

	public override string Kind => NineSliceImageElementData.KindName;

	/// <summary>Draws the bitmap as a 9-slice into the element's box; the base draw still applies rotation, flips,
	/// the drop shadow, the corner radius clip, opacity, blend mode and the tint pass around this content.</summary>
	protected override void DrawContent(SKCanvas canvas, SKRect bounds, SKPaint paint)
	{
		DrawSliced(canvas, Bitmap, SliceLeft, SliceTop, SliceRight, SliceBottom, ChunkScale, bounds, paint);
	}

	/// <summary>Draws <paramref name="bitmap"/> as a 9-slice into <paramref name="box"/>: the four margins split the
	/// bitmap into a 3x3 grid whose corners keep their bitmap-pixel size multiplied by <paramref name="chunkScale"/>,
	/// shrunk only when the box cannot fit them, while the edges stretch along one axis and the center along both.
	/// The margins are clamped into the bitmap, keeping at least one pixel of center chunk. Shared with the 9-slice
	/// editor's preview so both render identically.</summary>
	internal static void DrawSliced(SKCanvas canvas, SKBitmap bitmap, float left, float top, float right, float bottom, float chunkScale, SKRect box, SKPaint paint)
	{
		if (box.Width <= 0 || box.Height <= 0)
			return;

		//Margins outside the bitmap would collapse or invert chunks, so they clamp the same way the editor clamps them.
		left = Math.Clamp(left, 0f, Math.Max(0f, bitmap.Width - 1f));
		right = Math.Clamp(right, 0f, Math.Max(0f, bitmap.Width - left - 1f));
		top = Math.Clamp(top, 0f, Math.Max(0f, bitmap.Height - 1f));
		bottom = Math.Clamp(bottom, 0f, Math.Max(0f, bitmap.Height - top - 1f));

		//The chunk scale sizes the drawn chunks only; the source split stays in bitmap pixels, so scaling the
		//element on the canvas never changes how large the chunks are.
		chunkScale = Math.Clamp(chunkScale, MinChunkScale, MaxChunkScale);
		var scaledLeft = left * chunkScale;
		var scaledTop = top * chunkScale;
		var scaledRight = right * chunkScale;
		var scaledBottom = bottom * chunkScale;

		//The corners draw at their scaled size unless the box is too small to fit them.
		var fitX = scaledLeft + scaledRight > 0f ? box.Width / (scaledLeft + scaledRight) : 1f;
		var fitY = scaledTop + scaledBottom > 0f ? box.Height / (scaledTop + scaledBottom) : 1f;
		var cornerScale = Math.Min(1f, Math.Min(fitX, fitY));

		var sourceX = new[] { 0f, left, bitmap.Width - right, bitmap.Width };
		var sourceY = new[] { 0f, top, bitmap.Height - bottom, bitmap.Height };
		var destX = new[] { box.Left, box.Left + scaledLeft * cornerScale, box.Right - scaledRight * cornerScale, box.Right };
		var destY = new[] { box.Top, box.Top + scaledTop * cornerScale, box.Bottom - scaledBottom * cornerScale, box.Bottom };

		for (var row = 0; row < 3; row++)
		{
			for (var column = 0; column < 3; column++)
			{
				var source = new SKRect(sourceX[column], sourceY[row], sourceX[column + 1], sourceY[row + 1]);
				var dest = new SKRect(destX[column], destY[row], destX[column + 1], destY[row + 1]);
				if (source.Width <= 0 || source.Height <= 0 || dest.Width <= 0 || dest.Height <= 0)
					continue;

				canvas.DrawBitmap(bitmap, source, dest, paint);
			}
		}
	}

	/// <summary>Points the element at a different asset without cropping it: a 9-slice image always slices its whole
	/// bitmap, so the new bitmap fills the box through the margins instead of a center crop.</summary>
	internal override void RetargetAsset(string assetId)
	{
		AssetId = assetId;
		Crop = new SKRect(0, 0, Bitmap.Width, Bitmap.Height);
	}

	public override ElementState CaptureState() => new NineSliceImageElementState(base.CaptureState(), SliceLeft, SliceTop, SliceRight, SliceBottom, ChunkScale);

	public override void RestoreState(ElementState state)
	{
		if (state is not NineSliceImageElementState snapshot)
		{
			base.RestoreState(state);
			return;
		}

		base.RestoreState(snapshot.Image);
		SliceLeft = snapshot.SliceLeft;
		SliceTop = snapshot.SliceTop;
		SliceRight = snapshot.SliceRight;
		SliceBottom = snapshot.SliceBottom;
		ChunkScale = snapshot.ChunkScale;
	}

	/// <summary>Creates a copy of the 9-slice element referencing the same asset and restoring the rest of its state.</summary>
	public override CanvasElement Clone()
	{
		if (Document is not { } document)
			throw new InvalidOperationException("An image element outside a document cannot be cloned.");

		var clone = new NineSliceImageElement(document, AssetId, SKPoint.Empty);
		clone.RestoreState(CaptureState());
		clone.Tag = Tag;
		clone.IsLocked = IsLocked;
		clone.IsHidden = IsHidden;
		return clone;
	}

	/// <summary>The 9-slice inspector overrides the plain image's entirely: the slice settings come first, right after
	/// the panel's position and layer rows, cropping is not offered because a sliced bitmap is drawn whole, and the
	/// remaining image sections follow.</summary>
	public override void BuildInspectorRows(IInspectorBuilder builder)
	{
		builder.AddSection("9-Slice");
		builder.AddNineSliceEditorButton();
		//The margins are bitmap pixels: each says how much of that edge stays unstretched while the rest stretches to fill the box.
		builder.AddNumber("Left", () => SliceLeft, value => SliceLeft = value, 0f);
		builder.AddNumber("Top", () => SliceTop, value => SliceTop = value, 0f);
		builder.AddNumber("Right", () => SliceRight, value => SliceRight = value, 0f);
		builder.AddNumber("Bottom", () => SliceBottom, value => SliceBottom = value, 0f);
		//The chunk scale multiplies every margin when drawing; it does not move the guide lines, which stay in bitmap pixels.
		builder.AddNumber("Chunk scale", () => ChunkScale, value => ChunkScale = value, MinChunkScale, MaxChunkScale);

		BuildImageRows(builder);
		BuildSizeRows(builder);
		BuildAppearanceRows(builder);
		BuildShadowRows(builder);
		BuildTintRows(builder);
	}

	/// <summary>The 9-slice element's state: everything a plain image keeps, plus the four slice margins and the chunk scale.</summary>
	public sealed record NineSliceImageElementState(ElementState Image, float SliceLeft, float SliceTop, float SliceRight, float SliceBottom, float ChunkScale) : ElementState;

	public sealed class NineSliceImageElementData : ImageElement.ImageElementData
	{
		public new const string KindName = "9-slice";

		public override string Kind => KindName;

		public float SliceLeft { get; set; }

		public float SliceTop { get; set; }

		public float SliceRight { get; set; }

		public float SliceBottom { get; set; }
		public float ChunkScale { get; set; }
	}
}
