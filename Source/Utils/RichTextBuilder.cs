// Copyright (C) 2026 Sui_VT
// Licensed under the GNU GPL v3.0 or later - see LICENSE.md or <https://www.gnu.org/licenses/>.

using Avalonia.Controls.Documents;
using Avalonia.Media;
using System.Text.RegularExpressions;

namespace WhatSchedule.Utils
{
	public static class RichTextBuilder
	{
		private static readonly Regex TagRegex = new(@"<(/?)(?<tag>size)(?:=(?<size>\d+(?:\.\d+)?))?>"
			+ @"|<(/?)(?<tag2>[biu])>",
			RegexOptions.IgnoreCase | RegexOptions.Compiled);

		private static Run MakeRun(string text, ref bool bold, ref bool italic, ref bool underline, ref double? size)
		{
			Run run = new()
			{
				Text = text,
				FontWeight = bold ? FontWeight.Bold : FontWeight.Normal,
				FontStyle = italic ? FontStyle.Italic : FontStyle.Normal,
				TextDecorations = underline ? TextDecorations.Underline : null,
			};

			if (size.HasValue)
				run.FontSize = size.Value;

			return run;
		}

		public static InlineCollection Parse(params string[] texts)
		{
			InlineCollection runs = [];

			foreach(var text in texts)
			{
				if (string.IsNullOrEmpty(text))
					continue;

				bool bold = false, italic = false, underline = false;
				double? size = null;
				var sizeStack = new Stack<double?>();
				int pos = 0;

				foreach (Match m in TagRegex.Matches(text).Cast<Match>())
				{
					if (m.Index > pos)
						runs.Add(MakeRun(text.Substring(pos, m.Index - pos), ref bold, ref italic, ref underline, ref size));

					bool closing = m.Groups[1].Value == "/" || m.Groups[3].Value == "/";
					string? tag = m.Groups["tag"].Success ? "size" : m.Groups["tag2"].Value.ToLowerInvariant();

					switch (tag)
					{
						case "b": bold = !closing; break;
						case "i": italic = !closing; break;
						case "u": underline = !closing; break;
						case "size":
							if (!closing && m.Groups["size"].Success)
							{
								sizeStack.Push(size);
								if (double.TryParse(m.Groups["size"].Value,
										System.Globalization.CultureInfo.InvariantCulture,
										out var s))
									size = s;
							}
							else if (closing && sizeStack.Count > 0)
							{
								size = sizeStack.Pop();
							}
							break;
					}

					pos = m.Index + m.Length;
				}

				if (pos < text.Length)
					runs.Add(MakeRun(text.Substring(pos), ref bold, ref italic, ref underline, ref size));

				runs.Add("\n");
			}

			if (runs[^1] is Run { } run)
			{
				if (string.IsNullOrEmpty(run.Text) || run.Text == "\n")
					runs.RemoveAt(runs.Count - 1);
			}
			
			return runs;
		}
	}
}
