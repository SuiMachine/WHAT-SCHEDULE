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
		Selection,
		Anchor,
	}


	[JsonProperty("key")]
	[JsonConverter(typeof(StringEnumConverter))]
	public Key Key { get; set; } = Key.None;

	[JsonProperty("modifiers")]
	[JsonConverter(typeof(StringEnumConverter))]
	public KeyModifiers Modifiers { get; set; } = KeyModifiers.None;

	public bool Matches(Key key, KeyModifiers modifiers) => Key == key && Modifiers == modifiers;

	public static KeyBind Single(Key key) => new() { Key = key };
}
