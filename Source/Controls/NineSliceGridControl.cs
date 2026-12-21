// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace WhatSchedule.Controls;

public sealed class NineSliceGridControl : Control
{
	/// <summary>How close the pointer must be to a guide line, in pixels, for the line to be draggable.</summary>
	private const double LineHitTolerance = 6;

	private static readonly IPen LinePen = new Pen(ThemeDefinition.Selection, 1.5);
	private static readonly IPen FramePen = new Pen(ThemeDefinition.Border, 1);
	private static readonly IBrush StretchShade = new SolidColorBrush(Colors.White, 0.10);
	private static readonly Cursor HorizontalDragCursor = new(StandardCursorType.SizeWestEast);
	private static readonly Cursor VerticalDragCursor = new(StandardCursorType.SizeNorthSouth);

	/// <summary>The guide line the pointer currently drags, if any.</summary>
	private enum DragLine
	{
		None,
		Left,
		Top,
		Right,
		Bottom,
	}

	private DragLine dragged = DragLine.None;

	public static readonly StyledProperty<IImage?> SourceProperty =
		AvaloniaProperty.Register<NineSliceGridControl, IImage?>(nameof(Source));

	/// <summary>The bitmap the grid is drawn over, shown at its full resolution scaled uniformly into the control.</summary>
	public IImage? Source
	{
		get => GetValue(SourceProperty);
		set => SetValue(SourceProperty, value);
	}

	public float SliceLeft { get; private set; }
	public float SliceTop { get; private set; }
	public float SliceRight { get; private set; }
	public float SliceBottom { get; private set; }

	/// <summary>Raised when a guide line drag starts, so the owner can capture the state the drag began from.</summary>
	public event Action? DragBegun;

	/// <summary>Raised after every drag step that moved a margin; the margins are already updated when it fires.</summary>
	public event Action? MarginsChanged;

	/// <summary>Raised when a guide line drag ends, so the owner can record the whole drag as one change.</summary>
	public event Action? DragEnded;

	/// <summary>Sets all four margins at once, in bitmap pixels, and redraws; used to push external changes into the view.</summary>
	public void SetMargins(float left, float top, float right, float bottom)
	{
		SliceLeft = left;
		SliceTop = top;
		SliceRight = right;
		SliceBottom = bottom;
		InvalidateVisual();
	}

	protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
	{
		base.OnPropertyChanged(change);
		if (change.Property == SourceProperty)
			InvalidateVisual();
	}

	/// <summary>The rect the bitmap occupies inside the control: uniformly scaled to fit and centered.</summary>
	private Rect ImageRect
	{
		get
		{
			if (Source is null || Bounds.Width <= 0 || Bounds.Height <= 0)
				return default;

			var size = Source.Size;
			var scale = Math.Min(Bounds.Width / size.Width, Bounds.Height / size.Height);
			var width = size.Width * scale;
			var height = size.Height * scale;
			return new Rect((Bounds.Width - width) / 2, (Bounds.Height - height) / 2, width, height);
		}
	}

	public override void Render(DrawingContext context)
	{
		var rect = ImageRect;
		if (Source is null || rect.Width <= 0 || rect.Height <= 0)
			return;

		var size = Source.Size;
		context.DrawImage(Source, new Rect(0, 0, size.Width, size.Height), rect);

		var scaleX = rect.Width / size.Width;
		var scaleY = rect.Height / size.Height;
		var left = rect.X + SliceLeft * scaleX;
		var right = rect.X + (size.Width - SliceRight) * scaleX;
		var top = rect.Y + SliceTop * scaleY;
		var bottom = rect.Y + (size.Height - SliceBottom) * scaleY;

		//The five stretchable chunks are shaded; the four corners keep the bitmap's own look.
		FillIfNotEmpty(context, new Rect(left, rect.Y, right - left, top - rect.Y));
		FillIfNotEmpty(context, new Rect(left, bottom, right - left, rect.Bottom - bottom));
		FillIfNotEmpty(context, new Rect(rect.X, top, left - rect.X, bottom - top));
		FillIfNotEmpty(context, new Rect(right, top, rect.Right - right, bottom - top));
		FillIfNotEmpty(context, new Rect(left, top, right - left, bottom - top));

		context.DrawLine(LinePen, new Point(left, rect.Y), new Point(left, rect.Bottom));
		context.DrawLine(LinePen, new Point(right, rect.Y), new Point(right, rect.Bottom));
		context.DrawLine(LinePen, new Point(rect.X, top), new Point(rect.Right, top));
		context.DrawLine(LinePen, new Point(rect.X, bottom), new Point(rect.Right, bottom));
		context.DrawRectangle(FramePen, rect);
	}

	private static void FillIfNotEmpty(DrawingContext context, Rect rect)
	{
		if (rect.Width > 0 && rect.Height > 0)
			context.FillRectangle(StretchShade, rect);
	}

	/// <summary>The guide line under <paramref name="position"/>, or none when the pointer is not close enough to one.</summary>
	private DragLine HitTest(Point position)
	{
		var rect = ImageRect;
		if (Source is null || rect.Width <= 0 || rect.Height <= 0)
			return DragLine.None;

		var size = Source.Size;
		var scaleX = rect.Width / size.Width;
		var scaleY = rect.Height / size.Height;

		var best = DragLine.None;
		var bestDistance = LineHitTolerance;
		void Consider(DragLine line, double distance, bool withinSpan)
		{
			if (withinSpan && distance <= bestDistance)
			{
				best = line;
				bestDistance = distance;
			}
		}

		var verticalSpan = position.Y >= rect.Y - LineHitTolerance && position.Y <= rect.Bottom + LineHitTolerance;
		var horizontalSpan = position.X >= rect.X - LineHitTolerance && position.X <= rect.Right + LineHitTolerance;
		Consider(DragLine.Left, Math.Abs(position.X - (rect.X + SliceLeft * scaleX)), verticalSpan);
		Consider(DragLine.Right, Math.Abs(position.X - (rect.X + (size.Width - SliceRight) * scaleX)), verticalSpan);
		Consider(DragLine.Top, Math.Abs(position.Y - (rect.Y + SliceTop * scaleY)), horizontalSpan);
		Consider(DragLine.Bottom, Math.Abs(position.Y - (rect.Y + (size.Height - SliceBottom) * scaleY)), horizontalSpan);
		return best;
	}

	protected override void OnPointerPressed(PointerPressedEventArgs e)
	{
		base.OnPointerPressed(e);
		if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
			return;

		var line = HitTest(e.GetPosition(this));
		if (line == DragLine.None)
			return;

		dragged = line;
		DragBegun?.Invoke();
		e.Pointer.Capture(this);
		e.Handled = true;
	}

	protected override void OnPointerMoved(PointerEventArgs e)
	{
		base.OnPointerMoved(e);
		var position = e.GetPosition(this);

		if (dragged == DragLine.None)
		{
			Cursor = HitTest(position) switch
			{
				DragLine.Left or DragLine.Right => HorizontalDragCursor,
				DragLine.Top or DragLine.Bottom => VerticalDragCursor,
				_ => null,
			};
			return;
		}

		var rect = ImageRect;
		if (Source is null || rect.Width <= 0 || rect.Height <= 0)
			return;

		//The pointer position converted back to bitmap pixels; margins snap to whole pixels while dragging.
		var size = Source.Size;
		var width = (float)size.Width;
		var height = (float)size.Height;
		var bitmapX = (float)((position.X - rect.X) / rect.Width * size.Width);
		var bitmapY = (float)((position.Y - rect.Y) / rect.Height * size.Height);
		switch (dragged)
		{
			case DragLine.Left:
				SliceLeft = ClampLeft(MathF.Round(bitmapX));
				break;
			case DragLine.Right:
				SliceRight = ClampRight(MathF.Round(width - bitmapX));
				break;
			case DragLine.Top:
				SliceTop = ClampTop(MathF.Round(bitmapY));
				break;
			case DragLine.Bottom:
				SliceBottom = ClampBottom(MathF.Round(height - bitmapY));
				break;
		}

		InvalidateVisual();
		MarginsChanged?.Invoke();
	}

	protected override void OnPointerReleased(PointerReleasedEventArgs e)
	{
		base.OnPointerReleased(e);
		if (dragged == DragLine.None)
			return;

		dragged = DragLine.None;
		e.Pointer.Capture(null);
		DragEnded?.Invoke();
	}

	//Each margin clamps against the opposite one so the center chunk keeps at least one pixel, like the crop never collapsing to nothing.
	private float ClampLeft(float value) => Math.Clamp(value, 0f, Math.Max(0f, (float)(Source?.Size.Width ?? 0) - SliceRight - 1f));

	private float ClampRight(float value) => Math.Clamp(value, 0f, Math.Max(0f, (float)(Source?.Size.Width ?? 0) - SliceLeft - 1f));

	private float ClampTop(float value) => Math.Clamp(value, 0f, Math.Max(0f, (float)(Source?.Size.Height ?? 0) - SliceBottom - 1f));

	private float ClampBottom(float value) => Math.Clamp(value, 0f, Math.Max(0f, (float)(Source?.Size.Height ?? 0) - SliceTop - 1f));
}
