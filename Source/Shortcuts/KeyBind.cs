// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using Avalonia.Input;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace WhatSchedule.Shortcuts;

internal sealed class KeyBind
{
	internal enum KeyAction
	{
		Undo,
		Redo,
	}

	[JsonProperty("key")]
	[JsonConverter(typeof(StringEnumConverter))]
	public Key Key { get; set; } = Key.None;

	[JsonProperty("modifiers")]
	[JsonConverter(typeof(StringEnumConverter))]
	public KeyModifiers Modifiers { get; set; } = KeyModifiers.None;

	[JsonIgnore]
	public bool IsBound => Key != Key.None;

	/// <summary>The bind as "Q" or "Ctrl+Shift+Z", which the settings window and the menu show.</summary>
	[JsonIgnore]
	public string DisplayText
	{
		get
		{
			if (!IsBound)
				return "Not bound";

			var parts = new List<string>(4);
			if (Modifiers.HasFlag(KeyModifiers.Control))
				parts.Add("Ctrl");
			if (Modifiers.HasFlag(KeyModifiers.Shift))
				parts.Add("Shift");
			if (Modifiers.HasFlag(KeyModifiers.Alt))
				parts.Add("Alt");
			if (Modifiers.HasFlag(KeyModifiers.Meta))
				parts.Add("Win");
			parts.Add(Key.ToString());

			return string.Join("+", parts);
		}
	}

	public bool Matches(Key key, KeyModifiers modifiers) => Key == key && Modifiers == modifiers;

	public static KeyBind Single(Key key) => new() { Key = key };

	public KeyBind Duplicate() => new() { Key = Key, Modifiers = Modifiers };

	private static readonly Key[] modifierKeys =
	[
		Key.LeftShift, Key.RightShift, Key.LeftCtrl, Key.RightCtrl,
		Key.LeftAlt, Key.RightAlt, Key.LWin, Key.RWin,
	];
	public static bool IsModifierKey(Key key) => modifierKeys.Contains(key);

	private static readonly Key[] reservedKeys = [Key.Escape, Key.Left, Key.Right, Key.Up, Key.Down];
	public static bool IsReservedKey(Key key) => reservedKeys.Contains(key);

	//A bare modifier key is no gesture on its own, so such a bind shows no shortcut in the menu.
	public KeyGesture? ToGesture() => IsBound && !IsModifierKey(Key) ? new KeyGesture(Key, Modifiers) : null;
}
