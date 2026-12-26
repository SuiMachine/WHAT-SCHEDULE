// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using WhatSchedule.Documents;

namespace WhatSchedule.Elements;

public enum ScheduleFilter
{
	None,
	Streaming,
	TakingABreak,
	Final
}

public sealed class TagFilter
{
	/// <summary>The activity each day's tags of are kept out of the display, e.g. TakingABreak under the "Streaming" choice.</summary>
	private readonly Func<ScheduleDay, ScheduleActivity?> hiddenActivity;

	private TagFilter(Func<ScheduleDay, ScheduleActivity?> hiddenActivity) => this.hiddenActivity = hiddenActivity;

	public bool IsHidden(ScheduleTag tag) => hiddenActivity(tag.Day) == tag.Activity;
	public static readonly TagFilter Streaming = new(_ => ScheduleActivity.TakingABreak);
	public static readonly TagFilter TakingABreak = new(_ => ScheduleActivity.Streaming);

	/// <summary>The "Final" choice: a day the week's plan streams keeps its taking-a-break tags out, a day without a stream keeps its streaming tags out. Built from the live week on every render, so it follows the edit schedule window.</summary>
	public static TagFilter FromWeek(ScheduleWeek week)
	{
		return new(day => week.Days[(int)day].IsStreaming ? ScheduleActivity.TakingABreak : ScheduleActivity.Streaming);
	}
}
