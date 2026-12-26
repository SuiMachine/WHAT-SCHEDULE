// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using Avalonia.Controls;
using SkiaSharp;

namespace WhatSchedule.Elements;

public interface IInspectorBuilder
{
	void AddSection(string title);

	void AddRow(string header, Control editor);

	void AddTextBox(string header, Func<string> getter, Action<string> setter);

	void AddTextArea(string header, Func<string> getter, Action<string> setter, bool includeVariableButton);

	void AddComboBox(string header, string[] items, Func<string> getter, Action<string> setter);

	void AddNumber(string header, Func<float> getter, Action<float> setter, float? minimum = null, float? maximum = null, float stepSize = 1f);

	void AddToggle(string header, Func<bool> getter, Action<bool> setter);

	void AddSlider(string header, float minimum, float maximum, Func<float> getter, Action<float> setter);

	void AddColor(string header, Func<SKColor> getter, Action<SKColor> setter);
	void AddImageReplaceButton();
	void AddNineSliceEditorButton();
	void AddVectorMaskEditor(GroupElement group);

	void AddFontBox(string header, Func<string> getter, Action<string> setter);

	/// <summary>
	/// Re-runs <paramref name="sync"/> whenever the element changes on the canvas
	/// (dragging, scaling, undo/redo), so the row can follow values it does not edit.
	/// </summary>
	void AddSync(Action sync);

	/// <summary>Applies <paramref name="mutation"/> to the selected element and records it in the undo
	/// history as <paramref name="description"/>, which the undo and redo commands then show.</summary>
	void Apply(string description, Action mutation);
}
