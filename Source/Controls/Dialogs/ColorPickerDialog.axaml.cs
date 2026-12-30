// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using SkiaSharp;

namespace WhatSchedule.Controls.Dialogs
{
	/// <summary>What the user chose in the color dialog: OK with the color, a request to sample one from the canvas, or a plain cancel.</summary>
	public enum ColorPickOutcome
	{
		Picked,
		Sample,
		Cancelled,
	}

	public partial class ColorPickerDialog : Window
	{
		/// <summary>The live preview callback, invoked with every color the editor moves to; null when none was given.</summary>
		private Action<SKColor>? colorChanged;

		public ColorPickerDialog()
		{
			InitializeComponent();
		}

		private ColorPickerDialog(SKColor initialColor, Action<SKColor>? colorChanged)
		{
			InitializeComponent();
			ColorPickerControl.Color = new Color(initialColor.Alpha, initialColor.Red, initialColor.Green, initialColor.Blue);
			Background = ThemeDefinition.Background;
			//Subscribed only after the initial color is set, so the callback starts with the user's first edit.
			this.colorChanged = colorChanged;
			if (colorChanged is not null)
				ColorPickerControl.ColorChanged += OnColorChanged;
		}

		/// <summary>Opens the color editor; returns what the user chose, with the color for the picked outcome.
		/// When <paramref name="colorChanged"/> is given, it runs on every edit so a preview can follow the
		/// color live; the caller restores the earlier color itself when the outcome is not Picked.</summary>
		public static async Task<(ColorPickOutcome Outcome, SKColor Color)> ShowDialog(Window owner, SKColor initialColor, Action<SKColor>? colorChanged = null)
		{
			var dialog = new ColorPickerDialog(initialColor, colorChanged);
			var outcome = await dialog.ShowDialog<ColorPickOutcome?>(owner);
			if (outcome is null)
				return (ColorPickOutcome.Cancelled, initialColor);

			//The dialog's editor outlives the close, so OK still reads the color the user left there.
			var edited = dialog.ColorPickerControl.Color;
			return (outcome.Value, new SKColor(edited.R, edited.G, edited.B, edited.A));
		}

		private void OnColorChanged(object? sender, ColorChangedEventArgs e)
		{
			var color = e.NewColor;
			colorChanged?.Invoke(new SKColor(color.R, color.G, color.B, color.A));
		}

		private void OnOkClick(object? sender, RoutedEventArgs e)
		{
			Close(ColorPickOutcome.Picked);
		}

		private void OnSampleClick(object? sender, RoutedEventArgs e)
		{
			Close(ColorPickOutcome.Sample);
		}

		private void OnCancelClick(object? sender, RoutedEventArgs e)
		{
			Close(null);
		}
	}
}
