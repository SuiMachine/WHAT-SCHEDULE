// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using System.Globalization;

namespace WhatSchedule.Documents;

public enum ScheduleTimeFormat
{
	Hour24,
	Hour12,
}

public static class ScheduleTimeFormatting
{
	public static string Format(TimeOnly time, ScheduleTimeFormat format)
	{
		if (format == ScheduleTimeFormat.Hour12)
		{
			//Cultures without a designator of their own (e.g. Polish) fall back to the English one.
			var info = CultureInfo.CurrentCulture.DateTimeFormat;
			var designator = time.Hour < 12 ? info.AMDesignator : info.PMDesignator;
			if (string.IsNullOrEmpty(designator))
				designator = time.Hour < 12 ? "AM" : "PM";

			return $"{time.ToString("h:mm", CultureInfo.CurrentCulture)} {designator}";
		}

		return time.ToString("HH:mm", CultureInfo.CurrentCulture);
	}
}
