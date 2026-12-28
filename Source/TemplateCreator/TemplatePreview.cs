// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SkiaSharp;
using WhatSchedule.Documents;
using WhatSchedule.Rendering;

namespace WhatSchedule.TemplateCreator;

/// <summary>
/// The read-only preview of the template being configured in the template creator.
/// Renders the scratch document with the same renderer the main canvas and the PNG export
/// use, scaled to fit the whole template into the control; it accepts no input.
/// </summary>
public class TemplatePreview : Control, IDisposable
{
	private WriteableBitmap? bitmap;
	private bool dirty = true;
	private Document? document;

	/// <summary>The document being previewed; the preview re-renders whenever it raises Changed.</summary>
	public Document? Document
	{
		get => document;
		set
		{
			if (ReferenceEquals(document, value))
				return;

			if (document is not null)
				document.Changed -= OnDocumentChanged;
			document = value;
			if (document is not null)
				document.Changed += OnDocumentChanged;

			bitmap?.Dispose();
			bitmap = null;
			dirty = true;
			InvalidateVisual();
		}
	}

	private void OnDocumentChanged()
	{
		dirty = true;
		InvalidateVisual();
	}

	public void Dispose()
	{
		Document = null;
		GC.SuppressFinalize(this);
	}

	public override void Render(DrawingContext context)
	{
		var bounds = new Rect(Bounds.Size);
		context.FillRectangle(ThemeDefinition.Background, bounds);

		var document = Document;
		if (document is null || document.Width <= 0 || document.Height <= 0)
		{
			DrawHint(context, bounds);
			return;
		}

		EnsureBitmap(document);
		RenderDocument(document);

		//The whole template fits into the control, centered, growing past 100% when the control is larger.
		var scale = Math.Min(bounds.Width / document.Width, bounds.Height / document.Height);
		var width = document.Width * scale;
		var height = document.Height * scale;
		var imageRect = new Rect((bounds.Width - width) / 2, (bounds.Height - height) / 2, width, height);
		context.DrawImage(bitmap!, imageRect);
	}

	/// <summary>Recreates the preview bitmap when the document size changed.</summary>
	private void EnsureBitmap(Document document)
	{
		if (bitmap is not null && bitmap.PixelSize.Width == document.Width && bitmap.PixelSize.Height == document.Height)
			return;

		bitmap?.Dispose();
		bitmap = new WriteableBitmap(
			new PixelSize(document.Width, document.Height),
			new Vector(96, 96),
			PixelFormat.Bgra8888,
			AlphaFormat.Premul);
		dirty = true;
	}

	/// <summary>Re-renders the document into the bitmap if anything changed since the last render.</summary>
	private void RenderDocument(Document document)
	{
		if (!dirty || bitmap is null)
			return;

		using var framebuffer = bitmap.Lock();
		var info = new SKImageInfo(document.Width, document.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
		using var surface = SKSurface.Create(info, framebuffer.Address, framebuffer.RowBytes);
		DocumentRenderer.Render(document, surface.Canvas);
		dirty = false;
	}

	/// <summary>The hint shown while the template has no background yet.</summary>
	private static void DrawHint(DrawingContext context, Rect bounds)
	{
		var hint = new FormattedText("Pick a background image to preview the template.",
			CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
			ThemeDefinition.LabelTypeface, 12, ThemeDefinition.RulerTick);
		context.DrawText(hint, new Point(
			(bounds.Width - hint.Width) / 2,
			(bounds.Height - hint.Height) / 2));
	}
}
