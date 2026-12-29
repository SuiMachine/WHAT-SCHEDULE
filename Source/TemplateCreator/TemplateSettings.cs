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

	/// <summary>How the background image is placed on the canvas.</summary>
	public BackgroundScaleMode ScaleMode { get; set; } = BackgroundScaleMode.Stretch;

	/// <summary>The horizontal shift of the tiling origin in pixels; positive moves the pattern right, negative left.</summary>
	public int TileOffsetX { get; set; }

	/// <summary>The vertical shift of the tiling origin in pixels; positive moves the pattern down, negative up.</summary>
	public int TileOffsetY { get; set; }

	/// <summary>The ids of the enabled effect presets; they composite over the background in preset order.</summary>
	public HashSet<string> EnabledEffectIds { get; } = new();

	/// <summary>The canvas-sized background: black, with the picked image placed per the scale mode —
	/// stretched over the whole canvas, scaled to fill it with the overflow cropped, or tiled at its own size.</summary>
	public SKBitmap BuildBackground()
	{
		var composite = new SKBitmap(Width, Height);
		using var canvas = new SKCanvas(composite);
		canvas.Clear(SKColors.Black);
		if (Background is null)
			return composite;

		using var image = SKImage.FromBitmap(Background);
		using var paint = new SKPaint { IsAntialias = true };
		var sampling = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None);
		switch (ScaleMode)
		{
			case BackgroundScaleMode.Stretch:
				canvas.DrawImage(image, new SKRect(0, 0, Width, Height), sampling, paint);
				break;
			case BackgroundScaleMode.Fit:
				//Fit fills the canvas: the image scales by the larger ratio, keeping its aspect ratio and
				//centering, while the canvas bounds crop the overflowing axis.
				var scale = Math.Max((float)Width / Background.Width, (float)Height / Background.Height);
				var width = Background.Width * scale;
				var height = Background.Height * scale;
				var left = (Width - width) / 2;
				var top = (Height - height) / 2;
				canvas.DrawImage(image, new SKRect(left, top, left + width, top + height), sampling, paint);
				break;
			case BackgroundScaleMode.Tile:
				//The local matrix shifts the tiling origin by the offset, wrapping around the canvas edges.
				using (var shader = SKShader.CreateBitmap(Background, SKShaderTileMode.Repeat, SKShaderTileMode.Repeat, SKMatrix.CreateTranslation(TileOffsetX, TileOffsetY)))
				using (var tilePaint = new SKPaint { Shader = shader })
					canvas.DrawRect(new SKRect(0, 0, Width, Height), tilePaint);
				break;
			default:
				throw new ArgumentOutOfRangeException(nameof(ScaleMode));
		}

		//The enabled effects composite over the placed background in preset order, each stretched over the whole canvas.
		foreach (var preset in TemplateEffects.Presets)
		{
			if (!EnabledEffectIds.Contains(preset.Id) || TemplateEffects.GetBitmap(preset) is not { } effect)
				continue;

			using var effectImage = SKImage.FromBitmap(effect);
			using var effectPaint = new SKPaint { IsAntialias = true, BlendMode = preset.BlendMode };
			canvas.DrawImage(effectImage, new SKRect(0, 0, Width, Height), sampling, effectPaint);
		}

		return composite;
	}

	/// <summary>The warning about what the scale mode does to the picked image against the canvas size:
	/// null when nothing is picked, the mode is tiling, or the image maps onto the canvas without
	/// upscaling, cropping or distortion. Aspect ratios compare exactly by cross-multiplication.</summary>
	public string? BackgroundWarning()
	{
		if (Background is null || ScaleMode == BackgroundScaleMode.Tile)
			//Tiling keeps the native pixels and repeats them, so nothing is scaled or lost.
			return null;

		var sameAspect = SameAspect(Background.Width, Background.Height, Width, Height);
		var scaledUp = Width > Background.Width || Height > Background.Height;
		//Stretch distorts whenever the aspects differ; fit crops the overflowing axis instead.
		var distorted = ScaleMode == BackgroundScaleMode.Stretch && !sameAspect;
		var cropped = ScaleMode == BackgroundScaleMode.Fit && !sameAspect;
		if (!scaledUp && !distorted && !cropped)
			return null;

		var warning = $"The image is {Background.Width}×{Background.Height}, the canvas is {Width}×{Height}.";
		if (distorted)
			warning += " It will be stretched out of proportion.";
		if (scaledUp)
			warning += " It will be scaled up and may look blurry.";
		if (cropped)
			warning += " It will be cropped to fill the canvas.";
		return warning;
	}

	/// <summary>Whether two sizes share their aspect ratio, compared exactly by cross-multiplication.</summary>
	private static bool SameAspect(int widthA, int heightA, int widthB, int heightB) =>
		(long)widthA * heightB == (long)heightA * widthB;
}
