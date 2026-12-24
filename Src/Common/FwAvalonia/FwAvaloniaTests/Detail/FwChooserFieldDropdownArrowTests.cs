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
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FwAvaloniaTests.VisualChecks;
using NUnit.Framework;
using SIL.FieldWorks.Common.FwAvalonia.Detail;
using SIL.FieldWorks.Common.FwAvalonia.ViewDefinition;

namespace FwAvaloniaTests.Detail
{
	/// <summary>
	/// LT-22666: a chooser row such as Grammatical Info or Morph Type draws a dropdown arrow
	/// after its value, as the WinForms combo box does, exactly when a click on the row opens a
	/// picker. A click on the arrow opens the same picker as a click on the value.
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
			Assert.That(chooser.DropdownArrow.IsEffectivelyVisible, Is.True,
				"the arrow is visible with no pointer over the row");
			Assert.That(chooser.DropdownArrow.Opacity, Is.EqualTo(1),
				"the arrow shows without hovering, as the WinForms combo box arrow does");
			Assert.That(chooser.HoverAffordances, Does.Not.Contain(chooser.DropdownArrow),
				"the arrow is not a hover affordance, so hover reveal never hides it");
			Assert.That(chooser.DropdownArrow.Bounds.Width, Is.GreaterThan(0),
				"the arrow takes up room in the row's layout");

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

			Assert.That(flyout.IsOpen, Is.True, "a click on the arrow opens the row's picker");
			Assert.That(flyout.Content, Is.TypeOf<FwOptionChooser>(),
				"the same option picker a click on the value opens");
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
			Assert.That(chooser.DropdownArrow.IsEffectivelyVisible, Is.True,
				"the arrow is visible on the empty row");
		}

		[AvaloniaTest]
		public void TheConfigureGear_SitsAfterTheArrow()
		{
			var field = new DetailField("test/MorphType", "Morph Type", "MorphType", null,
				DetailFieldKind.Chooser, EditorClassification.Known, "MorphType", null,
				HostRouting.Inherit, null,
				new List<DetailChoiceOption> { new DetailChoiceOption("r", "root") }, "r",
				chooserLinks: new List<DetailChooserLink>
				{
					new DetailChooserLink("Edit the Morpheme Types list", "morphTypeEdit")
				});
			var chooser = new FwChooserField(field, "MorphType", new FakeDetailEditContext(),
				request => { });
			Show(chooser);

			var gear = chooser.HoverAffordances.Single();
			var arrowLeft = chooser.DropdownArrow.TranslatePoint(new Point(0, 0), chooser);
			var gearLeft = gear.TranslatePoint(new Point(0, 0), chooser);
			Assert.That(gearLeft.Value.X, Is.GreaterThan(arrowLeft.Value.X),
				"the order is value, arrow, then the hover-revealed configure gear");
		}

		[AvaloniaTest]
		public void AValueWiderThanItsCell_IsShortened_SoTheArrowAndGearStayInView()
		{
			const string longName = "Inflectional affix attached to transitive verbs in the past";
			var field = new DetailField("test/MSA", "Grammatical Info.", "MSA", null,
				DetailFieldKind.Chooser, EditorClassification.Known, "MSA", null,
				HostRouting.Inherit, null,
				new List<DetailChoiceOption> { new DetailChoiceOption("long", longName) }, "long",
				chooserLinks: new List<DetailChooserLink>
				{
					new DetailChooserLink("Edit the Grammatical Categories list", "posEdit")
				});
			var chooser = new FwChooserField(field, "MSA", new FakeDetailEditContext(),
				request => { });
			// Stands in for the detail view's value column, which is as wide as the pane allows
			// and never scrolls sideways.
			var cell = new Border
			{
				Width = 160,
				HorizontalAlignment = HorizontalAlignment.Left,
				Child = chooser
			};
			var window = Show(cell);

			var rowRight = chooser.Bounds.Width;
			Assert.That(rowRight, Is.LessThanOrEqualTo(160),
				"precondition: the row is held to its cell");
			var value = chooser.GetVisualDescendants().OfType<TextBlock>()
				.Single(t => t.Text == longName);
			var valueRight = value.TranslatePoint(new Point(value.Bounds.Width, 0), chooser);
			var arrow = chooser.DropdownArrow;
			var arrowLeft = arrow.TranslatePoint(new Point(0, 0), chooser);
			var arrowRight = arrow.TranslatePoint(new Point(arrow.Bounds.Width, 0), chooser);
			var gear = chooser.HoverAffordances.Single();
			var gearRight = gear.TranslatePoint(new Point(gear.Bounds.Width, 0), chooser);

			Assert.That(arrowRight.Value.X, Is.LessThanOrEqualTo(rowRight),
				"the arrow stays inside the row, so the row still reads as a dropdown");
			Assert.That(gearRight.Value.X, Is.LessThanOrEqualTo(rowRight),
				"the configure gear stays inside the row too");
			Assert.That(valueRight.Value.X, Is.LessThanOrEqualTo(arrowLeft.Value.X),
				"the value gives up room to the arrow rather than running under it");
			Assert.That(value.TextTrimming, Is.EqualTo(TextTrimming.CharacterEllipsis),
				"the shortened value ends in an ellipsis, so it reads as cut short");

			DialogSnapshot.Capture(window, "LT-22666-02-long-value-keeps-the-arrow");
		}

		[AvaloniaTest]
		public void ChooserThatOpensNoPicker_DrawsNoArrow()
		{
			var readOnly = new FwChooserField(
				ChooserField("Morph Type", "MorphType", "n", isEditable: false), "MorphType",
				new FakeDetailEditContext());
			var noContext = new FwChooserField(ChooserField("Morph Type", "MorphType", "n"),
				"MorphType", null);

			Assert.That(readOnly.Flyout, Is.Null,
				"precondition: a field that is not editable opens no picker");
			Assert.That(readOnly.DropdownArrow, Is.Null, "no picker, so no arrow");
			Assert.That(noContext.Flyout, Is.Null,
				"precondition: a row with no edit context only displays its value");
			Assert.That(noContext.DropdownArrow, Is.Null, "no picker, so no arrow");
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
				"the text row draws no shapes at all, so it has no arrow");
			Assert.That(morphType.DropdownArrow, Is.Not.Null, "the Morph Type row has an arrow");
			Assert.That(msa.DropdownArrow, Is.Not.Null, "the Grammatical Info. row has an arrow");

			DialogSnapshot.Capture(window, "LT-22666-01-chooser-rows-with-arrows");
		}
	}
}
