// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using SkiaSharp;
using WhatSchedule.Controls.Dialogs;
using WhatSchedule.Documents;
using WhatSchedule.Elements;

namespace WhatSchedule.Controls.ContextMenus;

/// <summary>The ruler and canvas context menus, including the add-element dialogs they open.</summary>
internal sealed class CanvasMenus
{
	private readonly PreviewCanvas canvas;
	private readonly ContextMenu rulerMenu;
	private readonly ContextMenu canvasMenu;
	private readonly MenuItem bringForwardItem;
	private readonly MenuItem sendBackwardItem;
	private readonly MenuItem replaceImageItem;
	private readonly MenuItem editNineSliceItem;
	private readonly MenuItem lockItem;
	private SKPoint contextMenuPosition;

	public CanvasMenus(PreviewCanvas canvas)
	{
		this.canvas = canvas;

		bringForwardItem = new MenuItem { Header = "Bring Forward" };
		bringForwardItem.Click += (_, _) => ReorderSelected(1);

		sendBackwardItem = new MenuItem { Header = "Send Backward" };
		sendBackwardItem.Click += (_, _) => ReorderSelected(-1);

		replaceImageItem = new MenuItem { Header = "Replace Image..." };
		replaceImageItem.Click += async (_, _) =>
		{
			if (canvas.Selection.SelectedElement is ImageElement image)
				await ReplaceImageAsync(image);
		};

		editNineSliceItem = new MenuItem { Header = "Edit 9-slice..." };
		editNineSliceItem.Click += async (_, _) =>
		{
			if (canvas.Selection.SelectedElement is NineSliceImageElement nineSlice)
				await EditNineSliceAsync(nineSlice);
		};

		lockItem = new MenuItem { Header = "Lock", ToggleType = MenuItemToggleType.CheckBox };
		lockItem.Click += (_, _) =>
		{
			if (canvas.Selection.SelectedElement is { } element && canvas.Document is { } document)
				document.SetLockTracked(element, !element.IsLocked);
		};

		rulerMenu = BuildRulerMenu();
		canvasMenu = BuildCanvasMenu();
	}

	public bool ShowRulerMenu(Point position)
	{
		var horizontal = position.X >= ThemeDefinition.RulerThickness && position.Y < ThemeDefinition.RulerThickness;
		var vertical = position.X < ThemeDefinition.RulerThickness && position.Y >= ThemeDefinition.RulerThickness;
		if (!horizontal && !vertical)
			return false;

		for (var i = 0; i < rulerMenu.Items.Count; i++)
		{
			if (rulerMenu.Items[i] is not MenuItem item)
				continue;
			item.IsChecked = canvas.Rulers.Unit == (RulerRenderer.RulerUnit)i;
		}

		Open(rulerMenu);
		return true;
	}

	public bool ShowCanvasMenu(Point position)
	{
		var document = canvas.Document;
		if (document is not { Width: > 0, Height: > 0 } || canvas.Surface.Bitmap is null)
			return false;

		UpdateLayerMenuItems(document);
		contextMenuPosition = canvas.Viewport.ScreenToDocument(position, canvas.GetImageRect(document));
		Open(canvasMenu);
		return true;
	}

	/// <summary>Enables the layering items when the selected element can actually move in that direction.</summary>
	private void UpdateLayerMenuItems(Document document)
	{
		var selected = canvas.Selection.SelectedElement;
		var elements = selected is not null ? document.SiblingsOf(selected) : null;
		var index = -1;
		for (var i = 0; elements is not null && i < elements.Count; i++)
		{
			if (ReferenceEquals(elements[i], selected))
			{
				index = i;
				break;
			}
		}

		bringForwardItem.IsEnabled = index >= 0 && index < elements!.Count - 1;
		sendBackwardItem.IsEnabled = index > 0;
		replaceImageItem.IsVisible = selected is ImageElement;
		editNineSliceItem.IsVisible = selected is NineSliceImageElement;

		//The lock acts on the selected element, so it is checked to it and disabled without one.
		lockItem.IsChecked = selected is { IsLocked: true };
		lockItem.IsEnabled = selected is not null;
	}

	private void Open(ContextMenu menu)
	{
		//A stupid hack because if you right click and call open, the open will run before the previous closing
		//because of some stupid nonsense Avalonia does in background
		//Don't question - it's a small detail, but makes it feel so much nicer
		if (menu.IsOpen)
		{
			menu.Close();
			Dispatcher.UIThread.Post(() => menu.Open(canvas));
		}
		else
			menu.Open(canvas);
	}

	private ContextMenu BuildRulerMenu()
	{
		var menu = new ContextMenu();

		foreach (var unit in Enum.GetValues<RulerRenderer.RulerUnit>())
		{
			var item = new MenuItem
			{
				Header = unit.ToString(),
				ToggleType = MenuItemToggleType.Radio,
			};
			item.Click += (_, _) =>
			{
				canvas.Rulers.Unit = unit;
				canvas.InvalidateVisual();
			};
			menu.Items.Add(item);
		}

		return menu;
	}

	private ContextMenu BuildCanvasMenu()
	{
		var menu = new ContextMenu();

		var addLabel = new MenuItem { Header = "Add Label..." };
		addLabel.Click += async (_, _) => await AddLabelAsync(contextMenuPosition);

		//The image creation paths sit under one parent so the menu stays short; each opens a dialog.
		var createImage = new MenuItem { Header = "Create image" };

		var addImageAsset = new MenuItem { Header = "Create an image..." };
		addImageAsset.Click += async (_, _) => await AddImageFromAssetAsync(contextMenuPosition);

		var addNineSliceImage = new MenuItem { Header = "Create a 9-slice image..." };
		addNineSliceImage.Click += async (_, _) => await AddNineSliceImageAsync(contextMenuPosition);

		var addTiledImage = new MenuItem { Header = "Create a tiled image..." };
		addTiledImage.Click += async (_, _) => await AddTiledImageAsync(contextMenuPosition);

		createImage.Items.Add(addImageAsset);
		createImage.Items.Add(addNineSliceImage);
		createImage.Items.Add(addTiledImage);

		menu.Items.Add(addLabel);
		menu.Items.Add(createImage);
		menu.Items.Add(replaceImageItem);
		menu.Items.Add(editNineSliceItem);
		menu.Items.Add(new Separator());
		menu.Items.Add(bringForwardItem);
		menu.Items.Add(sendBackwardItem);
		menu.Items.Add(new Separator());
		menu.Items.Add(lockItem);
		return menu;
	}

	/// <summary>Moves the selected element in the layering order by <paramref name="offset"/> steps.</summary>
	private void ReorderSelected(int offset)
	{
		if (canvas.Selection.SelectedElement is { } element && canvas.Document is { } document)
			document.ReorderTracked(element, offset);
	}

	public async Task AddLabelAsync(SKPoint position)
	{
		var document = canvas.Document;
		if (document is null || document.Width <= 0 || document.Height <= 0)
			return;

		if (TopLevel.GetTopLevel(canvas) is not Window window)
			return;

		var text = await TextPromptDialog.ShowDialog(window, "Add Label", "Label text", "", document);
		if (string.IsNullOrWhiteSpace(text))
			return;

		var element = new LabelElement { Text = text.Trim(), Position = position };
		document.Add(element, true);
		canvas.Selection.SelectedElement = element;
		canvas.Focus();
		canvas.InvalidateVisual();
	}

	public async Task AddImageFromAssetAsync(SKPoint position)
	{
		var document = canvas.Document;
		if (document is null || document.Width <= 0 || document.Height <= 0)
			return;

		if (TopLevel.GetTopLevel(canvas) is not Window window)
			return;

		var assetId = await AssetsManagerDialog.PickAssetAsync(window, document);
		if (assetId is null)
			return;

		document.Add(new ImageElement(document, assetId, position), true);
	}

	public async Task AddNineSliceImageAsync(SKPoint position)
	{
		var document = canvas.Document;
		if (document is null || document.Width <= 0 || document.Height <= 0)
			return;

		if (TopLevel.GetTopLevel(canvas) is not Window window)
			return;

		var assetId = await AssetsManagerDialog.PickAssetAsync(window, document);
		if (assetId is null)
			return;

		//The fresh element's margins are all zero, so the editor opens right away to set the slices.
		var element = new NineSliceImageElement(document, assetId, position);
		document.Add(element, true);
		canvas.Selection.SelectedElement = element;
		await EditNineSliceAsync(element);
	}

	public async Task AddTiledImageAsync(SKPoint position)
	{
		var document = canvas.Document;
		if (document is null || document.Width <= 0 || document.Height <= 0)
			return;

		if (TopLevel.GetTopLevel(canvas) is not Window window)
			return;

		var assetId = await AssetsManagerDialog.PickAssetAsync(window, document);
		if (assetId is null)
			return;

		document.Add(new TiledImageElement(document, assetId, position), true);
	}

	public async Task EditNineSliceAsync(NineSliceImageElement element)
	{
		var document = canvas.Document;
		if (document is null || !document.ContainsElement(element))
			return;

		if (TopLevel.GetTopLevel(canvas) is not Window window)
			return;

		await NineSliceEditorDialog.ShowAsync(window, element);
	}

	public async Task ReplaceImageAsync(ImageElement element)
	{
		var document = canvas.Document;
		if (document is null || !document.ContainsElement(element))
			return;

		if (TopLevel.GetTopLevel(canvas) is not Window window)
			return;

		var assetId = await AssetsManagerDialog.PickAssetAsync(window, document);
		if (assetId is null || assetId == element.AssetId)
			return;

		//While this is unlikely to happen in the future, we check whatever we replace image's bitmap with a different size and the component needs to crop it
		BitmapFit fit = element.MeasureBitmapFit(document.Assets[assetId].Bitmap);
		if (fit != BitmapFit.Same && element.UseCroppingOnSizeChange)
		{
			var relation = fit == BitmapFit.Taller ? "taller than" : "wider than";
			var cropped = fit == BitmapFit.Taller ? "from the top and bottom" : "from the left and right sides";
			if (!await ConfirmationDialog.ShowDialog(window, "Replace Image",
				$"The new image is {relation} the image it replaces, so it will be cropped {cropped} to fit the replaced image's box. Replace it anyway?", "Replace"))
				return;
		}

		CanvasElement.ElementState before = element.CaptureState();
		element.RetargetAsset(assetId);
		document.RecordStateChange(element, before, "Replace Image");
		//RecordStateChange only files the undo entry; the redraw happens through Changed, which marks the surface dirty.
		document.RaiseChanged();
		canvas.Focus();
	}
}
