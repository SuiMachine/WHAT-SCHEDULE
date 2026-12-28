// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using Avalonia.Controls;
using Avalonia.Layout;

namespace WhatSchedule.Controls.Dialogs
{
	public class PrivacyInformationDialog : Window
	{
		//Normally I would want to use XAML, CS structure of Avalonia, but will leave it like this due to dynamic content.

		public PrivacyInformationDialog()
		{
			Title = "Privacy Information";
			WindowStartupLocation = WindowStartupLocation.CenterOwner;
			CanResize = true;
			ShowInTaskbar = false;
			Width = 420;
			MinWidth = 360;
			//Stupid hacks, do not look
			SizeToContent = SizeToContent.Height;
			Opened += (_, _) => SizeToContent = SizeToContent.Manual;
			Background = ThemeDefinition.Background;

			var close = new Button { Content = "Close" };
			close.Click += (_, _) => Close(null);
			List<string> data =
			[
				"In order for the program to function correctly and provide a decent user experience the program stores certain user information in user's system or user's folders.",
				"<b>Data used by the program is local only and is not being sent anywhere.</b>",
				"\n",
				"The data is stored in following locations:",
			];

			if (OperatingSystem.IsWindows())
			{
				data.AddRange(@"HKEY_CURRENT_USER\Software\WHAT SCHEDULE",
					$"{Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WHAT SCHEDULE")}");
			}
			else
			{
				data.AddRange($"{Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WHAT SCHEDULE")}");
			}

			data.AddRange($"\n",
				"In order to allow for importing a schedule from Twitch an auth token is generated and then stored.",
				"This token uses minimal scope - the program is only capable of reading schedules from Twitch and that's it. It can not make changed to the schedule on your behalf or post it on socials.",
				"On Windows, this token is stored in encrypted form using DPAPI.");


			var bodyScroll = new ScrollViewer
			{
				Content = new TextBlock
				{
					Inlines = Utils.RichTextBuilder.Parse(data.ToArray().ToArray()),
					TextWrapping = Avalonia.Media.TextWrapping.Wrap,
				},
			};
			var buttons = new StackPanel
			{
				Orientation = Orientation.Horizontal,
				Spacing = 8,
				HorizontalAlignment = HorizontalAlignment.Right,
				Margin = new Avalonia.Thickness(0, 12, 0, 0),
				Children = { close },
			};
			Content = new Grid
			{
				Margin = new Avalonia.Thickness(12),
				RowDefinitions = new RowDefinitions("*,Auto"),
				Children = { bodyScroll, buttons },
			};
			Grid.SetRow(bodyScroll, 0);
			Grid.SetRow(buttons, 1);
		}

		public static async Task ShowAsync(Window owner)
		{
			var dialog = new PrivacyInformationDialog();
			_ = await dialog.ShowDialog<object?>(owner);
		}
	}
}
