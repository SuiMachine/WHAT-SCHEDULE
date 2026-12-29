// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using Avalonia.Platform;
using SkiaSharp;

namespace WhatSchedule.TemplateCreator;

/// <summary>The backend-defined effect presets: transparent PNGs composited over the background with a fixed
/// blend mode each. The user only enables or disables them; edit <see cref="Presets"/> to curate what the UI
/// offers. The PNGs are human-provided assets under Source/Assets/Effects.</summary>
public static class TemplateEffects
{
	/// <summary>One effect preset: the overlay image, its display name and its fixed blend mode.</summary>
	public sealed class Preset
	{
		/// <summary>The stable id used in template files.</summary>
		public required string Id { get; init; }

		/// <summary>The name shown in the effects list.</summary>
		public required string Name { get; init; }

		/// <summary>The avares URI of the transparent PNG, stretched over the whole canvas when composited.</summary>
		public required string AssetPath { get; init; }

		/// <summary>The blend mode the overlay composites with.</summary>
		public SKBlendMode BlendMode { get; init; } = SKBlendMode.SrcOver;
	}

	/// <summary>The presets exposed in the background section, in compositing order. These entries are examples
	/// showing the shape; edit the list to define the actual effects.</summary>
	public static readonly Preset[] Presets =
	[
		new() { Id = "vignette", Name = "Vignette", AssetPath = "avares://WhatSchedule/Assets/Effects/vignette.png", BlendMode = SKBlendMode.Multiply },
		new() { Id = "grain", Name = "Grain", AssetPath = "avares://WhatSchedule/Assets/Effects/grain.png", BlendMode = SKBlendMode.Overlay },
		new() { Id = "glow", Name = "Glow", AssetPath = "avares://WhatSchedule/Assets/Effects/glow.png", BlendMode = SKBlendMode.Screen },
	];

	private static readonly Dictionary<string, SKBitmap?> Bitmaps = new();

	/// <summary>The preset's decoded overlay, cached; null while its asset is not provided, which hides the preset.</summary>
	public static SKBitmap? GetBitmap(Preset preset)
	{
		if (Bitmaps.TryGetValue(preset.Id, out var cached))
			return cached;

		SKBitmap? bitmap = null;
		try
		{
			using var stream = AssetLoader.Open(new Uri(preset.AssetPath));
			bitmap = SKBitmap.Decode(stream);
		}
		catch (Exception)
		{
			//The asset is not provided yet; the preset stays hidden until it is.
		}

		Bitmaps[preset.Id] = bitmap;
		return bitmap;
	}
}
