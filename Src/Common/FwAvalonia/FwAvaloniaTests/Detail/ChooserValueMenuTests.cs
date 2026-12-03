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
	/// What a right-click, the context-menu key and Ctrl+click do on a chooser row's value in
	/// the detail view: a combo row opens its picker, and a reference row raises the host's
	/// item menu. Every gesture goes through the headless input pipeline.
	/// </summary>
	[TestFixture]
	public class ChooserValueMenuTests
	{
		private static DetailField Chooser(ChooserValueMenu menu, string selectedKey = "s1")
			=> new DetailField("LexSense/x/#0", "Status", "Status", null, DetailFieldKind.Chooser,
				EditorClassification.Known, "Status", null, HostRouting.Inherit, null,
				new List<DetailChoiceOption>
				{
					new DetailChoiceOption("s1", "Confirmed"),
					new DetailChoiceOption("s2", "Tentative")
				},
				selectedKey, menuId: "mnuDataTree-Help", objectHvo: 1234)
			{
				ValueMenu = menu
			};

		private static (Window Window, FwChooserField Chooser, List<DetailMenuRequest> Requests) Show(
			DetailField field, bool editable = true)
		{
			var requests = new List<DetailMenuRequest>();
			var model = new DetailModel("LexSense", "Normal", new List<DetailField> { field },
				new List<ViewDiagnostic>());
			var view = new DataTree(model, editContext: editable ? new FakeDetailEditContext() : null,
				menuRequested: requests.Add);
			var window = new Window { Content = view, Width = 480, Height = 200 };
			window.Show();
			Dispatcher.UIThread.RunJobs();
			return (window, view.GetVisualDescendants().OfType<FwChooserField>().Single(), requests);
		}

		private static void Click(Window window, Control control, MouseButton button,
			RawInputModifiers modifiers = RawInputModifiers.None)
		{
			var point = control.TranslatePoint(new Point(2, 2), window);
			Assert.That(point, Is.Not.Null, "the click target must be attached and laid out");
			window.MouseDown(point.Value, button, modifiers);
			window.MouseUp(point.Value, button, modifiers);
			Dispatcher.UIThread.RunJobs();
		}

		// Headless lists Apps among the context-menu keys and Win32 adds Shift+F10; the
		// release is the half that raises the request.
		private static void PressContextMenuKey(Window window)
		{
#pragma warning disable 618 // the Key-based overload avoids the headless physical-key map
			window.KeyPress(Key.Apps, RawInputModifiers.None);
			window.KeyRelease(Key.Apps, RawInputModifiers.None);
#pragma warning restore 618
			Dispatcher.UIThread.RunJobs();
		}

		private static bool PickerIsOpen(FwChooserField chooser)
			=> chooser.Flyout != null && chooser.Flyout.IsOpen;

		[AvaloniaTest]
		public void RightClickingAComboRow_OpensItsPicker_AndRaisesNoMenu()
		{
			var (window, chooser, requests) = Show(Chooser(ChooserValueMenu.Picker));

			Click(window, chooser, MouseButton.Right);

			Assert.That(PickerIsOpen(chooser), Is.True, "a right-click opens the picker, as a left click does");
			Assert.That(requests, Is.Empty);
		}

		[AvaloniaTest]
		public void TheContextMenuKey_OnAComboRow_OpensItsPicker()
		{
			var (window, chooser, requests) = Show(Chooser(ChooserValueMenu.Picker));
			chooser.Focus();
			Dispatcher.UIThread.RunJobs();

			PressContextMenuKey(window);

			Assert.That(PickerIsOpen(chooser), Is.True);
			Assert.That(requests, Is.Empty);
		}

		[AvaloniaTest]
		public void RightClickingAReadOnlyComboRow_ShowsNothing()
		{
			var (window, chooser, requests) = Show(Chooser(ChooserValueMenu.Picker), editable: false);

			Click(window, chooser, MouseButton.Right);

			Assert.That(chooser.Flyout, Is.Null, "a read-only row has no picker");
			Assert.That(requests, Is.Empty);
		}

		[AvaloniaTest]
		public void RightClickingAReferenceRow_RaisesTheChosenItemsMenu_AtThePointer()
		{
			var (window, chooser, requests) = Show(Chooser(ChooserValueMenu.ChosenItem));

			Click(window, chooser, MouseButton.Right);

			Assert.That(requests, Has.Count.EqualTo(1));
			Assert.That(requests[0].Kind, Is.EqualTo(DetailMenuKind.ItemMenu), "the item's menu, not the row's");
			Assert.That(requests[0].SelectedItemKey, Is.EqualTo("s1"), "the chosen item rides the request");
			Assert.That(requests[0].IsDefaultActivation, Is.False);
			Assert.That(requests[0].OpenAtPointer, Is.True);
			Assert.That(ReferenceEquals(requests[0].AnchorControl, chooser), Is.True);
			Assert.That(PickerIsOpen(chooser), Is.False, "the picker stays closed");
		}

		[AvaloniaTest]
		public void TheContextMenuKey_OnAReferenceRow_RaisesTheChosenItemsMenu_UnderTheValue()
		{
			var (window, chooser, requests) = Show(Chooser(ChooserValueMenu.ChosenItem));
			chooser.Focus();
			Dispatcher.UIThread.RunJobs();

			PressContextMenuKey(window);

			Assert.That(requests, Has.Count.EqualTo(1));
			Assert.That(requests[0].Kind, Is.EqualTo(DetailMenuKind.ItemMenu));
			Assert.That(requests[0].SelectedItemKey, Is.EqualTo("s1"));
			Assert.That(requests[0].OpenAtPointer, Is.False, "a keyboard-raised menu anchors under the value");
			Assert.That(ReferenceEquals(requests[0].AnchorControl, chooser), Is.True);
		}

		// The chooser below a text field that holds focus. The host answers a request with its
		// menu over the request's anchor.
		private static (Window Window, FwChooserField Chooser) ShowBelowAFocusedTextField(
			DetailField chooserField, List<DetailMenuRequest> requests, List<MenuFlyout> menus)
		{
			var text = new DetailField("Gloss", "Gloss", "Gloss", null, DetailFieldKind.Text,
				EditorClassification.Known, "Gloss", null, HostRouting.Inherit,
				new List<DetailWsValue> { new DetailWsValue("vern", "value") }, null, null,
				objectHvo: 1234);
			var model = new DetailModel("LexSense", "Normal", new List<DetailField> { text, chooserField },
				new List<ViewDiagnostic>());
			var view = new DataTree(model, editContext: new FakeDetailEditContext(), menuRequested: r =>
			{
				requests.Add(r);
				menus.Add(DetailMenuFlyout.Show(new List<DetailMenuItem> { new DetailMenuItem("Jump") },
					r.AnchorControl, r.OpenAtPointer));
			});
			var window = new Window { Content = view, Width = 480, Height = 300 };
			window.Show();
			Dispatcher.UIThread.RunJobs();
			view.GetVisualDescendants().OfType<TextBox>().First().Focus();
			Dispatcher.UIThread.RunJobs();
			return (window, view.GetVisualDescendants().OfType<FwChooserField>().Single());
		}

		[AvaloniaTest]
		public void RightClickingAReferenceRow_TakesFocus_SoTheContextMenuKeyThenOpensItsMenu()
		{
			var status = Chooser(ChooserValueMenu.RowObject);
			var requests = new List<DetailMenuRequest>();
			var menus = new List<MenuFlyout>();
			var (window, chooser) = ShowBelowAFocusedTextField(status, requests, menus);

			Click(window, chooser, MouseButton.Right);
			Assert.That(menus.Single().IsOpen, Is.True, "precondition: the right-click opened the menu");
			window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
			window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
			Dispatcher.UIThread.RunJobs();
			Assert.That(menus.Single().IsOpen, Is.False, "precondition: Esc closed the menu");

			Assert.That(chooser.IsFocused, Is.True, "closing the menu leaves focus on the chooser");
			PressContextMenuKey(window);
			Assert.That(requests, Has.Count.EqualTo(2), "the key raised a second menu request");
			Assert.That(requests[1].Field, Is.SameAs(status), "the key opens the chooser's menu");
			Assert.That(requests[1].OpenAtPointer, Is.False);
		}

		[AvaloniaTest]
		public void RightClickingAComboRow_TakesFocus_SoTheContextMenuKeyReopensItsPicker()
		{
			var requests = new List<DetailMenuRequest>();
			var (window, chooser) = ShowBelowAFocusedTextField(Chooser(ChooserValueMenu.Picker), requests,
				new List<MenuFlyout>());

			Click(window, chooser, MouseButton.Right);
			Assert.That(PickerIsOpen(chooser), Is.True, "precondition: the right-click opened the picker");
			// A click on empty space below the rows closes the picker and focuses nothing.
			var nothing = new Point(window.Width - 10, window.Height - 10);
			window.MouseDown(nothing, MouseButton.Left);
			window.MouseUp(nothing, MouseButton.Left);
			Dispatcher.UIThread.RunJobs();
			Assert.That(PickerIsOpen(chooser), Is.False, "precondition: the click closed the picker");

			Assert.That(chooser.IsFocused, Is.True, "closing the picker leaves focus on the chooser");
			PressContextMenuKey(window);
			Assert.That(PickerIsOpen(chooser), Is.True, "the key reopens the picker");
			Assert.That(requests, Is.Empty);
		}

		[AvaloniaTest]
		public void CtrlClickingAReferenceRow_RaisesTheDefaultActivation_InsteadOfOpeningThePicker()
		{
			var (window, chooser, requests) = Show(Chooser(ChooserValueMenu.ChosenItem));

			Click(window, chooser, MouseButton.Left, RawInputModifiers.Control);

			Assert.That(requests, Has.Count.EqualTo(1));
			Assert.That(requests[0].IsDefaultActivation, Is.True, "Ctrl+click runs the default jump");
			Assert.That(requests[0].Kind, Is.EqualTo(DetailMenuKind.ItemMenu));
			Assert.That(requests[0].SelectedItemKey, Is.EqualTo("s1"));
			Assert.That(PickerIsOpen(chooser), Is.False, "Ctrl+click does not open the picker");

			Click(window, chooser, MouseButton.Left);

			Assert.That(PickerIsOpen(chooser), Is.True, "a plain click still opens the picker");
			Assert.That(requests, Has.Count.EqualTo(1), "and raises no menu");
		}

		[AvaloniaTest]
		public void CtrlClickingTheConfigureGear_RunsTheGearsJump_NotTheDefaultActivation()
		{
			var field = new DetailField("LexSense/x/#0", "Status", "Status", null, DetailFieldKind.Chooser,
				EditorClassification.Known, "Status", null, HostRouting.Inherit, null,
				new List<DetailChoiceOption> { new DetailChoiceOption("s1", "Confirmed") }, "s1",
				objectHvo: 1234,
				chooserLinks: new List<DetailChooserLink> { new DetailChooserLink("Edit the list", "statusEdit") })
			{
				ValueMenu = ChooserValueMenu.RowObject
			};
			var links = new List<DetailLinkRequest>();
			var menus = new List<DetailMenuRequest>();
			var chooser = new FwChooserField(field, "Status", new FakeDetailEditContext(), links.Add,
				menuRequested: menus.Add);
			var window = new Window { Content = chooser, Width = 420, Height = 200 };
			window.Show();
			Dispatcher.UIThread.RunJobs();
			var gear = chooser.GetVisualDescendants().OfType<Button>()
				.Single(b => AutomationProperties.GetAutomationId(b) == "Status.Settings");

			Click(window, gear, MouseButton.Left, RawInputModifiers.Control);

			Assert.That(menus, Is.Empty, "the gear's press is not taken as the row's Ctrl+click");
			Assert.That(links, Has.Count.EqualTo(1), "the gear runs its own jump");
		}

		[AvaloniaTest]
		public void AnEmptyReferenceRow_RaisesNoMenu()
		{
			var (window, chooser, requests) = Show(Chooser(ChooserValueMenu.ChosenItem, selectedKey: null));

			Click(window, chooser, MouseButton.Right);

			Assert.That(requests, Is.Empty, "there is no chosen item to show a menu for");
			Assert.That(PickerIsOpen(chooser), Is.False);
		}

		[AvaloniaTest]
		public void AnEmptyRowObjectRow_StillRaisesItsMenu_AndItsCtrlClickDefault()
		{
			var (window, chooser, requests) = Show(Chooser(ChooserValueMenu.RowObject, selectedKey: null));

			Click(window, chooser, MouseButton.Right);
			Click(window, chooser, MouseButton.Left, RawInputModifiers.Control);

			Assert.That(requests, Has.Count.EqualTo(2), "the menu is the row's object's, value or not");
			Assert.That(requests[0].Kind, Is.EqualTo(DetailMenuKind.ItemMenu));
			Assert.That(requests[0].IsDefaultActivation, Is.False);
			Assert.That(requests[0].SelectedItemKey, Is.Null);
			Assert.That(requests[1].IsDefaultActivation, Is.True);
			Assert.That(PickerIsOpen(chooser), Is.False);
		}

		[AvaloniaTest]
		public void AfterAPick_TheMenuIsForTheNewlyChosenItem()
		{
			var (window, chooser, requests) = Show(Chooser(ChooserValueMenu.ChosenItem));
			var flyout = (Flyout)chooser.Flyout;
			flyout.ShowAt(chooser);
			Dispatcher.UIThread.RunJobs();
			var picker = (FwOptionChooser)flyout.Content;
			picker.OptionsList.SelectedIndex = 1;
			picker.CommitHighlighted();
			Dispatcher.UIThread.RunJobs();

			Click(window, chooser, MouseButton.Right);

			Assert.That(requests, Has.Count.EqualTo(1));
			Assert.That(requests[0].SelectedItemKey, Is.EqualTo("s2"));
		}

		[AvaloniaTest]
		public void Dispose_DetachesTheValueMenu()
		{
			var (window, chooser, requests) = Show(Chooser(ChooserValueMenu.ChosenItem));

			chooser.Dispose();
			Click(window, chooser, MouseButton.Right);

			Assert.That(chooser.AttachedHandlerCount, Is.Zero);
			Assert.That(requests, Is.Empty);
		}
	}
}
