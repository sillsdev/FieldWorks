// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIL.FieldWorks.Common.FwAvalonia.Detail;
using SIL.FieldWorks.Common.FwAvalonia.ViewDefinition;

namespace FwAvaloniaTests.Detail
{
	/// <summary>
	/// A right-click in a multi-string value box makes that field the one the user is on, as
	/// SimpleRootSite's right mouse-down does: the box takes focus and the caret moves to the
	/// pointer, unless the press lands inside the selection. Without that, focus stays in
	/// the field the user was in before, and closing the menu returns to it and scrolls the
	/// view back there.
	///
	/// A bridged row's menu is shown the way the host shows it, through
	/// <see cref="DetailMenuFlyout.Show"/>; an unbound row shows its own local menu.
	/// </summary>
	[TestFixture]
	public class ValueBoxRightClickTests
	{
		private static readonly IReadOnlyList<DetailMenuItem> HostItems =
			new List<DetailMenuItem> { new DetailMenuItem("Show in Concordance") };

		private static DetailField Row(string id, bool bridged)
		{
			var field = new DetailField(id, id, id, null, DetailFieldKind.Text,
				EditorClassification.Known, id, null, HostRouting.Inherit,
				new List<DetailWsValue> { new DetailWsValue("en", id + " value text") },
				null, null, isEditable: true, indent: 0, isCollapsible: false,
				isInitiallyExpanded: true,
				contextMenuId: bridged ? "mnuDataTree-LexemeFormContext" : null, objectHvo: 1234);
			field.IsMultiStringRow = true;
			return field;
		}

		private static (Window window, TextBox lexeme, TextBox gloss, List<MenuFlyout> shown) Show(
			bool bridged)
		{
			var shown = new List<MenuFlyout>();
			var model = new DetailModel("LexEntry", "Normal",
				new List<DetailField> { Row("Lexeme", bridged), Row("Gloss", bridged) },
				new List<ViewDiagnostic>());
			var view = new DataTree(model, null, null, null, null,
				r => shown.Add(DetailMenuFlyout.Show(HostItems, r.AnchorControl, r.OpenAtPointer)));
			var window = new Window { Content = view, Width = 800, Height = 600 };
			window.Show();
			Dispatcher.UIThread.RunJobs();
			var boxes = view.GetVisualDescendants().OfType<TextBox>().ToList();
			return (window, boxes[0], boxes[1], shown);
		}

		// The menu the last right-click opened: the host's for a bridged row, else the box's own.
		private static MenuFlyout OpenMenu(TextBox box, List<MenuFlyout> shown)
			=> shown.LastOrDefault() ?? (MenuFlyout)box.ContextFlyout;

		private static void Click(Window window, TextBox box, MouseButton button, double x)
		{
			var point = box.TranslatePoint(new Point(x, box.Bounds.Height / 2), window);
			Assert.That(point, Is.Not.Null, "the click target must be attached and laid out");
			window.MouseMove(point.Value);
			window.MouseDown(point.Value, button);
			window.MouseUp(point.Value, button);
			Dispatcher.UIThread.RunJobs();
		}

		// A point just past the box's text, so the caret lands at its end.
		private static double PastTheText(TextBox box)
			=> box.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.TextPresenter>().First()
				.TextLayout.WidthIncludingTrailingWhitespace + 20;

		[AvaloniaTest]
		public void RightClick_InAnotherFieldsValue_FocusesIt_WithTheCaretAtThePointer(
			[Values(false, true)] bool bridged)
		{
			var (window, lexeme, gloss, shown) = Show(bridged);
			Click(window, lexeme, MouseButton.Left, 4);
			Assert.That(lexeme.IsFocused, Is.True, "precondition: the user is in Lexeme");

			Click(window, gloss, MouseButton.Right, PastTheText(gloss));

			var menu = OpenMenu(gloss, shown);
			Assert.That(menu.IsOpen, Is.True);
			Assert.That(menu.Target, Is.SameAs(gloss));
			Assert.That(gloss.CaretIndex, Is.EqualTo(gloss.Text.Length),
				"the caret moved to the pointer");
			menu.Hide();
			Dispatcher.UIThread.RunJobs();
			Assert.That(gloss.IsFocused, Is.True, "closing the menu returns to the clicked field");
			Assert.That(lexeme.IsFocused, Is.False);
		}

		/// <summary>
		/// The reported case: a second right-click in the same field closes the first menu and
		/// opens another, and focus stays in that field rather than going back to the one the
		/// user started in.
		/// </summary>
		[AvaloniaTest]
		public void SecondRightClick_InTheSameField_KeepsFocusThere([Values(false, true)] bool bridged)
		{
			var (window, lexeme, gloss, shown) = Show(bridged);
			Click(window, lexeme, MouseButton.Left, 4);
			Click(window, gloss, MouseButton.Right, 20);
			var first = OpenMenu(gloss, shown);
			var closes = 0;
			first.Closed += (s, e) => closes++;

			Click(window, gloss, MouseButton.Right, PastTheText(gloss));

			Assert.That(closes, Is.EqualTo(1), "the second right-click closed the first menu");
			var second = OpenMenu(gloss, shown);
			Assert.That(second.IsOpen, Is.True, "and opened another");
			Assert.That(second.Target, Is.SameAs(gloss));
			second.Hide();
			Dispatcher.UIThread.RunJobs();
			Assert.That(gloss.IsFocused, Is.True, "focus never went back to Lexeme");
		}

		/// <summary>
		/// A bridged row's writing-system abbreviation raises the same menu as its value, so it
		/// moves focus to that value too.
		/// </summary>
		[AvaloniaTest]
		public void RightClick_OnABridgedRowsAbbreviation_FocusesItsValue()
		{
			var (window, lexeme, gloss, shown) = Show(bridged: true);
			Click(window, lexeme, MouseButton.Left, 4);
			var abbreviation = gloss.GetVisualAncestors().OfType<Grid>().First().Children
				.OfType<TextBlock>().First(t => t.Text == "en");
			var point = abbreviation.TranslatePoint(new Point(2, 2), window);
			Assert.That(point, Is.Not.Null);

			window.MouseDown(point.Value, MouseButton.Right);
			window.MouseUp(point.Value, MouseButton.Right);
			Dispatcher.UIThread.RunJobs();

			var menu = OpenMenu(gloss, shown);
			Assert.That(menu.IsOpen, Is.True, "the abbreviation raised the row's menu");
			menu.Hide();
			Dispatcher.UIThread.RunJobs();
			Assert.That(gloss.IsFocused, Is.True, "and moved focus to the row's value");
		}

		[AvaloniaTest]
		public void RightClick_InsideTheSelection_KeepsIt()
		{
			var (window, _, gloss, shown) = Show(bridged: false);
			Click(window, gloss, MouseButton.Left, 4);
			gloss.SelectionStart = 0;
			gloss.SelectionEnd = "Gloss value".Length;
			Dispatcher.UIThread.RunJobs();

			Click(window, gloss, MouseButton.Right, 4);

			Assert.That(OpenMenu(gloss, shown).IsOpen, Is.True);
			Assert.That(gloss.SelectionStart, Is.EqualTo(0), "the press landed inside the selection");
			Assert.That(gloss.SelectionEnd, Is.EqualTo("Gloss value".Length));
		}
	}
}
