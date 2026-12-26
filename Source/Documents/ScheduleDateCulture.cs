// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using System.Globalization;

namespace WhatSchedule.Documents;

public enum ScheduleDateCulture
{
	Local,
	EnUs,
}

public static class ScheduleDates
{
	public static CultureInfo Resolve(ScheduleDateCulture culture)
	{
		return culture == ScheduleDateCulture.EnUs ? CultureInfo.GetCultureInfo("en-US") : CultureInfo.CurrentCulture;
	}
}
