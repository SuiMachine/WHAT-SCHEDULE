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

	/// <summary>The shared size group tying the palette rows' label columns to one width.</summary>
	private const string PaletteLabelGroup = "PaletteLabel";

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

	/// <summary>Refreshes of the showing section's color editors, re-run when a template loads.</summary>
	private readonly List<Action> liveColorRefreshes = new();

	/// <summary>The source image sampled for palette colors; a session tool, never saved in the template.</summary>
	private SKBitmap? sourceImage;

	/// <summary>The source image row's live path box, null while another step shows.</summary>
	private TextBox? sourcePath;

	/// <summary>The source image's path, kept across visits so a rebuilt section shows it.</summary>
	private string sourcePathText = string.Empty;

	/// <summary>The source image's PNG bytes, precached when leaving the document section so the sampler opens instantly.</summary>
	private byte[]? sourceImagePng;

	/// <summary>The running precache of the source image's PNG bytes, when one is in flight.</summary>
	private Task<byte[]>? sourceImagePrep;

	/// <summary>Incremented on every source image re-pick, so a stale precache is never cached.</summary>
	private int sourceImageVersion;

	/// <summary>The section currently showing, null on the menu step.</summary>
	private TemplateSection? currentSection;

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
		LeaveDocumentSection();
		currentSection = null;
		ToMenuButton.IsVisible = false;
		backgroundPath = null;
		backgroundInfo = null;
		backgroundWarning = null;
		backgroundWarningRow = null;
		widthInput = null;
		heightInput = null;
		tileOffsetXInput = null;
		tileOffsetYInput = null;
		tileOffsetPanel = null;
		liveColorRefreshes.Clear();
		sourcePath = null;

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
	private void ShowSection(TemplateSection section, bool backwards = false)
	{
		StepHost.IsTransitionReversed = backwards;
		if (section != TemplateSection.Document)
			LeaveDocumentSection();
		currentSection = section;
		ToMenuButton.IsVisible = true;
		backgroundPath = null;
		backgroundInfo = null;
		backgroundWarning = null;
		backgroundWarningRow = null;
		widthInput = null;
		heightInput = null;
		tileOffsetXInput = null;
		tileOffsetYInput = null;
		tileOffsetPanel = null;
		liveColorRefreshes.Clear();
		sourcePath = null;

		//Back walks to the previous section; on the first one there is none, so it grays out.
		var backButton = new Button { Content = "Back" };
		if (PreviousSection(section) is { } previous)
			backButton.Click += (_, _) => ShowSection(previous, backwards: true);
		else
			backButton.IsEnabled = false;

		//Next walks to the next section; on the last one there is none, so it grays out.
		var nextButton = new Button { Content = "Next" };
		if (NextSection(section) is { } next)
			nextButton.Click += (_, _) => ShowSection(next);
		else
			nextButton.IsEnabled = false;

		var title = new TextBlock
		{
			Text = SectionTitle(section),
			FontWeight = FontWeight.Bold,
			Foreground = ThemeDefinition.RulerLabel,
			VerticalAlignment = VerticalAlignment.Center,
			Margin = new Thickness(8, 0, 0, 0),
		};

		//Back sits at the upper left, Next at the upper right, the title between them.
		var header = new Grid
		{
			ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
			Margin = new Thickness(0, 0, 0, 8),
		};
		header.Children.Add(backButton);
		Grid.SetColumn(title, 1);
		header.Children.Add(title);
		Grid.SetColumn(nextButton, 2);
		header.Children.Add(nextButton);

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

	/// <summary>The section after the given one in the grid's order, or null after the last.</summary>
	private static TemplateSection? NextSection(TemplateSection section) => section switch
	{
		TemplateSection.Document => TemplateSection.Background,
		TemplateSection.Background => TemplateSection.Layout,
		TemplateSection.Layout => TemplateSection.SaveLoad,
		_ => null,
	};

	/// <summary>The section before the given one in the grid's order, or null before the first.</summary>
	private static TemplateSection? PreviousSection(TemplateSection section) => section switch
	{
		TemplateSection.Background => TemplateSection.Document,
		TemplateSection.Layout => TemplateSection.Background,
		TemplateSection.SaveLoad => TemplateSection.Layout,
		_ => null,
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

	/// <summary>The document section: the canvas size in pixels, the suggested resolutions and the color palette.</summary>
	private StackPanel DocumentContent()
	{
		widthInput = NumberInput(settings.Width, TemplateSettings.MinCanvasSize, TemplateSettings.MaxCanvasSize, OnCanvasSizeChanged);
		heightInput = NumberInput(settings.Height, TemplateSettings.MinCanvasSize, TemplateSettings.MaxCanvasSize, OnCanvasSizeChanged);

		var content = new StackPanel
		{
			Spacing = 8,
			Children =
			{
				LabelRow("Width", widthInput),
				LabelRow("Height", heightInput),
				ResolutionGroup("Suggested resolutions (16:9):", SuggestedResolutions),
				new TextBlock
				{
					Text = "Source image:",
					FontSize = 12,
					Foreground = ThemeDefinition.RulerTick,
					Margin = new Thickness(0, 4, 0, 0),
				},
				SourceImageRow(),
				new TextBlock
				{
					Text = "Only used to sample palette colors from; it is not saved in the template and not used as a background. Click the path to view the image.",
					FontSize = 12,
					TextWrapping = TextWrapping.Wrap,
					Foreground = ThemeDefinition.RulerTick,
				},
				new TextBlock
				{
					Text = "Palette:",
					FontSize = 12,
					Foreground = ThemeDefinition.RulerTick,
					Margin = new Thickness(0, 4, 0, 0),
				},
				LabelRow("Dominant:", ColorEditor(() => settings.DominantColor, color => settings.DominantColor = color), PaletteLabelGroup),
				LabelRow("Secondary:", ColorEditor(() => settings.SecondaryColor, color => settings.SecondaryColor = color), PaletteLabelGroup),
				LabelRow("Accent:", ColorEditor(() => settings.AccentColor, color => settings.AccentColor = color), PaletteLabelGroup),
				LabelRow("Text:", ColorEditor(() => settings.TextColor, color => settings.TextColor = color), PaletteLabelGroup),
				new TextBlock
				{
					Text = "The dominant color tints the background image; the others are stored for the behavior that will use them later.",
					FontSize = 12,
					TextWrapping = TextWrapping.Wrap,
					Foreground = ThemeDefinition.RulerTick,
				},
			},
		};
		//The palette rows share their label column width, so the color editors line up in one column.
		Grid.SetIsSharedSizeScope(content, true);
		return content;
	}

	/// <summary>The source image row: the picked file's path (clicking it displays the image) and a browse button.</summary>
	private Grid SourceImageRow()
	{
		sourcePath = new TextBox
		{
			IsReadOnly = true,
			PlaceholderText = "No image selected",
			Text = sourcePathText,
			VerticalAlignment = VerticalAlignment.Center,
			Cursor = new Cursor(sourceImage is null ? StandardCursorType.Arrow : StandardCursorType.Hand),
		};
		sourcePath.PointerPressed += OnSourcePathPressed;

		var browseButton = new Button
		{
			Content = "Browse...",
			Margin = new Thickness(8, 0, 0, 0),
			VerticalAlignment = VerticalAlignment.Center,
		};
		browseButton.Click += OnBrowseSourceClick;

		var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
		row.Children.Add(sourcePath);
		Grid.SetColumn(browseButton, 1);
		row.Children.Add(browseButton);
		return row;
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

	/// <summary>A label and an input in a two-column grid. When <paramref name="labelSizeGroup"/> is given,
	/// the label column shares its width with every other row using the same group, so the inputs line up.</summary>
	private static Grid LabelRow(string label, Control input, string? labelSizeGroup = null)
	{
		var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
		if (labelSizeGroup is not null)
			row.ColumnDefinitions[0].SharedSizeGroup = labelSizeGroup;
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
				LabelRow("Tint:", ColorEditor(() => settings.DominantColor, color => settings.DominantColor = color)),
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

	/// <summary>The color sampling icon, loaded from the assets once a human-provided file is registered;
	/// null until then, which keeps the sampling button hidden.</summary>
	private static Image? SampleIcon()
	{
		try
		{
			using var stream = AssetLoader.Open(new Uri("avares://WhatSchedule/Assets/Icons/sample.png"));
			return new Image
			{
				Source = new Bitmap(stream),
				Width = 16,
				Height = 16,
				VerticalAlignment = VerticalAlignment.Center,
			};
		}
		catch (Exception)
		{
			//The icon asset is not registered yet; the sampling button stays hidden until it is.
			return null;
		}
	}

	/// <summary>The Save/Load section: persisting the template being edited as a .wtemplate file.</summary>
	private StackPanel SaveLoadContent()
	{
		var panel = new StackPanel { Spacing = 8 };
		Choice(panel, "Save template...", "Saves the the template to a .wtemplate file", OnSaveClick);
		Choice(panel, "Load template...", "Loads the template from a .wtemplate file. This will override the current template.", OnLoadClick);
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

	/// <summary>A color editor: a button jumping straight to sampling from the source image (hidden until its
	/// icon asset is provided), a swatch opening the picker with a live preview while it is open, and a hex
	/// box committing on Enter or focus loss. Reads and writes the color through <paramref name="get"/> and
	/// <paramref name="set"/>; the editor re-reads it when a template loads.</summary>
	private Grid ColorEditor(Func<SKColor> get, Action<SKColor> set)
	{
		var swatchFill = new Border
		{
			CornerRadius = new CornerRadius(3),
			BorderBrush = ThemeDefinition.Border,
			BorderThickness = new Thickness(1),
		};
		var swatch = new Button
		{
			Width = 18,
			Height = 18,
			Padding = new Thickness(0),
			Content = swatchFill,
			Cursor = new Cursor(StandardCursorType.Hand),
			VerticalAlignment = VerticalAlignment.Center,
		};
		//Straight to the source image sampler, without the picker in between; hidden until the icon asset exists.
		var sampleIcon = SampleIcon();
		var sampleButton = new Button
		{
			Width = 18,
			Height = 18,
			Padding = new Thickness(0),
			Margin = new Thickness(0, 0, 6, 0),
			Content = sampleIcon,
			IsVisible = sampleIcon is not null,
			Cursor = new Cursor(StandardCursorType.Hand),
			VerticalAlignment = VerticalAlignment.Center,
		};
		ToolTip.SetTip(sampleButton, "Sample a color from the source image");
		var box = new TextBox
		{
			Margin = new Thickness(6, 2, 0, 2),
			VerticalAlignment = VerticalAlignment.Center,
		};

		void Refresh()
		{
			var color = get();
			box.Text = "#" + ColorHex.ToHex(color);
			swatchFill.Background = new ImmutableSolidColorBrush(Color.FromArgb(color.Alpha, color.Red, color.Green, color.Blue));
		}

		void Apply(SKColor color)
		{
			set(color);
			ApplySettings();
			Refresh();
		}

		void Commit()
		{
			//An unparseable text reverts to the current color.
			if (ColorHex.TryParse(box.Text, out var color))
				Apply(color);
			else
				Refresh();
		}

		swatch.Click += async (_, _) =>
		{
			var previous = get();
			//While unset the picker starts from opaque white, the neutral multiply, so a picked hue shows at full strength.
			var current = previous.Alpha > 0 ? previous : SKColors.White;
			while (true)
			{
				var (outcome, picked) = await ColorPickerDialog.ShowDialog(this, current, Apply);
				if (outcome == ColorPickOutcome.Sample)
				{
					if (sourceImage is null)
					{
						await ConfirmNoSourceImageAsync();
						Apply(previous);
						return;
					}

					//Sampling reopens the picker with the clicked color; closing the sampler keeps the current one.
					if (await ShowSourceImageAsync(sourceImage, sampleOnClick: true) is { } sampled)
					{
						current = sampled;
						Apply(sampled);
					}
					continue;
				}

				//The live preview moved the color while picking; a close without OK restores the previous one.
				Apply(outcome == ColorPickOutcome.Picked ? picked : previous);
				return;
			}
		};

		sampleButton.Click += async (_, _) =>
		{
			if (sourceImage is null)
			{
				await ConfirmNoSourceImageAsync();
				return;
			}

			//Closing the sampler without a click changes nothing.
			if (await ShowSourceImageAsync(sourceImage, sampleOnClick: true) is { } sampled)
				Apply(sampled);
		};

		box.KeyDown += (_, e) =>
		{
			if (e.Key != Key.Enter)
				return;

			Commit();
			e.Handled = true;
		};
		box.LostFocus += (_, _) => Commit();

		var editor = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*") };
		editor.Children.Add(sampleButton);
		Grid.SetColumn(swatch, 1);
		editor.Children.Add(swatch);
		Grid.SetColumn(box, 2);
		editor.Children.Add(box);

		liveColorRefreshes.Add(Refresh);
		Refresh();
		return editor;
	}

	/// <summary>The message shown when sampling is attempted before a source image is loaded.</summary>
	private Task ConfirmNoSourceImageAsync() =>
		ConfirmationDialog.ShowMessage(this, "Template creator", "Load a source image in the document section to sample colors from it.");

	/// <summary>Starts precaching the source image's PNG bytes in the background when leaving the document
	/// section, where the image is picked, so the sampling window opens without a wait later.</summary>
	private void LeaveDocumentSection()
	{
		if (currentSection != TemplateSection.Document || sourceImage is null || sourceImagePng is not null || sourceImagePrep is not null)
			return;

		sourceImagePrep = EncodeSourceImageAsync(sourceImage);
	}

	/// <summary>Encodes a pixel copy of the image on a background thread, so the encode never touches a
	/// bitmap the UI might replace or dispose while it runs.</summary>
	private static Task<byte[]> EncodeSourceImageAsync(SKBitmap bitmap)
	{
		var copy = new SKBitmap(bitmap.Width, bitmap.Height);
		bitmap.CopyTo(copy);
		return Task.Run(() =>
		{
			try
			{
				return ColorSampleDialog.EncodePng(copy);
			}
			finally
			{
				copy.Dispose();
			}
		});
	}

	/// <summary>Opens the source image window, preparing the image behind a loading screen when the
	/// precache has not finished; returns the sampled color, or null when viewing or aborted.</summary>
	private async Task<SKColor?> ShowSourceImageAsync(SKBitmap bitmap, bool sampleOnClick)
	{
		if (sourceImagePng is null)
		{
			var version = sourceImageVersion;
			var prep = sourceImagePrep ??= EncodeSourceImageAsync(bitmap);

			Window? loading = null;
			if (!prep.IsCompleted)
			{
				loading = CreateLoadingWindow();
				loading.Show(this);
			}

			var png = await prep;
			loading?.Close();

			//Re-picked while preparing: the bytes are stale, so abort instead of showing the old image.
			if (version != sourceImageVersion)
				return null;

			sourceImagePng = png;
			sourceImagePrep = null;
		}

		return await ColorSampleDialog.ShowAsync(this, bitmap, sampleOnClick, sourceImagePng);
	}

	/// <summary>A small owned window shown while the source image prepares.</summary>
	private static Window CreateLoadingWindow()
	{
		return new Window
		{
			Title = "Template creator",
			Content = new TextBlock { Text = "Preparing image...", Margin = new Thickness(24), FontSize = 12 },
			SizeToContent = SizeToContent.WidthAndHeight,
			CanResize = false,
			ShowInTaskbar = false,
			WindowStartupLocation = WindowStartupLocation.CenterOwner,
			Background = ThemeDefinition.Background,
		};
	}

	/// <summary>Clicking the source image's path displays the image, when one is defined.</summary>
	private async void OnSourcePathPressed(object? sender, PointerPressedEventArgs e)
	{
		if (sourceImage is null)
		{
			await ConfirmationDialog.ShowMessage(this, "Template creator", "Load a source image first to view it and sample colors from it.");
			return;
		}

		//View mode only: the click result is ignored, sampling happens from the color editors.
		await ShowSourceImageAsync(sourceImage, sampleOnClick: false);
	}

	private async void OnBrowseSourceClick(object? sender, RoutedEventArgs e)
	{
		if (storageProvider is null)
			return;

		var files = await storageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
		{
			Title = "Open source image",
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

		//The source image stays in the dialog alone: never saved in the template, never used as a background.
		//A re-pick invalidates any precache; a stale in-flight encode is discarded by its version check.
		sourceImageVersion++;
		sourceImagePng = null;
		sourceImagePrep = null;
		sourceImage?.Dispose();
		sourceImage = bitmap;
		sourcePathText = files[0].Path.LocalPath;
		if (sourcePath is not null)
		{
			sourcePath.Text = sourcePathText;
			sourcePath.Cursor = new Cursor(StandardCursorType.Hand);
		}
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
		foreach (var refresh in liveColorRefreshes)
			refresh();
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

	private void OnToMenuClick(object? sender, RoutedEventArgs e) => ShowMenu(backwards: true);

	private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(null);

	protected override void OnClosing(WindowClosingEventArgs e)
	{
		base.OnClosing(e);
		Preview.Dispose();
		//The original picks never leave the dialog; the document's bitmaps only when nobody took ownership of it.
		settings.Background?.Dispose();
		sourceImage?.Dispose();
		if (!handedOver)
		{
			foreach (var asset in document.Assets.Values)
				asset.Bitmap.Dispose();
		}
	}
}
