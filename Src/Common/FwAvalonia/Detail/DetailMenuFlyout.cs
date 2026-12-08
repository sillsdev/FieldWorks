// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace SIL.FieldWorks.Common.FwAvalonia.Detail
{
	/// <summary>
	/// Framework-neutral context-menu item: what the host resolved from its menu system
	/// (for FieldWorks, the xCore ChoiceGroup -- labels, enablement, checkmarks, submenus, and an
	/// execute action that dispatches through the mediator). FwAvalonia renders these natively;
	/// it knows nothing about xCore, preserving the engine-isolation boundary.
	/// </summary>
	public sealed class DetailMenuItem
	{
		public DetailMenuItem(string label, bool isEnabled = true, bool isChecked = false,
			IReadOnlyList<DetailMenuItem> children = null, Action execute = null)
		{
			Label = label ?? string.Empty;
			IsEnabled = isEnabled;
			IsChecked = isChecked;
			Children = children ?? new List<DetailMenuItem>();
			Execute = execute;
		}

		private DetailMenuItem()
		{
			IsSeparator = true;
			Label = string.Empty;
			Children = new List<DetailMenuItem>();
		}

		public static DetailMenuItem Separator() => new DetailMenuItem();

		/// <summary>A leaf that is shown but cannot run.</summary>
		public static DetailMenuItem Disabled(string label)
			=> new DetailMenuItem(label, isEnabled: false, isChecked: false, children: null, execute: null);

		public string Label { get; }
		public bool IsEnabled { get; }
		public bool IsChecked { get; }
		public bool IsSeparator { get; }
		public IReadOnlyList<DetailMenuItem> Children { get; }
		public Action Execute { get; }
	}

	/// <summary>
	/// Renders host-built <see cref="DetailMenuItem"/> trees as a native Avalonia
	/// <see cref="MenuFlyout"/> -- the same items, enablement, checkmarks and submenus the
	/// host resolved, rendered with native Avalonia controls. Density: every item carries
	/// explicit compact padding and height
	/// (<see cref="FwAvaloniaDensity.MenuItemPadding"/>/<see cref="FwAvaloniaDensity.MenuItemMinHeight"/>,
	/// not the Fluent theme defaults); long menus keep the presenter's scrolling.
	/// </summary>
	public static class DetailMenuFlyout
	{
		/// <summary>Builds the flyout (separated from Show for headless testing).</summary>
		public static MenuFlyout Build(IReadOnlyList<DetailMenuItem> items)
		{
			var flyout = Configure(new MenuFlyout());
			foreach (var control in CreateControls(items))
				flyout.Items.Add(control);
			// A host menu is a popup like any other: a rebuild while it is up dismisses it
			// mid-choice. Reported here because the host that builds these holds no per-row
			// teardown to wire it from.
			PopupReporting.Wire(flyout);
			return flyout;
		}

		/// <summary>
		/// Gives a detail-view context menu its dismissal and placement. The click that closes
		/// the menu still reaches the control under it. A menu opened without a pointer drops
		/// from the caret of a text box, else from the target's bottom-left corner.
		/// </summary>
		/// <param name="flyout">The menu to configure.</param>
		/// <returns><paramref name="flyout"/>.</returns>
		public static MenuFlyout Configure(MenuFlyout flyout)
		{
			// Swallowing that click would leave focus in the old field, so the next
			// keyboard menu would open there instead of where the user clicked.
			flyout.OverlayDismissEventPassThrough = true;
			// A right-click still opens at the pointer: the flyout overrides this then.
			flyout.Placement = PlacementMode.Custom;
			flyout.CustomPopupPlacementCallback = PlaceUnderCaret;
			return flyout;
		}

		/// <summary>
		/// Shows the flyout over a target control: at the pointer for a right-click, dropped from
		/// the target when the request carries no pointer position.
		/// </summary>
		/// <param name="items">The menu items; null or empty shows nothing.</param>
		/// <param name="target">The control to open over; null shows nothing.</param>
		/// <param name="atPointer">False drops the menu as <see cref="Configure"/> places it --
		/// the context-menu key, Shift+F10, and keyboard button activation.</param>
		/// <returns>The flyout that was shown, or null when there was nothing to show.</returns>
		public static MenuFlyout Show(IReadOnlyList<DetailMenuItem> items, Control target,
			bool atPointer)
		{
			if (items == null || items.Count == 0 || target == null)
				return null;
			var flyout = Build(items);
			flyout.ShowAt(target, showAtPointer: atPointer);
			return flyout;
		}

		/// <summary>
		/// Makes a right press focus a text editor and put its caret at the pointer, keeping a
		/// selection the press lands in, so the menu that opens on the release belongs to it.
		/// </summary>
		/// <param name="surface">The editor, or the panel holding it and its per-run
		/// display.</param>
		/// <param name="box">The editor the menu acts on.</param>
		/// <returns>The teardown that removes the handler.</returns>
		internal static Action FocusOnRightPress(Control surface, TextBox box)
		{
			// On the per-run display the press has just swapped the box in, so it is laid out
			// before the caret is placed.
			EventHandler<PointerPressedEventArgs> rightPress = (s, e) =>
			{
				if (!e.GetCurrentPoint(surface).Properties.IsRightButtonPressed || !box.IsVisible)
					return;
				if (!box.IsFocused)
					box.Focus();
				surface.UpdateLayout();
				FwReferenceVectorField.PlaceCaretAtPointer(box, e);
			};
			surface.AddHandler(InputElement.PointerPressedEvent, rightPress, RoutingStrategies.Bubble,
				handledEventsToo: true);
			return () => surface.RemoveHandler(InputElement.PointerPressedEvent, rightPress);
		}

		/// <summary>
		/// Watches the editor's window, while a menu is open, for the press that dismisses it:
		/// one outside every popup. That press reaches its control before the menu closes.
		/// </summary>
		/// <param name="editor">The editor the menu's gesture returns focus to.</param>
		/// <returns>Called as the menu closes: stops the watch, and is true when such a press
		/// put focus on another control in the window.</returns>
		internal static Func<bool> WatchForDismissingPress(Control editor)
		{
			var topLevel = editor == null ? null : TopLevel.GetTopLevel(editor);
			if (topLevel == null)
				return () => false;
			var pressedOutside = false;
			EventHandler<PointerPressedEventArgs> press = (s, e) =>
			{
				if (!(e.Source is Visual source && InPopup(source)))
					pressedOutside = true;
			};
			topLevel.AddHandler(InputElement.PointerPressedEvent, press, RoutingStrategies.Tunnel,
				handledEventsToo: true);
			return () =>
			{
				topLevel.RemoveHandler(InputElement.PointerPressedEvent, press);
				return pressedOutside && topLevel.FocusManager?.GetFocusedElement() is Visual focused
					&& TopLevel.GetTopLevel(focused) == topLevel && !InPopup(focused)
					&& !focused.GetSelfAndVisualAncestors().Contains(editor);
			};
		}

		private static bool InPopup(Visual visual)
			=> visual.GetSelfAndVisualAncestors().OfType<IPopupHost>().Any();

		// The anchor arrives as the target's bounds in top-level coordinates; the
		// positioner mirrors left and right itself for a right-to-left target.
		private static void PlaceUnderCaret(CustomPopupPlacement placement)
		{
			var caret = CaretBounds(placement.Target as TextBox);
			if (caret.HasValue)
				placement.AnchorRectangle = caret.Value;
			placement.Anchor = PopupAnchor.BottomLeft;
			placement.Gravity = PopupGravity.BottomRight;
		}

		// The caret's line-high rectangle in top-level coordinates; null without a presenter
		// or a laid-out line.
		private static Rect? CaretBounds(TextBox box)
		{
			var presenter = box?.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault();
			var topLevel = TopLevel.GetTopLevel(box);
			if (presenter == null || topLevel == null)
				return null;
			var toTopLevel = presenter.TransformToVisual(topLevel);
			if (!toTopLevel.HasValue)
				return null;
			var caret = presenter.TextLayout.HitTestTextPosition(box.CaretIndex);
			if (caret.Height <= 0)
				return null;
			return caret.TransformToAABB(toTopLevel.Value);
		}

		private static IEnumerable<Control> CreateControls(IReadOnlyList<DetailMenuItem> items)
		{
			foreach (var item in items)
			{
				if (item.IsSeparator)
				{
					yield return new Separator();
					continue;
				}

				var menuItem = new MenuItem
				{
					Header = item.Label,
					IsEnabled = item.IsEnabled,
					// WinForms menu density, pinned explicitly (the Fluent defaults pad context
					// menus far taller than a WinForms menu).
					Padding = FwAvaloniaDensity.MenuItemPadding,
					MinHeight = FwAvaloniaDensity.MenuItemMinHeight
				};
				if (item.IsChecked)
					menuItem.Icon = new TextBlock { Text = "✓" };

				if (item.Children.Count > 0)
				{
					foreach (var child in CreateControls(item.Children))
						menuItem.Items.Add(child);
				}
				else if (item.Execute != null)
				{
					var execute = item.Execute;
					menuItem.Click += (s, e) => execute();
				}

				yield return menuItem;
			}
		}
	}
}
