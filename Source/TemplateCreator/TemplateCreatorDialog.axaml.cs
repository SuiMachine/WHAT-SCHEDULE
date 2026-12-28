// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using SkiaSharp;
using WhatSchedule.Controls.Dialogs;
using WhatSchedule.Documents;

namespace WhatSchedule.TemplateCreator;

public partial class TemplateCreatorDialog : Window
{
	private readonly IStorageProvider? storageProvider;

	/// <summary>The template being configured; the preview renders it and Create hands it to the caller.</summary>
	private readonly Document document = new();

	/// <summary>Whether the document's ownership moved to the caller, so closing must not dispose its assets.</summary>
	private bool handedOver;

	//The XAML loader needs a public parameterless constructor; the dialog itself always opens through ShowAsync.
	public TemplateCreatorDialog() : this(null)
	{
	}

	private TemplateCreatorDialog(IStorageProvider? storageProvider)
	{
		InitializeComponent();
		this.storageProvider = storageProvider;
		Preview.Document = document;
	}

	/// <summary>Shows the dialog; returns the configured template document, or null when the user cancels.</summary>
	public static async Task<Document?> ShowAsync(Window owner, IStorageProvider storageProvider)
	{
		return await new TemplateCreatorDialog(storageProvider).ShowDialog<Document?>(owner);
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

		//The new background replaces the old one; the previous asset is dropped once nothing references it.
		var previousId = document.BackgroundAssetId;
		document.SetBackgroundAsset(bitmap, "Background");
		if (previousId is not null && document.Assets.TryGetValue(previousId, out var previous) && document.RemoveAsset(previousId))
			previous.Bitmap.Dispose();

		BackgroundPath.Text = files[0].Path.LocalPath;
		BackgroundInfo.Text = $"{bitmap.Width} × {bitmap.Height} pixels";
		CreateButton.IsEnabled = true;
	}

	private void OnCreateClick(object? sender, RoutedEventArgs e)
	{
		if (document.Background is null)
			return;

		//Ownership of the document moves to the caller, so the dialog must not dispose its assets on closing.
		handedOver = true;
		Close(document);
	}

	private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(null);

	protected override void OnClosing(WindowClosingEventArgs e)
	{
		base.OnClosing(e);
		Preview.Dispose();
		//A document nobody took ownership of must not leak its bitmaps.
		if (!handedOver)
			foreach (var asset in document.Assets.Values)
				asset.Bitmap.Dispose();
	}
}
