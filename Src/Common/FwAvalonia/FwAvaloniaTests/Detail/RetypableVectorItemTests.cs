// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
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
	/// A reference-vector row whose domain can reconcile typed text renders its items as editors,
	/// so an item already on the field can be changed rather than only added and removed. Every
	/// other vector row keeps the read-only items it has always had, which most of these pin.
	/// </summary>
	[TestFixture]
	public class RetypableVectorItemTests
	{
		/// <summary>Records what the row stages, and whether it claims the capability.</summary>
		private sealed class FakeTextEditing : IDetailEditContext, IReferenceTextEditing
		{
			public bool Retypable = true;
			public bool SetResult = true;
			public readonly List<(string Key, string Text)> Edits = new List<(string, string)>();

			public bool CanEditReferenceItemText(DetailField field) => Retypable;

			public bool TrySetReferenceItemText(DetailField field, string itemKey, string text)
			{
				Edits.Add((itemKey, text));
				return SetResult;
			}

			public bool Creatable;
			public bool CreateResult = true;
			public readonly List<string> Created = new List<string>();

			public bool CanCreateReferenceItem(DetailField field) => Creatable;

			public bool TryCreateAndAddReferenceItem(DetailField field, string text)
			{
				Created.Add(text);
				return CreateResult;
			}

			public bool IsOpen => false;
			public bool TrySetText(DetailField f, string ws, string v) => false;
			public bool TrySetRichText(DetailField f, string ws, DetailRichTextValue v) => false;
			public bool TrySetOption(DetailField f, string key) => false;
			public bool TryAddReferenceItem(DetailField f, string key) => false;
			public bool TryRemoveReferenceItem(DetailField f, string key) => true;
			public bool TryMoveReferenceItem(DetailField f, string key, bool forward) => false;
			public bool TryResetReferenceOrder(DetailField f) => false;
			public IReadOnlyList<string> Validate() => new List<string>();
			public void Commit() { }
			public void Cancel() { }
		}

		private static DetailField Row() => new DetailField(
			"MoStemAllomorph/x/#0", "Environments", "PhoneEnv", null,
			DetailFieldKind.ReferenceVector, EditorClassification.Known, "PhoneEnv", null,
			HostRouting.Inherit, null, null, null, isEditable: true,
			items: new List<DetailChoiceOption>
			{
				new DetailChoiceOption("e1", "/_#"),
				new DetailChoiceOption("e2", "/_a")
			});

		private static DetailField RowOf(params string[] names) => new DetailField(
			"MoStemAllomorph/x/#0", "Environments", "PhoneEnv", null,
			DetailFieldKind.ReferenceVector, EditorClassification.Known, "PhoneEnv", null,
			HostRouting.Inherit, null, null, null, isEditable: true,
			items: names.Select((n, i) => new DetailChoiceOption("e" + i, n)).ToList());

		private static (FwReferenceVectorField Row, Window Window) Show(
			FakeTextEditing context, System.Action gestureCompleted = null)
		{
			var row = new FwReferenceVectorField(Row(), "PhoneEnv", context, gestureCompleted);
			var window = new Window { Content = row, Width = 480, Height = 200 };
			window.Show();
			Dispatcher.UIThread.RunJobs();
			return (row, window);
		}

		// Fails with the reason rather than handing back null, so a row that rendered labels
		// says so instead of surfacing as a NullReferenceException three lines later.
		private static TextBox NewItemSlot(FwReferenceVectorField row)
			=> row.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(
				b => AutomationProperties.GetAutomationId(b) == "PhoneEnv.New");

		private static void PressEnter(TextBox box)
		{
			box.RaiseEvent(new KeyEventArgs
			{
				RoutedEvent = InputElement.KeyDownEvent,
				Key = Key.Enter
			});
			Dispatcher.UIThread.RunJobs();
		}

		private static TextBox Editor(FwReferenceVectorField row, string key)
		{
			var box = row.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(
				b => AutomationProperties.GetAutomationId(b)
					== FwReferenceVectorField.ItemAutomationId("PhoneEnv", key));
			Assert.That(box, Is.Not.Null, "the row rendered no editor for item '" + key + "'");
			return box;
		}

		/// <summary>
		/// PhoneEnvReferenceView puts every item in one Views paragraph, which breaks to a new
		/// line when it runs out of width. A horizontal stack ran off the right edge instead,
		/// cutting whichever item the width ran out in -- the end of an environment simply
		/// disappeared.
		/// </summary>
		[AvaloniaTest]
		public void ARowNarrowerThanItsItems_WrapsThemRatherThanCuttingOne()
		{
			var row = new FwReferenceVectorField(
				RowOf("/_#", "/_a", "/ _ zt", "/_[V]", "/_[C]"), "PhoneEnv",
				new FakeTextEditing(), null);
			var host = new Border { Child = row, Width = 150 };
			var window = new Window { Content = host, Width = 200, Height = 300 };
			window.Show();
			Dispatcher.UIThread.RunJobs();
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();

			var overhang = row.Children
				.Where(c => c.Bounds.Right > row.Bounds.Width + 0.5)
				.Select(c => $"{c.GetType().Name} right={c.Bounds.Right:F1}")
				.ToList();

			Assert.That(overhang, Is.Empty,
				"an item arranged past the row's own width is cut off at the edge, which is "
				+ "how the end of an environment went missing; row width "
				+ row.Bounds.Width.ToString("F1"));
			Assert.That(row.Children.Any(c => c.Bounds.Y > 0.5), Is.True,
				"and they must actually have wrapped -- if everything still sits on one line "
				+ "the row was wide enough and this test proves nothing");
		}

		[AvaloniaTest]
		public void ARetypableRow_RendersItsItemsAsEditors()
		{
			var (row, _) = Show(new FakeTextEditing());

			Assert.That(Editor(row, "e1").Text, Is.EqualTo("/_#"),
				"an item the domain can reconcile has to be typeable and show its own text, or "
				+ "it can only be removed and re-added");
		}

		/// <summary>
		/// A TextBox measures its own text short of what it draws, so the last character was
		/// cut off. The editor is held to the width the text actually measures.
		/// </summary>
		[AvaloniaTest]
		public void AnItemEditor_IsNeverNarrowerThanItsOwnText()
		{
			var (row, _) = Show(new FakeTextEditing());
			var box = Editor(row, "e1");

			var label = new TextBlock { Text = box.Text, FontSize = box.FontSize };
			label.Measure(new Avalonia.Size(double.PositiveInfinity, double.PositiveInfinity));

			Assert.That(box.MinWidth, Is.GreaterThanOrEqualTo(label.DesiredSize.Width),
				"an editor narrower than its own text cuts the end off it; text '" + box.Text
				+ "' measures " + label.DesiredSize.Width.ToString("F1"));
		}

		/// <summary>
		/// Staging waits for the edit to finish, so between the first keystroke and that finish
		/// the domain knows nothing about the text. A host that rebuilds the view in that window
		/// -- an external change arriving while the user types -- would discard it, so the row
		/// has to report itself busy for as long as it holds text nobody else has.
		/// </summary>
		[AvaloniaTest]
		public void AnEditorHoldingTypedText_ReportsTheRowBusy_UntilTheEditFinishes()
		{
			var context = new FakeTextEditing();
			var (row, _) = Show(context);
			var box = Editor(row, "e1");
			Assert.That(row.HasUnstagedText, Is.False, "precondition: nothing typed yet");

			box.Text = "/_zz";
			Dispatcher.UIThread.RunJobs();

			Assert.That(row.HasUnstagedText, Is.True,
				"the domain has not been told, so a rebuild now would lose what was typed");

			PressEnter(box);

			Assert.That(row.HasUnstagedText, Is.False,
				"the edit finished and staged, so the row is no longer holding anything");
		}

		[AvaloniaTest]
		public void TypingIntoTheSlot_ReportsTheRowBusy()
		{
			var (row, _) = Show(new FakeTextEditing { Creatable = true });
			var slot = NewItemSlot(row);

			slot.Text = "/_zz";
			Dispatcher.UIThread.RunJobs();

			Assert.That(row.HasUnstagedText, Is.True,
				"a new environment being typed is as losable as a retyped one");
		}

		/// <summary>
		/// Restoring the original text leaves nothing to lose, so the row must stop holding the
		/// host: otherwise an abandoned edit would block refreshes indefinitely.
		/// </summary>
		[AvaloniaTest]
		public void RetypingBackToTheOriginal_StopsReportingBusy()
		{
			var (row, _) = Show(new FakeTextEditing());
			var box = Editor(row, "e1");

			box.Text = "/_zz";
			Dispatcher.UIThread.RunJobs();
			box.Text = "/_#";
			Dispatcher.UIThread.RunJobs();

			Assert.That(row.HasUnstagedText, Is.False);
		}

		/// <summary>
		/// A refused edit is still a finished one. Holding the host busy for it would block
		/// every later refresh, and the row can do nothing more about text the domain
		/// declined.
		/// </summary>
		[AvaloniaTest]
		public void ARefusedEdit_StopsReportingBusy()
		{
			var context = new FakeTextEditing { SetResult = false };
			var (row, _) = Show(context);
			var box = Editor(row, "e1");

			box.Text = "/_zz";
			Dispatcher.UIThread.RunJobs();
			PressEnter(box);

			Assert.That(context.Edits.Count, Is.EqualTo(1), "precondition: the edit was offered");
			Assert.That(row.HasUnstagedText, Is.False,
				"the domain refused it, and there is nothing further the row can do");
		}

		/// <summary>
		/// Cancelling must leave nothing behind. The editor stages on focus loss, so text left
		/// in it after a cancel would be staged by the next Tab -- saving the edit the user
		/// just discarded.
		/// </summary>
		[AvaloniaTest]
		public void DiscardingUnstagedText_RestoresTheEditor_AndStagesNothingOnLeaving()
		{
			var context = new FakeTextEditing();
			var (row, _) = Show(context);
			var box = Editor(row, "e1");
			box.Text = "/_zz";
			Dispatcher.UIThread.RunJobs();

			row.DiscardUnstagedText();
			Dispatcher.UIThread.RunJobs();

			Assert.That(box.Text, Is.EqualTo("/_#"), "the editor shows what it showed before");
			Assert.That(row.HasUnstagedText, Is.False, "and holds nothing the host must wait for");

			PressEnter(box);

			Assert.That(context.Edits, Is.Empty,
				"leaving the editor after a discard must not stage the cancelled text");
		}

		[AvaloniaTest]
		public void DiscardingUnstagedText_ClearsTheTypedSlot()
		{
			var context = new FakeTextEditing { Creatable = true };
			var (row, _) = Show(context);
			var slot = NewItemSlot(row);
			slot.Text = "/_zz";
			Dispatcher.UIThread.RunJobs();

			row.DiscardUnstagedText();
			PressEnter(slot);

			Assert.That(context.Created, Is.Empty,
				"a cancelled new environment must not be created by leaving the slot");
		}

		/// <summary>
		/// Right-clicking an item makes it current, which is what the menu it raises acts on.
		/// An editor marks the press handled to place its caret, so a handler added the ordinary
		/// way never sees it -- the item menu would then resolve no object and open empty.
		/// Asserted for an editor AND a read-only item, because the two must not diverge here.
		/// </summary>
		[AvaloniaTest]
		[TestCase(true, TestName = "RightClickingAnItemEditor_MakesItCurrentForItsMenu")]
		[TestCase(false, TestName = "RightClickingAReadOnlyItem_MakesItCurrentForItsMenu")]
		public void RightClickingAnItem_MakesItCurrentForItsMenu(bool retypable)
		{
			var requests = new List<DetailMenuRequest>();
			var row = new FwReferenceVectorField(Row(), "PhoneEnv",
				new FakeTextEditing { Retypable = retypable }, null, null, r => requests.Add(r));
			var window = new Window { Content = row, Width = 480, Height = 200 };
			window.Show();
			Dispatcher.UIThread.RunJobs();
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();

			var item = row.GetVisualDescendants().OfType<Control>().FirstOrDefault(
				c => AutomationProperties.GetAutomationId(c)
					== FwReferenceVectorField.ItemAutomationId("PhoneEnv", "e1"));
			Assert.That(item, Is.Not.Null, "precondition: the row rendered item e1");
			var centre = new Avalonia.Point(
				item.Bounds.X + item.Bounds.Width / 2,
				item.Bounds.Y + item.Bounds.Height / 2);

			window.MouseDown(centre, MouseButton.Right);
			Dispatcher.UIThread.RunJobs();

			Assert.That(row.SelectedItemKey, Is.EqualTo("e1"),
				"a right-click press must make the item under the pointer current");

			window.MouseUp(centre, MouseButton.Right);
			Dispatcher.UIThread.RunJobs();

			Assert.That(requests, Is.Not.Empty, "the right-click raised a menu request");
			Assert.That(requests[requests.Count - 1].SelectedItemKey, Is.EqualTo("e1"),
				"and the request names the item, or the host resolves no object and the menu "
				+ "opens empty -- which reads as the right-click doing nothing at all");
		}

		[AvaloniaTest]
		public void ARowThatCannotRetype_KeepsReadOnlyItems()
		{
			var (row, _) = Show(new FakeTextEditing { Retypable = false });

			Assert.That(row.GetVisualDescendants().OfType<TextBox>(), Is.Empty,
				"every other vector row in the app must be untouched by this");
			Assert.That(row.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text),
				Does.Contain("/_#"));
		}

		/// <summary>
		/// Staged when the edit FINISHES, not per keystroke. Each stage reconciles the text
		/// against the project, so staging every keystroke of "/_zz" would leave junk
		/// environments behind for "/", "/_" and "/_z".
		/// </summary>
		[AvaloniaTest]
		public void TypingAlone_StagesNothing_UntilTheEditIsFinished()
		{
			var context = new FakeTextEditing();
			var (row, _) = Show(context);
			var box = Editor(row, "e1");

			box.Text = "/_zz";
			Dispatcher.UIThread.RunJobs();

			Assert.That(context.Edits, Is.Empty,
				"a stage per keystroke would mint an environment per keystroke");

			box.RaiseEvent(new KeyEventArgs
			{
				RoutedEvent = InputElement.KeyDownEvent,
				Key = Key.Enter
			});
			Dispatcher.UIThread.RunJobs();

			Assert.That(context.Edits, Is.EqualTo(new[] { ("e1", "/_zz") }),
				"finishing the edit stages it once, against the item's own key");
		}

		/// <summary>
		/// Emptying an item is how the user removes it, so the row must pass the blank text
		/// through to the domain rather than treating it as nothing to do.
		/// </summary>
		[AvaloniaTest]
		public void EmptyingAnItemEditor_StagesTheBlankText()
		{
			var context = new FakeTextEditing();
			var (row, _) = Show(context);
			var box = Editor(row, "e1");

			box.Text = string.Empty;
			PressEnter(box);

			Assert.That(context.Edits.Count, Is.EqualTo(1),
				"a cleared item must reach the domain, which is what removes it");
			Assert.That(context.Edits[0].Key, Is.EqualTo("e1"));
			Assert.That(string.IsNullOrEmpty(context.Edits[0].Text), Is.True,
				"and it must arrive blank, not filtered out on the way");
		}

		[AvaloniaTest]
		public void FinishingAnUnchangedEdit_StagesNothing()
		{
			var context = new FakeTextEditing();
			var (row, _) = Show(context);
			var box = Editor(row, "e1");

			box.RaiseEvent(new KeyEventArgs
			{
				RoutedEvent = InputElement.KeyDownEvent,
				Key = Key.Enter
			});
			Dispatcher.UIThread.RunJobs();

			Assert.That(context.Edits, Is.Empty,
				"text that did not change must not reconcile, which would rewrite the shared "
				+ "environment for every field referencing it");
		}

		/// <summary>
		/// PhoneEnvReferenceView keeps an always-present empty line at the end, so a new
		/// environment can be typed without going near the chooser. The "+" picker stays: it is
		/// the other route, not the only one.
		/// </summary>
		[AvaloniaTest]
		public void ARowThatCanCreate_OffersATypedSlot_AlongsideThePicker()
		{
			var (row, _) = Show(new FakeTextEditing { Creatable = true });

			Assert.That(NewItemSlot(row), Is.Not.Null,
				"adding by typing must not require the chooser");
			Assert.That(row.GetVisualDescendants().OfType<Button>()
					.Any(b => AutomationProperties.GetAutomationId(b) == "PhoneEnv.Add"),
				Is.True, "and the picker is still there -- this adds a route, it replaces none");
		}

		[AvaloniaTest]
		public void ARowThatCannotCreate_OffersNoTypedSlot()
		{
			var (row, _) = Show(new FakeTextEditing { Creatable = false });

			Assert.That(NewItemSlot(row), Is.Null,
				"a row that cannot mint a target has nothing to type into");
		}

		[AvaloniaTest]
		public void TypingIntoTheSlot_CreatesOnlyWhenTheEditFinishes()
		{
			var context = new FakeTextEditing { Creatable = true };
			var (row, _) = Show(context);
			var slot = NewItemSlot(row);

			slot.Text = "/_zz";
			Dispatcher.UIThread.RunJobs();
			Assert.That(context.Created, Is.Empty,
				"creating per keystroke would mint an environment per keystroke");

			PressEnter(slot);

			Assert.That(context.Created, Is.EqualTo(new[] { "/_zz" }),
				"finishing the edit creates once, through the same seam the picker's create row "
				+ "uses");
		}

		[AvaloniaTest]
		public void FinishingAnEmptySlot_CreatesNothing()
		{
			var context = new FakeTextEditing { Creatable = true };
			var (row, _) = Show(context);

			PressEnter(NewItemSlot(row));

			Assert.That(context.Created, Is.Empty,
				"an untouched slot is how the row always looks; leaving it must mint nothing");
		}

		/// <summary>
		/// The slot names no item. Without clearing the row's current item, a menu request from
		/// here would carry whichever item was clicked before and act on that one instead.
		/// </summary>
		[AvaloniaTest]
		public void FocusingTheSlot_ClearsTheRowsCurrentItem()
		{
			var (row, _) = Show(new FakeTextEditing { Creatable = true });
			row.SelectItem("e1");
			Assert.That(row.SelectedItemKey, Is.EqualTo("e1"), "precondition: an item is current");

			NewItemSlot(row).Focus();
			Dispatcher.UIThread.RunJobs();

			Assert.That(row.SelectedItemKey, Is.Null,
				"no item is current while the caret is in the slot, so a menu request from here "
				+ "carries none rather than a stale one");
		}

		[AvaloniaTest]
		public void AStagedEdit_CompletesTheGesture_AndARefusedOneDoesNot()
		{
			var gestures = 0;
			var context = new FakeTextEditing();
			var (row, _) = Show(context, () => gestures++);
			Editor(row, "e1").Text = "/_zz";
			Editor(row, "e1").RaiseEvent(new KeyEventArgs
			{
				RoutedEvent = InputElement.KeyDownEvent,
				Key = Key.Enter
			});
			Dispatcher.UIThread.RunJobs();
			Assert.That(gestures, Is.EqualTo(1), "a staged edit commits and re-shows");

			context.SetResult = false;
			var refused = new FakeTextEditing { SetResult = false };
			var (other, _) = Show(refused, () => gestures++);
			Editor(other, "e2").Text = "/_yy";
			Editor(other, "e2").RaiseEvent(new KeyEventArgs
			{
				RoutedEvent = InputElement.KeyDownEvent,
				Key = Key.Enter
			});
			Dispatcher.UIThread.RunJobs();

			Assert.That(gestures, Is.EqualTo(1),
				"a refused edit completes no gesture, so the row is not re-shown over an edit "
				+ "the domain did not take");
		}

		// ===== The text editor the row's menus act on =====

		private static DetailMenuRequest LabelMenuRequest(FwReferenceVectorField row)
			=> DetailMenuRequest.FromAnchor(null, Row(), DetailMenuKind.SliceMenu, row);

		[AvaloniaTest]
		public void ARowOfReadOnlyItems_HasNoTextEditor()
		{
			var (row, _) = Show(new FakeTextEditing { Retypable = false });
			row.SelectItem("e1");

			Assert.That(row.HasTextEditor, Is.False);
			var request = LabelMenuRequest(row);
			Assert.That(request.HasTextEditor, Is.False);
			Assert.That(request.EditorSelectionEnd, Is.EqualTo(-1));
			Assert.That(request.ReplaceEditorSelection("/", 0), Is.False, "nothing to type into");
		}

		[AvaloniaTest]
		public void AMenuRequest_SnapshotsTheFocusedEditorsTextAndSelection()
		{
			var (row, _) = Show(new FakeTextEditing());
			var editor = Editor(row, "e2");
			editor.Focus();
			editor.CaretIndex = 1;
			Dispatcher.UIThread.RunJobs();

			var request = LabelMenuRequest(row);

			Assert.That(request.SelectedItemKey, Is.EqualTo("e2"), "focus made the item current");
			Assert.That(request.HasTextEditor, Is.True);
			Assert.That(request.EditorText, Is.EqualTo("/_a"));
			Assert.That(request.EditorSelectionAnchor, Is.EqualTo(1));
			Assert.That(request.EditorSelectionEnd, Is.EqualTo(1));
		}

		/// <summary>
		/// A right press does not focus an editor, so the press itself must make the item under
		/// the pointer the one the item menu's inserts type into.
		/// </summary>
		[AvaloniaTest]
		public void RightClickingAnItemEditor_MakesItTheEditorTheMenuActsOn()
		{
			var requests = new List<DetailMenuRequest>();
			var row = new FwReferenceVectorField(Row(), "PhoneEnv", new FakeTextEditing(), null, null,
				r => requests.Add(r));
			var window = new Window { Content = row, Width = 480, Height = 200 };
			window.Show();
			Dispatcher.UIThread.RunJobs();
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();
			var item = Editor(row, "e1");
			// Just inside the right edge of the text, past the last character.
			var nearTheEnd = new Avalonia.Point(item.Bounds.X + item.Bounds.Width - 2,
				item.Bounds.Y + item.Bounds.Height / 2);

			window.MouseDown(nearTheEnd, MouseButton.Right);
			window.MouseUp(nearTheEnd, MouseButton.Right);
			Dispatcher.UIThread.RunJobs();

			Assert.That(requests, Has.Count.EqualTo(1));
			Assert.That(requests[0].HasTextEditor, Is.True);
			Assert.That(requests[0].EditorText, Is.EqualTo("/_#"));
			Assert.That(item.IsFocused, Is.True,
				"the right press focused the editor, so the menu's gesture returns focus to it");
			Assert.That(item.CaretIndex, Is.EqualTo(3),
				"the right press put the caret under the pointer, as PhoneEnvReferenceView does");
			Assert.That(requests[0].EditorSelectionAnchor, Is.EqualTo(3),
				"the snapshot is the editor's selection at request time");
			Assert.That(requests[0].EditorSelectionEnd, Is.EqualTo(3));
		}

		/// <summary>
		/// A right press inside a range selection keeps the range, as SimpleRootSite does, so
		/// the item menu's inserts replace what the user selected.
		/// </summary>
		[AvaloniaTest]
		public void RightClickingInsideASelection_KeepsIt_ForTheMenu()
		{
			var requests = new List<DetailMenuRequest>();
			var row = new FwReferenceVectorField(Row(), "PhoneEnv", new FakeTextEditing(), null, null,
				r => requests.Add(r));
			var window = new Window { Content = row, Width = 480, Height = 200 };
			window.Show();
			Dispatcher.UIThread.RunJobs();
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();
			var item = Editor(row, "e1");
			item.Focus();
			item.SelectionStart = 0;
			item.SelectionEnd = 3; // the whole of "/_#"
			Dispatcher.UIThread.RunJobs();
			var nearTheEnd = new Avalonia.Point(item.Bounds.X + item.Bounds.Width - 2,
				item.Bounds.Y + item.Bounds.Height / 2);

			window.MouseDown(nearTheEnd, MouseButton.Right);
			window.MouseUp(nearTheEnd, MouseButton.Right);
			Dispatcher.UIThread.RunJobs();

			Assert.That(requests, Has.Count.EqualTo(1));
			Assert.That(requests[0].EditorSelectionAnchor, Is.EqualTo(0), "the press landed inside the range");
			Assert.That(requests[0].EditorSelectionEnd, Is.EqualTo(3));
			Assert.That(item.ContextFlyout, Is.Null,
				"the theme's Cut/Copy/Paste flyout is gone, so only the bridged menu can show");
		}

		/// <summary>
		/// The slot is where a new environment is typed, as the empty last line of
		/// PhoneEnvReferenceView is, so with the caret there a label menu's inserts type into it
		/// while no item is current.
		/// </summary>
		[AvaloniaTest]
		public void TheSlot_IsTheEditorTheLabelMenuActsOn_WhileItHasTheCaret()
		{
			var (row, _) = Show(new FakeTextEditing { Creatable = true });
			row.SelectItem("e1");
			var slot = NewItemSlot(row);
			slot.Focus();
			Dispatcher.UIThread.RunJobs();

			var request = LabelMenuRequest(row);

			Assert.That(request.SelectedItemKey, Is.Null, "no item is current");
			Assert.That(request.HasTextEditor, Is.True, "but the slot is the editor");
			Assert.That(request.EditorText, Is.EqualTo(string.Empty));
			Assert.That(request.EditorSelectionEnd, Is.EqualTo(0));
		}

		/// <summary>
		/// The slot has no item of its own, so a right-click on it raises the row's label menu
		/// with the slot as the editor, and nothing commits the typed text on the way.
		/// </summary>
		[AvaloniaTest]
		public void RightClickingTheSlot_RaisesTheLabelMenu_WithTheSlotAsEditor_AndCommitsNothing()
		{
			var requests = new List<DetailMenuRequest>();
			var context = new FakeTextEditing { Creatable = true };
			var row = new FwReferenceVectorField(Row(), "PhoneEnv", context, null, null, r => requests.Add(r));
			var window = new Window { Content = row, Width = 480, Height = 200 };
			window.Show();
			Dispatcher.UIThread.RunJobs();
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();
			var slot = NewItemSlot(row);
			slot.Focus();
			slot.Text = "/#f";
			slot.CaretIndex = 3;
			Dispatcher.UIThread.RunJobs();
			var centre = new Avalonia.Point(slot.Bounds.X + slot.Bounds.Width / 2,
				slot.Bounds.Y + slot.Bounds.Height / 2);

			window.MouseDown(centre, MouseButton.Right);
			window.MouseUp(centre, MouseButton.Right);
			Dispatcher.UIThread.RunJobs();

			Assert.That(slot.ContextFlyout, Is.Null, "no theme flyout to take focus from the slot");
			Assert.That(requests, Has.Count.EqualTo(1));
			Assert.That(requests[0].Kind, Is.EqualTo(DetailMenuKind.SliceMenu), "the row's label menu");
			Assert.That(requests[0].SelectedItemKey, Is.Null, "no item is current");
			Assert.That(requests[0].HasTextEditor, Is.True);
			Assert.That(requests[0].EditorText, Is.EqualTo("/#f"));
			Assert.That(context.Created, Is.Empty, "the typed text is still pending");
		}

		// A row that raises menu requests, laid out so a pointer can reach its parts.
		private static (FwReferenceVectorField Row, Window Window, List<DetailMenuRequest> Requests)
			ShowWithMenu(FakeTextEditing context)
		{
			var requests = new List<DetailMenuRequest>();
			var row = new FwReferenceVectorField(Row(), "PhoneEnv", context, null, null, r => requests.Add(r));
			var window = new Window { Content = row, Width = 480, Height = 200 };
			window.Show();
			Dispatcher.UIThread.RunJobs();
			window.UpdateLayout();
			Dispatcher.UIThread.RunJobs();
			return (row, window, requests);
		}

		// The row is the window's content, so a part's bounds are window coordinates.
		private static void RightClick(Window window, Control control)
		{
			var point = new Avalonia.Point(control.Bounds.X + control.Bounds.Width / 2,
				control.Bounds.Y + control.Bounds.Height / 2);
			window.MouseDown(point, MouseButton.Right);
			window.MouseUp(point, MouseButton.Right);
			Dispatcher.UIThread.RunJobs();
		}

		/// <summary>
		/// A right press on the slot makes it the menu's editor even though an item had focus:
		/// otherwise the insert lands in that item.
		/// </summary>
		[AvaloniaTest]
		public void RightClickingTheSlot_WhileAnItemHasFocus_MakesTheSlotTheEditor()
		{
			var (row, window, requests) = ShowWithMenu(new FakeTextEditing { Creatable = true });
			var item = Editor(row, "e1");
			item.Focus();
			item.CaretIndex = 1;
			Dispatcher.UIThread.RunJobs();

			RightClick(window, NewItemSlot(row));

			Assert.That(requests, Has.Count.EqualTo(1));
			var request = requests[0];
			Assert.That(request.HasTextEditor, Is.True);
			Assert.That(request.EditorText, Is.EqualTo(string.Empty), "the slot, not the item");
			Assert.That(request.SelectedItemKey, Is.Null, "no item is current");
			Assert.That(request.ReplaceEditorSelection("()", 1), Is.True);
			Assert.That(NewItemSlot(row).Text, Is.EqualTo("()"));
			Assert.That(item.Text, Is.EqualTo("/_#"), "the item is untouched");
		}

		[AvaloniaTest]
		public void RightClickingTheSlot_OnARowNotYetClickedInto_MakesTheSlotTheEditor()
		{
			var (row, window, requests) = ShowWithMenu(new FakeTextEditing { Creatable = true });

			RightClick(window, NewItemSlot(row));

			Assert.That(requests, Has.Count.EqualTo(1));
			Assert.That(requests[0].HasTextEditor, Is.True, "so Insert Environment slash is enabled");
			Assert.That(requests[0].EditorText, Is.EqualTo(string.Empty));
			Assert.That(requests[0].EditorSelectionEnd, Is.EqualTo(0));
		}

		/// <summary>
		/// Right-clicking the slot moves focus off an item holding unsaved text, which stages
		/// that text; then the insert leaves the slot holding unsaved text of its own, which is
		/// what keeps the host from rebuilding the row until the slot is left.
		/// </summary>
		[AvaloniaTest]
		public void RightClickingTheSlot_StagesAnItemsUnsavedText_AndTheInsertStaysPending()
		{
			var context = new FakeTextEditing { Creatable = true };
			var (row, window, requests) = ShowWithMenu(context);
			var item = Editor(row, "e1");
			item.Focus();
			item.Text = "/_#x";
			Dispatcher.UIThread.RunJobs();

			RightClick(window, NewItemSlot(row));
			var request = requests.Single();
			request.BeginMenuGesture();
			request.ReplaceEditorSelection("/", 0);
			request.EndMenuGesture();
			Dispatcher.UIThread.RunJobs();

			Assert.That(context.Edits, Is.EqualTo(new[] { ("e1", "/_#x") }), "the item's text was staged");
			Assert.That(NewItemSlot(row).Text, Is.EqualTo("/"));
			Assert.That(context.Created, Is.Empty, "the slot's text waits for the slot to be left");
			Assert.That(row.HasUnstagedText, Is.True, "which holds the host's refresh");
		}

		[AvaloniaTest]
		public void RightClickingAnotherItem_StagesTheFirstItemsUnsavedText()
		{
			var context = new FakeTextEditing();
			var (row, window, requests) = ShowWithMenu(context);
			var first = Editor(row, "e1");
			first.Focus();
			first.Text = "/_#x";
			Dispatcher.UIThread.RunJobs();

			RightClick(window, Editor(row, "e2"));

			Assert.That(context.Edits, Is.EqualTo(new[] { ("e1", "/_#x") }));
			Assert.That(requests.Single().SelectedItemKey, Is.EqualTo("e2"));
			Assert.That(requests.Single().EditorText, Is.EqualTo("/_a"));
		}

		[AvaloniaTest]
		public void ReplaceEditorSelection_TypesAtTheCaret_AndStagesNothingYet()
		{
			var context = new FakeTextEditing();
			var (row, _) = Show(context);
			var editor = Editor(row, "e1");
			editor.Focus();
			editor.CaretIndex = 1;
			Dispatcher.UIThread.RunJobs();
			var request = LabelMenuRequest(row);

			Assert.That(request.ReplaceEditorSelection("()", caretBack: 1), Is.True);

			Assert.That(editor.Text, Is.EqualTo("/()_#"));
			Assert.That(editor.CaretIndex, Is.EqualTo(2), "the caret sits between the parentheses");
			Assert.That(editor.SelectionStart, Is.EqualTo(editor.SelectionEnd), "nothing is selected");
			Assert.That(context.Edits, Is.Empty, "typing through the menu commits as typing does: later");
			Assert.That(row.HasUnstagedText, Is.True);
		}

		[AvaloniaTest]
		public void ReplaceEditorSelection_ReplacesASelectedSpan()
		{
			var (row, _) = Show(new FakeTextEditing());
			var editor = Editor(row, "e1");
			editor.Focus();
			editor.SelectionStart = 2;
			editor.SelectionEnd = 3;
			Dispatcher.UIThread.RunJobs();

			LabelMenuRequest(row).ReplaceEditorSelection("_", 0);

			Assert.That(editor.Text, Is.EqualTo("/__"));
			Assert.That(editor.CaretIndex, Is.EqualTo(3));
		}

		/// <summary>
		/// A TextBox collapses its selection when it loses focus, which opening the menu can
		/// cause. The insert replaces the span the request snapshotted, not what is left.
		/// </summary>
		[AvaloniaTest]
		public void ReplaceEditorSelection_ReplacesTheSnapshottedSpan_AfterTheEditorCollapsedIts()
		{
			var (row, _) = Show(new FakeTextEditing());
			var editor = Editor(row, "e1");
			editor.Focus();
			editor.SelectionStart = 1;
			editor.SelectionEnd = 2;
			Dispatcher.UIThread.RunJobs();
			var request = LabelMenuRequest(row);
			Assert.That(request.EditorSelectionAnchor, Is.EqualTo(1), "precondition: the span is snapshotted");
			Assert.That(request.EditorSelectionEnd, Is.EqualTo(2));

			editor.ClearSelection(); // what the menu taking focus does to the editor
			Dispatcher.UIThread.RunJobs();
			request.ReplaceEditorSelection("#", 0);

			Assert.That(editor.Text, Is.EqualTo("/##"), "the selected bar was replaced, not kept");
			Assert.That(editor.CaretIndex, Is.EqualTo(2));
		}

		/// <summary>
		/// Opening a menu can move keyboard focus off the editor. That blur is not the user
		/// leaving the item, so the commit waits, and the gesture's end puts focus back.
		/// </summary>
		[AvaloniaTest]
		public void AMenuGesture_HoldsTheCommit_WhileTheMenuHasFocus_AndReturnsFocusAfter()
		{
			var context = new FakeTextEditing();
			var row = new FwReferenceVectorField(Row(), "PhoneEnv", context);
			var elsewhere = new TextBox();
			var window = new Window
			{
				Content = new StackPanel { Children = { row, elsewhere } },
				Width = 480,
				Height = 200
			};
			window.Show();
			Dispatcher.UIThread.RunJobs();
			var editor = Editor(row, "e1");
			editor.Focus();
			editor.Text = "/_#x";
			editor.CaretIndex = editor.Text.Length;
			Dispatcher.UIThread.RunJobs();
			var request = LabelMenuRequest(row);

			request.BeginMenuGesture();
			elsewhere.Focus(); // the menu taking focus
			Dispatcher.UIThread.RunJobs();
			Assert.That(context.Edits, Is.Empty, "the blur during the gesture commits nothing");

			request.ReplaceEditorSelection("_", 0);
			request.EndMenuGesture();
			Dispatcher.UIThread.RunJobs();
			Assert.That(editor.IsFocused, Is.True, "the gesture's end returns focus to the editor");
			Assert.That(context.Edits, Is.Empty, "and still commits nothing");

			elsewhere.Focus(); // the user leaving the item
			Dispatcher.UIThread.RunJobs();
			Assert.That(context.Edits, Is.EqualTo(new[] { ("e1", "/_#x_") }),
				"leaving the editor commits the typed and inserted text once");
		}

		[AvaloniaTest]
		public void AMenuGesture_ThatNeverTookFocus_LeavesFocusWhereItWas()
		{
			var row = new FwReferenceVectorField(Row(), "PhoneEnv", new FakeTextEditing());
			var elsewhere = new TextBox();
			var window = new Window
			{
				Content = new StackPanel { Children = { row, elsewhere } },
				Width = 480,
				Height = 200
			};
			window.Show();
			Dispatcher.UIThread.RunJobs();
			row.SelectItem("e1");
			elsewhere.Focus();
			Dispatcher.UIThread.RunJobs();
			var request = LabelMenuRequest(row);

			request.BeginMenuGesture();
			request.EndMenuGesture();
			Dispatcher.UIThread.RunJobs();

			Assert.That(elsewhere.IsFocused, Is.True, "nothing moved focus, so nothing restores it");
		}

		/// <summary>
		/// The click that closes an item's menu reaches the control under it first. The
		/// focus it gave that control stays: the gesture's end does not pull it back.
		/// </summary>
		[AvaloniaTest]
		public void AMenuGesture_EndedByAClickOnAnotherControl_LeavesFocusThere()
		{
			var (row, elsewhere, window, shown) = ShowWithHostMenus(new FakeTextEditing());
			var editor = Editor(row, "e1");
			ClickAt(window, editor, new Point(4, 4), MouseButton.Right);
			Assert.That(shown.Single().IsOpen, Is.True, "precondition: the item's menu is open");

			ClickFarEnd(window, elsewhere);

			Assert.That(shown.Single().IsOpen, Is.False, "the click dismissed the menu");
			Assert.That(elsewhere.IsFocused, Is.True, "and the focus it gave stayed there");
			Assert.That(editor.IsFocused, Is.False);
		}

		/// <summary>
		/// That click is the user leaving the editor, so it commits the text typed before the
		/// menu opened. Left uncommitted, a rebuild of the row would discard it.
		/// </summary>
		[AvaloniaTest]
		public void AMenuGesture_EndedByAClickOnAnotherControl_CommitsTheTypedText()
		{
			var context = new FakeTextEditing();
			var (row, elsewhere, window, shown) = ShowWithHostMenus(context);
			var editor = Editor(row, "e1");
			editor.Focus();
			editor.Text = "/_#x";
			Dispatcher.UIThread.RunJobs();
			ClickAt(window, editor, new Point(4, 4), MouseButton.Right);
			Assert.That(shown.Single().IsOpen, Is.True, "precondition: the item's menu is open");
			Assert.That(context.Edits, Is.Empty, "precondition: the menu taking focus commits nothing");

			ClickFarEnd(window, elsewhere);

			Assert.That(context.Edits, Is.EqualTo(new[] { ("e1", "/_#x") }),
				"the click that dismissed the menu committed the typed text once");
			Assert.That(row.HasUnstagedText, Is.False, "and the editor holds nothing uncommitted");
		}

		// The row above another text box, its menu requests answered as RecordEditView answers
		// them.
		private static (FwReferenceVectorField Row, TextBox Elsewhere, Window Window, List<MenuFlyout> Shown)
			ShowWithHostMenus(FakeTextEditing context)
		{
			var shown = new List<MenuFlyout>();
			var row = new FwReferenceVectorField(Row(), "PhoneEnv", context, null, null, r =>
			{
				r.BeginMenuGesture();
				var menu = DetailMenuFlyout.Show(new[] { new DetailMenuItem("Insert") }, r.AnchorControl,
					r.OpenAtPointer);
				menu.Closed += (s, e) => r.EndMenuGesture();
				shown.Add(menu);
			});
			var elsewhere = new TextBox();
			var window = new Window
			{
				Content = new StackPanel { Children = { row, elsewhere } },
				Width = 800,
				Height = 600
			};
			window.Show();
			Dispatcher.UIThread.RunJobs();
			return (row, elsewhere, window, shown);
		}

		// Near the far end, clear of a menu dropped from an item above it.
		private static void ClickFarEnd(Window window, Control control)
			=> ClickAt(window, control, new Point(control.Bounds.Width - 6, 4), MouseButton.Left);

		private static void ClickAt(Window window, Control control, Point at, MouseButton button)
		{
			var point = control.TranslatePoint(at, window);
			Assert.That(point, Is.Not.Null, "the click target must be attached and laid out");
			window.MouseMove(point.Value);
			window.MouseDown(point.Value, button);
			window.MouseUp(point.Value, button);
			Dispatcher.UIThread.RunJobs();
		}
	}
}
