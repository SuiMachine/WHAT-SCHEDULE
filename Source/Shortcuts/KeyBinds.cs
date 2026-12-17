// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using Avalonia.Input;
using Newtonsoft.Json;
using System.Diagnostics;

namespace WhatSchedule.Shortcuts;

internal sealed class KeyBinds
{
	private static string BindsPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WHAT SCHEDULE", "keybinds.json");

	[JsonProperty("selection")]
	public KeyBind Selection { get; set; } = KeyBind.Single(Key.Q);

	[JsonProperty("anchor")]
	public KeyBind Anchor { get; set; } = KeyBind.Single(Key.W);

	public KeyBind.KeyAction? FindAction(Key key, KeyModifiers modifiers)
	{
		if (Selection.Matches(key, modifiers))
			return KeyBind.KeyAction.Selection;
		if (Anchor.Matches(key, modifiers))
			return KeyBind.KeyAction.Anchor;

		return null;
	}

	public static KeyBinds Load()
	{
		if (!File.Exists(BindsPath))
		{
			var defaults = new KeyBinds();
			defaults.Save();
			return defaults;
		}

		try
		{
			//Only the actions the file names are overridden, so a file listing one action keeps the default for the others.
			var loaded = JsonConvert.DeserializeObject<KeyBinds>(File.ReadAllText(BindsPath)) ?? new KeyBinds();
			loaded.FillMissing();
			return loaded;
		}
		catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
		{
			Debug.WriteLine(error);
			return new KeyBinds();
		}
	}

	public void Save()
	{
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(BindsPath)!);
			File.WriteAllText(BindsPath, JsonConvert.SerializeObject(this, Formatting.Indented));
		}
		catch (Exception error) when (error is IOException or UnauthorizedAccessException)
		{
			Debug.WriteLine(error);
		}
	}

	private void FillMissing()
	{
		Selection ??= KeyBind.Single(Key.Q);
		Anchor ??= KeyBind.Single(Key.W);
	}
}
