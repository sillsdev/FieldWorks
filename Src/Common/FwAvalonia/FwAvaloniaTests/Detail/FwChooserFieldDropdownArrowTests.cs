// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FwAvaloniaTests.VisualChecks;
using NUnit.Framework;
using SIL.FieldWorks.Common.FwAvalonia.Detail;
using SIL.FieldWorks.Common.FwAvalonia.ViewDefinition;

namespace FwAvaloniaTests.Detail
{
	/// <summary>
	/// LT-22666: an editable chooser row such as Grammatical Info or Morph Type draws a
	/// dropdown arrow after its value, as the WinForms combo box does. The arrow is part of
	/// the click surface and opens the same picker as the value.
	/// </summary>
	[TestFixture]
	public class FwChooserFieldDropdownArrowTests
	{
		private static DetailField ChooserField(string label, string field, string selectedKey,
			bool isEditable = true)
			=> new DetailField("test/" + field, label, field, null, DetailFieldKind.Chooser,
				EditorClassification.Known, field, null, HostRouting.Inherit, null,
				new List<DetailChoiceOption>
				{
					new DetailChoiceOption("n", "Noun"),
					new DetailChoiceOption("v", "Verb")
				},
				selectedKey, isEditable);

		private static DetailField TextField()
			=> new DetailField("test/CitationForm", "Citation Form", "CitationForm", null,
				DetailFieldKind.Text, EditorClassification.Known, "CitationForm", null,
				HostRouting.Inherit,
				new List<DetailWsValue> { new DetailWsValue("seh", "nyumba", wsTag: "seh") },
				null, null);

		private static Window Show(Control content)
		{
			var window = new Window { Content = content, Width = 420, Height = 160 };
			window.Show();
			Dispatcher.UIThread.RunJobs();
			return window;
		}

		[AvaloniaTest]
		public void EditableChooser_DrawsTheArrowAfterItsValue_WithoutHovering()
		{
			var chooser = new FwChooserField(ChooserField("Grammatical Info.", "MSA", "n"),
				"MSA", new FakeDetailEditContext());
			Show(chooser);

			Assert.That(chooser.DropdownArrow, Is.Not.Null, "an editable chooser draws an arrow");
			Assert.That(chooser.GetVisualDescendants().Contains(chooser.DropdownArrow), Is.True,
				"the arrow is inside the row");
			Assert.That(chooser.DropdownArrow.IsEffectivelyVisible, Is.True);
			Assert.That(chooser.DropdownArrow.Opacity, Is.EqualTo(1),
				"the arrow shows without hovering, as the WinForms combo box arrow did");
			Assert.That(chooser.HoverAffordances, Does.Not.Contain(chooser.DropdownArrow),
				"hover reveal never hides the arrow");
			Assert.That(chooser.DropdownArrow.Bounds.Width, Is.GreaterThan(0));

			var value = chooser.GetVisualDescendants().OfType<TextBlock>()
				.Single(t => t.Text == "Noun");
			var valueRight = value.TranslatePoint(new Point(value.Bounds.Width, 0), chooser);
			var arrowLeft = chooser.DropdownArrow.TranslatePoint(new Point(0, 0), chooser);
			Assert.That(arrowLeft.Value.X, Is.GreaterThanOrEqualTo(valueRight.Value.X),
				"the arrow follows the value text");
		}

		[AvaloniaTest]
		public void ClickingTheArrow_OpensThePicker()
		{
			var chooser = new FwChooserField(ChooserField("Morph Type", "MorphType", "n"),
				"MorphType", new FakeDetailEditContext());
			var window = Show(chooser);
			var flyout = (Flyout)chooser.Flyout;
			Assert.That(flyout.IsOpen, Is.False, "precondition: the picker starts closed");

			var arrow = chooser.DropdownArrow;
			var center = arrow.TranslatePoint(
				new Point(arrow.Bounds.Width / 2, arrow.Bounds.Height / 2), window);
			window.MouseDown(center.Value, MouseButton.Left);
			window.MouseUp(center.Value, MouseButton.Left);
			Dispatcher.UIThread.RunJobs();

			Assert.That(flyout.IsOpen, Is.True, "a click on the arrow opens the picker");
			Assert.That(flyout.Content, Is.TypeOf<FwOptionChooser>());
		}

		[AvaloniaTest]
		public void EmptyEditableChooser_StillDrawsTheArrow()
		{
			var chooser = new FwChooserField(ChooserField("Grammatical Info.", "MSA", null),
				"MSA", new FakeDetailEditContext());
			Show(chooser);

			Assert.That(chooser.ValueText, Is.Empty, "precondition: nothing chosen yet");
			Assert.That(chooser.DropdownArrow, Is.Not.Null,
				"an empty row is still a dropdown, and the arrow is all it shows");
			Assert.That(chooser.DropdownArrow.IsEffectivelyVisible, Is.True);
		}

		[AvaloniaTest]
		public void ChooserThatCannotEdit_DrawsNoArrow()
		{
			var readOnly = new FwChooserField(
				ChooserField("Morph Type", "MorphType", "n", isEditable: false), "MorphType",
				new FakeDetailEditContext());
			var noContext = new FwChooserField(ChooserField("Morph Type", "MorphType", "n"),
				"MorphType", null);

			Assert.That(readOnly.Flyout, Is.Null, "precondition: a read-only row has no picker");
			Assert.That(readOnly.DropdownArrow, Is.Null, "no picker, no arrow");
			Assert.That(noContext.Flyout, Is.Null, "precondition: no edit context, no picker");
			Assert.That(noContext.DropdownArrow, Is.Null, "no picker, no arrow");
		}

		[AvaloniaTest]
		public void TextRow_DrawsNoArrow_ButTheChooserRowsBelowItDo()
		{
			var context = new FakeDetailEditContext();
			var rows = new StackPanel { Orientation = Orientation.Vertical };
			var text = SliceFactory.Build(TextField(), "CitationForm",
				new SliceFactoryContext(editContext: context));
			var morphType = (FwChooserField)SliceFactory.Build(
				ChooserField("Morph Type", "MorphType", "n"), "MorphType",
				new SliceFactoryContext(editContext: context));
			var msa = (FwChooserField)SliceFactory.Build(
				ChooserField("Grammatical Info.", "MSA", "v"), "MSA",
				new SliceFactoryContext(editContext: context));
			rows.Children.Add(text);
			rows.Children.Add(morphType);
			rows.Children.Add(msa);
			var window = Show(rows);

			Assert.That(text.GetVisualDescendants().OfType<Path>().Any(), Is.False,
				"a text row draws no arrow");
			Assert.That(morphType.DropdownArrow, Is.Not.Null);
			Assert.That(msa.DropdownArrow, Is.Not.Null);

			DialogSnapshot.Capture(window, "LT-22666-01-chooser-rows-with-arrows");
		}
	}
}
