// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using System.Globalization;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using SkiaSharp;
using WhatSchedule.Controls.Dialogs;
using WhatSchedule.Documents;
using WhatSchedule.Utils;

namespace WhatSchedule.TemplateCreator;

public partial class TemplateCreatorDialog : Window
{
	private readonly IStorageProvider? storageProvider;

	/// <summary>The template being configured: the canvas size and the background pick.</summary>
	private TemplateSettings settings = new();

	/// <summary>The scratch document the preview renders and Create hands to the caller; its background
	/// is a canvas-sized composite of the picked image.</summary>
	private Document document = new();

	/// <summary>Whether the document's ownership moved to the caller, so closing must not dispose its assets.</summary>
	private bool handedOver;

	/// <summary>The live controls of the showing section, rebuilt on every visit; null while another step shows.</summary>
	private TextBox? backgroundPath;
	private TextBlock? backgroundInfo;
	private TextBlock? backgroundWarning;
	private Grid? backgroundWarningRow;
	private NumericUpDown? widthInput;
	private NumericUpDown? heightInput;
	private NumericUpDown? tileOffsetXInput;
	private NumericUpDown? tileOffsetYInput;
	private StackPanel? tileOffsetPanel;
	private Border? tintSwatchFill;
	private TextBox? tintBox;

	/// <summary>The background section's texts, kept across visits so a rebuilt section shows the current state.</summary>
	private string backgroundPathText = string.Empty;
	private string backgroundInfoText = string.Empty;
	private string backgroundWarningText = string.Empty;

	/// <summary>The suggested 16:9 canvas sizes, from Full HD up to 4K.</summary>
	private static readonly (int Width, int Height)[] SuggestedResolutions =
	[
		(1920, 1080),
		(2560, 1440),
		(3840, 2160),
	];

	//The XAML loader needs a public parameterless constructor; the dialog itself always opens through ShowAsync.
	public TemplateCreatorDialog() : this(null)
	{
	}

	private TemplateCreatorDialog(IStorageProvider? storageProvider)
	{
		InitializeComponent();
		this.storageProvider = storageProvider;
		//The steps slide like the variable selector's: forward from the right, back from the left.
		StepHost.PageTransition = new PageSlide(TimeSpan.FromMilliseconds(200), PageSlide.SlideAxis.Horizontal);
		Preview.Document = document;
		ShowMenu();
		//The preview shows the black empty canvas at the default resolution from the start.
		ApplySettings();
	}

	/// <summary>Shows the dialog; returns the configured template document, or null when the user cancels.</summary>
	public static async Task<Document?> ShowAsync(Window owner, IStorageProvider storageProvider)
	{
		return await new TemplateCreatorDialog(storageProvider).ShowDialog<Document?>(owner);
	}

	/// <summary>The first step: the fixed 2x2 grid of section buttons.</summary>
	private void ShowMenu(bool backwards = false)
	{
		StepHost.IsTransitionReversed = backwards;
		backgroundPath = null;
		backgroundInfo = null;
		backgroundWarning = null;
		backgroundWarningRow = null;
		widthInput = null;
		heightInput = null;
		tileOffsetXInput = null;
		tileOffsetYInput = null;
		tileOffsetPanel = null;
		tintSwatchFill = null;
		tintBox = null;

		var grid = new UniformGrid
		{
			Columns = 2,
			Rows = 2,
			HorizontalAlignment = HorizontalAlignment.Center,
			Margin = new Thickness(0, 8, 0, 0),
		};
		grid.Children.Add(SectionButton("Document", TemplateSection.Document));
		grid.Children.Add(SectionButton("Background", TemplateSection.Background));
		grid.Children.Add(SectionButton("Layout", TemplateSection.Layout));
		grid.Children.Add(SectionButton("Save/Load", TemplateSection.SaveLoad));

		var panel = new StackPanel { Spacing = 8 };
		panel.Children.Add(new TextBlock { Text = "Pick a section to edit.", Foreground = ThemeDefinition.RulerTick });
		panel.Children.Add(grid);
		StepHost.Content = panel;
	}

	/// <summary>A fixed-size button of the section grid, opening its section when clicked; icons join its content later.</summary>
	private Button SectionButton(string title, TemplateSection section)
	{
		var button = new Button
		{
			Content = title,
			Tag = section,
			Width = 110,
			Height = 70,
			Margin = new Thickness(4),
			FontSize = 12,
			HorizontalContentAlignment = HorizontalAlignment.Center,
			VerticalContentAlignment = VerticalAlignment.Center,
		};
		button.Click += OnSectionClick;
		return button;
	}

	private void OnSectionClick(object? sender, RoutedEventArgs e)
	{
		if (sender is Button { Tag: TemplateSection section })
			ShowSection(section);
	}

	/// <summary>The second step: the picked section's settings, with a back button returning to the grid.</summary>
	private void ShowSection(TemplateSection section)
	{
		StepHost.IsTransitionReversed = false;
		backgroundPath = null;
		backgroundInfo = null;
		backgroundWarning = null;
		backgroundWarningRow = null;
		widthInput = null;
		heightInput = null;
		tileOffsetXInput = null;
		tileOffsetYInput = null;
		tileOffsetPanel = null;
		tintSwatchFill = null;
		tintBox = null;

		var backButton = new Button { Content = "Back" };
		backButton.Click += (_, _) => ShowMenu(backwards: true);

		var header = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 8,
			Margin = new Thickness(0, 0, 0, 8),
			Children =
			{
				backButton,
				new TextBlock
				{
					Text = SectionTitle(section),
					FontWeight = FontWeight.Bold,
					Foreground = ThemeDefinition.RulerLabel,
					VerticalAlignment = VerticalAlignment.Center,
				},
			},
		};

		var panel = new DockPanel { LastChildFill = true };
		DockPanel.SetDock(header, Dock.Top);
		panel.Children.Add(header);
		panel.Children.Add(new ScrollViewer { Content = SectionContent(section) });
		StepHost.Content = panel;
	}

	private static string SectionTitle(TemplateSection section) => section switch
	{
		TemplateSection.Document => "Document",
		TemplateSection.Background => "Background",
		TemplateSection.Layout => "Layout",
		TemplateSection.SaveLoad => "Save/Load",
		_ => throw new ArgumentOutOfRangeException(nameof(section)),
	};

	/// <summary>The settings of one section; the unfinished ones say so until they are filled in.</summary>
	private Control SectionContent(TemplateSection section) => section switch
	{
		TemplateSection.Document => DocumentContent(),
		TemplateSection.Background => BackgroundContent(),
		TemplateSection.SaveLoad => SaveLoadContent(),
		_ => PlaceholderContent(),
	};

	private static TextBlock PlaceholderContent() => new()
	{
		Text = "Nothing here yet.",
		FontSize = 12,
		TextWrapping = TextWrapping.Wrap,
		Foreground = ThemeDefinition.RulerTick,
	};

	/// <summary>The document section: the canvas size in pixels, with the suggested resolutions below it.</summary>
	private StackPanel DocumentContent()
	{
		widthInput = NumberInput(settings.Width, TemplateSettings.MinCanvasSize, TemplateSettings.MaxCanvasSize, OnCanvasSizeChanged);
		heightInput = NumberInput(settings.Height, TemplateSettings.MinCanvasSize, TemplateSettings.MaxCanvasSize, OnCanvasSizeChanged);

		return new StackPanel
		{
			Spacing = 8,
			Children =
			{
				LabelRow("Width", widthInput),
				LabelRow("Height", heightInput),
				ResolutionGroup("Suggested resolutions (16:9):", SuggestedResolutions),
			},
		};
	}

	/// <summary>A labeled grid of resolution buttons, each applying its size when clicked.</summary>
	private StackPanel ResolutionGroup(string label, (int Width, int Height)[] resolutions)
	{
		var grid = new UniformGrid { Columns = 2, Margin = new Thickness(0, 4, 0, 0) };
		foreach (var (width, height) in resolutions)
		{
			var button = new Button { Content = $"{width}×{height}", Margin = new Thickness(2), FontSize = 12 };
			button.Click += (_, _) => SetCanvasSize(width, height);
			grid.Children.Add(button);
		}

		return new StackPanel
		{
			Spacing = 4,
			Children =
			{
				new TextBlock { Text = label, FontSize = 12, Foreground = ThemeDefinition.RulerTick },
				grid,
			},
		};
	}

	/// <summary>A pixel value editor with spin buttons, bounded to the given range; changes run <paramref name="changed"/> live.</summary>
	private static NumericUpDown NumberInput(int value, int minimum, int maximum, EventHandler<NumericUpDownValueChangedEventArgs> changed)
	{
		var input = new NumericUpDown
		{
			FormatString = "0",
			NumberFormat = CultureInfo.InvariantCulture.NumberFormat,
			Minimum = minimum,
			Maximum = maximum,
			Value = value,
			Increment = 1,
			HorizontalAlignment = HorizontalAlignment.Stretch,
		};
		input.ValueChanged += changed;
		return input;
	}

	private static Grid LabelRow(string label, Control input)
	{
		var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
		row.Children.Add(new TextBlock
		{
			Text = label,
			Foreground = ThemeDefinition.RulerLabel,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(0, 0, 8, 0),
		});
		Grid.SetColumn(input, 1);
		row.Children.Add(input);
		return row;
	}

	private void OnCanvasSizeChanged(object? sender, NumericUpDownValueChangedEventArgs e)
	{
		if (widthInput?.Value is not { } width || heightInput?.Value is not { } height)
			return;

		settings.Width = (int)Math.Round(width);
		settings.Height = (int)Math.Round(height);
		ApplySettings();
	}

	/// <summary>Applies a suggested resolution. The inputs' change handler applies it as well; the explicit
	/// call covers the case where the canvas already had the suggested size.</summary>
	private void SetCanvasSize(int width, int height)
	{
		settings.Width = width;
		settings.Height = height;
		if (widthInput is not null)
			widthInput.Value = width;
		if (heightInput is not null)
			heightInput.Value = height;
		ApplySettings();
	}

	/// <summary>Rebuilds the scratch document's background from the settings: a canvas-sized composite of the
	/// picked image, or the black empty canvas while none is picked. The replaced bitmap is disposed.
	/// Create stays disabled until an image is actually picked. The background warning follows the pick
	/// against the canvas size.</summary>
	private void ApplySettings()
	{
		var previousId = document.BackgroundAssetId;
		document.SetBackgroundAsset(settings.BuildBackground(), "Background");
		CreateButton.IsEnabled = settings.Background is not null;

		if (previousId is not null && document.Assets.TryGetValue(previousId, out var previous) && document.RemoveAsset(previousId))
			previous.Bitmap.Dispose();

		UpdateBackgroundWarning();
	}

	/// <summary>The background section: the image composited onto the canvas.</summary>
	private StackPanel BackgroundContent()
	{
		backgroundPath = new TextBox
		{
			IsReadOnly = true,
			PlaceholderText = "No image selected",
			Text = backgroundPathText,
			VerticalAlignment = VerticalAlignment.Center,
		};
		backgroundInfo = new TextBlock
		{
			FontSize = 12,
			TextWrapping = TextWrapping.Wrap,
			Foreground = ThemeDefinition.RulerTick,
			Text = backgroundInfoText,
		};

		var browseButton = new Button
		{
			Content = "Browse...",
			Margin = new Thickness(8, 0, 0, 0),
			VerticalAlignment = VerticalAlignment.Center,
		};
		browseButton.Click += OnBrowseClick;

		var pathRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
		pathRow.Children.Add(backgroundPath);
		Grid.SetColumn(browseButton, 1);
		pathRow.Children.Add(browseButton);

		//The combo's items follow the enum's order, so the selected index is the mode.
		var scaleCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
		scaleCombo.Items.Add(new ComboBoxItem { Content = "Stretch" });
		scaleCombo.Items.Add(new ComboBoxItem { Content = "Fit" });
		scaleCombo.Items.Add(new ComboBoxItem { Content = "Tile" });
		scaleCombo.SelectedIndex = (int)settings.ScaleMode;
		scaleCombo.SelectionChanged += OnScaleModeChanged;

		//The offset applies to tiling alone, so its rows show only while tile is the mode.
		tileOffsetXInput = NumberInput(settings.TileOffsetX, -TemplateSettings.MaxCanvasSize, TemplateSettings.MaxCanvasSize, OnTileOffsetChanged);
		tileOffsetYInput = NumberInput(settings.TileOffsetY, -TemplateSettings.MaxCanvasSize, TemplateSettings.MaxCanvasSize, OnTileOffsetChanged);
		tileOffsetPanel = new StackPanel
		{
			Spacing = 8,
			IsVisible = settings.ScaleMode == BackgroundScaleMode.Tile,
			Children =
			{
				LabelRow("Offset X:", tileOffsetXInput),
				LabelRow("Offset Y:", tileOffsetYInput),
			},
		};

		//The tint row mirrors the inspector's color editor: a swatch opening the picker and a hex box.
		tintSwatchFill = new Border
		{
			CornerRadius = new CornerRadius(3),
			BorderBrush = ThemeDefinition.Border,
			BorderThickness = new Thickness(1),
		};
		var tintSwatch = new Button
		{
			Width = 18,
			Height = 18,
			Padding = new Thickness(0),
			Content = tintSwatchFill,
			Cursor = new Cursor(StandardCursorType.Hand),
			VerticalAlignment = VerticalAlignment.Center,
		};
		tintSwatch.Click += OnTintSwatchClick;

		tintBox = new TextBox
		{
			Margin = new Thickness(6, 2, 0, 2),
			VerticalAlignment = VerticalAlignment.Center,
		};
		tintBox.KeyDown += OnTintBoxKeyDown;
		tintBox.LostFocus += OnTintBoxLostFocus;

		var tintEditor = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
		tintEditor.Children.Add(tintSwatch);
		Grid.SetColumn(tintBox, 1);
		tintEditor.Children.Add(tintBox);
		RefreshTintControls();

		backgroundWarningRow = WarningRow();
		var effectsPanel = EffectsPanel();
		return new StackPanel
		{
			Spacing = 8,
			Children =
			{
				new TextBlock
				{
					Text = "The background image is composited onto the canvas size set in the document section.",
					FontSize = 12,
					TextWrapping = TextWrapping.Wrap,
					Foreground = ThemeDefinition.RulerTick,
				},
				pathRow,
				LabelRow("Scaling:", scaleCombo),
				tileOffsetPanel,
				LabelRow("Tint:", tintEditor),
				backgroundInfo,
				backgroundWarningRow,
				effectsPanel,
			},
		};
	}

	/// <summary>The effects group of the background section: one toggle per loadable preset, hidden entirely
	/// while no preset assets are provided.</summary>
	private StackPanel EffectsPanel()
	{
		var toggles = new StackPanel { Spacing = 4 };
		foreach (var preset in TemplateEffects.Presets)
		{
			if (TemplateEffects.GetBitmap(preset) is null)
				continue;

			var toggle = new CheckBox
			{
				Content = preset.Name,
				IsChecked = settings.EnabledEffectIds.Contains(preset.Id),
			};
			toggle.IsCheckedChanged += (_, _) => OnEffectToggled(preset.Id, toggle.IsChecked == true);
			toggles.Children.Add(toggle);
		}

		var panel = new StackPanel { Spacing = 4 };
		if (toggles.Children.Count > 0)
		{
			panel.Children.Add(new TextBlock
			{
				Text = "Effects:",
				FontSize = 12,
				Foreground = ThemeDefinition.RulerTick,
				Margin = new Thickness(0, 4, 0, 0),
			});
			panel.Children.Add(toggles);
		}
		return panel;
	}

	private void OnEffectToggled(string presetId, bool enabled)
	{
		if (enabled)
			settings.EnabledEffectIds.Add(presetId);
		else
			settings.EnabledEffectIds.Remove(presetId);
		ApplySettings();
	}

	/// <summary>The warning row of the background section: the icon and the message, hidden while the pick
	/// matches the canvas. The icon loads from the assets once provided; until then the row is text alone.</summary>
	private Grid WarningRow()
	{
		var row = new Grid
		{
			ColumnDefinitions = new ColumnDefinitions("Auto,*"),
			IsVisible = backgroundWarningText.Length > 0,
		};

		if (WarningIcon() is { } icon)
			row.Children.Add(icon);

		backgroundWarning = new TextBlock
		{
			Text = backgroundWarningText,
			FontSize = 12,
			TextWrapping = TextWrapping.Wrap,
			Foreground = ThemeDefinition.Warning,
			VerticalAlignment = VerticalAlignment.Center,
		};
		Grid.SetColumn(backgroundWarning, 1);
		row.Children.Add(backgroundWarning);
		return row;
	}

	/// <summary>The warning icon, loaded from the assets once the file is provided; null until then.</summary>
	private static Image? WarningIcon()
	{
		try
		{
			using var stream = AssetLoader.Open(new Uri("avares://WhatSchedule/Assets/Icons/warning.png"));
			return new Image
			{
				Source = new Bitmap(stream),
				Width = 16,
				Height = 16,
				VerticalAlignment = VerticalAlignment.Top,
				Margin = new Thickness(0, 2, 6, 0),
			};
		}
		catch (Exception)
		{
			//The icon asset is not registered yet; the warning shows as text alone until it is.
			return null;
		}
	}

	/// <summary>The Save/Load section: persisting the template being edited as a .wtemplate file.</summary>
	private StackPanel SaveLoadContent()
	{
		var panel = new StackPanel { Spacing = 8 };
		Choice(panel, "Save template...", "Writes the template to a .wtemplate file", OnSaveClick);
		Choice(panel, "Load template...", "Replaces the template with a saved .wtemplate file", OnLoadClick);
		return panel;
	}

	/// <summary>A full-width button with a title and a dim hint below it, running <paramref name="pick"/> when clicked.</summary>
	private static void Choice(StackPanel panel, string title, string hint, EventHandler<RoutedEventArgs> pick)
	{
		var button = new Button
		{
			Content = new StackPanel
			{
				Spacing = 2,
				Children =
				{
					new TextBlock { Text = title, Foreground = ThemeDefinition.RulerLabel },
					new TextBlock { Text = hint, Foreground = ThemeDefinition.RulerTick, FontSize = 11 },
				},
			},
			HorizontalAlignment = HorizontalAlignment.Stretch,
			HorizontalContentAlignment = HorizontalAlignment.Left,
			Padding = new Thickness(10, 6),
		};
		button.Click += pick;
		panel.Children.Add(button);
	}

	private void OnScaleModeChanged(object? sender, SelectionChangedEventArgs e)
	{
		if (sender is not ComboBox { SelectedIndex: >= 0 } combo)
			return;

		settings.ScaleMode = (BackgroundScaleMode)combo.SelectedIndex;
		if (tileOffsetPanel is not null)
			tileOffsetPanel.IsVisible = settings.ScaleMode == BackgroundScaleMode.Tile;
		ApplySettings();
	}

	private void OnTileOffsetChanged(object? sender, NumericUpDownValueChangedEventArgs e)
	{
		if (tileOffsetXInput?.Value is not { } x || tileOffsetYInput?.Value is not { } y)
			return;

		settings.TileOffsetX = (int)Math.Round(x);
		settings.TileOffsetY = (int)Math.Round(y);
		ApplySettings();
	}

	/// <summary>Shows the current tint in the background section's live controls, when the section is showing.</summary>
	private void RefreshTintControls()
	{
		if (tintSwatchFill is null || tintBox is null)
			return;

		var color = settings.TintColor;
		tintBox.Text = "#" + ColorHex.ToHex(color);
		tintSwatchFill.Background = new ImmutableSolidColorBrush(Color.FromArgb(color.Alpha, color.Red, color.Green, color.Blue));
	}

	private async void OnTintSwatchClick(object? sender, RoutedEventArgs e)
	{
		//While untinted the picker starts from opaque white, the neutral multiply, so a picked hue shows
		//at full strength; the sample action has no canvas to sample here, so only OK commits.
		var previous = settings.TintColor;
		var initial = previous.Alpha > 0 ? previous : SKColors.White;
		var (outcome, picked) = await ColorPickerDialog.ShowDialog(this, initial, ApplyTintLive);
		//The live preview moved the tint while picking; a close without OK restores the previous one.
		settings.TintColor = outcome == ColorPickOutcome.Picked ? picked : previous;
		ApplySettings();
		RefreshTintControls();
	}

	/// <summary>Applies the picker's color as it changes, so the preview follows the edit live.</summary>
	private void ApplyTintLive(SKColor color)
	{
		settings.TintColor = color;
		ApplySettings();
		RefreshTintControls();
	}

	/// <summary>Commits the hex box's color when it parses; an unparseable text reverts to the current tint.</summary>
	private void CommitTintBox()
	{
		if (tintBox is null)
			return;

		if (ColorHex.TryParse(tintBox.Text, out var color))
		{
			settings.TintColor = color;
			ApplySettings();
		}
		RefreshTintControls();
	}

	private void OnTintBoxKeyDown(object? sender, KeyEventArgs e)
	{
		if (e.Key != Key.Enter)
			return;

		CommitTintBox();
		e.Handled = true;
	}

	private void OnTintBoxLostFocus(object? sender, RoutedEventArgs e) => CommitTintBox();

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

		//The original pick stays in the settings; the document carries a canvas-sized composite of it.
		settings.Background?.Dispose();
		settings.Background = bitmap;
		ApplySettings();
		SetBackgroundTexts(files[0].Path.LocalPath, $"{bitmap.Width} × {bitmap.Height} pixels");
	}

	/// <summary>Remembers the background section's texts and updates its live controls when the section is showing.</summary>
	private void SetBackgroundTexts(string path, string info)
	{
		backgroundPathText = path;
		backgroundInfoText = info;
		if (backgroundPath is not null)
			backgroundPath.Text = path;
		if (backgroundInfo is not null)
			backgroundInfo.Text = info;
	}

	/// <summary>Recomputes the background warning from the pick and the canvas size, and updates the live
	/// row when the background section is showing.</summary>
	private void UpdateBackgroundWarning()
	{
		backgroundWarningText = settings.BackgroundWarning() ?? string.Empty;
		if (backgroundWarningRow is null)
			return;

		backgroundWarningRow.IsVisible = backgroundWarningText.Length > 0;
		if (backgroundWarning is not null)
			backgroundWarning.Text = backgroundWarningText;
	}

	private async void OnSaveClick(object? sender, RoutedEventArgs e)
	{
		if (storageProvider is null)
			return;

		var file = await storageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
		{
			Title = "Save template",
			SuggestedFileName = "template",
			DefaultExtension = "wtemplate",
			FileTypeChoices = [new FilePickerFileType("WHAT Schedule template") { Patterns = ["*.wtemplate"] }],
		});
		if (file is null)
			return;

		await using var stream = await file.OpenWriteAsync();
		TemplateSerializer.Save(settings, stream);
	}

	private async void OnLoadClick(object? sender, RoutedEventArgs e)
	{
		if (storageProvider is null)
			return;

		var files = await storageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
		{
			Title = "Load template",
			AllowMultiple = false,
			FileTypeFilter = [new FilePickerFileType("WHAT Schedule template") { Patterns = ["*.wtemplate"] }],
		});
		if (files.Count != 1)
			return;

		try
		{
			await using var stream = await files[0].OpenReadAsync();
			ReplaceTemplate(TemplateSerializer.Load(stream), files[0].Path.LocalPath);
		}
		catch (Exception ex)
		{
			await ConfirmationDialog.ShowMessage(this, "Error", "The file could not be loaded: " + ex.Message);
		}
	}

	/// <summary>Replaces the template being edited with a loaded one; the previous template's bitmaps must not leak.</summary>
	private void ReplaceTemplate(TemplateSettings loaded, string path)
	{
		foreach (var asset in document.Assets.Values)
			asset.Bitmap.Dispose();
		settings.Background?.Dispose();

		settings = loaded;
		document = new Document();
		Preview.Document = document;
		ApplySettings();

		SetBackgroundTexts(path, settings.Background is { } background ? $"{background.Width} × {background.Height} pixels" : string.Empty);
		if (widthInput is not null)
			widthInput.Value = settings.Width;
		if (heightInput is not null)
			heightInput.Value = settings.Height;
		RefreshTintControls();
	}

	private async void OnCreateClick(object? sender, RoutedEventArgs e)
	{
		if (settings.Background is null)
			return;

		//Applying replaces the main window's document and ends the creator session, so ask first and
		//remind the user that only a saved .wtemplate file keeps the template editable later.
		var apply = await ConfirmationDialog.ShowDialog(this, "Template creator",
			"Apply this template? This replaces the current document. Save the template first if you want to edit it further.",
			"Apply", "Cancel");
		if (!apply)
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
		//The original pick never leaves the dialog; the document's bitmaps only when nobody took ownership of it.
		settings.Background?.Dispose();
		if (!handedOver)
			foreach (var asset in document.Assets.Values)
				asset.Bitmap.Dispose();
	}
}
