// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless.NUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIL.FieldWorks.Common.FwAvalonia;
using SIL.FieldWorks.Common.FwAvalonia.Detail;
using SIL.FieldWorks.Common.FwAvalonia.ViewDefinition;
using Ursa.Controls;

namespace FwAvaloniaTests
{
	/// <summary>
	/// A detail row is as tall as its text and the rule under it, as in the WinForms detail
	/// view, so the view shows as many rows as that one does (LT-22667). Heights are compared
	/// with the text each row draws, so the tests hold for any font.
	/// </summary>
	[TestFixture]
	public class DetailRowDensityTests
	{
		// Layout rounds each edge to a whole pixel.
		private const double Rounding = 1d;

		private static DetailField Field(string id, DetailFieldKind kind,
			IReadOnlyList<DetailWsValue> values = null, bool collapsible = false, string hotlinks = null,
			int indent = 0)
			=> new DetailField(id, id, id, null, kind, EditorClassification.Known, id, null,
				HostRouting.Inherit, values, null, null, isEditable: kind != DetailFieldKind.Header,
				indent: indent, isCollapsible: collapsible, hotlinksId: hotlinks, objectHvo: 1234);

		private static DetailField Header(string id, string hotlinks = null)
			=> Field(id, DetailFieldKind.Header, collapsible: true, hotlinks: hotlinks);

		private static DetailField Text(string id, params string[] writingSystems)
		{
			var field = Field(id, DetailFieldKind.Text,
				writingSystems.Select(ws => new DetailWsValue(ws, "value", wsTag: ws)).ToList());
			field.IsMultiStringRow = writingSystems.Length > 1;
			return field;
		}

		private static DetailField Chooser(string id) => new DetailField(id, id, id, null,
			DetailFieldKind.Chooser, EditorClassification.Known, id, null, HostRouting.Inherit, null,
			new List<DetailChoiceOption> { new DetailChoiceOption("g1", "stem") }, "g1");

		private static DetailField Vector(string id) => new DetailField(id, id, id, null,
			DetailFieldKind.ReferenceVector, EditorClassification.Known, id, null,
			HostRouting.Inherit, null, null, null,
			items: new List<DetailChoiceOption> { new DetailChoiceOption("p1", "Main Dictionary") });

		// The last row draws no rule, so every caller ends with one it does not measure.
		private static DataTree Show(params DetailField[] fields) => ShowWithHeadingSize(0, fields);

		private static DataTree ShowWithHeadingSize(double headingSize, params DetailField[] fields)
		{
			var model = new DetailModel("LexEntry", "Normal", fields.ToList(), new List<ViewDiagnostic>())
			{
				UiElementFontSize = headingSize
			};
			var view = new DataTree(model, new FakeDetailEditContext(), menuRequested: request => { },
				hotlinkItems: field => new[] { new DetailMenuItem("Insert Example", execute: () => { }) });
			new Window { Content = view, Width = 520, Height = 400 }.Show();
			Dispatcher.UIThread.RunJobs();
			return view;
		}

		// The distance from the top of a row to the top of the next one.
		private static double Pitch(DataTree view, int row)
		{
			var tops = view.GetVisualDescendants().OfType<FormItem>()
				.Select(item => item.TranslatePoint(new Point(0, -item.Margin.Top), view).Value.Y).ToList();
			return tops[row + 1] - tops[row];
		}

		private static TextBlock Label(Visual view, string id)
			=> view.GetVisualDescendants().OfType<TextBlock>()
				.Single(t => AutomationProperties.GetAutomationId(t) == id + ".Label");

		private static double LabelTextHeight(Visual view, string id) => Label(view, id).TextLayout.Height;

		private static IReadOnlyList<TextPresenter> ValueTexts(Visual view, string id)
			=> view.GetVisualDescendants().OfType<FwMultiWsTextField>()
				.Single(f => AutomationProperties.GetAutomationId(f) == id)
				.GetVisualDescendants().OfType<TextPresenter>().ToList();

		[AvaloniaTest]
		public void SectionHeader_IsAsTallAsItsText()
		{
			var view = Show(Header("Sense1"), Text("Gloss", "en"));
			var text = view.GetVisualDescendants().OfType<DetailSectionHeader>().Single()
				.GetVisualDescendants().OfType<TextBlock>().Single();

			Assert.That(Pitch(view, 0),
				Is.LessThanOrEqualTo(text.TextLayout.Height + FwAvaloniaDensity.SliceRuleHeight + Rounding));
		}

		/// <summary>
		/// The heading takes its size from a project style, so its line can be shorter than a
		/// link's.
		/// </summary>
		[AvaloniaTest]
		public void SectionHeader_KeepsItsHeight_WhenItsHotlinksAppear([Values(0d, 9d, 20d)] double headingSize)
		{
			// Only a field inside the section keeps the links hidden until it has focus.
			var inside = Field("Gloss", DetailFieldKind.Text,
				new List<DetailWsValue> { new DetailWsValue("en", "value", wsTag: "en") }, indent: 1);
			var view = ShowWithHeadingSize(headingSize, Header("Sense1", "mnuDataTree-Sense-Hotlinks"), inside);
			Func<bool> linksShown = () => view.GetVisualDescendants().OfType<Button>()
				.Any(b => AutomationProperties.GetAutomationId(b) == "Sense1.Hotlinks.0");
			Assert.That(linksShown(), Is.False, "precondition: no links before the section has focus");
			var before = Pitch(view, 0);

			view.GetVisualDescendants().OfType<TextBox>().First().Focus();
			Dispatcher.UIThread.RunJobs();

			Assert.That(linksShown(), Is.True, "precondition: the links are shown");
			Assert.That(Pitch(view, 0), Is.EqualTo(before), "the rows below must not move");
		}

		[AvaloniaTest]
		public void TextRow_IsAsTallAsItsLines([Values(1, 2, 3)] int writingSystems)
		{
			var view = Show(Text("Gloss", new[] { "en", "pt", "seh" }.Take(writingSystems).ToArray()),
				Text("Last", "en"));
			var lines = ValueTexts(view, "Gloss").Sum(t => t.TextLayout.Height);

			Assert.That(Pitch(view, 0), Is.LessThanOrEqualTo(
				Math.Max(lines, LabelTextHeight(view, "Gloss")) + FwAvaloniaDensity.SliceRuleHeight + writingSystems * Rounding));
		}

		[AvaloniaTest]
		public void TextField_OutsideADetailRow_KeepsRoomierSpacing()
		{
			var field = new FwMultiWsTextField(Text("Gloss", "en", "pt"), "Gloss",
				new FakeDetailEditContext(), null);
			new Window { Content = field, Width = 520, Height = 400 }.Show();
			Dispatcher.UIThread.RunJobs();

			Assert.That(field.Spacing, Is.EqualTo(FwAvaloniaDensity.RowSpacing));
			Assert.That(field.GetVisualDescendants().OfType<TextBox>().Select(box => box.Padding),
				Is.All.EqualTo(FwAvaloniaDensity.EditorPadding));
		}

		[AvaloniaTest]
		public void ChooserAndVectorRows_AreAsTallAsTheirTallestText()
		{
			var view = Show(Chooser("MorphType"), Vector("PublishIn"), Text("Last", "en"));

			foreach (var (row, id) in new[] { (0, "MorphType"), (1, "PublishIn") })
			{
				// The vector's "+" launcher is text too, a little taller than the label.
				var tallest = view.GetVisualDescendants().OfType<Control>()
					.Single(c => AutomationProperties.GetAutomationId(c) == id)
					.GetVisualDescendants().OfType<TextBlock>().Max(t => t.TextLayout.Height);
				Assert.That(Pitch(view, row), Is.LessThanOrEqualTo(
					Math.Max(tallest, LabelTextHeight(view, id)) + FwAvaloniaDensity.SliceRuleHeight + Rounding), id);
			}
		}

		/// <summary>
		/// Without padding a text box is exactly one line high, so a taller font must still make
		/// the row grow to the font's full line.
		/// </summary>
		[AvaloniaTest]
		public void TextBox_IsNeverShorterThanItsText([Values(0d, 11d, 16d, 30d)] double fontSize)
		{
			var field = Field("Form", DetailFieldKind.Text, new List<DetailWsValue>
			{
				new DetailWsValue("en", "g\u0323\u0301\u0302y", wsTag: "en", fontSize: fontSize),
				new DetailWsValue("ar", "\u0626\u064E\u0651", wsTag: "ar", rightToLeft: true, fontSize: fontSize)
			});
			field.IsMultiStringRow = true;
			var view = Show(field, Text("Last", "en"));

			foreach (var text in ValueTexts(view, "Form"))
			{
				Assert.That(text.Bounds.Height, Is.GreaterThanOrEqualTo(text.TextLayout.Height - 0.01));
				var box = text.FindAncestorOfType<TextBox>();
				Assert.That(box.Bounds.Height, Is.GreaterThanOrEqualTo(text.TextLayout.Height - 0.01));
			}
		}
	}
}
