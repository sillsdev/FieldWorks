// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.NUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NUnit.Framework;
using SIL.FieldWorks.Common.FwAvalonia;
using SIL.FieldWorks.Common.FwAvalonia.Detail;
using SIL.FieldWorks.Common.FwAvalonia.ViewDefinition;

namespace FwAvaloniaTests.Detail
{
	/// <summary>
	/// The Reversal Entries control (<see cref="FwReversalEntriesField"/>) rendered
	/// headlessly: its groups and rows, when a row commits, and the row jump. A recording
	/// fake stands in for the edit context, whose LCModel side is tested on its own.
	/// </summary>
	[TestFixture]
	public class FwReversalEntriesFieldTests
	{
		private const string FieldId = "Reversal";

		// Records every row commit and jump, in order, so a test can check which came first.
		private sealed class RecordingReversalContext : IDetailEditContext, IReversalEntryEditing
		{
			public readonly List<string> Events = new List<string>();

			public int Batches;

			// What every commit reports, so a test can play the context's other answers.
			public ReversalCommitOutcome Outcome = ReversalCommitOutcome.Staged;

			public ReversalCommitOutcome CommitRows(IReadOnlyList<KeyValuePair<string, string>> edits)
			{
				Batches++;
				foreach (var edit in edits)
					Events.Add("commit " + edit.Key + "=" + edit.Value);
				return Outcome;
			}

			public bool TryCommitRow(string rowKey, string typedText)
				=> CommitRows(new[] { new KeyValuePair<string, string>(rowKey, typedText) })
					== ReversalCommitOutcome.Staged;

			private int _issued;

			public string IssueAddRowKey(string rowKey) => "en-add" + ++_issued;

			public Guid? TryResolveMainEntryGuid(string rowKey) => Guid.Empty;

			public bool IsOpen => false;

			public bool TrySetText(DetailField field, string ws, string value) => false;

			public bool TrySetRichText(DetailField field, string ws, DetailRichTextValue value) => false;

			public bool TrySetOption(DetailField field, string optionKey) => false;

			public bool TryAddReferenceItem(DetailField field, string optionKey) => false;

			public bool TryRemoveReferenceItem(DetailField field, string optionKey) => false;

			public bool TryMoveReferenceItem(DetailField field, string optionKey, bool forward) => false;

			public bool TryResetReferenceOrder(DetailField field) => false;

			public IReadOnlyList<string> Validate() => Array.Empty<string>();

			public void Commit()
			{
			}

			public void Cancel()
			{
			}
		}

		private static DetailReversalGroup English(params string[] forms)
		{
			var rows = forms.Select((f, i) => new DetailReversalRow("en" + i, f, false)).ToList();
			rows.Add(new DetailReversalRow("en-add", string.Empty, true));
			return new DetailReversalGroup("en", "Eng", null, false, rows);
		}

		private static (FwReversalEntriesField Field, TextBox Other, Window Window) Show(
			IDetailEditContext context, List<string> jumps, params DetailReversalGroup[] groups)
		{
			Action<string> navigate = null;
			if (jumps != null)
				navigate = key => jumps.Add(key);
			var field = new FwReversalEntriesField("Reversal Entries", FieldId, groups, context,
				navigationRequested: navigate);
			var other = new TextBox();
			var panel = new StackPanel();
			panel.Children.Add(field);
			panel.Children.Add(other);
			var window = new Window { Content = panel, Width = 420, Height = 300 };
			window.Show();
			Dispatcher.UIThread.RunJobs();
			return (field, other, window);
		}

		private static T Find<T>(Control root, string automationId) where T : Control
			=> root.GetVisualDescendants().OfType<T>()
				.FirstOrDefault(c => AutomationProperties.GetAutomationId(c) == automationId);

		private static void TypeAndLeave(TextBox box, string text, TextBox other)
		{
			box.Focus();
			box.Text = text;
			other.Focus();
			Dispatcher.UIThread.RunJobs();
		}

		private static void CtrlClick(Window window, Control control)
		{
			var point = control.TranslatePoint(new Point(2, 2), window);
			Assert.That(point, Is.Not.Null, "the click target must be attached and laid out");
			window.MouseDown(point.Value, MouseButton.Left, RawInputModifiers.Control);
			window.MouseUp(point.Value, MouseButton.Left, RawInputModifiers.Control);
			Dispatcher.UIThread.RunJobs();
		}

		[AvaloniaTest]
		public void AGroup_ShowsItsEntries_ThenOneAddRow_UnderOneLabel()
		{
			var (field, _, _) = Show(new RecordingReversalContext(), null, English("dwelling", "abode"));

			Assert.That(Find<TextBox>(field, "Reversal.en.0").Text, Is.EqualTo("dwelling"));
			Assert.That(Find<TextBox>(field, "Reversal.en.1").Text, Is.EqualTo("abode"));
			Assert.That(Find<TextBox>(field, "Reversal.en.Add").Text, Is.Empty);
			Assert.That(field.GetVisualDescendants().OfType<TextBlock>().Count(t => t.Text == "Eng"), Is.EqualTo(1),
				"the abbreviation labels the group once, not every entry");
		}

		[AvaloniaTest]
		public void AGroupsSlots_ShareOneLine_WithABarBetweenEachPair()
		{
			var (field, _, window) = Show(new RecordingReversalContext(), null, English("dwelling", "abode"));
			var group = Find<Panel>(field, "Reversal.en");
			var first = Find<TextBox>(field, "Reversal.en.0");
			var second = Find<TextBox>(field, "Reversal.en.1");
			var add = Find<TextBox>(field, "Reversal.en.Add");

			Assert.That(group.Children.OfType<Border>().Count(), Is.EqualTo(2),
				"three slots, so two bars");
			Assert.That(second.TranslatePoint(new Point(0, 0), window).Value.Y,
				Is.EqualTo(first.TranslatePoint(new Point(0, 0), window).Value.Y), "short entries share a line");
			Assert.That(add.TranslatePoint(new Point(0, 0), window).Value.X,
				Is.GreaterThan(second.TranslatePoint(new Point(0, 0), window).Value.X), "the add slot comes last");
		}

		// A text-sized editor clips a caret at the end of its text, and an empty one has no room
		// for a caret at all, so each slot's text area must be wider than its text.
		[AvaloniaTest]
		public void EverySlot_LeavesRoomForTheCaretAfterItsText()
		{
			var (field, _, _) = Show(new RecordingReversalContext(), null, English("Antarctica"));

			foreach (var id in new[] { "Reversal.en.0", "Reversal.en.Add" })
			{
				var box = Find<TextBox>(field, id);
				box.Focus();
				box.CaretIndex = box.Text?.Length ?? 0;
				Dispatcher.UIThread.RunJobs();
				var presenter = box.GetVisualDescendants()
					.OfType<Avalonia.Controls.Presenters.TextPresenter>().Single();

				Assert.That(presenter.Bounds.Width,
					Is.GreaterThanOrEqualTo(presenter.DesiredSize.Width + FwAvaloniaDensity.CaretAllowance), id);
			}
		}

		[AvaloniaTest]
		public void ALongEntry_StaysOnOneLine_InsideItsSlot()
		{
			var longForm = string.Join(" ", Enumerable.Repeat("dwelling", 30));
			var (field, _, _) = Show(new RecordingReversalContext(), null, English("home", longForm));

			Assert.That(Find<TextBox>(field, "Reversal.en.1").Bounds.Height,
				Is.EqualTo(Find<TextBox>(field, "Reversal.en.0").Bounds.Height),
				"text wider than the line does not wrap inside its slot");
		}

		[AvaloniaTest]
		public void TheAddSlot_FillsTheRestOfItsLine_AndEntrySlotsDoNot()
		{
			var (field, _, window) = Show(new RecordingReversalContext(), null, English("dwelling"));
			var group = Find<Panel>(field, "Reversal.en");
			var entry = Find<TextBox>(field, "Reversal.en.0");
			var add = Find<TextBox>(field, "Reversal.en.Add");

			Assert.That(add.Bounds.Right, Is.EqualTo(group.Bounds.Width).Within(0.5),
				"the add slot reaches the end of its line");
			Assert.That(add.Bounds.Width, Is.GreaterThan(add.DesiredSize.Width));
			Assert.That(entry.Bounds.Width, Is.EqualTo(entry.DesiredSize.Width).Within(0.5),
				"an entry slot stays as wide as its text");
		}

		[AvaloniaTest]
		public void AfterGrowth_OnlyTheNewLastSlotStretches()
		{
			var (field, _, _) = Show(new RecordingReversalContext(), null, English());
			var group = Find<Panel>(field, "Reversal.en");
			var typed = Find<TextBox>(field, "Reversal.en.Add");

			typed.Focus();
			typed.Text = "home";
			Dispatcher.UIThread.RunJobs();
			var fresh = Find<TextBox>(field, "Reversal.en.Add1");

			Assert.That(typed.Bounds.Width, Is.EqualTo(typed.DesiredSize.Width).Within(0.5));
			Assert.That(fresh.Bounds.Right, Is.EqualTo(group.Bounds.Width).Within(0.5));
		}

		[AvaloniaTest]
		public void ALoneAddSlot_HasNoBar()
		{
			var (field, _, _) = Show(new RecordingReversalContext(), null, English());

			Assert.That(Find<Panel>(field, "Reversal.en").Children.OfType<Border>(), Is.Empty);
		}

		[AvaloniaTest]
		public void ClickingAGroupsFreeSpace_StartsTypingInItsAddSlot()
		{
			var (field, _, window) = Show(new RecordingReversalContext(), null, English("dwelling"));
			var group = Find<Panel>(field, "Reversal.en");
			var point = group.TranslatePoint(new Point(group.Bounds.Width - 2, 2), window);

			window.MouseDown(point.Value, MouseButton.Left);
			window.MouseUp(point.Value, MouseButton.Left);
			Dispatcher.UIThread.RunJobs();

			Assert.That(Find<TextBox>(field, "Reversal.en.Add").IsFocused, Is.True);
		}

		[AvaloniaTest]
		public void EachIndex_IsItsOwnGroup()
		{
			var french = new DetailReversalGroup("fr", "Fre", null, false,
				new[] { new DetailReversalRow("fr0", "maison", false), new DetailReversalRow("fr-add", "", true) });

			var (field, _, _) = Show(new RecordingReversalContext(), null, English("house"), french);

			Assert.That(Find<Panel>(field, "Reversal.en"), Is.Not.Null);
			Assert.That(Find<Panel>(field, "Reversal.fr"), Is.Not.Null);
			Assert.That(Find<TextBox>(field, "Reversal.fr.0").Text, Is.EqualTo("maison"));
		}

		[AvaloniaTest]
		public void OtherWritingSystemForms_ShowAsAReadOnlySuffix()
		{
			var rows = new[]
			{
				new DetailReversalRow("en0", "house", false,
					new[] { new DetailReversalAlternative("EnGB", "houze", null) }),
				new DetailReversalRow("en1", "home", false),
				new DetailReversalRow("en-add", "", true)
			};
			var (field, _, _) = Show(new RecordingReversalContext(), null,
				new DetailReversalGroup("en", "Eng", null, false, rows));

			var suffix = Find<TextBlock>(field, "Reversal.en.0.OtherWs");
			Assert.That(suffix, Is.Not.Null);
			Assert.That(string.Concat(suffix.Inlines.OfType<Avalonia.Controls.Documents.Run>().Select(r => r.Text)),
				Is.EqualTo("[EnGB houze]"));
			Assert.That(Find<TextBlock>(field, "Reversal.en.1.OtherWs"), Is.Null, "an entry with no alternatives has none");
			Assert.That(Find<TextBlock>(field, "Reversal.en.Add.OtherWs"), Is.Null, "an add row has none");
			Assert.That(field.GetVisualDescendants().OfType<TextBox>().Any(b => b.Text?.Contains("houze") == true),
				Is.False, "the alternatives are display text, never an editor");
		}

		[AvaloniaTest]
		public void AChangedRow_CommitsOnceWhenItLosesFocus()
		{
			var context = new RecordingReversalContext();
			var (field, other, _) = Show(context, null, English("dwelling"));
			var add = Find<TextBox>(field, "Reversal.en.Add");

			add.Focus();
			add.Text = "h";
			add.Text = "home";
			Assert.That(context.Events, Is.Empty, "typing alone commits nothing");
			other.Focus();
			Dispatcher.UIThread.RunJobs();

			Assert.That(context.Events, Is.EqualTo(new[] { "commit en-add=home" }));

			add.Focus();
			other.Focus();
			Dispatcher.UIThread.RunJobs();
			Assert.That(context.Events, Has.Count.EqualTo(1), "leaving again without a change commits nothing more");
		}

		[AvaloniaTest]
		public void MovingBetweenSlots_CommitsNothing_UntilFocusLeavesTheField()
		{
			var context = new RecordingReversalContext();
			var (field, other, _) = Show(context, null, English("dwelling"));
			var entry = Find<TextBox>(field, "Reversal.en.0");
			var add = Find<TextBox>(field, "Reversal.en.Add");

			entry.Focus();
			entry.Text = "abode";
			add.Focus();
			add.Text = "home";
			entry.Focus();
			Dispatcher.UIThread.RunJobs();
			Assert.That(context.Events, Is.Empty, "focus is still inside the field");

			other.Focus();
			Dispatcher.UIThread.RunJobs();
			Assert.That(context.Events, Is.EqualTo(new[] { "commit en0=abode", "commit en-add=home" }),
				"leaving the field commits every changed slot, in order");
			Assert.That(context.Batches, Is.EqualTo(1), "the changed slots are saved as one change");
		}

		[AvaloniaTest]
		public void Escape_RestoresEverySlotsSavedText_AndSavesNothing()
		{
			var context = new RecordingReversalContext();
			var (field, other, _) = Show(context, null, English("dwelling", "abode"));
			var first = Find<TextBox>(field, "Reversal.en.0");
			var second = Find<TextBox>(field, "Reversal.en.1");
			TypeAndLeave(first, "house", other);
			first.Focus();
			first.Text = "home";
			second.Focus();
			second.Text = "hut";

			Press(second, Key.Escape);
			other.Focus();
			Dispatcher.UIThread.RunJobs();

			Assert.That(first.Text, Is.EqualTo("house"), "the text saved earlier stays");
			Assert.That(second.Text, Is.EqualTo("abode"));
			Assert.That(context.Events, Is.EqualTo(new[] { "commit en0=house" }),
				"nothing typed since the last save is saved");
		}

		// Text that changes nothing is not an edit: reporting it as held would let it take
		// every Undo while the slot keeps it.
		[AvaloniaTest]
		public void TextThatChangesNothing_IsNotHeld_AndIsNotOfferedAgain()
		{
			var context = new RecordingReversalContext { Outcome = ReversalCommitOutcome.Unchanged };
			var (field, _, _) = Show(context, null, English("dwelling"));
			var add = Find<TextBox>(field, "Reversal.en.Add");
			add.Text = "   ";

			Assert.That(field.CommitPendingEdits(), Is.False, "nothing differs from what is saved");
			Assert.That(field.CommitPendingEdits(), Is.False);
			Assert.That(context.Batches, Is.EqualTo(1), "the text is offered once, not on every save");
			Assert.That(add.Text, Is.EqualTo("   "), "what was typed stays in the slot");
		}

		// A failed save spends one gesture on the edit it lost, then the slot shows what is
		// saved, so later saves and Undos do not keep failing on it.
		[AvaloniaTest]
		public void AFailedSave_IsHeldOnce_ThenTheSlotShowsWhatIsSaved()
		{
			var context = new RecordingReversalContext { Outcome = ReversalCommitOutcome.Failed };
			var (field, _, _) = Show(context, null, English("dwelling"));
			var entry = Find<TextBox>(field, "Reversal.en.0");
			entry.Text = "abode";

			Assert.That(field.CommitPendingEdits(), Is.True, "the lost edit was held");
			Assert.That(entry.Text, Is.EqualTo("dwelling"), "the slot shows what is saved again");
			Assert.That(field.CommitPendingEdits(), Is.False, "and holds nothing after that");
			Assert.That(context.Batches, Is.EqualTo(1));
		}

		[AvaloniaTest]
		public void CommitPendingEdits_SavesWhileFocusIsStillInside()
		{
			var context = new RecordingReversalContext();
			var (field, other, _) = Show(context, null, English("dwelling"));
			var entry = Find<TextBox>(field, "Reversal.en.0");
			entry.Focus();
			entry.Text = "house";

			field.CommitPendingEdits();
			Assert.That(entry.IsFocused, Is.True);
			other.Focus();
			Dispatcher.UIThread.RunJobs();

			Assert.That(context.Events, Is.EqualTo(new[] { "commit en0=house" }),
				"leaving afterwards saves nothing more");
		}

		[AvaloniaTest]
		public void TypingIntoTheAddSlot_OpensAFreshOne_WithoutSaving()
		{
			var context = new RecordingReversalContext();
			var (field, _, _) = Show(context, null, English("dwelling"));
			var add = Find<TextBox>(field, "Reversal.en.Add");

			add.Focus();
			add.Text = "h";
			Dispatcher.UIThread.RunJobs();

			var fresh = Find<TextBox>(field, "Reversal.en.Add1");
			Assert.That(fresh, Is.Not.Null, "the first keystroke opens another empty slot");
			Assert.That(fresh.Text, Is.Empty);
			Assert.That(Find<Panel>(field, "Reversal.en").Children.OfType<Border>().Count(), Is.EqualTo(2),
				"the new slot is joined to the line by a bar");
			Assert.That(add.IsFocused, Is.True, "typing continues in the same slot");
			Assert.That(context.Events, Is.Empty, "nothing is saved while typing");
		}

		[AvaloniaTest]
		public void FurtherKeystrokes_OpenNoMoreSlots()
		{
			var (field, _, _) = Show(new RecordingReversalContext(), null, English());
			var add = Find<TextBox>(field, "Reversal.en.Add");

			add.Focus();
			add.Text = "h";
			add.Text = "ho";
			add.Text = "home";
			Dispatcher.UIThread.RunJobs();

			Assert.That(field.GetVisualDescendants().OfType<TextBox>().Count(), Is.EqualTo(2));
		}

		[AvaloniaTest]
		public void EachNewSlot_SavesWithItsOwnKey_WhenFocusLeaves()
		{
			var context = new RecordingReversalContext();
			var (field, other, _) = Show(context, null, English());

			// TextChanged arrives through the dispatcher, so each keystroke is run before the
			// next step.
			var add = Find<TextBox>(field, "Reversal.en.Add");
			add.Focus();
			add.Text = "one";
			Dispatcher.UIThread.RunJobs();
			var second = Find<TextBox>(field, "Reversal.en.Add1");
			second.Focus();
			second.Text = "two";
			Dispatcher.UIThread.RunJobs();
			Assert.That(Find<TextBox>(field, "Reversal.en.Add2"), Is.Not.Null, "typing in the new slot opens a third");
			Assert.That(context.Events, Is.Empty);

			other.Focus();
			Dispatcher.UIThread.RunJobs();

			Assert.That(context.Events, Is.EqualTo(new[] { "commit en-add=one", "commit en-add1=two" }),
				"each typed slot saves under its own key; the empty last slot saves nothing");
		}

		[AvaloniaTest]
		public void AnAddSlotEmptiedAgain_IsRemovedWhenTheUserMovesOn()
		{
			var context = new RecordingReversalContext();
			var (field, _, _) = Show(context, null, English("dwelling"));
			var add = Find<TextBox>(field, "Reversal.en.Add");

			add.Focus();
			add.Text = "h";
			Dispatcher.UIThread.RunJobs();
			add.Text = string.Empty;
			Dispatcher.UIThread.RunJobs();
			Find<TextBox>(field, "Reversal.en.Add1").Focus();
			Dispatcher.UIThread.RunJobs();

			Assert.That(Find<TextBox>(field, "Reversal.en.Add"), Is.Null);
			Assert.That(Find<Panel>(field, "Reversal.en").Children.OfType<Border>().Count(), Is.EqualTo(1),
				"the removed slot takes its bar with it");
			Assert.That(context.Events, Is.Empty);
		}

		private static void Press(TextBox box, Key key, KeyModifiers modifiers = KeyModifiers.None)
		{
			box.RaiseEvent(new KeyEventArgs
			{
				RoutedEvent = InputElement.KeyDownEvent,
				Key = key,
				KeyModifiers = modifiers,
				Source = box
			});
			Dispatcher.UIThread.RunJobs();
		}

		private static void PlaceCaret(TextBox box, int caret)
		{
			box.Focus();
			box.CaretIndex = caret;
			box.SelectionStart = caret;
			box.SelectionEnd = caret;
		}

		private static DetailReversalGroup French(params string[] forms)
		{
			var rows = forms.Select((f, i) => new DetailReversalRow("fr" + i, f, false)).ToList();
			rows.Add(new DetailReversalRow("fr-add", string.Empty, true));
			return new DetailReversalGroup("fr", "Fre", null, false, rows);
		}

		[AvaloniaTest]
		public void LeftAtASlotsStart_MovesToTheEndOfThePreviousSlot()
		{
			var (field, _, _) = Show(new RecordingReversalContext(), null, English("dwelling", "abode"));
			var first = Find<TextBox>(field, "Reversal.en.0");
			PlaceCaret(Find<TextBox>(field, "Reversal.en.1"), 0);

			Press(Find<TextBox>(field, "Reversal.en.1"), Key.Left);

			Assert.That(first.IsFocused, Is.True);
			Assert.That(first.CaretIndex, Is.EqualTo("dwelling".Length));
		}

		[AvaloniaTest]
		public void RightAtASlotsEnd_MovesToTheStartOfTheNextSlot()
		{
			var (field, _, _) = Show(new RecordingReversalContext(), null, English("dwelling", "abode"));
			var second = Find<TextBox>(field, "Reversal.en.1");
			var first = Find<TextBox>(field, "Reversal.en.0");
			PlaceCaret(first, "dwelling".Length);

			Press(first, Key.Right);

			Assert.That(second.IsFocused, Is.True);
			Assert.That(second.CaretIndex, Is.Zero);
		}

		private static void Tab(Window window, bool shift = false)
		{
			window.KeyPressQwerty(PhysicalKey.Tab, shift ? RawInputModifiers.Shift : RawInputModifiers.None);
			Dispatcher.UIThread.RunJobs();
		}

		private static string FocusedId(Window window)
			=> window.FocusManager?.GetFocusedElement() is Control focused
				? AutomationProperties.GetAutomationId(focused)
				: null;

		[AvaloniaTest]
		public void Tab_VisitsEverySlotInOrder_IncludingAddSlotsOpenedWhileTyping()
		{
			var (field, _, window) = Show(new RecordingReversalContext(), null,
				English("dwelling"), French("maison"));
			var add = Find<TextBox>(field, "Reversal.en.Add");
			add.Focus();
			add.Text = "home";
			Dispatcher.UIThread.RunJobs();
			Find<TextBox>(field, "Reversal.en.0").Focus();

			var visited = new List<string>();
			for (var i = 0; i < 4; i++)
			{
				Tab(window);
				visited.Add(FocusedId(window));
			}

			Assert.That(visited, Is.EqualTo(new[]
			{
				"Reversal.en.Add", "Reversal.en.Add1", "Reversal.fr.0", "Reversal.fr.Add"
			}));
		}

		[AvaloniaTest]
		public void ShiftTab_VisitsTheSlotsInReverse()
		{
			var (field, _, window) = Show(new RecordingReversalContext(), null,
				English("dwelling"), French("maison"));
			Find<TextBox>(field, "Reversal.fr.Add").Focus();

			var visited = new List<string>();
			for (var i = 0; i < 3; i++)
			{
				Tab(window, shift: true);
				visited.Add(FocusedId(window));
			}

			Assert.That(visited, Is.EqualTo(new[] { "Reversal.fr.0", "Reversal.en.Add", "Reversal.en.0" }));
		}

		[AvaloniaTest]
		public void Tab_MovesMidText_WithoutEditingTheSlot()
		{
			var (field, _, window) = Show(new RecordingReversalContext(), null, English("dwelling", "abode"));
			var first = Find<TextBox>(field, "Reversal.en.0");
			PlaceCaret(first, 3);

			Tab(window);

			Assert.That(FocusedId(window), Is.EqualTo("Reversal.en.1"));
			Assert.That(first.Text, Is.EqualTo("dwelling"), "Tab is navigation, never typed text");
		}

		[AvaloniaTest]
		public void TabFromTheLastSlot_LeavesTheField_AndSavesIt()
		{
			var context = new RecordingReversalContext();
			var (field, other, window) = Show(context, null, English("dwelling"));
			var entry = Find<TextBox>(field, "Reversal.en.0");
			entry.Focus();
			entry.Text = "house";
			Tab(window);
			Assert.That(context.Events, Is.Empty, "moving to the add slot stays inside the field");

			Tab(window);

			Assert.That(other.IsFocused, Is.True, "Tab from the final add slot goes to the next control");
			Assert.That(context.Events, Is.EqualTo(new[] { "commit en0=house" }));
		}

		[AvaloniaTest]
		public void ShiftTabFromTheFirstSlot_LeavesTheField()
		{
			var field = new FwReversalEntriesField("Reversal Entries", FieldId,
				new[] { English("dwelling") }, new RecordingReversalContext());
			var before = new TextBox();
			var panel = new StackPanel();
			panel.Children.Add(before);
			panel.Children.Add(field);
			var window = new Window { Content = panel, Width = 420, Height = 300 };
			window.Show();
			Dispatcher.UIThread.RunJobs();
			Find<TextBox>(field, "Reversal.en.0").Focus();

			Tab(window, shift: true);

			Assert.That(before.IsFocused, Is.True);
		}

		// The detail view orders Tab by row, so a slot opened after the view built the row must
		// still sort with its row.
		[AvaloniaTest]
		public void InTheDetailView_TabFromAnAddSlotOpenedWhileTyping_MovesToTheNextRow()
		{
			var context = new RecordingReversalContext();
			var reversal = new DetailField("Reversal", "Reversal Entries", "ReferringReversalIndexEntries",
				null, DetailFieldKind.Custom, EditorClassification.Known, FieldId, null, HostRouting.Inherit,
				null, null, null, objectHvo: 1,
				controlFactory: render => new FwReversalEntriesField("Reversal Entries", FieldId,
					new[] { English("dwelling") }, context));
			var next = new DetailField("Next", "Next", "Next", null, DetailFieldKind.Text,
				EditorClassification.Known, "Next", null, HostRouting.Inherit,
				new List<DetailWsValue> { new DetailWsValue("vern", "value") }, null, null, objectHvo: 1);
			var model = new DetailModel("LexSense", "Normal", new List<DetailField> { reversal, next },
				new List<ViewDiagnostic>());
			var view = new DataTree(model, editContext: context);
			var window = new Window { Content = view, Width = 480, Height = 300 };
			window.Show();
			Dispatcher.UIThread.RunJobs();
			var add = Find<TextBox>(view, "Reversal.en.Add");
			add.Focus();
			add.Text = "home";
			Dispatcher.UIThread.RunJobs();

			Tab(window);
			Assert.That(FocusedId(window), Is.EqualTo("Reversal.en.Add1"));
			Tab(window);

			Assert.That(FocusedId(window), Is.EqualTo("Next.vern"));
		}

		// A slot holds what is typed with no session open, so only this tells the host to hold
		// a refresh that would save the half-typed text and rebuild under the caret.
		[AvaloniaTest]
		public void InTheDetailView_TextTypedIntoASlot_IsUnsubmittedUntilFocusLeavesTheField()
		{
			var context = new RecordingReversalContext();
			var reversal = new DetailField("Reversal", "Reversal Entries", "ReferringReversalIndexEntries",
				null, DetailFieldKind.Custom, EditorClassification.Known, FieldId, null, HostRouting.Inherit,
				null, null, null, objectHvo: 1,
				controlFactory: render => new FwReversalEntriesField("Reversal Entries", FieldId,
					new[] { English("dwelling") }, context));
			var next = new DetailField("Next", "Next", "Next", null, DetailFieldKind.Text,
				EditorClassification.Known, "Next", null, HostRouting.Inherit,
				new List<DetailWsValue> { new DetailWsValue("vern", "value") }, null, null, objectHvo: 1);
			var model = new DetailModel("LexSense", "Normal", new List<DetailField> { reversal, next },
				new List<ViewDiagnostic>());
			var view = new DataTree(model, editContext: context);
			var window = new Window { Content = view, Width = 480, Height = 300 };
			window.Show();
			Dispatcher.UIThread.RunJobs();
			var entry = Find<TextBox>(view, "Reversal.en.0");
			Assert.That(view.HasUnsubmittedText, Is.False, "precondition: nothing typed yet");

			entry.Focus();
			entry.Text = "dwel";
			Dispatcher.UIThread.RunJobs();
			Assert.That(view.HasUnsubmittedText, Is.True, "the slot holds text no session has seen");

			Find<TextBox>(view, "Next.vern").Focus();
			Dispatcher.UIThread.RunJobs();
			Assert.That(context.Events, Is.EqualTo(new[] { "commit en0=dwel" }));
			Assert.That(view.HasUnsubmittedText, Is.False, "leaving the field offered the text");
		}

		// Text that changes nothing opens no session, so no edit completes to release a refresh
		// held while the slot held it; leaving the field must release it instead.
		[AvaloniaTest]
		public void InTheDetailView_LeavingWithTextThatChangesNothing_ReleasesAHeldRefresh()
		{
			var context = new RecordingReversalContext { Outcome = ReversalCommitOutcome.Unchanged };
			var reversal = new DetailField("Reversal", "Reversal Entries", "ReferringReversalIndexEntries",
				null, DetailFieldKind.Custom, EditorClassification.Known, FieldId, null, HostRouting.Inherit,
				null, null, null, objectHvo: 1,
				controlFactory: render => new FwReversalEntriesField("Reversal Entries", FieldId,
					new[] { English("dwelling") }, context));
			var next = new DetailField("Next", "Next", "Next", null, DetailFieldKind.Text,
				EditorClassification.Known, "Next", null, HostRouting.Inherit,
				new List<DetailWsValue> { new DetailWsValue("vern", "value") }, null, null, objectHvo: 1);
			var model = new DetailModel("LexSense", "Normal", new List<DetailField> { reversal, next },
				new List<ViewDiagnostic>());
			var view = new DataTree(model, editContext: context);
			var window = new Window { Content = view, Width = 480, Height = 300 };
			window.Show();
			Dispatcher.UIThread.RunJobs();
			var released = 0;
			view.InteractionCompleted += (s, e) => released++;
			var entry = Find<TextBox>(view, "Reversal.en.0");
			var add = Find<TextBox>(view, "Reversal.en.Add");

			add.Focus();
			add.Text = "   ";
			entry.Focus();
			Dispatcher.UIThread.RunJobs();
			Assert.That(released, Is.Zero, "moving between slots keeps the text held");

			Find<TextBox>(view, "Next.vern").Focus();
			Dispatcher.UIThread.RunJobs();
			Assert.That(context.Batches, Is.EqualTo(1), "precondition: the text was offered");
			Assert.That(view.HasUnsubmittedText, Is.False);
			Assert.That(released, Is.GreaterThan(0), "the view reports itself idle again");
		}

		[AvaloniaTest]
		public void Enter_DoesNothing()
		{
			var context = new RecordingReversalContext();
			var (field, _, window) = Show(context, null, English("dwelling"));
			var box = Find<TextBox>(field, "Reversal.en.0");
			var reachedHost = 0;
			window.AddHandler(InputElement.KeyDownEvent, (s, e) => reachedHost++, RoutingStrategies.Bubble);
			box.Focus();
			box.Text = "house";
			PlaceCaret(box, 2);

			Press(box, Key.Enter);
			Press(box, Key.Enter, KeyModifiers.Control);

			Assert.That(reachedHost, Is.Zero, "Enter never reaches the view, so it saves nothing");
			Assert.That(box.Text, Is.EqualTo("house"));
			Assert.That(box.IsFocused, Is.True);
			Assert.That(context.Events, Is.Empty);
		}

		[AvaloniaTest]
		public void HomeAndEnd_GoToTheEdgesOfTheLine_AcrossSlots()
		{
			var (field, _, _) = Show(new RecordingReversalContext(), null, English("dwelling", "abode"));
			var first = Find<TextBox>(field, "Reversal.en.0");
			var middle = Find<TextBox>(field, "Reversal.en.1");
			var add = Find<TextBox>(field, "Reversal.en.Add");

			PlaceCaret(middle, 2);
			Press(middle, Key.Home);
			Assert.That(first.IsFocused, Is.True);
			Assert.That(first.CaretIndex, Is.Zero);

			PlaceCaret(middle, 2);
			Press(middle, Key.End);
			Assert.That(add.IsFocused, Is.True, "the line ends with the add slot");
			Assert.That(add.CaretIndex, Is.Zero);

			PlaceCaret(first, 3);
			Press(first, Key.End);
			PlaceCaret(add, 0);
			Press(add, Key.Home);
			Assert.That(first.IsFocused, Is.True);
		}

		[AvaloniaTest]
		public void HomeAndEnd_StayOnTheirOwnLine_WhenTheGroupWraps()
		{
			var forms = Enumerable.Range(0, 12).Select(i => "dwellingplace" + i).ToArray();
			var (field, _, _) = Show(new RecordingReversalContext(), null, English(forms));
			var boxes = Enumerable.Range(0, forms.Length)
				.Select(i => Find<TextBox>(field, "Reversal.en." + i)).ToList();
			var group = Find<Panel>(field, "Reversal.en");
			double Top(TextBox box) => box.TranslatePoint(new Point(0, 0), group).Value.Y;
			var firstLineTop = Top(boxes[0]);
			var onSecondLine = boxes.Where(b => Top(b) > firstLineTop).ToList();
			Assert.That(onSecondLine, Is.Not.Empty, "precondition: the group wraps");
			var secondLine = onSecondLine.Where(b => Top(b).Equals(Top(onSecondLine[0]))).ToList();

			var current = secondLine.Last();
			PlaceCaret(current, 1);
			Press(current, Key.Home);
			Assert.That(secondLine[0].IsFocused, Is.True, "Home goes to the start of this line, not the group");

			PlaceCaret(boxes[0], 1);
			Press(boxes[0], Key.End);
			var firstLine = boxes.Where(b => Top(b).Equals(firstLineTop)).ToList();
			Assert.That(firstLine.Last().IsFocused, Is.True, "End goes to the end of this line");
			Assert.That(firstLine.Last().CaretIndex, Is.EqualTo(firstLine.Last().Text.Length));
		}

		[AvaloniaTest]
		public void ModifiedHomeAndEnd_StayInTheSlot()
		{
			var (field, _, _) = Show(new RecordingReversalContext(), null, English("dwelling", "abode"));
			var middle = Find<TextBox>(field, "Reversal.en.1");

			PlaceCaret(middle, 2);
			Press(middle, Key.Home, KeyModifiers.Shift);

			Assert.That(middle.IsFocused, Is.True);
		}

		// Every slot of the field, in build order; a row's read-only suffix is a TextBlock, so
		// the text boxes are exactly the slots.
		private static List<TextBox> Slots(Control field)
			=> field.GetVisualDescendants().OfType<TextBox>().ToList();

		private static TextBox FocusedSlot(Window window)
			=> window.FocusManager?.GetFocusedElement() as TextBox;

		private static void Click(Window window, Control control)
		{
			var point = control.TranslatePoint(new Point(2, 2), window);
			Assert.That(point, Is.Not.Null, "the click target must be attached and laid out");
			window.MouseDown(point.Value, MouseButton.Left);
			window.MouseUp(point.Value, MouseButton.Left);
			Dispatcher.UIThread.RunJobs();
		}

		// A group wide enough to wrap, so the field has more than one visual line.
		private static (FwReversalEntriesField Field, Window Window, List<TextBox> FirstLine,
			List<TextBox> SecondLine) ShowWrappingGroup()
		{
			var forms = Enumerable.Range(0, 12).Select(i => "dwellingplace" + i).ToArray();
			var (field, _, window) = Show(new RecordingReversalContext(), null, English(forms));
			var group = Find<Panel>(field, "Reversal.en");
			var slots = Slots(field);
			double Top(TextBox box) => box.TranslatePoint(new Point(0, 0), group).Value.Y;
			var firstTop = Top(slots[0]);
			var below = slots.Where(box => Top(box) > firstTop).ToList();
			Assert.That(below, Is.Not.Empty, "precondition: the group wraps");
			var secondTop = Top(below[0]);
			return (field, window,
				slots.Where(box => Top(box).Equals(firstTop)).ToList(),
				slots.Where(box => Top(box).Equals(secondTop)).ToList());
		}

		[AvaloniaTest]
		public void UpAndDown_MoveBetweenTheLinesOfAWrappingGroup()
		{
			var (_, window, firstLine, secondLine) = ShowWrappingGroup();
			var start = secondLine[0];

			PlaceCaret(start, 1);
			Press(start, Key.Up);
			Assert.That(firstLine, Does.Contain(FocusedSlot(window)), "Up moves to the line above");

			Press(FocusedSlot(window), Key.Down);
			Assert.That(secondLine, Does.Contain(FocusedSlot(window)), "Down moves back down");
		}

		[AvaloniaTest]
		public void Down_MovesIntoTheNextGroup_AndUpComesBack()
		{
			var (field, _, window) = Show(new RecordingReversalContext(), null,
				English("dwelling"), French("maison"));
			var start = Find<TextBox>(field, "Reversal.en.0");

			PlaceCaret(start, 2);
			Press(start, Key.Down);
			Assert.That(FocusedId(window), Does.StartWith("Reversal.fr."),
				"the next line is the next group's");

			Press(FocusedSlot(window), Key.Up);
			Assert.That(FocusedId(window), Does.StartWith("Reversal.en."));
		}

		[AvaloniaTest]
		public void ARunOfUpAndDown_KeepsTheHorizontalPositionItStartedFrom()
		{
			var (_, window, firstLine, _) = ShowWrappingGroup();
			var start = firstLine.Last();
			PlaceCaret(start, start.Text.Length);

			Press(start, Key.Down);
			Press(FocusedSlot(window), Key.Up);

			Assert.That(FocusedSlot(window), Is.SameAs(start),
				"the caret returns to where the run started, not to the slot under the line below");
			Assert.That(start.CaretIndex, Is.EqualTo(start.Text.Length));
		}

		[AvaloniaTest]
		public void AClick_RestartsThePositionUpAndDownNavigateBy()
		{
			var (_, window, firstLine, secondLine) = ShowWrappingGroup();
			var start = firstLine.Last();
			PlaceCaret(start, start.Text.Length);
			Press(start, Key.Down);

			Click(window, secondLine[0]);
			Press(secondLine[0], Key.Up);

			Assert.That(FocusedSlot(window), Is.SameAs(firstLine[0]),
				"Up follows the click's own position, not the run it interrupted");
		}

		// A mouse-drag selection cannot be driven headlessly, and a key-made one would clear the
		// run by itself. The caret goes at the selection's start, where it does not collapse it.
		private static void PlaceSelection(TextBox box, int caret, int start, int end)
		{
			box.Focus();
			box.SelectionStart = start;
			box.SelectionEnd = end;
			box.CaretIndex = caret;
			Assert.That(box.SelectionStart, Is.Not.EqualTo(box.SelectionEnd),
				"precondition: the slot holds a selection");
			Assert.That(box.CaretIndex, Is.EqualTo(caret), "precondition: the caret is where it was put");
		}

		[AvaloniaTest]
		public void AnArrowWithASelection_OnlyCollapsesIt_AndTheNextPressMoves()
		{
			var (field, _, _) = Show(new RecordingReversalContext(), null, English("dwelling", "abode"));
			var first = Find<TextBox>(field, "Reversal.en.0");
			var second = Find<TextBox>(field, "Reversal.en.1");
			PlaceSelection(second, 0, 0, "abode".Length);

			Press(second, Key.Left);

			Assert.That(second.SelectionStart, Is.EqualTo(second.SelectionEnd), "the selection is gone");
			Assert.That(second.IsFocused, Is.True, "the first press collapses and goes no further");
			Assert.That(second.CaretIndex, Is.Zero, "Left collapses to the selection's start");

			Press(second, Key.Left);

			Assert.That(first.IsFocused, Is.True, "the next press moves as usual");
			Assert.That(first.CaretIndex, Is.EqualTo("dwelling".Length));
		}

		[AvaloniaTest]
		public void RightWithASelection_CollapsesToItsEnd()
		{
			var (field, _, _) = Show(new RecordingReversalContext(), null, English("dwelling", "abode"));
			var second = Find<TextBox>(field, "Reversal.en.1");
			PlaceSelection(second, 0, 0, "abode".Length);

			Press(second, Key.Right);

			Assert.That(second.IsFocused, Is.True);
			Assert.That(second.CaretIndex, Is.EqualTo("abode".Length));
			Assert.That(second.SelectionStart, Is.EqualTo(second.SelectionEnd));
		}

		[AvaloniaTest]
		public void ASelection_RestartsThePositionUpAndDownNavigateBy()
		{
			var (_, window, firstLine, secondLine) = ShowWrappingGroup();
			var start = firstLine.Last();
			PlaceCaret(start, start.Text.Length);
			Press(start, Key.Down);
			var target = secondLine[0];
			PlaceSelection(target, 0, 0, target.Text.Length);

			Press(target, Key.Up);
			Assert.That(target.SelectionStart, Is.EqualTo(target.SelectionEnd), "the selection is gone");
			Assert.That(FocusedSlot(window), Is.SameAs(target), "the first press only collapses");

			Press(target, Key.Up);

			Assert.That(FocusedSlot(window), Is.SameAs(firstLine[0]),
				"the selection ended the run, so Up follows the caret's own position");
		}

		[AvaloniaTest]
		public void ShiftArrows_StillExtendTheSelection()
		{
			var (field, _, _) = Show(new RecordingReversalContext(), null, English("dwelling", "abode"));
			var box = Find<TextBox>(field, "Reversal.en.0");
			PlaceSelection(box, 0, 0, 3);

			Press(box, Key.Right, KeyModifiers.Shift);

			Assert.That(box.SelectionStart, Is.Not.EqualTo(box.SelectionEnd),
				"a selection gesture is not a navigation one, so it is left alone");
			Assert.That(box.IsFocused, Is.True);
		}

		private static void PressKey(Window window, PhysicalKey key,
			RawInputModifiers modifiers = RawInputModifiers.None)
		{
			window.KeyPressQwerty(key, modifiers);
			Dispatcher.UIThread.RunJobs();
		}

		private static int DrawnCaret(TextBox box)
			=> box.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.TextPresenter>().First().CaretIndex;

		private static void AssertCaret(TextBox box, int caret, string because)
		{
			var state = $"{because} (caret {box.CaretIndex}, drawn {DrawnCaret(box)}, "
				+ $"selection {box.SelectionStart}..{box.SelectionEnd}, focused {box.IsFocused})";
			Assert.That(box.IsFocused, Is.True, state);
			Assert.That(DrawnCaret(box), Is.EqualTo(caret), state);
			Assert.That(box.CaretIndex, Is.EqualTo(caret), state);
			Assert.That(box.SelectionStart, Is.EqualTo(box.SelectionEnd), state);
		}

		// A keyboard selection draws the caret at its moving end, and the arrows that follow
		// must work from there, wherever the text box keeps its own caret index meanwhile.
		[AvaloniaTest]
		public void AfterAKeyboardSelection_ArrowsMoveFromWhereTheCaretIsDrawn()
		{
			var (field, _, window) = Show(new RecordingReversalContext(), null,
				English("dwelling"), French("maison"));
			var word = Find<TextBox>(field, "Reversal.en.0");
			var below = Find<TextBox>(field, "Reversal.fr.0");
			PlaceCaret(word, "dwelling".Length);

			PressKey(window, PhysicalKey.ArrowLeft, RawInputModifiers.Control | RawInputModifiers.Shift);
			Assert.That(word.SelectedText, Is.EqualTo("dwelling"), "precondition: the word is selected");

			PressKey(window, PhysicalKey.ArrowDown);
			AssertCaret(word, 0, "Down collapses the selection where the caret is drawn, and stays");

			PressKey(window, PhysicalKey.ArrowDown);
			AssertCaret(below, 0, "the line below is entered under the caret, not under the word's end");

			PressKey(window, PhysicalKey.ArrowUp);
			AssertCaret(word, 0, "Up comes back to the same place");

			PressKey(window, PhysicalKey.ArrowRight);
			AssertCaret(word, 1, "Right moves within the word, since the caret is at its start");

			PressKey(window, PhysicalKey.ArrowLeft);
			AssertCaret(word, 0, "Left moves back within the word");
		}

		[AvaloniaTest]
		public void AModifiedArrow_RestartsThePositionUpAndDownNavigateBy()
		{
			var (_, window, firstLine, secondLine) = ShowWrappingGroup();
			var start = firstLine.Last();
			PlaceCaret(start, start.Text.Length);
			Press(start, Key.Down);
			PlaceCaret(secondLine[0], 0);

			Press(secondLine[0], Key.Up, KeyModifiers.Shift);
			Press(secondLine[0], Key.Up);

			Assert.That(FocusedSlot(window), Is.SameAs(firstLine[0]),
				"the modified arrow ended the run, so Up follows the caret's own position");
		}

		[AvaloniaTest]
		public void UpAtTheTopLine_AndDownAtTheBottom_StayPut()
		{
			var (field, _, _) = Show(new RecordingReversalContext(), null, English("dwelling"));
			var first = Find<TextBox>(field, "Reversal.en.0");
			var add = Find<TextBox>(field, "Reversal.en.Add");

			PlaceCaret(first, 2);
			Press(first, Key.Up);
			Assert.That(first.IsFocused, Is.True);

			PlaceCaret(add, 0);
			Press(add, Key.Down);
			Assert.That(add.IsFocused, Is.True);
		}

		[AvaloniaTest]
		public void CtrlHomeAndCtrlEnd_GoToTheEndsOfTheWholeField()
		{
			var (field, _, _) = Show(new RecordingReversalContext(), null,
				English("dwelling", "abode"), French("maison"));
			var first = Find<TextBox>(field, "Reversal.en.0");
			var last = Find<TextBox>(field, "Reversal.fr.Add");
			var middle = Find<TextBox>(field, "Reversal.fr.0");

			PlaceCaret(middle, 1);
			Press(middle, Key.Home, KeyModifiers.Control);
			Assert.That(first.IsFocused, Is.True, "Ctrl+Home goes to the field's own first slot");
			Assert.That(first.CaretIndex, Is.Zero);

			PlaceCaret(first, 2);
			Press(first, Key.End, KeyModifiers.Control);
			Assert.That(last.IsFocused, Is.True, "Ctrl+End goes to the field's own last slot");
			Assert.That(last.CaretIndex, Is.EqualTo(last.Text.Length));
		}

		[AvaloniaTest]
		public void CtrlArrows_AtASlotsEdge_MoveBetweenSlotsToo()
		{
			var (field, _, _) = Show(new RecordingReversalContext(), null, English("dwelling", "abode"));
			var first = Find<TextBox>(field, "Reversal.en.0");
			var second = Find<TextBox>(field, "Reversal.en.1");

			PlaceCaret(second, 0);
			Press(second, Key.Left, KeyModifiers.Control);
			Assert.That(first.IsFocused, Is.True);
			Assert.That(first.CaretIndex, Is.EqualTo("dwelling".Length));

			PlaceCaret(first, "dwelling".Length);
			Press(first, Key.Right, KeyModifiers.Control);
			Assert.That(second.IsFocused, Is.True);
			Assert.That(second.CaretIndex, Is.Zero);
		}

		[AvaloniaTest]
		public void ArrowsInsideASlot_StayInIt()
		{
			var (field, _, _) = Show(new RecordingReversalContext(), null, English("dwelling", "abode"));
			var second = Find<TextBox>(field, "Reversal.en.1");

			PlaceCaret(second, 2);
			Press(second, Key.Left);
			Assert.That(second.IsFocused, Is.True, "the caret is not at the start");

			PlaceCaret(second, 0);
			Press(second, Key.Left, KeyModifiers.Shift);
			Assert.That(second.IsFocused, Is.True, "a selecting arrow keeps its text behavior");

			PlaceCaret(second, 2);
			Press(second, Key.Left, KeyModifiers.Control);
			Assert.That(second.IsFocused, Is.True, "Ctrl+Left inside the text moves within the slot");
		}

		[AvaloniaTest]
		public void ArrowsAtTheFieldsEnds_GoNowhere()
		{
			var (field, _, _) = Show(new RecordingReversalContext(), null, English("dwelling"));
			var first = Find<TextBox>(field, "Reversal.en.0");
			var add = Find<TextBox>(field, "Reversal.en.Add");

			PlaceCaret(first, 0);
			Press(first, Key.Left);
			Assert.That(first.IsFocused, Is.True);

			PlaceCaret(add, 0);
			Press(add, Key.Right);
			Assert.That(add.IsFocused, Is.True);
		}

		[AvaloniaTest]
		public void RightAtAGroupsLastSlot_MovesIntoTheNextGroup()
		{
			var (field, _, _) = Show(new RecordingReversalContext(), null, English("dwelling"), French("maison"));
			var add = Find<TextBox>(field, "Reversal.en.Add");
			PlaceCaret(add, 0);

			Press(add, Key.Right);

			Assert.That(Find<TextBox>(field, "Reversal.fr.0").IsFocused, Is.True);
		}

		[AvaloniaTest]
		public void InARightToLeftGroup_TheArrowsMirror()
		{
			var arabic = new DetailReversalGroup("ar", "Ara", null, true, new[]
			{
				new DetailReversalRow("ar0", "بيت", false),
				new DetailReversalRow("ar1", "دار", false),
				new DetailReversalRow("ar-add", "", true)
			});
			var (field, _, _) = Show(new RecordingReversalContext(), null, arabic);
			var first = Find<TextBox>(field, "Reversal.ar.0");
			var second = Find<TextBox>(field, "Reversal.ar.1");

			PlaceCaret(second, 0);
			Press(second, Key.Right);
			Assert.That(first.IsFocused, Is.True, "Right at the start moves back, since the start is on the right");

			PlaceCaret(first, first.Text.Length);
			Press(first, Key.Left);
			Assert.That(second.IsFocused, Is.True, "Left at the end moves on");
		}

		[AvaloniaTest]
		public void MovingBetweenSlotsByArrow_SavesNothing()
		{
			var context = new RecordingReversalContext();
			var (field, _, _) = Show(context, null, English("dwelling", "abode"));
			var first = Find<TextBox>(field, "Reversal.en.0");
			first.Focus();
			first.Text = "house";
			PlaceCaret(first, first.Text.Length);

			Press(first, Key.Right);

			Assert.That(context.Events, Is.Empty);
		}

		[AvaloniaTest]
		public void AnUntouchedRow_NeverCommits()
		{
			var context = new RecordingReversalContext();
			var (field, other, _) = Show(context, null, English("dwelling"));

			TypeAndLeave(Find<TextBox>(field, "Reversal.en.0"), "dwelling", other);
			TypeAndLeave(Find<TextBox>(field, "Reversal.en.Add"), string.Empty, other);

			Assert.That(context.Events, Is.Empty);
		}

		[AvaloniaTest]
		public void ClearingARow_CommitsEmptyText()
		{
			var context = new RecordingReversalContext();
			var (field, other, _) = Show(context, null, English("dwelling"));

			TypeAndLeave(Find<TextBox>(field, "Reversal.en.0"), string.Empty, other);

			Assert.That(context.Events, Is.EqualTo(new[] { "commit en0=" }));
		}

		[AvaloniaTest]
		public void CtrlClick_CommitsPendingTextThenJumps()
		{
			var context = new RecordingReversalContext();
			var jumps = new List<string>();
			var (field, _, window) = Show(context, jumps, English("dwelling"));
			var add = Find<TextBox>(field, "Reversal.en.Add");

			add.Focus();
			add.Text = "home";
			CtrlClick(window, add);

			Assert.That(context.Events, Is.EqualTo(new[] { "commit en-add=home" }),
				"the typed entry exists before it is shown");
			Assert.That(jumps, Is.EqualTo(new[] { "en-add" }));
		}

		[AvaloniaTest]
		public void CtrlClick_OnAnEmptyAddRow_DoesNothing()
		{
			var jumps = new List<string>();
			var (field, _, window) = Show(new RecordingReversalContext(), jumps, English("dwelling"));

			CtrlClick(window, Find<TextBox>(field, "Reversal.en.Add"));

			Assert.That(jumps, Is.Empty);
		}

		[AvaloniaTest]
		public void TheRowMenu_OffersTheJump()
		{
			var jumps = new List<string>();
			var (field, _, _) = Show(new RecordingReversalContext(), jumps, English("dwelling"));
			var menu = Find<TextBox>(field, "Reversal.en.0").ContextFlyout as MenuFlyout;

			Assert.That(menu, Is.Not.Null);
			var item = menu.Items.OfType<MenuItem>().Single();
			Assert.That(item.Header, Is.EqualTo(FwAvaloniaStrings.ReversalShowInReversalIndex));
			item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

			Assert.That(jumps, Is.EqualTo(new[] { "en0" }));
		}

		/// <summary>
		/// A right-click on an entry the user is not in moves focus and the caret there, so the
		/// jump menu belongs to that entry and closing it does not return to the other field.
		/// </summary>
		[AvaloniaTest]
		public void ARightClickOnAnEntry_FocusesIt_WithTheCaretAtThePointer()
		{
			var (field, other, window) = Show(new RecordingReversalContext(), new List<string>(),
				English("dwelling"));
			var box = Find<TextBox>(field, "Reversal.en.0");
			other.Focus();
			Dispatcher.UIThread.RunJobs();
			var nearTheEnd = box.TranslatePoint(new Point(box.Bounds.Width - 2, box.Bounds.Height / 2),
				window);
			Assert.That(nearTheEnd, Is.Not.Null);

			window.MouseDown(nearTheEnd.Value, MouseButton.Right);
			window.MouseUp(nearTheEnd.Value, MouseButton.Right);
			Dispatcher.UIThread.RunJobs();

			var menu = (MenuFlyout)box.ContextFlyout;
			Assert.That(menu.IsOpen, Is.True, "the right-click opened the entry's menu");
			Assert.That(box.CaretIndex, Is.EqualTo("dwelling".Length), "the caret moved to the pointer");
			menu.Hide();
			Dispatcher.UIThread.RunJobs();
			Assert.That(box.IsFocused, Is.True, "closing the menu returns to the entry");
		}

		[AvaloniaTest]
		public void WithoutTheReversalCapability_RowsAreReadOnly_AndOfferNoJump()
		{
			var jumps = new List<string>();
			var (field, _, _) = Show(new FakeDetailEditContext(), jumps, English("dwelling"));
			var box = Find<TextBox>(field, "Reversal.en.0");

			Assert.That(box.IsReadOnly, Is.True);
			var jumpItems = (box.ContextFlyout as MenuFlyout)?.Items.OfType<MenuItem>()
				.Where(i => Equals(i.Header, FwAvaloniaStrings.ReversalShowInReversalIndex));
			Assert.That(jumpItems ?? Enumerable.Empty<MenuItem>(), Is.Empty,
				"the text box keeps its own menu, but without the jump");
		}

		[AvaloniaTest]
		public void ARightToLeftGroup_FlowsRightToLeft()
		{
			var arabic = new DetailReversalGroup("ar", "Ara", null, true,
				new[] { new DetailReversalRow("ar0", "بيت", false), new DetailReversalRow("ar-add", "", true) });

			var (field, _, _) = Show(new RecordingReversalContext(), null, arabic);

			Assert.That(Find<TextBox>(field, "Reversal.ar.0").FlowDirection, Is.EqualTo(FlowDirection.RightToLeft));
			Assert.That(Find<TextBox>(field, "Reversal.ar.Add").FlowDirection, Is.EqualTo(FlowDirection.RightToLeft));
		}

		[AvaloniaTest]
		public void Dispose_DetachesEveryHandler()
		{
			var (field, _, _) = Show(new RecordingReversalContext(), new List<string>(), English("dwelling"));
			var box = Find<TextBox>(field, "Reversal.en.0");
			var jumpMenu = box.ContextFlyout;
			Assert.That(field.AttachedHandlerCount, Is.GreaterThan(0));

			field.Dispose();

			Assert.That(field.AttachedHandlerCount, Is.Zero);
			Assert.That(box.ContextFlyout, Is.Not.SameAs(jumpMenu), "the row menu is released");
		}
	}
}
