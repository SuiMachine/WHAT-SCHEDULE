using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace WhatSchedule.Controls.Dialogs
{
	public partial class AssetsEditorDialog : Window
	{
		public AssetsEditorDialog()
		{
			InitializeComponent();
		}

		internal static async Task ShowAsync(Window parent)
		{
			var window = new AssetsEditorDialog();
			await window.ShowDialog<object?>(parent);
		}
	}
}