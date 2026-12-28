// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using SkiaSharp;

namespace WhatSchedule.TemplateCreator;

/// <summary>The template creator's settings: the canvas size and the background image.
/// Further sections add their settings here as they are built.</summary>
public sealed class TemplateSettings
{
	/// <summary>The smallest canvas side the creator accepts.</summary>
	public const int MinCanvasSize = 1;

	/// <summary>The largest canvas side the creator accepts; beyond it a composite would allocate an unreasonable bitmap.</summary>
	public const int MaxCanvasSize = 16384;

	/// <summary>The canvas width in pixels; the document setting drives the canvas, not the background image.</summary>
	public int Width { get; set; } = 1920;

	/// <summary>The canvas height in pixels.</summary>
	public int Height { get; set; } = 1080;

	/// <summary>The picked background image in its original resolution. The document carries a canvas-sized
	/// composite of it, so repeated size changes always resample from this original rather than from an
	/// already scaled copy.</summary>
	public SKBitmap? Background { get; set; }

	/// <summary>The display name of the background asset.</summary>
	public string BackgroundName { get; set; } = "Background";

	/// <summary>The canvas-sized background: the picked image drawn over the whole canvas, or plain black
	/// while none is picked — the empty canvas the preview shows at the selected resolution. Stretching
	/// to fill is the only fit for now; the background section gains its fit setting later.</summary>
	public SKBitmap BuildBackground()
	{
		var composite = new SKBitmap(Width, Height);
		using var canvas = new SKCanvas(composite);
		if (Background is null)
		{
			canvas.Clear(SKColors.Black);
			return composite;
		}

		using var image = SKImage.FromBitmap(Background);
		using var paint = new SKPaint { IsAntialias = true };
		canvas.DrawImage(image, new SKRect(0, 0, Width, Height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None), paint);
		return composite;
	}
}
