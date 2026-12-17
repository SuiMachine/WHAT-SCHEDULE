// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using Avalonia.Controls;

namespace WhatSchedule.Controls.Dialogs
{
	public partial class SettingsWindow : Window
	{
		public SettingsWindow()
		{
			InitializeComponent();
		}

		internal static async Task ShowAsync(Window owner)
		{
			var dialog = new SettingsWindow();
			_ = await dialog.ShowDialog<object?>(owner);
		}
	}
}