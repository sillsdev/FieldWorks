// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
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
	/// Where a detail-view context menu opens, and on which field. A keyboard-opened menu
	/// (Shift+F10 or the Menu key) drops from the caret of the focused text box, or from the
	/// bottom-left corner of any other target; a right-click opens at the pointer. The click
	/// that dismisses a menu still lands, so it moves focus to the field the user clicked.
	///
	/// Every row here is a real <see cref="DataTree"/> row. A bridged row's or a paragraph's
	/// menu is shown the way the host shows it: through <see cref="DetailMenuFlyout.Show"/>,
	/// inside the request's menu gesture. An unbound row shows its own local menu.
	/// </summary>
	[TestFixture]
	public class KeyboardMenuPlacementTests
	{
		private const string LongValue =
			"a definition long enough to wrap onto several lines of the value box in a window "
			+ "this narrow, so the caret can sit on a line above the last one";

		private static readonly IReadOnlyList<DetailMenuItem> HostItems =
			new List<DetailMenuItem> { new DetailMenuItem("Show in Concordance") };

		private static DetailField Row(string id, bool bridged, string value = null,
			bool rightToLeft = false)
		{
			var field = new DetailField(id, id, id, null, DetailFieldKind.Text,
				EditorClassification.Known, id, null, HostRouting.Inherit,
				new List<DetailWsValue>
				{
					new DetailWsValue("en", value ?? id + " value text", rightToLeft: rightToLeft)
				},
				null, null, isEditable: true, indent: 0, isCollapsible: false,
				isInitiallyExpanded: true,
				contextMenuId: bridged ? "mnuDataTree-MultiStringSlice" : null, objectHvo: 1234);
			field.IsMultiStringRow = true;
			return field;
		}

		// A structured-text row of one single-run paragraph, so its editor box is always
		// shown. Its menu requests carry the paragraph, which returns focus as a menu closes.
		private static DetailField Paragraph(string id, string text)
			=> new DetailField(id, id, id, null, DetailFieldKind.StructuredText,
				EditorClassification.Known, id, null, HostRouting.Inherit, null, null, null,
				isEditable: true, objectHvo: 1234,
				paragraphs: new List<DetailParagraph>
				{
					new DetailParagraph(DetailRichTextEditAlgorithms.FromRuns(text,
						new[] { new DetailTextRun(text, "en") }))
				});

		// The host's own answer to a request, as RecordEditView gives it: the menu gesture
		// begins, DetailMenuFlyout.Show drops the menu over the anchor, and closing ends it.
		private static (Window window, DataTree view, List<MenuFlyout> shown) Show(
			params DetailField[] fields)
		{
			var shown = new List<MenuFlyout>();
			var model = new DetailModel("LexEntry", "Normal", fields.ToList(), new List<ViewDiagnostic>());
			var view = new DataTree(model, null, null, null, null, r =>
			{
				r.BeginMenuGesture();
				var menu = DetailMenuFlyout.Show(HostItems, r.AnchorControl, r.OpenAtPointer);
				menu.Closed += (s, e) => r.EndMenuGesture();
				shown.Add(menu);
			});
			var window = new Window { Content = view, Width = 480, Height = 400 };
			window.Show();
			Dispatcher.UIThread.RunJobs();
			return (window, view, shown);
		}

		// The value boxes in row order.
		private static TextBox Box(DataTree view, int row)
			=> view.GetVisualDescendants().OfType<TextBox>().ElementAt(row);

		// The screen point at the bottom-left of the caret, from the box's own text layout.
		private static PixelPoint CaretBottomLeft(TextBox box)
		{
			var presenter = box.GetVisualDescendants().OfType<TextPresenter>().First();
			var caret = presenter.TextLayout.HitTestTextPosition(box.CaretIndex);
			return presenter.PointToScreen(caret.BottomLeft);
		}

		// Control.OnKeyUp raises ContextRequested for the platform's OpenContextMenu
		// hotkeys. Headless lists Apps and Win32 adds Shift+F10, so Apps covers both.
		private static void PressContextMenuKey(Window window)
		{
#pragma warning disable 618 // the Key-based overload avoids the headless physical-key map
			window.KeyPress(Key.Apps, RawInputModifiers.None);
			window.KeyRelease(Key.Apps, RawInputModifiers.None);
#pragma warning restore 618
			Dispatcher.UIThread.RunJobs();
		}

		private static void LeftClick(Window window, Control control)
		{
			var point = control.TranslatePoint(new Point(4, 4), window);
			Assert.That(point, Is.Not.Null, "the click target must be attached and laid out");
			window.MouseDown(point.Value, MouseButton.Left);
			window.MouseUp(point.Value, MouseButton.Left);
			Dispatcher.UIThread.RunJobs();
		}

		// Clicks near the control's right end, clear of a menu dropped from the row above.
		private static void ClickFarEnd(Window window, Control control, MouseButton button)
		{
			var point = control.TranslatePoint(new Point(control.Bounds.Width - 6, 4), window);
			Assert.That(point, Is.Not.Null, "the click target must be attached and laid out");
			window.MouseMove(point.Value);
			window.MouseDown(point.Value, button);
			window.MouseUp(point.Value, button);
			Dispatcher.UIThread.RunJobs();
		}

		// The menu a keyboard press opened: the host's last menu for a bridged row, else the
		// box's own flyout.
		private static MenuFlyout OpenMenu(TextBox box, List<MenuFlyout> shown)
			=> shown.LastOrDefault() ?? (MenuFlyout)box.ContextFlyout;

		// The screen position of an open menu's top-left corner.
		private static PixelPoint MenuOrigin(MenuFlyout menu)
			=> MenuHost(menu).PointToScreen(new Point(0, 0));

		// Headless hosts a popup in the window's overlay layer, not a top level of its own.
		private static Visual MenuHost(MenuFlyout menu)
		{
			var item = menu.Items.OfType<MenuItem>().First();
			var host = item.GetVisualAncestors().OfType<IPopupHost>().FirstOrDefault() as Visual;
			Assert.That(host, Is.Not.Null, "the menu is open in a popup host");
			return host;
		}

		// Room for the whole menu: a popup that would overflow the window slides back inside
		// it, away from its anchor.
		private static Window WideWindow(Control content)
		{
			var window = new Window { Content = content, Width = 800, Height = 600 };
			window.Show();
			Dispatcher.UIThread.RunJobs();
			return window;
		}

		private static void AssertAt(PixelPoint actual, PixelPoint expected, string because)
		{
			Assert.That(actual.X, Is.EqualTo(expected.X).Within(1), because + " (x)");
			Assert.That(actual.Y, Is.EqualTo(expected.Y).Within(1), because + " (y)");
		}

		/// <summary>
		/// The reported case: open the keyboard menu in one field, click another, open it
		/// again. The second menu belongs to the field that was clicked.
		/// </summary>
		[AvaloniaTest]
		public void ContextMenuKey_AfterClickingAnotherFieldWhileAMenuIsOpen_OpensOnTheClickedField(
			[Values(false, true)] bool bridged)
		{
			var (window, view, shown) = Show(Row("Definition", bridged), Row("Gloss", bridged));
			var definition = Box(view, 0);
			var gloss = Box(view, 1);
			LeftClick(window, definition);
			PressContextMenuKey(window);
			var first = OpenMenu(definition, shown);
			Assert.That(first.IsOpen, Is.True, "precondition: the menu opened on Definition");
			Assert.That(first.Target, Is.SameAs(definition));

			LeftClick(window, gloss);

			Assert.That(first.IsOpen, Is.False, "the click dismissed the menu");
			Assert.That(gloss.IsFocused, Is.True, "and still reached the field it landed on");

			PressContextMenuKey(window);
			var second = OpenMenu(gloss, shown);
			Assert.That(second.IsOpen, Is.True);
			Assert.That(second.Target, Is.SameAs(gloss), "the menu opens on the clicked field");
			Assert.That(first.IsOpen, Is.False);
		}

		/// <summary>
		/// A paragraph's menu hands focus back to the paragraph as it closes. The click on
		/// another field that closed it reaches that field first, and its focus stays there.
		/// </summary>
		[AvaloniaTest]
		public void ContextMenuKey_AfterClickingAnotherFieldWhileAParagraphMenuIsOpen_OpensOnTheClickedField()
		{
			var (window, view, shown) = Show(Paragraph("Description", "A short sentence."),
				Row("Title", bridged: true));
			var description = Box(view, 0);
			var title = Box(view, 1);
			LeftClick(window, description);
			PressContextMenuKey(window);
			var first = shown.Single();
			Assert.That(first.Target, Is.SameAs(description), "precondition: the menu opened on Description");

			ClickFarEnd(window, title, MouseButton.Left);

			Assert.That(first.IsOpen, Is.False, "the click dismissed the menu");
			Assert.That(title.IsFocused, Is.True, "and the focus it gave Title stayed");

			PressContextMenuKey(window);
			Assert.That(shown.Last().Target, Is.SameAs(title), "the menu opens on the clicked field");
		}

		[AvaloniaTest]
		public void RightClick_OnAnotherFieldWhileAParagraphMenuIsOpen_LeavesFocusThere()
		{
			var (window, view, shown) = Show(Paragraph("Description", "A short sentence."),
				Row("Title", bridged: true));
			var description = Box(view, 0);
			var title = Box(view, 1);
			LeftClick(window, description);
			PressContextMenuKey(window);
			var first = shown.Single();

			ClickFarEnd(window, title, MouseButton.Right);

			Assert.That(first.IsOpen, Is.False, "the right-click dismissed the paragraph's menu");
			var second = shown.Last();
			Assert.That(second, Is.Not.SameAs(first));
			Assert.That(second.IsOpen, Is.True, "and opened Title's");
			Assert.That(second.Target, Is.SameAs(title));
			second.Hide();
			Dispatcher.UIThread.RunJobs();
			Assert.That(title.IsFocused, Is.True, "focus never went back to Description");
		}

		/// <summary>
		/// Only a click keeps focus away from the paragraph: a menu closed by Escape or a
		/// command returns focus to it, wherever focus went while the menu was open.
		/// </summary>
		[AvaloniaTest]
		public void AParagraphMenuClosedWithoutAClick_ReturnsFocusToTheParagraph()
		{
			var (window, view, shown) = Show(Paragraph("Description", "A short sentence."),
				Row("Title", bridged: true));
			var description = Box(view, 0);
			var title = Box(view, 1);
			LeftClick(window, description);
			PressContextMenuKey(window);
			var menu = shown.Single();
			// Focus leaves the paragraph without a click, as when the open menu takes it.
			title.Focus();
			Dispatcher.UIThread.RunJobs();

			menu.Hide();
			Dispatcher.UIThread.RunJobs();

			Assert.That(description.IsFocused, Is.True);
		}

		[AvaloniaTest]
		public void ContextMenuKey_OpensTheMenuUnderTheCaret([Values(false, true)] bool bridged)
		{
			var (window, view, shown) = Show(Row("Definition", bridged), Row("Gloss", bridged));
			var gloss = Box(view, 1);
			LeftClick(window, gloss);
			gloss.CaretIndex = "Gloss val".Length;
			Dispatcher.UIThread.RunJobs();

			PressContextMenuKey(window);

			var menu = OpenMenu(gloss, shown);
			Assert.That(menu.Target, Is.SameAs(gloss));
			var caret = CaretBottomLeft(gloss);
			Assert.That(caret.X, Is.GreaterThan(gloss.PointToScreen(new Point(0, 0)).X + 10),
				"precondition: the caret sits well inside the field");
			AssertAt(MenuOrigin(menu), caret, "the menu's top-left is at the bottom of the caret");
		}

		/// <summary>
		/// In a wrapped value the menu opens under the caret's line, not below the whole field.
		/// </summary>
		[AvaloniaTest]
		public void ContextMenuKey_InAWrappedValue_OpensUnderTheCaretsLine()
		{
			var (window, view, shown) = Show(Row("Definition", bridged: false, value: LongValue));
			var definition = Box(view, 0);
			LeftClick(window, definition);
			definition.CaretIndex = 0;
			Dispatcher.UIThread.RunJobs();
			var caret = CaretBottomLeft(definition);
			var fieldBottom = definition.PointToScreen(new Point(0, definition.Bounds.Height)).Y;
			Assert.That(caret.Y, Is.LessThan(fieldBottom - 10),
				"precondition: the value wraps, so the first line ends above the field's bottom");

			PressContextMenuKey(window);

			AssertAt(MenuOrigin(OpenMenu(definition, shown)), caret, "the menu opens under the first line");
		}

		[AvaloniaTest]
		public void ContextMenuKey_InAnEmptyField_OpensBelowItsLine()
		{
			var (window, view, shown) = Show(Row("Definition", bridged: false, value: string.Empty));
			var definition = Box(view, 0);
			LeftClick(window, definition);

			PressContextMenuKey(window);

			var presenter = definition.GetVisualDescendants().OfType<TextPresenter>().First();
			var lineBottom = presenter.PointToScreen(new Point(0, presenter.Bounds.Height)).Y;
			Assert.That(MenuOrigin(OpenMenu(definition, shown)).Y, Is.GreaterThanOrEqualTo(lineBottom - 1),
				"the menu does not cover the empty line");
		}

		/// <summary>
		/// In a right-to-left value the menu grows leftward from the caret, toward the text's
		/// start.
		/// </summary>
		[AvaloniaTest]
		public void ContextMenuKey_InARightToLeftValue_OpensLeftwardFromTheCaret()
		{
			var (window, view, shown) = Show(
				Row("Definition", bridged: false, value: "ابجد هوز",
					rightToLeft: true));
			var definition = Box(view, 0);
			LeftClick(window, definition);
			definition.CaretIndex = 4;
			Dispatcher.UIThread.RunJobs();
			var caret = CaretBottomLeft(definition);

			PressContextMenuKey(window);

			var host = MenuHost(OpenMenu(definition, shown));
			var corners = new[]
			{
				host.PointToScreen(new Point(0, 0)), host.PointToScreen(new Point(host.Bounds.Width, 0))
			};
			Assert.That(corners.Max(p => p.X), Is.EqualTo(caret.X).Within(2),
				"the menu's right edge is at the caret");
			Assert.That(corners.Min(p => p.Y), Is.EqualTo(caret.Y).Within(1),
				"and its top is at the bottom of the caret");
		}

		/// <summary>
		/// A target with no caret -- a label cell, a button, a list item -- drops the menu
		/// from its bottom-left corner.
		/// </summary>
		[AvaloniaTest]
		public void PointerlessMenu_OnATargetWithoutACaret_DropsFromItsBottomLeft()
		{
			var target = new Button { Content = "field", Margin = new Thickness(40, 30, 0, 0) };
			var window = WideWindow(target);

			var menu = DetailMenuFlyout.Show(HostItems, target, atPointer: false);
			Dispatcher.UIThread.RunJobs();

			AssertAt(MenuOrigin(menu), target.PointToScreen(new Point(0, target.Bounds.Height)),
				"the menu's top-left is at the target's bottom-left");
		}

		[AvaloniaTest]
		public void RightClickMenu_StillOpensAtThePointer()
		{
			var target = new Button { Content = "field", Width = 200, Height = 60 };
			var window = WideWindow(target);
			var pointer = target.TranslatePoint(new Point(150, 40), window).Value;
			window.MouseMove(pointer);
			Dispatcher.UIThread.RunJobs();

			var menu = DetailMenuFlyout.Show(HostItems, target, atPointer: true);
			Dispatcher.UIThread.RunJobs();

			AssertAt(MenuOrigin(menu), window.PointToScreen(pointer), "the menu opens at the pointer");
		}
	}
}
