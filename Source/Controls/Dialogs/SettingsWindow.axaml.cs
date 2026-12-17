// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using WhatSchedule.Shortcuts;

namespace WhatSchedule.Controls.Dialogs
{
	public partial class SettingsWindow : Window
	{
		private readonly KeyBinds binds;
		private readonly KeyBinds original;
		private readonly Dictionary<KeyBind.KeyAction, TextBlock> bindTexts = [];
		private readonly Dictionary<KeyBind.KeyAction, Button> rebindButtons = [];
		private KeyBind.KeyAction? capturing;
		private bool applied;

		//The XAML loader needs a public parameterless constructor; the dialog itself always opens through ShowAsync.
		public SettingsWindow() : this(new KeyBinds())
		{
		}

		internal SettingsWindow(KeyBinds binds)
		{
			InitializeComponent();
			this.binds = binds;
			original = binds.Copy();
			BuildRows();
			//Tunnelling takes the pressed keys before a focused button could click itself with them.
			AddHandler(KeyDownEvent, OnCaptureKeyDown, RoutingStrategies.Tunnel);
		}

		internal static async Task ShowAsync(Window owner, KeyBinds binds)
		{
			await new SettingsWindow(binds).ShowDialog<object?>(owner);
		}

		private static string Label(KeyBind.KeyAction action) => action switch
		{
			KeyBind.KeyAction.Selection => "Selection tool",
			KeyBind.KeyAction.Anchor => "Anchor tool",
			KeyBind.KeyAction.Undo => "Undo",
			KeyBind.KeyAction.Redo => "Redo",
			_ => action.ToString(),
		};

		private void BuildRows()
		{
			ShortcutRows.Children.Clear();
			bindTexts.Clear();
			rebindButtons.Clear();

			foreach (var action in Enum.GetValues<KeyBind.KeyAction>())
			{
				var name = new TextBlock
				{
					Text = Label(action),
					VerticalAlignment = VerticalAlignment.Center,
					Foreground = ThemeDefinition.RulerLabel,
				};
				var bindText = new TextBlock
				{
					Margin = new Thickness(0, 0, 12, 0),
					VerticalAlignment = VerticalAlignment.Center,
					Foreground = ThemeDefinition.Selection,
				};
				var rebind = new Button
				{
					Content = "Rebind",
					Classes = { "rebind" },
					VerticalAlignment = VerticalAlignment.Center,
				};
				rebind.Click += (_, _) => Capture(action);

				var row = new Grid
				{
					ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"),
					Margin = new Thickness(8, 4),
				};
				row.Children.Add(name);
				Grid.SetColumn(bindText, 1);
				row.Children.Add(bindText);
				Grid.SetColumn(rebind, 2);
				row.Children.Add(rebind);

				ShortcutRows.Children.Add(new Border
				{
					BorderBrush = ThemeDefinition.Border,
					BorderThickness = new Thickness(0, 0, 0, 1),
					Child = row,
				});

				bindTexts[action] = bindText;
				rebindButtons[action] = rebind;
			}

			RefreshRows();
		}

		private void Capture(KeyBind.KeyAction action)
		{
			capturing = action;
			RefreshRows();
		}

		private void RefreshRows()
		{
			foreach (var action in bindTexts.Keys)
			{
				var waiting = capturing == action;
				bindTexts[action].Text = waiting ? "Press keys…" : binds.GetBind(action).DisplayText;
				rebindButtons[action].Classes.Set("capturing", waiting);
			}
		}

		private void OnCaptureKeyDown(object? sender, KeyEventArgs e)
		{
			if (capturing is not { } action)
				return;

			if (KeyBind.IsModifierKey(e.Key))
			{
				e.Handled = true;
				return;
			}

			if (e.Key == Key.Escape)
				capturing = null;
			else
			{
				binds.SetBind(action, e.Key is Key.Back or Key.Delete ? new KeyBind() : new KeyBind { Key = e.Key, Modifiers = e.KeyModifiers });
				capturing = null;
			}

			RefreshRows();
			e.Handled = true;
		}

		private void OnResetClick(object? sender, RoutedEventArgs e)
		{
			capturing = null;
			binds.CopyFrom(new KeyBinds());
			RefreshRows();
		}

		private async void OnCancelClick(object? sender, RoutedEventArgs e)
		{
			var dialog = await ConfirmationDialog.ShowDialog(this, "Confirmation", "Are you sure you want to discard current settings?", "Yes", "No");
			if (!dialog)
				return;

			applied = false;
			Close();
		}

		private void OnOkClick(object? sender, RoutedEventArgs e)
		{
			binds.Save();
			applied = true;
			Close();
		}

		protected override void OnClosing(WindowClosingEventArgs e)
		{
			base.OnClosing(e);
			//Anything but OK (Cancel, Esc, the title bar's close button) puts the binds back the way they were.
			if (!applied)
				binds.CopyFrom(original);
		}
	}
}
