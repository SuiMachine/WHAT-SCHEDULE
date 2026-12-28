// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace WhatSchedule.Controls;

public class CaptionButton : Button
{
	//This is a part of a big ass hack to pseudo-button title buttons took identical to the rest of the window since certain systems (e.g. Win 10 will just display standard, ugly bar there).
	//The content in here just handles logic for that to make sure it's as close as to what normal minimize/maximize/close buttons do.
	private bool armed;

	protected override Type StyleKeyOverride => typeof(Button);

	protected override void OnPointerPressed(PointerPressedEventArgs e)
	{
		if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
			return;

		armed = true;
		e.Pointer.Capture(this);
		PseudoClasses.Set(":armed", true);
		e.Handled = true; //Keeps the press from reaching the title bar's move-drag handler.
	}

	protected override void OnPointerMoved(PointerEventArgs e)
	{
		base.OnPointerMoved(e);
		//While armed, the pressed highlight follows the pointer like on the native caption buttons.
		if (armed)
			PseudoClasses.Set(":armed", IsPointerOver);
	}

	protected override void OnPointerReleased(PointerReleasedEventArgs e)
	{
		if (!armed || e.InitialPressMouseButton != MouseButton.Left)
			return;

		armed = false;
		e.Pointer.Capture(null);
		PseudoClasses.Set(":armed", false);
		e.Handled = true;

		if (new Rect(0, 0, Bounds.Width, Bounds.Height).Contains(e.GetPosition(this)))
			OnClick();
	}

	protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
	{
		armed = false;
		PseudoClasses.Set(":armed", false);
	}
}
