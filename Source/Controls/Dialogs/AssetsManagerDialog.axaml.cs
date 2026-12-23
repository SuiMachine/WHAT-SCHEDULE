// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using SkiaSharp;
using System.Globalization;
using WhatSchedule.Documents;

namespace WhatSchedule.Controls.Dialogs;

public partial class AssetsManagerDialog : Window
{
	private readonly Document document;
	private readonly bool pickMode;
	private List<AssetRow> rows = new();
	private string? pickedAssetId;
	private WriteableBitmap? preview;
	private readonly Dictionary<string, WriteableBitmap> thumbnails = new();

	/// <summary>The largest edge of the big preview, in pixels; bigger assets are downscaled into it.</summary>
	private const int PreviewMaxSize = 256;

	/// <summary>The largest edge of a row's tiny preview, in pixels.</summary>
	private const int ThumbnailMaxSize = 32;

	/// <summary>One table row: the id the buttons act on, the editable custom name, the row's thumbnail and the usage text.</summary>
	private sealed class AssetRow
	{
		public AssetRow(string id, string name, WriteableBitmap thumbnail, string usage)
		{
			Id = id;
			Name = name;
			Thumbnail = thumbnail;
			Usage = usage;
		}

		public string Id { get; }

		public string Name { get; set; }

		public WriteableBitmap Thumbnail { get; }

		public string Usage { get; }
	}

	//The XAML loader needs a public parameterless constructor; the dialog itself always opens through ShowAsync or PickAssetAsync.
	public AssetsManagerDialog() : this(new Document(), pickMode: false)
	{
	}

	private AssetsManagerDialog(Document document, bool pickMode)
	{
		this.document = document;
		this.pickMode = pickMode;
		InitializeComponent();

		Title = pickMode ? "Pick Asset" : "Assets Manager";
		PickButton.IsVisible = pickMode;
		CloseButton.Content = pickMode ? "Cancel" : "Close";

		AssetList.ItemTemplate = new FuncDataTemplate<AssetRow?>((row, _) =>
		{
			if(row is { } assetRow)
				return BuildRow(assetRow);
			else
				return new Panel();
		});

		ImportButton.Click += OnImportClick;
		DuplicateButton.Click += OnDuplicateClick;
		RemoveButton.Click += OnRemoveClick;
		PickButton.Click += (_, _) => PickSelected();
		CloseButton.Click += (_, _) => Close();
		AssetList.SelectionChanged += (_, _) => OnSelectionChanged();

		//Image files dragged from elsewhere land in the manager as new assets, the same way the Import button adds them.
		DragDrop.SetAllowDrop(this, true);
		AddHandler(DragDrop.DragOverEvent, OnDragOver, RoutingStrategies.Bubble);
		AddHandler(DragDrop.DropEvent, OnFileDrop, RoutingStrategies.Bubble);
		AssetList.DoubleTapped += (_, _) =>
		{
			if (pickMode)
				PickSelected();
		};

		RefreshRows();
	}

	internal static async Task ShowAsync(Window parent, Document document)
	{
		var window = new AssetsManagerDialog(document, pickMode: false);
		await window.ShowDialog<object?>(parent);
	}

	/// <summary>Opens the picker and returns the id of the asset the user chose, or null when they cancelled.</summary>
	internal static async Task<string?> PickAssetAsync(Window parent, Document document)
	{
		var window = new AssetsManagerDialog(document, pickMode: true);
		await window.ShowDialog<object?>(parent);
		return window.pickedAssetId;
	}

	private string? SelectedAssetId => AssetList.SelectedIndex >= 0 && AssetList.SelectedIndex < rows.Count ? rows[AssetList.SelectedIndex].Id : null;

	/// <summary>Builds one table row. Preview image, user-friendly name, id (by which we tie elements), use counter.</summary>
	private Grid BuildRow(AssetRow row)
	{
		var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("44,*,180,56") };

		var thumbnail = new Image
		{
			Source = row.Thumbnail,
			Width = ThumbnailMaxSize,
			Height = ThumbnailMaxSize,
			Margin = new Thickness(6, 3, 6, 3),
			Stretch = Stretch.Uniform,
		};
		Grid.SetColumn(thumbnail, 0);

		//The name commits on Enter or when the box loses focus; empty input reverts to the stored name.
		var name = new TextBox
		{
			Text = row.Name,
			VerticalAlignment = VerticalAlignment.Center,
			Background = Brushes.Transparent,
			BorderThickness = new Thickness(0),
		};
		ToolTip.SetTip(name, "Click to edit the asset's custom name");
		void CommitName()
		{
			var trimmed = name.Text?.Trim() ?? string.Empty;
			if (trimmed == row.Name)
				return;
			if (trimmed.Length == 0 || !document.RenameAssetTracked(row.Id, trimmed))
			{
				name.Text = row.Name;
				return;
			}
			row.Name = trimmed;
		}
		name.KeyDown += (_, e) =>
		{
			if (e.Key == Key.Enter)
				CommitName();
		};
		name.LostFocus += (_, _) => CommitName();
		Grid.SetColumn(name, 1);

		var id = new TextBlock
		{
			Text = row.Id,
			FontFamily = new FontFamily("monospace"),
			FontSize = 11,
			TextTrimming = TextTrimming.CharacterEllipsis,
			VerticalAlignment = VerticalAlignment.Center,
			Foreground = ThemeDefinition.RulerTick,
		};
		ToolTip.SetTip(id, row.Id);
		Grid.SetColumn(id, 2);

		var usage = new TextBlock
		{
			Text = row.Usage,
			VerticalAlignment = VerticalAlignment.Center,
			HorizontalAlignment = HorizontalAlignment.Center,
		};
		Grid.SetColumn(usage, 3);

		grid.Children.Add(thumbnail);
		grid.Children.Add(name);
		grid.Children.Add(id);
		grid.Children.Add(usage);
		return grid;
	}

	/// <summary>Rebuilds the table from the store, keeping the selection on the same asset when it still exists.</summary>
	private void RefreshRows()
	{
		//A removed asset's thumbnail outlives its row only until the next refresh.
		foreach (var id in thumbnails.Keys.Where(id => !document.Assets.ContainsKey(id)).ToList())
		{
			thumbnails[id].Dispose();
			thumbnails.Remove(id);
		}

		var selectedId = SelectedAssetId;
		var selectedIndex = AssetList.SelectedIndex;

		//Collection expression can go suck a dick! To list()
		rows = document.Assets.Values.Select(asset => new AssetRow(
			asset.Id,
			asset.Name,
			GetThumbnail(asset),
			document.CountAssetReferences(asset.Id).ToString(CultureInfo.InvariantCulture))).ToList();
		AssetList.ItemsSource = rows;

		var index = selectedId is not null ? rows.FindIndex(row => row.Id == selectedId) : -1;
		if (index < 0)
			index = selectedIndex >= 0 ? Math.Min(selectedIndex, rows.Count - 1) : 0;
		AssetList.SelectedIndex = rows.Count > 0 ? index : -1;
		RefreshButtons();
	}

	/// <summary>The row's tiny preview, rendered once per asset and kept until the dialog closes.</summary>
	private WriteableBitmap GetThumbnail(DocumentAsset asset)
	{
		if (!thumbnails.TryGetValue(asset.Id, out var thumbnail))
		{
			thumbnail = CreatePreview(asset.Bitmap, ThumbnailMaxSize);
			thumbnails.Add(asset.Id, thumbnail);
		}
		return thumbnail;
	}

	private void SelectAsset(string id)
	{
		var index = rows.FindIndex(row => row.Id == id);
		AssetList.SelectedIndex = index >= 0 ? index : rows.Count > 0 ? 0 : -1;
	}

	private void RefreshButtons()
	{
		var id = SelectedAssetId;
		DuplicateButton.IsEnabled = id is not null;
		PickButton.IsEnabled = id is not null;
		RemoveButton.IsEnabled = id is not null && document.CountAssetReferences(id) == 0;
		ToolTip.SetTip(RemoveButton, RemoveButton.IsEnabled ? null : "Only assets without any references can be removed.");
	}

	private void OnSelectionChanged()
	{
		RefreshButtons();
		UpdatePreview();
	}

	/// <summary>Shows the selected asset in the big preview box; clears the box when nothing is selected.</summary>
	private void UpdatePreview()
	{
		PreviewImage.Source = null;
		preview?.Dispose();
		preview = null;

		if (SelectedAssetId is not { } id || !document.Assets.TryGetValue(id, out var asset))
			return;

		preview = CreatePreview(asset.Bitmap, PreviewMaxSize);
		PreviewImage.Source = preview;
	}

	/// <summary>Renders the asset into an Avalonia bitmap whose largest edge is at most <paramref name="maxSize"/>, transparent where the asset is.</summary>
	private static WriteableBitmap CreatePreview(SKBitmap source, int maxSize)
	{
		var scale = Math.Min(1.0, (double)maxSize / Math.Max(source.Width, source.Height));
		var width = Math.Max(1, (int)Math.Round(source.Width * scale));
		var height = Math.Max(1, (int)Math.Round(source.Height * scale));

		var bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
		using (var framebuffer = bitmap.Lock())
		{
			var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
			using var surface = SKSurface.Create(info, framebuffer.Address, framebuffer.RowBytes);
			surface.Canvas.Clear(SKColors.Transparent);
			using var image = SKImage.FromBitmap(source);
			using var paint = new SKPaint { IsAntialias = true };
			surface.Canvas.DrawImage(image, new SKRect(0, 0, width, height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None), paint);
		}
		return bitmap;
	}

	protected override void OnClosed(EventArgs e)
	{
		preview?.Dispose();
		preview = null;
		foreach (var thumbnail in thumbnails.Values)
			thumbnail.Dispose();
		thumbnails.Clear();
		base.OnClosed(e);
	}

	private async void OnImportClick(object? sender, RoutedEventArgs e)
	{
		var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
		{
			Title = "Import asset",
			AllowMultiple = true,
			FileTypeFilter = [FilePickerFileTypes.ImageAll],
		});

		await ImportFilesAsync(files);
	}

	/// <summary>
	/// Decodes every file as an image and adds it as an asset; the last successful import stays selected.
	/// A file that is no image or cannot be read is skipped, so one bad file does not stop the rest.
	/// </summary>
	private async Task ImportFilesAsync(IReadOnlyList<IStorageFile> files)
	{
		string? lastId = null;
		foreach (var file in files)
		{
			SKBitmap? bitmap;
			try
			{
				await using var stream = await file.OpenReadAsync();
				bitmap = SKBitmap.Decode(stream);
			}
			catch
			{
				continue;
			}

			if (bitmap is null)
				continue;

			lastId = document.AddAsset(bitmap, file.Name);
		}

		if (lastId is null)
		{
			if (files.Count > 0)
				await ConfirmationDialog.ShowMessage(this, "Import Asset", "No file could be loaded as an image.");
			return;
		}

		RefreshRows();
		SelectAsset(lastId);
	}

	/// <summary>Accepts a drag hovering over the dialog while it drags files; the copy effect tells the source the drop will import them.</summary>
	private void OnDragOver(object? sender, DragEventArgs e)
	{
		e.DragEffects = e.DataTransfer.Formats.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;
		e.Handled = true;
	}

	/// <summary>Imports the image files dropped onto the dialog as new assets, the same way the Import button does.</summary>
	private async void OnFileDrop(object? sender, DragEventArgs e)
	{
		e.Handled = true;

		//The dragged items are read before the first await, so the drag's payload cannot be disposed mid-loop.
		var files = new List<IStorageFile>();
		foreach (var item in e.DataTransfer.Items)
		{
			if (item.TryGetFile() is IStorageFile file)
				files.Add(file);
		}

		await ImportFilesAsync(files);
	}

	private void OnDuplicateClick(object? sender, RoutedEventArgs e)
	{
		if (SelectedAssetId is not { } id)
			return;

		var copyId = document.DuplicateAsset(id);
		RefreshRows();
		if (copyId is not null)
			SelectAsset(copyId);
	}

	private async void OnRemoveClick(object? sender, RoutedEventArgs e)
	{
		if (SelectedAssetId is not { } id)
			return;

		if (!document.RemoveAssetTracked(id))
		{
			await ConfirmationDialog.ShowMessage(this, "Remove Asset", "The asset is still used within the document and cannot be removed.");
			return;
		}

		RefreshRows();
	}

	private void PickSelected()
	{
		if (SelectedAssetId is not { } id)
			return;

		pickedAssetId = id;
		Close();
	}
}
