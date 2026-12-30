// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using System.Globalization;
using SkiaSharp;

namespace WhatSchedule.Utils
{
	public static class ColorHex
	{
		public static string ToHex(SKColor color)
		{
			return ((uint)(color.Red << 24 | color.Green << 16 | color.Blue << 8 | color.Alpha))
				.ToString("X8", CultureInfo.InvariantCulture);
		}

		public static bool TryParse(string? text, out SKColor color)
		{
			color = default;

			var hex = text?.Trim().TrimStart('#');
			if (hex is null || (hex.Length != 6 && hex.Length != 8) ||
				!uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var packed))
				return false;

			if (hex.Length == 6)
				packed = (packed << 8) | 0xFF;

			color = new SKColor(
				(byte)(packed >> 24 & 0xFF),
				(byte)(packed >> 16 & 0xFF),
				(byte)(packed >> 8 & 0xFF),
				(byte)(packed & 0xFF));
			return true;
		}
	}
}
