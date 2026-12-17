// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using Avalonia.Input;
using Newtonsoft.Json;
using System.Diagnostics;

namespace WhatSchedule.Shortcuts;

internal sealed class KeyBinds
{
	private static readonly KeyBind.KeyAction[] allActions = Enum.GetValues<KeyBind.KeyAction>();

	private static string BindsPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WHAT SCHEDULE", "keybinds.json");

	[JsonProperty("selection")]
	public KeyBind Selection { get; set; } = KeyBind.Single(Key.Q);

	[JsonProperty("anchor")]
	public KeyBind Anchor { get; set; } = KeyBind.Single(Key.W);

	[JsonProperty("undo")]
	public KeyBind Undo { get; set; } = new() { Key = Key.Z, Modifiers = KeyModifiers.Control };

	[JsonProperty("redo")]
	public KeyBind Redo { get; set; } = new() { Key = Key.Y, Modifiers = KeyModifiers.Control };

	public KeyBind GetBind(KeyBind.KeyAction action) => action switch
	{
		KeyBind.KeyAction.Selection => Selection,
		KeyBind.KeyAction.Anchor => Anchor,
		KeyBind.KeyAction.Undo => Undo,
		KeyBind.KeyAction.Redo => Redo,
		_ => throw new ArgumentOutOfRangeException(nameof(action)),
	};

	//An action already listening for the same keys loses its bind, so one press never runs two commands.
	public void SetBind(KeyBind.KeyAction action, KeyBind bind)
	{
		if (bind.IsBound)
		{
			foreach (var other in allActions)
			{
				if (other != action && GetBind(other).Matches(bind.Key, bind.Modifiers))
					Put(other, new KeyBind());
			}
		}

		Put(action, bind);
	}

	public KeyBind.KeyAction? FindAction(Key key, KeyModifiers modifiers)
	{
		foreach (var action in allActions)
		{
			if (GetBind(action).Matches(key, modifiers))
				return action;
		}

		return null;
	}

	public KeyBinds Copy() => new()
	{
		Selection = Selection.Duplicate(),
		Anchor = Anchor.Duplicate(),
		Undo = Undo.Duplicate(),
		Redo = Redo.Duplicate(),
	};

	//Puts the binds of source back on this instance, which is the one the main window keeps using.
	public void CopyFrom(KeyBinds source)
	{
		Selection = source.Selection.Duplicate();
		Anchor = source.Anchor.Duplicate();
		Undo = source.Undo.Duplicate();
		Redo = source.Redo.Duplicate();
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

	private void Put(KeyBind.KeyAction action, KeyBind bind)
	{
		switch (action)
		{
			case KeyBind.KeyAction.Selection:
				Selection = bind;
				break;
			case KeyBind.KeyAction.Anchor:
				Anchor = bind;
				break;
			case KeyBind.KeyAction.Undo:
				Undo = bind;
				break;
			case KeyBind.KeyAction.Redo:
				Redo = bind;
				break;
		}
	}

	private void FillMissing()
	{
		Selection ??= KeyBind.Single(Key.Q);
		Anchor ??= KeyBind.Single(Key.W);
		Undo ??= new() { Key = Key.Z, Modifiers = KeyModifiers.Control };
		Redo ??= new() { Key = Key.Y, Modifiers = KeyModifiers.Control };
	}
}
