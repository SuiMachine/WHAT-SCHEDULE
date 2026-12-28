// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using System.Globalization;
using System.IO.Compression;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SkiaSharp;
using WhatSchedule.Elements;
using WhatSchedule.Rendering.Definitions;

namespace WhatSchedule.Documents
{
	public static class DocumentSerializer
	{
		/// <summary>The name of the JSON entry inside the saved archive.</summary>
		private const string DocumentEntryName = "document.json";

		private static readonly JsonSerializer Serializer = JsonSerializer.Create(new JsonSerializerSettings
		{
			NullValueHandling = NullValueHandling.Ignore,
			Culture = CultureInfo.InvariantCulture,
			Formatting = Formatting.Indented,
			Converters = { new ElementDataConverter() }
		});

		public static Document Load(Stream stream)
		{
			ArgumentNullException.ThrowIfNull(stream);

			//Files saved before compression are plain JSON; newer ones are zip archives holding it.
			if (!stream.CanSeek)
			{
				using var buffer = new MemoryStream();
				stream.CopyTo(buffer);
				buffer.Position = 0;
				return Load(buffer);
			}

			return IsZipArchive(stream) ? LoadArchive(stream) : ReadJson(stream);
		}

		/// <summary>Whether the stream starts with the zip magic bytes; the stream's position is left unchanged.</summary>
		private static bool IsZipArchive(Stream stream)
		{
			var position = stream.Position;
			Span<byte> magic = stackalloc byte[2];
			var read = stream.Read(magic);
			stream.Position = position;
			return read == 2 && magic[0] == (byte)'P' && magic[1] == (byte)'K';
		}

		private static Document LoadArchive(Stream stream)
		{
			using var archive = OpenArchive(stream);
			var entry = archive.GetEntry(DocumentEntryName)
				?? throw new JsonSerializationException("The file does not contain a schedule document.");
			using var entryStream = entry.Open();
			return ReadJson(entryStream);
		}

		/// <summary>Reads the JSON document from the stream, whether it lies in an archive or in a plain file.</summary>
		private static Document ReadJson(Stream stream)
		{
			using var reader = new StreamReader(stream, leaveOpen: true);
			using var jsonReader = new JsonTextReader(reader);
			try
			{
				var data = Serializer.Deserialize<DocumentData>(jsonReader)
					?? throw new JsonSerializationException("The file does not contain a schedule document.");
				return FromData(data);
			}
			catch (JsonReaderException error)
			{
				throw new JsonSerializationException("The file does not contain a schedule document.", error);
			}
		}

		/// <summary>Opens the stream as a read archive; anything that is not a zip archive is rejected with a clear error.</summary>
		private static ZipArchive OpenArchive(Stream stream)
		{
			try
			{
				return new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
			}
			catch (InvalidDataException error)
			{
				throw new JsonSerializationException("The file is not a schedule document.", error);
			}
		}

		/// <summary>Saves the document as JSON, wrapped in a deflated zip archive when <paramref name="compressed"/> is set, as plain JSON otherwise. Loading accepts both.</summary>
		public static void Save(Document document, Stream stream, bool compressed = true)
		{
			ArgumentNullException.ThrowIfNull(document);
			ArgumentNullException.ThrowIfNull(stream);

			DocumentData data = ToData(document);
			if (!compressed)
			{
				WriteJson(stream, data);
				return;
			}

			using var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
			var entry = archive.CreateEntry(DocumentEntryName, CompressionLevel.Optimal);
			using var entryStream = entry.Open();
			WriteJson(entryStream, data);
		}

		private static void WriteJson(Stream stream, DocumentData data)
		{
			using var writer = new StreamWriter(stream, leaveOpen: true);
			Serializer.Serialize(writer, data);
		}

		private static DocumentData ToData(Document document) => new()
		{
			BackgroundAssetId = document.BackgroundAssetId,
			Assets = document.Assets.Values.Select(ToData).ToList(),
			Guides = new List<Guide>(document.Guides),
			Elements = document.RootElements.Select(ToData).ToList(),

			//The week and the custom variables complete the picture: without them every label referencing
			//the schedule's variables would render empty once the file loads back.
			Week = ToData(document.Week),
			//Nothing is written when the document defines none, so old files keep their small shape.
			Variables = document.Variables.Count > 0 ? new Dictionary<string, string>(document.Variables) : null,
		};

		private static AssetData ToData(DocumentAsset asset) => new()
		{
			Id = asset.Id,
			Name = asset.Name,
			Png = EncodePng(asset.Bitmap),
		};
		private static Document FromData(DocumentData data)
		{
			var document = new Document();

			//The assets load first, so the background and the elements can resolve their references.
			if (data.Assets is { } assets)
			{
				foreach (var asset in assets)
				{
					var bitmap = asset.Png is null ? null : SKBitmap.Decode(Convert.FromBase64String(asset.Png));
					if (bitmap is null)
						throw new JsonSerializationException("An asset could not be decoded.");
					document.RestoreAsset(asset.Id, asset.Name ?? "Asset", bitmap);
				}
			}

			if (data.BackgroundAssetId is { } backgroundId)
			{
				if (!document.Assets.ContainsKey(backgroundId))
					throw new JsonSerializationException("The document background references an asset the file does not contain.");
				document.BackgroundAssetId = backgroundId;
			}
			else if (data.Background is { } backgroundBase64)
			{
				//Files saved before assets existed carry the background inline; it migrates into the store.
				var background = SKBitmap.Decode(Convert.FromBase64String(backgroundBase64));
				if (background is null)
					throw new JsonSerializationException("The document background could not be decoded.");
				document.BackgroundAssetId = document.AddAsset(background, "Background");
			}
			else
				throw new JsonSerializationException("The document background could not be decoded.");

			foreach (var guide in data.Guides)
				document.AddGuide(guide);

			//Files saved before the week was stored keep their freshly initialized week, untouched.
			FromData(document.Week, data.Week);
			if (data.Variables is { } variables)
			{
				foreach (var pair in variables)
					document.Variables[pair.Key] = pair.Value;
			}

			foreach (var element in data.Elements)
				document.Add(FromData(document, element), false);
			return document;
		}

		/// <summary>The week's JSON shape: fields absent (saved by an older version) keep the week's in-memory default.</summary>
		private static WeekData ToData(ScheduleWeek week) => new()
		{
			WeekStart = week.WeekStart?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
			TimeFormat = week.TimeFormat.ToString(),
			DateCulture = week.DateCulture.ToString(),
			TimeZoneId = week.TimeZoneId,
			Conversions = [.. week.Conversions.Select(ToData)],
			Days = [.. week.Days.Select(ToData)],
		};

		private static ConversionData ToData(ScheduleZoneConversion conversion) => new()
		{
			Suffix = conversion.Suffix,
			TimeZoneId = conversion.TimeZoneId,
		};

		private static DayEntryData ToData(ScheduleDayEntry entry) => new()
		{
			StreamTitle = entry.StreamTitle,
			//Streaming is the exception, not the rule: days that do not stream stay unwritten.
			IsStreaming = entry.IsStreaming ? true : null,
			StreamTime = entry.StreamTime is { } time ? time.ToString("HH:mm", CultureInfo.InvariantCulture) : null,
		};

		/// <summary>Restores whatever of the week the file carries onto <paramref name="week"/>; the file's nulls
		/// (fields saved by an older version omitted) leave the corresponding week setting at its default.</summary>
		private static void FromData(ScheduleWeek week, WeekData? data)
		{
			if (data is null)
				return;

			if (data.WeekStart is { } startText && DateOnly.TryParseExact(startText, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start))
				week.WeekStart = start;
			if (Enum.TryParse(data.TimeFormat, out ScheduleTimeFormat timeFormat))
				week.TimeFormat = timeFormat;
			if (Enum.TryParse(data.DateCulture, out ScheduleDateCulture dateCulture))
				week.DateCulture = dateCulture;
			if (data.TimeZoneId is { } zone)
				week.TimeZoneId = zone;

			week.Conversions = [.. data.Conversions?.Select(FromData) ?? []];
			if (data.Days is { } days)
			{
				//The week holds one entry per day; a file holding fewer or more leaves the rest at their defaults.
				for (var i = 0; i < week.Days.Length && i < days.Count; i++)
				{
					if (days[i].StreamTitle is { } title)
						week.Days[i].StreamTitle = title;
					week.Days[i].IsStreaming = days[i].IsStreaming == true;
					if (days[i].StreamTime is { } timeText && TimeOnly.TryParseExact(timeText, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
						week.Days[i].StreamTime = time;
				}
			}
		}

		private static ScheduleZoneConversion FromData(ConversionData data) => new()
		{
			Suffix = data.Suffix ?? string.Empty,
			TimeZoneId = data.TimeZoneId,
		};

		private static CanvasElement.ElementData ToData(CanvasElement element)
		{
			CanvasElement.ElementData data = element switch
			{
				GroupElement group => new GroupElement.GroupElementData
				{
					Name = element.Name,
					Position = ToData(group.Position),
					Rotation = group.Rotation,
					ScaleX = group.ScaleX,
					ScaleY = group.ScaleY,
					//The mask is only written when the group carries one, so files saved by older versions load and save unchanged.
					Mask = group.Mask?.Select(vertex => ToData(vertex)).ToList(),
					Children = group.Children.Select(ToData).ToList()
				},
				LabelElement label => new LabelElement.LabelElementData
				{
					Name = element.Name,
					Position = ToData(label.Position),
					Rotation = label.Rotation,
					Text = label.Text,
					FontFamily = label.FontFamily,
					FontWeight = label.FontStyle.Weight,
					FontSlant = (int)label.FontStyle.Slant,
					FontSize = label.FontSize,
					LetterSpacing = label.LetterSpacing,
					Stretch = label.Stretch,
					Skew = label.Skew,
					LineHeight = label.LineHeight,
					Alignment = label.Alignment.ToString(),
					VerticalPlacement = label.VerticalPlacement.ToString(),
					Width = label.Width,
					Height = label.Height,
					Transform = label.Transform.ToString(),
					TextColor = ToData(label.TextColor),
					Opacity = label.Opacity,
					GradientFill = label.GradientFill,
					GradientColor = ToData(label.GradientColor),
					GradientAngle = label.GradientAngle,
					OutlineColor = ToData(label.OutlineColor),
					OutlineWidth = label.OutlineWidth,
					OutlinePosition = label.OutlinePosition.ToString(),
					SecondOutlineColor = ToData(label.SecondOutlineColor),
					SecondOutlineWidth = label.SecondOutlineWidth,
					ShadowColor = ToData(label.ShadowColor),
					ShadowBlur = label.ShadowBlur,
					ShadowOffset = ToData(label.ShadowOffset),
					ShadowBlendMode = label.ShadowBlendMode.ToString(),
					GlowColor = ToData(label.GlowColor),
					GlowBlur = label.GlowBlur,
					Blur = label.Blur,
					BlendMode = label.BlendMode.ToString(),
					FlipX = label.FlipX,
					FlipY = label.FlipY
				},
				TiledImageElement tiled => FillTiledData(tiled),
				NineSliceImageElement nineSlice => FillNineSliceData(nineSlice),
				ImageElement image => FillImageData(new ImageElement.ImageElementData(), image),
				_ => throw new NotSupportedException($"Cannot save {element.GetType().Name} elements.")
			};

			//The tag is only written when the element carries one, so files saved before tags existed load and save unchanged.
			if (element.Tag is { } tag)
				data.Tags = [tag.SaveName];

			//The lock is only written when the element carries it, so files saved before locks existed load and save unchanged.
			if (element.IsLocked)
				data.IsLocked = true;

			//The anchor is only written when one was placed, so files saved before anchors existed load and save unchanged.
			if (element.Anchor is { } anchor)
				data.Anchor = ToData(anchor);

			return data;
		}

		/// <summary>Saves a tiled image: everything a plain image keeps, plus its tile scale.</summary>
		private static TiledImageElement.TiledImageElementData FillTiledData(TiledImageElement tiled)
		{
			var data = FillImageData(new TiledImageElement.TiledImageElementData(), tiled);
			data.TileScale = tiled.TileScale;
			return data;
		}

		/// <summary>Saves a 9-slice image: everything a plain image keeps, plus its four slice margins and chunk scale.</summary>
		private static NineSliceImageElement.NineSliceImageElementData FillNineSliceData(NineSliceImageElement nineSlice)
		{
			var data = FillImageData(new NineSliceImageElement.NineSliceImageElementData(), nineSlice);
			data.SliceLeft = nineSlice.SliceLeft;
			data.SliceTop = nineSlice.SliceTop;
			data.SliceRight = nineSlice.SliceRight;
			data.SliceBottom = nineSlice.SliceBottom;
			data.ChunkScale = nineSlice.ChunkScale;
			return data;
		}

		/// <summary>Fills the fields every image element saves, so plain and 9-slice images share one list.</summary>
		private static T FillImageData<T>(T data, ImageElement image) where T : ImageElement.ImageElementData
		{
			data.Name = image.Name;
			data.Position = ToData(image.Position);
			data.Rotation = image.Rotation;
			data.Asset = image.AssetId;
			data.Width = image.Width;
			data.Height = image.Height;
			data.CropLeft = image.Crop.Left;
			data.CropTop = image.Crop.Top;
			data.CropRight = image.Bitmap.Width - image.Crop.Right;
			data.CropBottom = image.Bitmap.Height - image.Crop.Bottom;
			data.Opacity = image.Opacity;
			data.CornerRadius = image.CornerRadius;
			data.FlipX = image.FlipX;
			data.FlipY = image.FlipY;
			data.ShadowColor = ToData(image.ShadowColor);
			data.ShadowBlur = image.ShadowBlur;
			data.ShadowOffset = ToData(image.ShadowOffset);
			data.TintColor = ToData(image.TintColor);
			data.TintMode = image.TintMode.ToString();
			data.BlendMode = image.BlendMode.ToString();
			return data;
		}

		/// <summary>The asset id an image element's saved data points at, migrating the inline PNG of pre-asset files into the store.</summary>
		private static string ResolveImageAssetId(Document document, ImageElement.ImageElementData image, string? name)
		{
			if (image.Asset is { } id)
			{
				if (!document.Assets.ContainsKey(id))
					throw new JsonSerializationException("An image element references an asset the file does not contain.");
				return id;
			}

			if (image.Png is { } png)
			{
				//Files saved before assets existed carry the image inline; it migrates into the store as its own asset.
				var migrated = SKBitmap.Decode(Convert.FromBase64String(png));
				if (migrated is null)
					throw new JsonSerializationException("An image element could not be decoded.");
				return document.AddAsset(migrated, name ?? "Image");
			}

			throw new JsonSerializationException("An image element carries no image.");
		}

		/// <summary>Restores the saved size, crop and styling onto a freshly constructed image element.</summary>
		private static void RestoreImageProperties(ImageElement restored, ImageElement.ImageElementData image)
		{
			var bitmap = restored.Bitmap;
			restored.Width = image.Width ?? bitmap.Width;
			restored.Height = image.Height ?? bitmap.Height;
			restored.Opacity = image.Opacity ?? 1f;
			restored.CornerRadius = image.CornerRadius ?? 0f;
			restored.FlipX = image.FlipX ?? false;
			restored.FlipY = image.FlipY ?? false;
			restored.ShadowColor = ToSKColor(image.ShadowColor, SKColor.Empty);
			restored.ShadowBlur = image.ShadowBlur ?? 6f;
			restored.ShadowOffset = image.ShadowOffset is { } imageShadowOffset ? ToSKPoint(imageShadowOffset) : new SKPoint(3f, 3f);
			restored.TintColor = ToSKColor(image.TintColor, SKColor.Empty);
			restored.TintMode = Enum.TryParse(image.TintMode, out SKBlendMode tintMode) ? tintMode : SKBlendMode.SrcIn;
			restored.BlendMode = Enum.TryParse(image.BlendMode, out SKBlendMode imageBlendMode) ? imageBlendMode : SKBlendMode.SrcOver;
			restored.Crop = SKRect.Create(image.CropLeft, image.CropTop,
				bitmap.Width - image.CropLeft - image.CropRight, bitmap.Height - image.CropTop - image.CropBottom);
		}

		private static CanvasElement FromData(Document document, CanvasElement.ElementData data)
		{
			var position = data.Position;
			CanvasElement element;
			switch (data)
			{
				case GroupElement.GroupElementData group:
					{
						var restored = new GroupElement
						{
							Position = ToSKPoint(position),
							ScaleX = group.ScaleX,
							ScaleY = group.ScaleY
						};
						//An empty vertex list would clip nothing forever and save forever, so it loads as no mask at all.
						restored.Mask = group.Mask is { Count: > 0 } mask ? mask.Select(vertex => ToSKPoint(vertex)).ToList() : null;
						foreach (var child in group.Children)
							restored.InsertChild(FromData(document, child), restored.Children.Count);
						element = restored;
						break;
					}
				case LabelElement.LabelElementData label:
					{
						element = new LabelElement
						{
							Position = ToSKPoint(position),
							Text = label.Text,
							FontFamily = label.FontFamily,
							//Skia's width has no named constant for normal, and the renderer only ever needs the weight and slant.
							FontStyle = new SKFontStyle(label.FontWeight ?? 400, 5, (SKFontStyleSlant)(label.FontSlant ?? 0)),
							FontSize = label.FontSize,
							LetterSpacing = label.LetterSpacing ?? 0f,
							Stretch = label.Stretch ?? 100f,
							Skew = label.Skew ?? 0f,
							LineHeight = label.LineHeight ?? 1f,
							Alignment = Enum.TryParse(label.Alignment, out TextAlignment alignment) ? alignment : TextAlignment.Left,
							VerticalPlacement = Enum.TryParse(label.VerticalPlacement, out TextVerticalPlacement verticalPlacement) ? verticalPlacement : TextVerticalPlacement.Top,
							Width = label.Width,
							Height = label.Height,
							Transform = Enum.TryParse(label.Transform, out TextTransform transform) ? transform : TextTransform.None,
							TextColor = ToSKColor(label.TextColor, SKColors.White),
							Opacity = label.Opacity ?? 1f,
							GradientFill = label.GradientFill ?? false,
							GradientColor = ToSKColor(label.GradientColor, SKColors.White),
							GradientAngle = label.GradientAngle ?? 0f,
							OutlineColor = ToSKColor(label.OutlineColor, SKColors.Black),
							OutlineWidth = label.OutlineWidth,
							OutlinePosition = Enum.TryParse(label.OutlinePosition, out OutlinePosition outlinePosition) ? outlinePosition : OutlinePosition.Center,
							SecondOutlineColor = ToSKColor(label.SecondOutlineColor, SKColors.White),
							SecondOutlineWidth = label.SecondOutlineWidth ?? 0f,
							ShadowColor = ToSKColor(label.ShadowColor, SKColors.Black.WithAlpha(140)),
							ShadowBlur = label.ShadowBlur,
							ShadowOffset = label.ShadowOffset is { } shadowOffset ? ToSKPoint(shadowOffset) : new SKPoint(3f, 3f),
							ShadowBlendMode = Enum.TryParse(label.ShadowBlendMode, out SKBlendMode shadowBlendMode) ? shadowBlendMode : SKBlendMode.SrcOver,
							GlowColor = ToSKColor(label.GlowColor, SKColors.Transparent),
							GlowBlur = label.GlowBlur ?? 0f,
							Blur = label.Blur ?? 0f,
							BlendMode = Enum.TryParse(label.BlendMode, out SKBlendMode blendMode) ? blendMode : SKBlendMode.SrcOver,
							FlipX = label.FlipX ?? false,
							FlipY = label.FlipY ?? false
						};
						break;
					}
				case TiledImageElement.TiledImageElementData tiled:
					{
						var restored = new TiledImageElement(document, ResolveImageAssetId(document, tiled, data.Name), ToSKPoint(position))
						{
							TileScale = Math.Clamp(tiled.TileScale ?? 1f, TiledImageElement.MinTileScale, TiledImageElement.MaxTileScale)
						};
						RestoreImageProperties(restored, tiled);
						element = restored;
						break;
					}
				case NineSliceImageElement.NineSliceImageElementData nineSlice:
					{
						var restored = new NineSliceImageElement(document, ResolveImageAssetId(document, nineSlice, data.Name), ToSKPoint(position))
						{
							SliceLeft = nineSlice.SliceLeft,
							SliceTop = nineSlice.SliceTop,
							SliceRight = nineSlice.SliceRight,
							SliceBottom = nineSlice.SliceBottom,
							ChunkScale = Math.Clamp(nineSlice.ChunkScale, NineSliceImageElement.MinChunkScale, NineSliceImageElement.MaxChunkScale)
						};
						RestoreImageProperties(restored, nineSlice);
						element = restored;
						break;
					}
				case ImageElement.ImageElementData image:
					{
						var restored = new ImageElement(document, ResolveImageAssetId(document, image, data.Name), ToSKPoint(position));
						RestoreImageProperties(restored, image);
						element = restored;
						break;
					}
				default:
					throw new JsonSerializationException($"Unknown element kind '{data.Kind}'.");
			}

			element.Rotation = data.Rotation;
			element.Name = data.Name;

			//Absence means the element rotates around its default, the state every element had before anchors existed.
			if (data.Anchor is { } anchor)
				element.Anchor = ToSKPoint(anchor);

			//Absence means unlocked, the state every element had before locks existed.
			element.IsLocked = data.IsLocked is true;

			//Absence means showing, the state every element had before hiding existed.
			element.IsHidden = data.IsHidden is true;

			//Files saved by older versions could carry several tags; the first valid one becomes the element's single tag.
			//Unknown tag names (saved by a newer version) are skipped instead of failing the whole document.
			if (data.Tags is { } saved)
			{
				foreach (var name in saved)
				{
					if (ScheduleTag.TryParse(name) is { } tag)
					{
						element.Tag = tag;
						break;
					}
				}
			}

			return element;
		}

		private static string EncodePng(SKBitmap? bitmap)
		{
			if (bitmap is null)
				return string.Empty;

			using var image = SKImage.FromBitmap(bitmap);
			using var data = image.Encode(SKEncodedImageFormat.Png, 100);
			return Convert.ToBase64String(data.ToArray());
		}

		private static CanvasElement.PointData ToData(SKPoint point) => new() { X = point.X, Y = point.Y };

		private static SKPoint ToSKPoint(CanvasElement.PointData point) => new(point.X, point.Y);

		private static string ToData(SKColor color)
		{
			var packed = (uint)(color.Red << 24 | color.Green << 16 | color.Blue << 8 | color.Alpha);
			return "#" + packed.ToString("X8", CultureInfo.InvariantCulture);
		}

		private static SKColor ToSKColor(string? value, SKColor defaultValue)
		{
			if (value is null)
				return defaultValue;

			if (value.Length != 9 || value[0] != '#' || !uint.TryParse(value.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var packed))
				throw new JsonSerializationException($"Invalid color value '{value}'.");

			return new SKColor(
				(byte)(packed >> 24 & 0xFF),
				(byte)(packed >> 16 & 0xFF),
				(byte)(packed >> 8 & 0xFF),
				(byte)(packed & 0xFF));
		}

		/// <summary>
		/// Reads an element's JSON as the storage class its kind names; writing needs no custom
		/// logic, because elements are serialized by their runtime type, kind included.
		/// </summary>
		private sealed class ElementDataConverter : JsonConverter
		{
			public override bool CanConvert(Type objectType) => objectType == typeof(CanvasElement.ElementData);

			public override object ReadJson(JsonReader reader, Type objectType, object? existingValue, JsonSerializer serializer)
			{
				var element = JObject.Load(reader);
				var kind = element[nameof(CanvasElement.ElementData.Kind)]?.ToString();

				CanvasElement.ElementData data = kind switch
				{
					LabelElement.LabelElementData.KindName => new LabelElement.LabelElementData(),
					TiledImageElement.TiledImageElementData.KindName => new TiledImageElement.TiledImageElementData(),
					NineSliceImageElement.NineSliceImageElementData.KindName => new NineSliceImageElement.NineSliceImageElementData(),
					ImageElement.ImageElementData.KindName => new ImageElement.ImageElementData(),
					GroupElement.GroupElementData.KindName => new GroupElement.GroupElementData(),
					_ => throw new JsonSerializationException($"Unknown element kind '{kind}'.")
				};

				using var elementReader = element.CreateReader();
				serializer.Populate(elementReader, data);
				return data;
			}

			public override void WriteJson(JsonWriter writer, object? value, JsonSerializer serializer) =>
				throw new NotSupportedException("The converter only reads; elements are written by their runtime type.");
		}
	}

	public sealed class DocumentData
	{
		public int Version { get; set; } = 2;

		public string? BackgroundAssetId { get; set; }

		public string? Background { get; set; }

		public List<AssetData>? Assets { get; set; }

		public List<Guide> Guides { get; set; } = new();

		public List<CanvasElement.ElementData> Elements { get; set; } = new();

		public WeekData? Week { get; set; }

		public Dictionary<string, string>? Variables { get; set; }
	}

	/// <summary>JSON shape of one stored image asset: the id elements reference, its display name and its pixels as base64 PNG.</summary>
	public sealed class AssetData
	{
		public string Id { get; set; } = string.Empty;

		public string? Name { get; set; }

		public string? Png { get; set; }
	}

	public sealed class WeekData
	{
		public string? WeekStart { get; set; }

		public string? TimeFormat { get; set; }

		public string? DateCulture { get; set; }

		public string? TimeZoneId { get; set; }

		public List<ConversionData>? Conversions { get; set; }

		public List<DayEntryData>? Days { get; set; }
	}

	public sealed class ConversionData
	{
		/// <summary>The suffix the conversion's variable names carry, e.g. "ET" in "Monday_Time_ET".</summary>
		public string? Suffix { get; set; }

		/// <summary>The zone the times convert into, as a portable (IANA) ID; null converts into the system's local zone.</summary>
		public string? TimeZoneId { get; set; }
	}

	public sealed class DayEntryData
	{
		public string? StreamTitle { get; set; }

		public bool? IsStreaming { get; set; }

		public string? StreamTime { get; set; }
	}
}
