// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using System.Globalization;
using Newtonsoft.Json;
using SkiaSharp;

namespace WhatSchedule.TemplateCreator;

/// <summary>
/// Saves and loads template files: the template creator's settings plus the assets those
/// settings reference, as plain JSON in a .wtemplate file. Unlike a schedule document, a
/// template carries no week or variables — it is the reusable design, not someone's schedule.
/// </summary>
public static class TemplateSerializer
{
	private static readonly JsonSerializer Serializer = JsonSerializer.Create(new JsonSerializerSettings
	{
		NullValueHandling = NullValueHandling.Ignore,
		Culture = CultureInfo.InvariantCulture,
		Formatting = Formatting.Indented,
	});

	/// <summary>Saves the template the creator configured. Every setting's image goes into the assets node;
	/// an image identical to one already stored reuses that entry, so no pixels are stored twice.</summary>
	public static void Save(TemplateSettings settings, Stream stream)
	{
		ArgumentNullException.ThrowIfNull(settings);
		ArgumentNullException.ThrowIfNull(stream);

		var data = new TemplateData();
		var assets = new List<TemplateAssetData>();
		data.Settings.Width = settings.Width;
		data.Settings.Height = settings.Height;
		data.Settings.Background = StoreAsset(assets, settings.Background, settings.BackgroundName);
		//The default mode stays unwritten, so files keep their small shape.
		if (settings.ScaleMode != BackgroundScaleMode.Stretch)
			data.Settings.ScaleMode = settings.ScaleMode.ToString();
		if (settings.TileOffsetX != 0)
			data.Settings.TileOffsetX = settings.TileOffsetX;
		if (settings.TileOffsetY != 0)
			data.Settings.TileOffsetY = settings.TileOffsetY;
		//Enabled effects are written in preset order; none enabled keeps the node unwritten.
		var enabledEffects = TemplateEffects.Presets.Where(preset => settings.EnabledEffectIds.Contains(preset.Id)).Select(preset => preset.Id).ToList();
		if (enabledEffects.Count > 0)
			data.Settings.Effects = enabledEffects;
		if (assets.Count > 0)
			data.Assets = assets;

		using var writer = new StreamWriter(stream, leaveOpen: true);
		Serializer.Serialize(writer, data);
	}

	/// <summary>Loads a template file into the settings it describes; fields the file omits keep their defaults.</summary>
	public static TemplateSettings Load(Stream stream)
	{
		ArgumentNullException.ThrowIfNull(stream);

		TemplateData data;
		using (var reader = new StreamReader(stream, leaveOpen: true))
		using (var jsonReader = new JsonTextReader(reader))
		{
			try
			{
				data = Serializer.Deserialize<TemplateData>(jsonReader)
					?? throw new JsonSerializationException("The file does not contain a template.");
			}
			catch (JsonReaderException error)
			{
				throw new JsonSerializationException("The file does not contain a template.", error);
			}
		}

		var settings = new TemplateSettings();
		if (data.Settings?.Width is { } width)
		{
			if (width < TemplateSettings.MinCanvasSize || width > TemplateSettings.MaxCanvasSize)
				throw new JsonSerializationException("The template's canvas width is out of range.");
			settings.Width = width;
		}

		if (data.Settings?.Height is { } height)
		{
			if (height < TemplateSettings.MinCanvasSize || height > TemplateSettings.MaxCanvasSize)
				throw new JsonSerializationException("The template's canvas height is out of range.");
			settings.Height = height;
		}

		//An unknown mode name keeps the default, like the document serializer's enum fields.
		if (data.Settings?.ScaleMode is { } modeText && Enum.TryParse(modeText, out BackgroundScaleMode mode))
			settings.ScaleMode = mode;
		if (data.Settings?.TileOffsetX is { } offsetX)
			settings.TileOffsetX = offsetX;
		if (data.Settings?.TileOffsetY is { } offsetY)
			settings.TileOffsetY = offsetY;
		//Ids of presets that no longer exist are ignored, so older files keep loading.
		if (data.Settings?.Effects is { } effectIds)
			foreach (var id in effectIds)
				if (TemplateEffects.Presets.Any(preset => preset.Id == id))
					settings.EnabledEffectIds.Add(id);

		//The assets load first, so the settings can resolve the entries they reference.
		var assets = new Dictionary<string, (string Name, SKBitmap Bitmap)>();
		if (data.Assets is { } assetList)
		{
			foreach (var asset in assetList)
			{
				var bitmap = asset.Png is null ? null : SKBitmap.Decode(Convert.FromBase64String(asset.Png));
				if (bitmap is null)
					throw new JsonSerializationException("An asset could not be decoded.");
				assets[asset.Id] = (asset.Name ?? "Asset", bitmap);
			}
		}

		if (data.Settings?.Background is { } backgroundId)
		{
			if (!assets.TryGetValue(backgroundId, out var background))
				throw new JsonSerializationException("The background setting references an asset the file does not contain.");
			settings.Background = background.Bitmap;
			settings.BackgroundName = background.Name;
		}

		return settings;
	}

	/// <summary>Stores one setting's image in the assets node, reusing the entry an identical image already
	/// occupies; returns the id the setting references, or null when the setting has no image.</summary>
	private static string? StoreAsset(List<TemplateAssetData> assets, SKBitmap? bitmap, string name)
	{
		if (bitmap is null)
			return null;

		var png = EncodePng(bitmap);
		var existing = assets.FindIndex(asset => asset.Png == png);
		if (existing >= 0)
			return assets[existing].Id;

		var id = "asset" + (assets.Count + 1).ToString(CultureInfo.InvariantCulture);
		assets.Add(new TemplateAssetData { Id = id, Name = name, Png = png });
		return id;
	}

	private static string EncodePng(SKBitmap bitmap)
	{
		using var image = SKImage.FromBitmap(bitmap);
		using var data = image.Encode(SKEncodedImageFormat.Png, 100);
		return Convert.ToBase64String(data.ToArray());
	}
}

/// <summary>The JSON shape of a template file: the creator's settings and the assets they reference.</summary>
public sealed class TemplateData
{
	public int Version { get; set; } = 1;

	public TemplateSettingsData Settings { get; set; } = new();

	public List<TemplateAssetData>? Assets { get; set; }
}

/// <summary>The creator's settings; each image setting names the assets entry it references.</summary>
public sealed class TemplateSettingsData
{
	/// <summary>The canvas width in pixels; absent keeps the creator's default.</summary>
	public int? Width { get; set; }

	/// <summary>The canvas height in pixels; absent keeps the creator's default.</summary>
	public int? Height { get; set; }

	/// <summary>The id of the assets entry the background image setting references.</summary>
	public string? Background { get; set; }

	/// <summary>The background scale mode by name; absent keeps the default (stretch).</summary>
	public string? ScaleMode { get; set; }

	/// <summary>The horizontal tiling offset in pixels; absent keeps zero.</summary>
	public int? TileOffsetX { get; set; }

	/// <summary>The vertical tiling offset in pixels; absent keeps zero.</summary>
	public int? TileOffsetY { get; set; }

	/// <summary>The ids of the enabled effect presets; absent keeps none enabled.</summary>
	public List<string>? Effects { get; set; }
}

/// <summary>JSON shape of one stored image: the id settings reference, its display name and its pixels as base64 PNG.</summary>
public sealed class TemplateAssetData
{
	public string Id { get; set; } = string.Empty;

	public string? Name { get; set; }

	public string? Png { get; set; }
}
