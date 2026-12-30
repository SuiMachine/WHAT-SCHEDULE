// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using SkiaSharp;

namespace WhatSchedule.TemplateCreator
{
	/// <summary>A window displaying the source image: in sampling mode clicking a pixel closes it with
	/// that color, in view mode it only displays the image. Ctrl+wheel zooms toward the cursor and the
	/// scroll viewer pans when the zoomed image outgrows the window. Closing without a click returns null.</summary>
	public sealed class ColorSampleDialog : Window
	{
		private const double MaxImageWidth = 900;
		private const double MaxImageHeight = 700;
		private const double ZoomStep = 1.25;
		private const double WindowMargin = 8;

		private ColorSampleDialog(SKBitmap bitmap, bool sampleOnClick, byte[]? png)
		{
			Title = sampleOnClick ? "Sample color" : "Source image";
			WindowStartupLocation = WindowStartupLocation.CenterOwner;
			CanResize = true;
			ShowInTaskbar = false;
			Background = ThemeDefinition.Background;

			//The image starts fitted into the window; Ctrl+wheel zooms from there, between a quarter
			//of the fit and at least 16x for pixel-precise sampling.
			var fitScale = Math.Min(MaxImageWidth / bitmap.Width, MaxImageHeight / bitmap.Height);
			var scale = fitScale;
			var minScale = fitScale / 4;
			var maxScale = Math.Max(fitScale * 16, 16);

			//A precached PNG skips the encode; otherwise the dialog encodes the bitmap itself.
			var imageBitmap = png is null ? Decode(bitmap) : new Bitmap(new MemoryStream(png));
			Closed += (_, _) => imageBitmap.Dispose();

			var image = new Image
			{
				Source = imageBitmap,
				Width = bitmap.Width * scale,
				Height = bitmap.Height * scale,

				//Fill maps the bitmap exactly onto the scaled bounds; None would draw it at natural
				//size and clip it, showing only a corner of large images.
				Stretch = Stretch.Fill,
			};

			//The transparent border makes the image area hit-testable and carries the handlers.
			var frame = new Border { Background = Brushes.Transparent, Child = image };

			var scroll = new ScrollViewer
			{
				HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
				VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			};

			if (sampleOnClick)
			{
				frame.Cursor = new Cursor(StandardCursorType.Cross);
				frame.PointerPressed += (_, e) =>
				{
					if (SampleAt(bitmap, scale, e.GetPosition(image)) is { } color)
						Close(color);
				};
			}

			//The wheel handler sits on the frame so Ctrl+wheel zooms before the scroll viewer would
			//scroll; a plain wheel still bubbles up and scrolls normally. The scroll offset shifts by
			//how far the point under the cursor moves within the resized image, keeping that point
			//under the cursor instead of jumping to the upper-left corner.
			frame.PointerWheelChanged += (_, e) =>
			{
				if (!e.KeyModifiers.HasFlag(KeyModifiers.Control))
					return;

				e.Handled = true;
				var newScale = Math.Clamp(scale * (e.Delta.Y > 0 ? ZoomStep : 1 / ZoomStep), minScale, maxScale);
				if (newScale == scale)
					return;

				var cursorInImage = e.GetPosition(image);
				var shift = newScale / scale - 1;
				var target = scroll.Offset + new Vector(cursorInImage.X * shift, cursorInImage.Y * shift);

				scale = newScale;
				image.Width = bitmap.Width * scale;
				image.Height = bitmap.Height * scale;

				//The extent only updates once the resize is laid out, so lay out before applying the offset.
				scroll.UpdateLayout();
				scroll.Offset = new Vector(Math.Max(0, target.X), Math.Max(0, target.Y));
			};

			scroll.Content = frame;

			var hint = new TextBlock
			{
				Text = (sampleOnClick ? "Click the image to sample a color. " : "The source image sampled for palette colors. ") + "Ctrl+wheel zooms.",
				FontSize = 12,
				Foreground = ThemeDefinition.RulerTick,
				Margin = new Thickness(0, 0, 0, 8),
			};
			DockPanel.SetDock(hint, Dock.Top);

			Content = new DockPanel
			{
				Margin = new Thickness(WindowMargin),
				Children = { hint, scroll },
			};

			//An explicit initial size keeps the window resizable and maximizable on every platform;
			//SizeToContent would reset to Manual on X11 and fight the scroll viewer.
			hint.Measure(Size.Infinity);
			Width = bitmap.Width * fitScale + 2 * WindowMargin;
			Height = bitmap.Height * fitScale + hint.DesiredSize.Height + hint.Margin.Top + hint.Margin.Bottom + 2 * WindowMargin;
		}

		/// <summary>Shows the image window; in sampling mode returns the clicked pixel's color,
		/// in view mode always null. Either way null when closed without a click. A precached PNG
		/// skips the encode, so the window opens without a wait.</summary>
		public static async Task<SKColor?> ShowAsync(Window owner, SKBitmap bitmap, bool sampleOnClick = true, byte[]? png = null)
		{
			return await new ColorSampleDialog(bitmap, sampleOnClick, png).ShowDialog<SKColor?>(owner);
		}

		/// <summary>The pixel under a click position in the scaled image, or null outside the image.</summary>
		internal static SKColor? SampleAt(SKBitmap bitmap, double scale, Point position)
		{
			var x = (int)(position.X / scale);
			var y = (int)(position.Y / scale);
			if (x < 0 || y < 0 || x >= bitmap.Width || y >= bitmap.Height)
				return null;

			return bitmap.GetPixel(x, y);
		}

		/// <summary>Encodes the bitmap as PNG bytes; shared with the template dialog's precache.</summary>
		internal static byte[] EncodePng(SKBitmap bitmap)
		{
			using var image = SKImage.FromBitmap(bitmap);
			using var data = image.Encode(SKEncodedImageFormat.Png, 100);
			return data.ToArray();
		}

		/// <summary>Copies the bitmap into an Avalonia image through a PNG round-trip.</summary>
		private static Bitmap Decode(SKBitmap bitmap)
		{
			using var stream = new MemoryStream(EncodePng(bitmap));
			return new Bitmap(stream);
		}
	}
}
