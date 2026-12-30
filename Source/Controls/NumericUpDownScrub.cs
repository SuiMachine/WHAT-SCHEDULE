// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using System.Runtime.CompilerServices;

namespace WhatSchedule.Controls;

public sealed class NumericUpDownScrub : AvaloniaObject
{
	private const double ScrubThreshold = 3;
	private const double PixelsPerStep = 5;

	public static readonly AttachedProperty<bool> IsEnabledProperty = AvaloniaProperty.RegisterAttached<NumericUpDownScrub, NumericUpDown, bool>("IsEnabled");

	/// <summary>Raised on the editor when a scrub drag ends, so listeners can file the whole drag
	/// as a single undo entry instead of waiting for focus loss.</summary>
	public static readonly RoutedEvent<RoutedEventArgs> ScrubCompletedEvent = RoutedEvent.Register<NumericUpDownScrub, RoutedEventArgs>("ScrubCompleted", RoutingStrategies.Bubble);

	private static readonly ConditionalWeakTable<NumericUpDown, Controller> Controllers = new();

	private NumericUpDownScrub()
	{
	}

	static NumericUpDownScrub()
	{
		IsEnabledProperty.Changed.AddClassHandler<NumericUpDown>(OnIsEnabledChanged);
	}

	public static bool GetIsEnabled(NumericUpDown box) => box.GetValue(IsEnabledProperty);

	public static void SetIsEnabled(NumericUpDown box, bool value) => box.SetValue(IsEnabledProperty, value);

	private static void OnIsEnabledChanged(NumericUpDown box, AvaloniaPropertyChangedEventArgs e)
	{
		if (e.GetNewValue<bool>())
		{
			if (!Controllers.TryGetValue(box, out _))
				Controllers.Add(box, new Controller(box));
		}
		else if (Controllers.TryGetValue(box, out var controller))
		{
			controller.Detach();
			Controllers.Remove(box);
		}
	}

	/// <summary>The drag state machine of one editor; exists only while the behavior is enabled on it.</summary>
	private sealed class Controller
	{
		private readonly NumericUpDown box;
		private bool pressed;
		private bool scrubbing;
		private Point startPosition;
		private decimal startValue;
		private int pointerId = -1;
		private Cursor? previousCursor;

		public Controller(NumericUpDown box)
		{
			this.box = box;
			//The press is handled in the tunnel phase so the inner text box never starts a caret
			//placement or a text selection that a vertical drag would otherwise turn into.
			box.AddHandler(InputElement.PointerPressedEvent, OnPressed, RoutingStrategies.Tunnel);
			box.AddHandler(InputElement.PointerMovedEvent, OnMoved, RoutingStrategies.Bubble);
			box.AddHandler(InputElement.PointerReleasedEvent, OnReleased, RoutingStrategies.Bubble);
			box.AddHandler(InputElement.PointerCaptureLostEvent, OnCaptureLost, RoutingStrategies.Direct);
		}

		public void Detach()
		{
			box.RemoveHandler(InputElement.PointerPressedEvent, OnPressed);
			box.RemoveHandler(InputElement.PointerMovedEvent, OnMoved);
			box.RemoveHandler(InputElement.PointerReleasedEvent, OnReleased);
			box.RemoveHandler(InputElement.PointerCaptureLostEvent, OnCaptureLost);
		}

		private void OnPressed(object? sender, PointerPressedEventArgs e)
		{
			//Presses on the spin buttons are left to them; only the value itself scrubs.
			if (e.Source is Visual source && source.GetSelfAndVisualAncestors().OfType<Button>().Any())
				return;
			if (!e.GetCurrentPoint(box).Properties.IsLeftButtonPressed || !box.IsEffectivelyEnabled || box.IsReadOnly)
				return;

			pressed = true;
			scrubbing = false;
			pointerId = e.Pointer.Id;
			startPosition = e.GetPosition(box);
			startValue = box.Value ?? 0m;
			previousCursor = box.Cursor;
			e.Handled = true;
			e.Pointer.Capture(box);
		}

		private void OnMoved(object? sender, PointerEventArgs e)
		{
			if (!pressed || e.Pointer.Id != pointerId)
				return;
			if (!e.GetCurrentPoint(box).Properties.IsLeftButtonPressed)
			{
				e.Pointer.Capture(null);
				Reset();
				return;
			}

			var deltaY = e.GetPosition(box).Y - startPosition.Y;
			if (!scrubbing)
			{
				if (Math.Abs(deltaY) < ScrubThreshold)
					return;

				scrubbing = true;
				box.Cursor = new Cursor(StandardCursorType.SizeNorthSouth);
				//Focus stays within the editor while scrubbing, so live sync refreshes don't fight the drag.
				box.Focus();
			}

			//Value does not clamp itself to the bounds when set, so the drag clamps explicitly.
			var steps = (int)Math.Round(-deltaY / PixelsPerStep);
			var value = startValue + steps * box.Increment;
			if (value < box.Minimum)
				value = box.Minimum;
			if (value > box.Maximum)
				value = box.Maximum;
			box.Value = value;
			e.Handled = true;
		}

		private void OnReleased(object? sender, PointerReleasedEventArgs e)
		{
			if (!pressed || e.Pointer.Id != pointerId)
				return;

			var wasScrubbing = scrubbing;
			Reset();
			e.Pointer.Capture(null);
			e.Handled = true;
			if (wasScrubbing)
			{
				EndScrub();
				return;
			}

			//A press that never became a scrub is a click: focus the text box so the value can be
			//typed, selecting it all so typing replaces it.
			var textBox = box.GetVisualDescendants().OfType<TextBox>().FirstOrDefault();
			if (textBox is not null)
			{
				textBox.Focus();
				textBox.SelectAll();
			}
			else
			{
				box.Focus();
			}
		}

		private void OnCaptureLost(object? sender, PointerCaptureLostEventArgs e)
		{
			if (!pressed || e.Pointer.Id != pointerId)
				return;

			//The drag ended without a release (the window was deactivated mid-drag, say); end it like one.
			if (scrubbing)
				EndScrub();
			Reset();
		}

		private void EndScrub()
		{
			box.RaiseEvent(new RoutedEventArgs(ScrubCompletedEvent));
			TopLevel.GetTopLevel(box)?.FocusManager.Focus(null);
		}

		private void Reset()
		{
			pressed = false;
			scrubbing = false;
			pointerId = -1;
			box.Cursor = previousCursor;
			previousCursor = null;
		}
	}
}
