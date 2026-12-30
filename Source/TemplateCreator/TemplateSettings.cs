// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using SkiaSharp;

namespace WhatSchedule.TemplateCreator;

/// <summary>The template creator's settings: the canvas size, the background image and the color palette.
/// Further sections add their settings here as they are built.</summary>
public sealed class TemplateSettings
{
	public const int MinCanvasSize = 720;
	public const int MaxCanvasSize = 7680;
	public int Width { get; set; } = 1920;
	public int Height { get; set; } = 1080;
	public SKBitmap? Background { get; set; }

	public string BackgroundName { get; set; } = "Background";
	public BackgroundScaleMode ScaleMode { get; set; } = BackgroundScaleMode.Stretch;
	public int TileOffsetX { get; set; }
	public int TileOffsetY { get; set; }

	/// <summary>The palette's dominant color, multiplied into the placed background image as its tint;
	/// the alpha sets the tint strength. Transparent leaves the background untinted.</summary>
	public SKColor DominantColor { get; set; } = new(0x41, 0x3E, 0x53, 0xFF);

	/// <summary>The palette's secondary color; stored for the behavior that will use it later.</summary>
	public SKColor SecondaryColor { get; set; } = new(0x54, 0xAF, 0x30, 0xFF);

	/// <summary>The palette's accent color; stored for the behavior that will use it later.</summary>
	public SKColor AccentColor { get; set; } = new(0x00, 0x00, 0x00, 0xFF);

	/// <summary>The palette's text color; stored for the behavior that will use it later.</summary>
	public SKColor TextColor { get; set; } = new(0xD5, 0xD4, 0xD9, 0xFF);

	/// <summary>The ids of the enabled effect presets; they composite over the background in preset order.</summary>
	public HashSet<string> EnabledEffectIds { get; } = new();

	/// <summary>The canvas-sized background: black, with the picked image placed per the scale mode —
	/// stretched over the whole canvas, scaled to fill it with the overflow cropped, or tiled at its own
	/// size. A set dominant color multiplies the placed image's colors as its tint, and the enabled
	/// effects composite on top, unaffected by the tint.</summary>
	public SKBitmap BuildBackground()
	{
		var composite = new SKBitmap(Width, Height);
		using var canvas = new SKCanvas(composite);
		canvas.Clear(SKColors.Black);
		if (Background is null)
			return composite;

		using var image = SKImage.FromBitmap(Background);
		var sampling = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None);

		//Places the picked image per the scale mode with the given paint; the tint redraw reuses this.
		void PlaceBackground(SKPaint paint)
		{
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
					{
						paint.Shader = shader;
						canvas.DrawRect(new SKRect(0, 0, Width, Height), paint);
					}
					break;
				default:
					throw new ArgumentOutOfRangeException(nameof(ScaleMode));
			}
		}

		using (var paint = new SKPaint { IsAntialias = true })
			PlaceBackground(paint);

		if (DominantColor.Alpha > 0)
		{
			//The dominant color multiplies the placed image's colors by its own RGB, and its alpha sets how
			//strongly the multiplied redraw mixes back over the plain one. The layer keeps the mix against
			//the image alone, so transparent pixels still show the black backdrop.
			using var filter = SKColorFilter.CreateBlendMode(DominantColor.WithAlpha(255), SKBlendMode.Modulate);
			using var layerPaint = new SKPaint { Color = SKColors.White.WithAlpha(DominantColor.Alpha) };
			canvas.SaveLayer(layerPaint);
			using (var tintPaint = new SKPaint { IsAntialias = true, ColorFilter = filter })
				PlaceBackground(tintPaint);
			canvas.Restore();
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
	private static bool SameAspect(int widthA, int heightA, int widthB, int heightB)
	{
		return (long)widthA * heightB == (long)heightA * widthB;
	}
}
