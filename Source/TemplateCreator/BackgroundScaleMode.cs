// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

namespace WhatSchedule.TemplateCreator;

/// <summary>How the background image is placed on the canvas when their sizes differ.</summary>
public enum BackgroundScaleMode
{
	/// <summary>The image is stretched over the whole canvas, distorting when the aspect ratios differ.</summary>
	Stretch,

	/// <summary>The image is scaled to fill the canvas keeping its aspect ratio, centered, with the overflow cropped.</summary>
	Fit,

	/// <summary>The image repeats at its own size across the canvas.</summary>
	Tile,
}
