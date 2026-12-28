// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SkiaSharp;

namespace WhatSchedule.Controls.Dialogs;

public partial class TemplateCreatorDialog : Window
{
	private readonly IStorageProvider? storageProvider;

	/// <summary>The picked background, owned by the dialog until Create hands it to the caller.</summary>
	private SKBitmap? background;

	//The XAML loader needs a public parameterless constructor; the dialog itself always opens through ShowAsync.
	public TemplateCreatorDialog() : this(null)
	{
	}

	private TemplateCreatorDialog(IStorageProvider? storageProvider)
	{
		InitializeComponent();
		this.storageProvider = storageProvider;
	}

	/// <summary>Shows the dialog; returns the picked background bitmap, or null when the user cancels.</summary>
	public static async Task<SKBitmap?> ShowAsync(Window owner, IStorageProvider storageProvider)
	{
		return await new TemplateCreatorDialog(storageProvider).ShowDialog<SKBitmap?>(owner);
	}

	private async void OnBrowseClick(object? sender, RoutedEventArgs e)
	{
		if (storageProvider is null)
			return;

		var files = await storageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
		{
			Title = "Open background image",
			AllowMultiple = false,
			FileTypeFilter = [new FilePickerFileType("Image files") { Patterns = ["*.png", "*.jpg", "*.jpeg", "*.bmp"] }],
		});

		if (files.Count != 1)
			return;

		await using var stream = await files[0].OpenReadAsync();
		var bitmap = SKBitmap.Decode(stream);
		if (bitmap is null)
		{
			await ConfirmationDialog.ShowMessage(this, "Template creator", "The selected file is not a readable image.");
			return;
		}

		background?.Dispose();
		background = bitmap;
		BackgroundPath.Text = files[0].Path.LocalPath;
		BackgroundInfo.Text = $"{bitmap.Width} × {bitmap.Height} pixels";
		CreateButton.IsEnabled = true;
	}

	private void OnCreateClick(object? sender, RoutedEventArgs e)
	{
		if (background is null)
			return;

		//Ownership of the bitmap moves to the document, so the dialog must not dispose it on closing.
		var result = background;
		background = null;
		Close(result);
	}

	private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(null);

	protected override void OnClosing(WindowClosingEventArgs e)
	{
		base.OnClosing(e);
		//A bitmap nobody took ownership of must not leak.
		background?.Dispose();
		background = null;
	}
}
