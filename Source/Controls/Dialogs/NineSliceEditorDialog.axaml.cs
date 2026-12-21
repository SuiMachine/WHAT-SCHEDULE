// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SkiaSharp;
using System.Globalization;
using WhatSchedule.Elements;

namespace WhatSchedule.Controls.Dialogs;

public partial class NineSliceEditorDialog : Window
{
	/// <summary>The largest edge of the stretched preview, in pixels.</summary>
	private const int PreviewMaxSize = 220;

	private readonly NineSliceImageElement? element;
	private WriteableBitmap? gridBitmap;
	private WriteableBitmap? preview;

	/// <summary>The state a guide line drag or a numeric edit run began from, captured so the whole run commits as one undo entry.</summary>
	private CanvasElement.ElementState? dragStartState;
	private CanvasElement.ElementState? editStartState;

	/// <summary>True while the inputs are being refreshed from the element, so the refresh does not start an edit run.</summary>
	private bool syncingInputs;

	//The XAML loader needs a public parameterless constructor; the editor always opens through ShowAsync with a real element.
	public NineSliceEditorDialog()
	{
		InitializeComponent();

		CloseButton.Click += (_, _) => Close();

		LeftInput.ValueChanged += (_, _) => OnInputChanged();
		TopInput.ValueChanged += (_, _) => OnInputChanged();
		RightInput.ValueChanged += (_, _) => OnInputChanged();
		BottomInput.ValueChanged += (_, _) => OnInputChanged();

		//Like the inspector's number editors: the value previews live while it changes and the whole
		//edit run commits as a single undo entry when the box loses focus or Enter is pressed.
		foreach (var input in new[] { LeftInput, TopInput, RightInput, BottomInput })
		{
			input.LostFocus += (_, _) => CommitInputEdit();
			input.KeyDown += (_, e) =>
			{
				if (e.Key != Key.Enter)
					return;

				CommitInputEdit();
				e.Handled = true;
			};
		}

		GridView.DragBegun += () => dragStartState = element?.CaptureState();
		GridView.MarginsChanged += () => ApplyMargins(GridView.SliceLeft, GridView.SliceTop, GridView.SliceRight, GridView.SliceBottom, refreshInputs: true);
		GridView.DragEnded += () =>
		{
			if (element is not null && dragStartState is { } before)
				element.Document?.RecordStateChange(element, before, "Edit 9-Slice");
			dragStartState = null;
		};
	}

	private NineSliceEditorDialog(NineSliceImageElement element) : this()
	{
		this.element = element;
		LoadElement();
	}

	/// <summary>Opens the editor for <paramref name="element"/>; its margins apply to the element live while the window is open.</summary>
	internal static async Task ShowAsync(Window parent, NineSliceImageElement element)
	{
		var window = new NineSliceEditorDialog(element);
		await window.ShowDialog<object?>(parent);
	}

	/// <summary>The element's bitmap, or null when its asset is missing from the document.</summary>
	private SKBitmap? Bitmap => element?.Document is { } document && document.Assets.TryGetValue(element.AssetId, out var asset)
		? asset.Bitmap
		: null;

	private void LoadElement()
	{
		var bitmap = Bitmap;
		if (element is null || bitmap is null)
			return;

		gridBitmap = ToWriteableBitmap(bitmap);
		GridView.Source = gridBitmap;
		GridView.SetMargins(element.SliceLeft, element.SliceTop, element.SliceRight, element.SliceBottom);

		LeftInput.Maximum = bitmap.Width;
		TopInput.Maximum = bitmap.Height;
		RightInput.Maximum = bitmap.Width;
		BottomInput.Maximum = bitmap.Height;

		SyncInputs();
		BitmapSizeText.Text = string.Format(CultureInfo.InvariantCulture, "Bitmap: {0} × {1} px", bitmap.Width, bitmap.Height);
		RefreshChunkInfo();
		RefreshPreview();
	}

	/// <summary>Pushes the element's margins into the numeric inputs without starting an edit run.</summary>
	private void SyncInputs()
	{
		if (element is null)
			return;

		syncingInputs = true;
		LeftInput.Value = (decimal)element.SliceLeft;
		TopInput.Value = (decimal)element.SliceTop;
		RightInput.Value = (decimal)element.SliceRight;
		BottomInput.Value = (decimal)element.SliceBottom;
		syncingInputs = false;
	}

	private void OnInputChanged()
	{
		if (syncingInputs || element is null)
			return;

		editStartState ??= element.CaptureState();
		//The inputs keep what the user typed while editing; a clamped value is shown when the edit run commits.
		ApplyMargins((float)(LeftInput.Value ?? 0m), (float)(TopInput.Value ?? 0m), (float)(RightInput.Value ?? 0m), (float)(BottomInput.Value ?? 0m), refreshInputs: false);
	}

	/// <summary>Records the numeric edit run that just ended as one undo entry and shows the clamped values that actually landed.</summary>
	private void CommitInputEdit()
	{
		if (element is not null && editStartState is { } before)
			element.Document?.RecordStateChange(element, before, "Edit 9-Slice");
		editStartState = null;
		SyncInputs();
	}

	/// <summary>Applies the margins to the element, clamps them into the bitmap, and refreshes the views;
	/// the numeric inputs are only refreshed when the change did not come from them.</summary>
	private void ApplyMargins(float left, float top, float right, float bottom, bool refreshInputs)
	{
		if (element is null)
			return;

		var (clampedLeft, clampedTop, clampedRight, clampedBottom) = ClampMargins(left, top, right, bottom);
		element.SliceLeft = clampedLeft;
		element.SliceTop = clampedTop;
		element.SliceRight = clampedRight;
		element.SliceBottom = clampedBottom;
		element.Document?.RaiseChanged();

		GridView.SetMargins(clampedLeft, clampedTop, clampedRight, clampedBottom);
		if (refreshInputs)
			SyncInputs();
		RefreshChunkInfo();
		RefreshPreview();
	}

	/// <summary>Clamps the margins into the bitmap, keeping at least one pixel of center chunk between opposite margins.</summary>
	private (float Left, float Top, float Right, float Bottom) ClampMargins(float left, float top, float right, float bottom)
	{
		var bitmap = Bitmap;
		if (bitmap is null)
			return (left, top, right, bottom);

		left = Math.Clamp(left, 0f, Math.Max(0f, bitmap.Width - 1f));
		right = Math.Clamp(right, 0f, Math.Max(0f, bitmap.Width - left - 1f));
		top = Math.Clamp(top, 0f, Math.Max(0f, bitmap.Height - 1f));
		bottom = Math.Clamp(bottom, 0f, Math.Max(0f, bitmap.Height - top - 1f));
		return (left, top, right, bottom);
	}

	/// <summary>Describes how the bitmap splits into chunks at the current margins.</summary>
	private void RefreshChunkInfo()
	{
		var bitmap = Bitmap;
		if (element is null || bitmap is null)
			return;

		var centerWidth = bitmap.Width - element.SliceLeft - element.SliceRight;
		var centerHeight = bitmap.Height - element.SliceTop - element.SliceBottom;
		ChunkInfoText.Text = string.Format(CultureInfo.InvariantCulture,
			"Corners (fixed): {0}×{1} / {2}×{1} / {0}×{3} / {2}×{3} px\nCenter (stretches both ways): {4}×{5} px",
			element.SliceLeft, element.SliceTop, element.SliceRight, element.SliceBottom, centerWidth, centerHeight);
	}

	/// <summary>Renders the 9-slice result into the element's box aspect and shows it in the preview.</summary>
	private void RefreshPreview()
	{
		StretchPreview.Source = null;
		preview?.Dispose();
		preview = null;

		var bitmap = Bitmap;
		if (element is null || bitmap is null)
			return;

		var (left, top, right, bottom) = ClampMargins(element.SliceLeft, element.SliceTop, element.SliceRight, element.SliceBottom);

		//The preview keeps the element's aspect ratio, so the stretch matches how the canvas draws the element.
		var fit = Math.Min(PreviewMaxSize / (double)Math.Max(1f, element.Width), PreviewMaxSize / (double)Math.Max(1f, element.Height));
		var width = Math.Max(1, (int)Math.Round(element.Width * fit));
		var height = Math.Max(1, (int)Math.Round(element.Height * fit));

		var rendered = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
		using (var framebuffer = rendered.Lock())
		{
			var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
			using var surface = SKSurface.Create(info, framebuffer.Address, framebuffer.RowBytes);
			surface.Canvas.Clear(SKColors.Transparent);
			using var paint = new SKPaint { IsAntialias = true };
			//The same slicing routine the canvas render uses, so the preview cannot drift from it.
			NineSliceImageElement.DrawSliced(surface.Canvas, bitmap, left, top, right, bottom, new SKRect(0, 0, width, height), paint);
		}

		preview = rendered;
		StretchPreview.Source = preview;
	}

	/// <summary>Copies the bitmap into an Avalonia bitmap at its native resolution for the grid view.</summary>
	private static WriteableBitmap ToWriteableBitmap(SKBitmap source)
	{
		var bitmap = new WriteableBitmap(new PixelSize(source.Width, source.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
		using (var framebuffer = bitmap.Lock())
		{
			var info = new SKImageInfo(source.Width, source.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
			using var surface = SKSurface.Create(info, framebuffer.Address, framebuffer.RowBytes);
			surface.Canvas.Clear(SKColors.Transparent);
			using var paint = new SKPaint { IsAntialias = true };
			surface.Canvas.DrawBitmap(source, new SKRect(0, 0, source.Width, source.Height), paint);
		}
		return bitmap;
	}

	protected override void OnClosed(EventArgs e)
	{
		gridBitmap?.Dispose();
		gridBitmap = null;
		preview?.Dispose();
		preview = null;
		base.OnClosed(e);
	}
}
