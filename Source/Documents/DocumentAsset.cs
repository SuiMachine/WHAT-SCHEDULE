// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using SkiaSharp;

namespace WhatSchedule.Documents;

public sealed class DocumentAsset
{
	public DocumentAsset(string id, string name, SKBitmap bitmap)
	{
		Id = id;
		Name = name;
		Bitmap = bitmap;
	}

	public string Id { get; }

	public string Name { get; set; }

	public SKBitmap Bitmap { get; }
}
