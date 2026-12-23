// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Avalonia.Styling;
using SIL.FieldWorks.Common.FwAvalonia;
using SIL.FieldWorks.Common.FwAvalonia.Seams;
using Ursa.Controls;
using Ursa.Common;

namespace SIL.FieldWorks.Common.FwAvalonia.Detail
{
	/// <summary>
	/// A data-driven Avalonia view that renders a <see cref="DetailModel"/>.
	/// It builds one row per detail field from the typed view definition, so the same renderer scales
	/// from preview scenarios to product-backed layouts. Each field's renderer is chosen from its
	/// <see cref="DetailFieldKind"/>.
	/// Stable, nonlocalized automation ids come from the field (falling back to the stable node id).
	///
	/// Editing: when an <see cref="IDetailEditContext"/> is supplied,
	/// field editors stage writes through it (which opens the fenced LCModel session on the first
	/// edit) and the session auto-commits on focus loss -- the legacy save-as-you-go behavior,
	/// one
	/// undo step per field, no Save/Cancel buttons. Validation failures show inline and block the
	/// commit; Escape rolls the session back. Without a context the view is read-only display.
	/// </summary>
	public sealed class DataTree : UserControl, IDetailPopupSink, IDisposable
	{
		private readonly IDetailEditContext _editContext;
		private readonly Action<string> _writingSystemFocused;
		private readonly Action<double> _labelColumnWidthChanged;
		private TextBlock _validationBlock;

		// Each shown field's row is one of this Form's Items, in field order. A collapse or
		// expand removes or inserts only the rows it hides or shows.
		private readonly Form _form;

		// Session-recorded expansion overrides, keyed by DetailField.ExpansionKey; a toggle
		// writes here (and through _expansionChanged for persistence) before ApplyVisibility()
		// re-reads it.
		private readonly Dictionary<string, bool> _expansionState = new Dictionary<string, bool>();

		// The built row of each field, by field index; null while a collapsed header hides it.
		private readonly ShownRow[] _rows;

		// The indices of the collapsible headers that own at least one row.
		private readonly HashSet<int> _toggleableHeaders = new HashSet<int>();

		private readonly Func<string, bool?> _getExpansionState;
		private readonly Action<string, bool> _expansionChanged;
		private readonly Action<DetailMenuRequest> _menuRequested;
		private readonly Action<DetailLinkRequest> _linkRequested;
		private readonly Func<DetailField, IReadOnlyList<DetailMenuItem>> _hotlinkItems;
		private bool _disposed;

		// The field index of the header whose hotlinks are shown; -1 when none are.
		private int _activeHotlinksHeader = -1;

		// The parts of one shown row the view itself acts on after building it.
		private sealed class ShownRow
		{
			public Control Item;
			// An editor that attaches handlers of its own, disposed when its row is removed.
			public IDisposable Editor;
			public FwReferenceVectorField Vector;
			// The label, whose wrap cap tracks the label column width, and the width beside it
			// that the cap leaves out.
			public TextBlock Label;
			public double LabelReserved;
			public DetailSectionHeader Header;
			public DetailHotlinkStrip Hotlinks;
			// The row's content and label cell, the parts a focused control can sit in.
			public Control[] Parts;
		}

		private IEnumerable<ShownRow> ShownRows => _rows.Where(row => row != null);

		// The field index of each shown row, by each of its parts.
		private readonly Dictionary<Control, int> _rowIndexByPart = new Dictionary<Control, int>();

		/// <summary>Raised when keyboard focus moves into a row, with that row's field.</summary>
		public event Action<DetailField> RowFocused;

		/// <summary>Raised with a structured-text paragraph's selection while that paragraph
		/// has focus.</summary>
		public event Action<DetailTextSelectionSnapshot> TextSelectionChanged;

		/// <summary>The reference-vector row that has a current item; null when none
		/// does.</summary>
		internal FwReferenceVectorField SelectedVector { get; private set; }

		/// <summary>The reference-vector rows of the shown fields, in field order.</summary>
		internal IReadOnlyList<FwReferenceVectorField> VectorRows
			=> ShownRows.Where(row => row.Vector != null).Select(row => row.Vector).ToList();

		/// <summary>True when the rebuild that follows should give keyboard focus to the vector
		/// row's current item.</summary>
		internal bool VectorFocusRequested { get; private set; }

		/// <summary>
		/// Asks the rebuild that follows to give keyboard focus to the vector row's current item,
		/// for a gesture (a menu-driven move) made while no editor had focus.
		/// </summary>
		public void RequestVectorFocusOnRebuild() => VectorFocusRequested = true;

		// Each row's focus targets by its automation id (a header row's "editor" is the
		// header itself), for a focus requested across a rebuild.
		private readonly Dictionary<string, (Control Editor, Control Kebab)> _rowFocusTargets =
			new Dictionary<string, (Control Editor, Control Kebab)>(StringComparer.Ordinal);

		/// <summary>The automation ids of the rows the rebuild that follows should try to
		/// focus, in order; null when none was requested.</summary>
		internal IReadOnlyList<string> RowFocusRequested { get; private set; }

		/// <summary>
		/// Asks the rebuild that follows to give keyboard focus to the first of
		/// <paramref name="rowAutomationIds"/> it shows, for a gesture that removed the
		/// focused row and may have removed its neighbours with it.
		/// </summary>
		public void RequestRowFocusOnRebuild(IReadOnlyList<string> rowAutomationIds)
			=> RowFocusRequested = rowAutomationIds;

		/// <summary>The object whose first shown row the rebuild that follows should focus;
		/// 0 when none was requested.</summary>
		internal int ObjectFocusRequested { get; private set; }

		/// <summary>The field of that object whose row the rebuild that follows should focus
		/// first; null for none.</summary>
		internal string ObjectFieldFocusRequested { get; private set; }

		/// <summary>
		/// Asks the rebuild that follows to give keyboard focus to the first row showing
		/// <paramref name="hvo"/>, for a gesture that replaced the focused row's object with
		/// a new one (its rows have ids the outgoing view cannot know).
		/// </summary>
		/// <param name="fieldName">The field whose row of that object to focus first; null
		/// for none.</param>
		public void RequestObjectFocusOnRebuild(int hvo, string fieldName = null)
		{
			ObjectFocusRequested = hvo;
			ObjectFieldFocusRequested = fieldName;
		}

		/// <summary>
		/// Focuses the first shown row of the object with <paramref name="hvo"/> that shows
		/// <paramref name="fieldName"/> and can take focus, else its first editor row that can,
		/// else its first header row that can; false when none can.
		/// </summary>
		/// <param name="fieldName">Null to skip the first choice.</param>
		internal bool FocusFirstRowOf(int hvo, string fieldName = null)
		{
			if (hvo == 0)
				return false;
			var rows = Model.Fields.Where(f => f.ObjectHvo == hvo).ToList();
			return fieldName != null && FocusFirstRow(rows.Where(f => f.Field == fieldName).Select(f => f.RowAutomationId))
				|| FocusFirstRow(rows.Where(f => f.Kind != DetailFieldKind.Header).Select(f => f.RowAutomationId))
				|| FocusFirstRow(rows.Where(f => f.Kind == DetailFieldKind.Header).Select(f => f.RowAutomationId));
		}

		/// <summary>
		/// Focuses the first row of <paramref name="rowAutomationIds"/> that is shown and
		/// can take focus; false when none can.
		/// </summary>
		internal bool FocusFirstRow(IEnumerable<string> rowAutomationIds)
		{
			if (rowAutomationIds == null)
				return false;
			foreach (var id in rowAutomationIds)
			{
				if (FocusRow(id))
					return true;
			}
			return false;
		}

		/// <summary>
		/// Focuses the row with <paramref name="rowAutomationId"/> as a label gesture does,
		/// falling back to its field-menu button when the editor is hidden (a collapsed
		/// section); false when no such row is shown or neither can take focus.
		/// </summary>
		internal bool FocusRow(string rowAutomationId)
		{
			if (rowAutomationId == null || !_rowFocusTargets.TryGetValue(rowAutomationId, out var row))
				return false;
			var target = FocusTargetOf(row.Editor, row.Kebab);
			if (target == null || !target.IsEffectivelyVisible)
				target = row.Kebab;
			if (target == null || !target.IsEffectivelyVisible)
				return false;
			return target.Focus();
		}
		private readonly IFwClipboard _clipboard;

		// Computed once per view (not per field/row) from the widest WS abbreviation across the
		// whole model, so every multi-WS field's gutter lines up at the same adaptive width.
		private readonly double _wsAbbrevColumnWidth;
		// The live label column width, which each shown row's label wrap cap tracks. Capping
		// from the token instead would ignore both a host-persisted width and a splitter drag.
		private double _labelColumnWidth;

		/// <summary>
		/// Optional expansion-state hooks: <paramref name="getExpansionState"/> supplies the
		/// persisted state per header stable id (overriding the layout's initial state) and
		/// <paramref name="expansionChanged"/> records toggles, so collapse state survives record
		/// switches and re-shows.
		/// <paramref name="getLabelColumnWidth"/>/<paramref name="labelColumnWidthChanged"/> persist
		/// the splitter position the same way: the host owns the remembered width so it
		/// survives re-shows WITHOUT a process-global field -- each host/window keeps its own.
		/// <paramref name="hotlinkItems"/> supplies a header's hotlink commands, asked when
		/// keyboard focus enters that header's section; without it no hotlinks are shown.
		/// </summary>
		public DataTree(DetailModel model, IDetailEditContext editContext = null,
			Action<string> writingSystemFocused = null,
			Func<string, bool?> getExpansionState = null,
			Action<string, bool> expansionChanged = null,
			Action<DetailMenuRequest> menuRequested = null,
			Action<DetailLinkRequest> linkRequested = null,
			IFwClipboard clipboard = null,
			Func<double?> getLabelColumnWidth = null,
			Action<double> labelColumnWidthChanged = null,
			Func<DetailField, IReadOnlyList<DetailMenuItem>> hotlinkItems = null)
		{
			Model = model ?? throw new ArgumentNullException(nameof(model));
			_rows = new ShownRow[Model.Fields.Count];
			foreach (var range in DetailVisibility.GetCollapsibleRanges(Model.Fields))
				_toggleableHeaders.Add(range.HeaderIndex);
			_editContext = editContext;
			_writingSystemFocused = writingSystemFocused;
			_getExpansionState = getExpansionState;
			_expansionChanged = expansionChanged;
			_menuRequested = menuRequested;
			_linkRequested = linkRequested;
			_hotlinkItems = hotlinkItems;
			_clipboard = clipboard;
			_labelColumnWidthChanged = labelColumnWidthChanged;
			_wsAbbrevColumnWidth = FwMultiWsTextField.ComputeWsAbbrevColumnWidth(Model);
			var labelColumnWidth = getLabelColumnWidth?.Invoke() ?? FwAvaloniaDensity.LabelColumnWidth;

			Name = "DataTree";
			AutomationProperties.SetAutomationId(this, "DataTree");
			AutomationProperties.SetName(this, FwAvaloniaStrings.DetailAreaName);

			// WinForms-density font baseline for the detail view, applied to this view's
			// own subtree so runtime and headless hosts render it the same. Stays FLAT
			// (FwAvaloniaDensity); only drops the Fluent ~14px font.
			FwSurfaceStyles.Apply(this);

			_form = new Form
			{
				LabelPosition = Position.Left,
				// Ursa's Form ControlTheme sets HorizontalAlignment=Left (sizes to content);
				// override so the value column fills the pane instead of hugging the left edge.
				HorizontalAlignment = HorizontalAlignment.Stretch
			};

			// Ursa's FormItem ControlTheme sets Margin="0 8" on every item (16px of dead space
			// per
			// field); scoped to this Form only, trimmed toward the legacy DataTree row pitch.
			_form.Styles.Add(new Style(s => s.OfType<FormItem>())
			{
				Setters = { new Setter(Layoutable.MarginProperty, new Thickness(0, FwAvaloniaDensity.FieldSpacing)) }
			});

			// Column 0 is the single source for the label column's width: the splitter drags
			// it, and ApplyLabelColumnWidth is the only place anything is derived from it.
			var outerGrid = new Grid
			{
				Margin = FwAvaloniaDensity.SliceMargin,
				ColumnDefinitions = new ColumnDefinitions
				{
					new ColumnDefinition(labelColumnWidth, GridUnitType.Pixel),
					new ColumnDefinition(FwAvaloniaDensity.SplitterWidth, GridUnitType.Pixel),
					new ColumnDefinition(GridLength.Star)
				}
			};
			Grid.SetColumn(_form, 0);
			Grid.SetColumnSpan(_form, 3);
			outerGrid.Children.Add(_form);
			ApplyLabelColumnWidth(labelColumnWidth, notifyHost: false);

			var splitter = new GridSplitter
			{
				ResizeDirection = GridResizeDirection.Columns,
				Background = FwAvaloniaDensity.TransparentBrush, // the splitter is invisible, not chrome
				Width = FwAvaloniaDensity.SplitterWidth
			};
			AutomationProperties.SetAutomationId(splitter, "DataTree.Splitter");
			// Chrome, not a field: a column-resize handle has no row of its own for a
			// TabIndex, so it defaults to Avalonia's int.MaxValue and sorts out of
			// order. Excluded from the tab order entirely (LT-22688).
			Avalonia.Input.KeyboardNavigation.SetIsTabStop(splitter, false);
			Grid.SetColumn(splitter, 1);
			outerGrid.Children.Add(splitter); // added after the Form so its drag handle stays hit-testable
			outerGrid.LayoutUpdated += (s, e) =>
			{
				var w = outerGrid.ColumnDefinitions[0].Width;
				if (w.IsAbsolute && w.Value > 0)
					ApplyLabelColumnWidth(w.Value, notifyHost: true);
			};

			ApplyVisibility();

			// Viewing parity (11.x): the whole detail view scrolls, like legacy DataTree's AutoScroll panel.
			// Equal row height read-only vs editable (layout parity): the field container is
			// ALWAYS wrapped in
			// the same StackPanel, whether or not an edit context is present. A bare grid placed straight in
			// the ScrollViewer is arranged against the full viewport extent, while a grid inside a StackPanel
			// is arranged against its own desired height; those two arrange contexts round the grid's Auto
			// content rows to whole-pixel heights 1px differently, so wrapping only in the
			// editable state
			// would shift every row by 1px on the edit toggle -- a visible rhythm mismatch.
			// Wrapping identically in both states keeps the rows pixel-for-pixel stable across the toggle; the
			// validation footer is the only edit-only child added.
			var panel = new StackPanel();
			panel.Children.Add(outerGrid);
			if (_editContext != null)
				panel.Children.Add(CreateEditFooter());
			Control body = panel;

			var scroller = new ScrollViewer
			{
				Content = body,
				HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
				VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
			};
			AutomationProperties.SetAutomationId(scroller, "DataTree.Scroll");
			Content = scroller;

			// Contains Tab/Shift+Tab to this view instead of continuing into the hosting
			// WinForms Form (LT-22688).
			Avalonia.Input.KeyboardNavigation.SetTabNavigation(this,
				Avalonia.Input.KeyboardNavigationMode.Contained);

			// Screen-local command shortcuts:
			// Enter commits (validation-gated), Escape cancels -- handled at the view so they
			// work
			// from any field editor.
			AddHandler(Avalonia.Input.InputElement.KeyDownEvent, OnViewKeyDown,
				Avalonia.Interactivity.RoutingStrategies.Bubble);

			// Ctrl+Z and Ctrl+Y undo typing, then reach FieldWorks' Undo and Redo (LT-22820).
			// Tunnel, to decide before a text box's own undo does.
			AddHandler(Avalonia.Input.InputElement.KeyDownEvent, OnUndoRedoKeyDown,
				Avalonia.Interactivity.RoutingStrategies.Tunnel);

			// Auto-save: the view commits as the user moves on, so any editor losing focus
			// while a session is open commits it (validation-gated; one undo step per field).
			AddHandler(Avalonia.Input.InputElement.LostFocusEvent, (s, e) =>
			{
				if (_editContext != null && _editContext.IsOpen)
					OnSave();
				// An edit that changed nothing opens no session, so no completion releases a
				// refresh held while its text was unsubmitted.
				else if (!HasUnsubmittedText)
					DeliverWhenIdle();
			}, Avalonia.Interactivity.RoutingStrategies.Bubble);

			// A click on another row autosaves and re-shows, rebuilding controls between press
			// and release. Tunnel, to beat any descendant to the press.
			AddHandler(Avalonia.Input.InputElement.PointerPressedEvent, (s, e) =>
				_pointerGestureActive = true,
				Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
			// Bubble, so descendants finish the gesture (a checkbox toggles, and may itself
			// commit) before the held re-show is released.
			AddHandler(Avalonia.Input.InputElement.PointerReleasedEvent, (s, e) => EndPointerGesture(),
				Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);

			// Scrolls newly focused rows into view (LT-22688).
			AddHandler(Avalonia.Input.InputElement.GotFocusEvent, OnRowGotFocus,
				Avalonia.Interactivity.RoutingStrategies.Bubble);
		}

		// A press that takes no capture, released after the pointer leaves the view, bubbles
		// nowhere near this control. The top level catches it, so no gesture outlives its
		// button and wedges the view busy.
		protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
		{
			base.OnAttachedToVisualTree(e);
			_topLevel = e.Root as Avalonia.Input.InputElement;
			_topLevel?.AddHandler(Avalonia.Input.InputElement.PointerReleasedEvent,
				OnTopLevelPointerReleased, Avalonia.Interactivity.RoutingStrategies.Bubble,
				handledEventsToo: true);
		}

		protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
		{
			_topLevel?.RemoveHandler(Avalonia.Input.InputElement.PointerReleasedEvent,
				(EventHandler<Avalonia.Input.PointerReleasedEventArgs>)OnTopLevelPointerReleased);
			_topLevel = null;
			base.OnDetachedFromVisualTree(e);
		}

		private void OnTopLevelPointerReleased(object sender,
			Avalonia.Input.PointerReleasedEventArgs e) => EndPointerGesture();

		/// <summary>
		/// Re-derives everything that depends on the label column's width, from that width. The
		/// grid column is the source and this is its only consumer, so the three derived values
		/// cannot drift apart the way they did when construction and the splitter handler each
		/// computed their own.
		/// </summary>
		/// <param name="columnWidth">The label column's width, in pixels.</param>
		/// <param name="notifyHost">
		/// Whether to report the new width to the host. False while constructing, because
		/// the host supplied the width in the first place.
		/// </param>
		private void ApplyLabelColumnWidth(double columnWidth, bool notifyHost)
		{
			_labelColumnWidth = columnWidth;
			// Covers the splitter column too: the value area would otherwise begin under the
			// splitter, which is on top and swallows clicks on it. FormItem honors only an
			// absolute width.
			_form.LabelWidth = new GridLength(columnWidth + FwAvaloniaDensity.SplitterWidth);
			// Runs on every layout pass, so it walks the rows without allocating.
			foreach (var row in _rows)
			{
				if (row?.Label != null)
					row.Label.MaxWidth = Math.Max(0, columnWidth - row.LabelReserved);
			}
			if (notifyHost)
				// Reports the label column itself, not the form's label+splitter span.
				_labelColumnWidthChanged?.Invoke(columnWidth);
		}

		private void OnViewKeyDown(object sender, Avalonia.Input.KeyEventArgs e)
		{
			if (_editContext == null)
				return;
			switch (e.Key)
			{
				case Avalonia.Input.Key.Enter:
					OnSave();
					e.Handled = true;
					break;
				case Avalonia.Input.Key.Escape:
					OnCancel();
					e.Handled = true;
					break;
			}
		}

		// The focused text box undoes and redoes its own typing first. Once it has nothing left,
		// the field's edit is closed and the host gets the key. A popup's editor keeps it.
		private void OnUndoRedoKeyDown(object sender, Avalonia.Input.KeyEventArgs e)
		{
			if (!IsUndoOrRedoKey(e) || !(e.Source is Visual source)
				|| (source != this && !this.IsVisualAncestorOf(source)))
				return;
			var redo = e.Key == Avalonia.Input.Key.Y;
			var box = source.FindAncestorOfType<TextBox>(includeSelf: true);
			if (box != null && box.IsUndoEnabled && (redo ? box.CanRedo : box.CanUndo))
				return;
			// A long edit can outrun the box's history. The typing left over is then the oldest
			// change, so this press drops it, and only the next one reaches FieldWorks.
			if (!redo && box != null && HasTypingBeyondUndoHistory(box))
			{
				OnCancel();
				e.Handled = true;
				return;
			}
			// Typed reference text opens no edit session. Refused text still takes the key, so
			// the step before it is not undone in its place.
			var heldText = false;
			foreach (var vector in VectorRows)
				heldText |= vector.StageUnstagedText();
			var editOpen = _editContext != null && _editContext.IsOpen;
			if (heldText)
			{
				if (editOpen)
					OnSave();
				e.Handled = true;
				return;
			}
			if (editOpen && !CloseEditBeforeUndoOrRedo(redo, box != null))
			{
				e.Handled = true;
				return;
			}
			UndoRedoKeyUnhandled?.Invoke(this, e);
		}

		/// <summary>
		/// Closes the open edit so FieldWorks can undo or redo past it.
		/// </summary>
		/// <param name="redo">Whether the key is Redo rather than Undo.</param>
		/// <param name="inTextBox">Whether focus is in a text box with no typing left to
		/// undo.</param>
		/// <returns>Whether the key should go on to FieldWorks.</returns>
		private bool CloseEditBeforeUndoOrRedo(bool redo, bool inTextBox)
		{
			// Changing the record since the last step left nothing for FieldWorks to redo.
			if (redo)
				return false;
			// An invalid edit is the latest change, so this press undoes it, as Escape does.
			if (_editContext.Validate().Count > 0)
			{
				OnCancel();
				return false;
			}
			// The text box has undone its typing, so cancelling loses nothing. Any other open
			// edit is saved first, so FieldWorks undoes it and Redo can bring it back.
			if (inTextBox)
				OnCancel();
			else
				OnSave();
			return true;
		}

		/// <summary>
		/// Empties the undo history of a text box gaining focus with nothing pending. A text box
		/// records the value it was given as an undoable change, so its first Ctrl+Z would blank
		/// the field instead of reaching FieldWorks' Undo.
		/// </summary>
		/// <param name="source">The control that gained focus.</param>
		private void ForgetShownValueAsUndoable(Control source)
		{
			if (source == null || (_editContext != null && _editContext.IsOpen) || HasUnsubmittedText)
				return;
			var box = source.FindAncestorOfType<TextBox>(includeSelf: true);
			if (box == null || !box.IsUndoEnabled || !this.IsVisualAncestorOf(box))
				return;
			// Turning undo off empties the history, as in WPF's TextBox.
			box.IsUndoEnabled = false;
			box.IsUndoEnabled = true;
			_shownTextAtFocus.Remove(box);
			_shownTextAtFocus.Add(box, box.Text ?? string.Empty);
		}

		// Whether the box still differs from the value it showed when its history was emptied.
		private bool HasTypingBeyondUndoHistory(TextBox box)
		{
			string shown;
			return _shownTextAtFocus.TryGetValue(box, out shown)
				&& !string.Equals(box.Text ?? string.Empty, shown, StringComparison.Ordinal);
		}

		// The value each text box showed when its undo history was last emptied.
		private readonly System.Runtime.CompilerServices.ConditionalWeakTable<TextBox, string>
			_shownTextAtFocus = new System.Runtime.CompilerServices.ConditionalWeakTable<TextBox, string>();

		private static bool IsUndoOrRedoKey(Avalonia.Input.KeyEventArgs e)
			=> e.KeyModifiers == Avalonia.Input.KeyModifiers.Control
				&& (e.Key == Avalonia.Input.Key.Z || e.Key == Avalonia.Input.Key.Y);

		// Scrolls newly focused rows into view (LT-22688), reports the row, and shows the
		// hotlinks of the section it is in.
		private void OnRowGotFocus(object sender, Avalonia.Input.GotFocusEventArgs e)
		{
			var source = e.Source as Control;
			ForgetShownValueAsUndoable(source);
			source?.BringIntoView();
			for (var control = source; control != null && control != this; control = control.GetVisualParent() as Control)
			{
				if (_rowIndexByPart.TryGetValue(control, out var index))
				{
					RowFocused?.Invoke(Model.Fields[index]);
					ShowHotlinksFor(index);
					return;
				}
			}
		}

		/// <summary>
		/// Makes the section holding the field at <paramref name="index"/> the one being worked
		/// in, whose hotlinks are shown. Focus moving within that section leaves its links as
		/// they are.
		/// </summary>
		private void ShowHotlinksFor(int index)
		{
			if (_hotlinkItems == null)
				return;
			var header = DetailVisibility.GetHotlinksHeaderIndex(Model.Fields, index);
			if (header == _activeHotlinksHeader)
				return;
			_activeHotlinksHeader = header;
			UpdateHotlinks();
		}

		/// <summary>
		/// Shows the hotlinks of the section being worked in, and of every section that shows no
		/// field (it is empty or collapsed), since focus cannot enter such a section to bring its
		/// links. Clears every other header's links. A header already showing its links keeps
		/// them as they are.
		/// </summary>
		private void UpdateHotlinks()
		{
			if (_hotlinkItems == null)
				return;
			for (var i = 0; i < _rows.Length; i++)
			{
				var strip = _rows[i]?.Hotlinks;
				if (strip == null)
					continue;
				var offered = i == _activeHotlinksHeader || !SectionShowsAField(i);
				if (offered && !strip.IsShown)
					FillHotlinks(i);
				else if (!offered && strip.IsShown)
					strip.Clear();
			}
		}

		// Whether a row under the header at headerIndex is shown that is not itself a header;
		// a header is not a Tab stop, so it gives the keyboard no way into the section.
		private bool SectionShowsAField(int headerIndex)
		{
			var indent = Model.Fields[headerIndex].Indent;
			for (var i = headerIndex + 1; i < Model.Fields.Count && Model.Fields[i].Indent > indent; i++)
			{
				if (_rows[i] != null && Model.Fields[i].Kind != DetailFieldKind.Header)
					return true;
			}
			return false;
		}

		/// <summary>
		/// Shows the hotlinks of the header row with <paramref name="headerAutomationId"/>, as
		/// focus entering its section would; does nothing when no such header is shown.
		/// </summary>
		internal void ShowHotlinksOf(string headerAutomationId)
		{
			for (var i = 0; i < Model.Fields.Count; i++)
			{
				if (Model.Fields[i].RowAutomationId == headerAutomationId)
				{
					ShowHotlinksFor(i);
					return;
				}
			}
		}

		// The hotlink strip of a shown header row; null when the row is not shown or has none.
		private DetailHotlinkStrip HotlinksOf(int index)
			=> index < 0 ? null : _rows[index]?.Hotlinks;

		private void FillHotlinks(int index) => HotlinksOf(index)?.Show(_hotlinkItems(Model.Fields[index]));

		/// <summary>
		/// Applies <paramref name="row"/> as the TabIndex of <paramref name="root"/> and every
		/// visual descendant, not just <paramref name="root"/> itself -- TabIndex does not
		/// inherit in Avalonia, so a composite control's real focusable parts (a header's
		/// hotlink button, a multi-writing-system field's per-value text box, ...) would
		/// otherwise keep Avalonia's default TabIndex (int.MaxValue) and sort after every
		/// explicitly row-indexed control regardless of visual position (LT-22688).
		/// </summary>
		private static void ApplyRowTabIndex(Control root, int row)
		{
			Avalonia.Input.KeyboardNavigation.SetTabIndex(root, row);
			foreach (var descendant in root.GetVisualDescendants())
			{
				if (descendant is Control descendantControl)
					Avalonia.Input.KeyboardNavigation.SetTabIndex(descendantControl, row);
			}
		}

		/// <summary>The detail model this view renders.</summary>
		public DetailModel Model { get; }

		/// <summary>
		/// Disposes the editors the view holds, detaching every handler they attached. The host
		/// calls this once the view is out of its window and never shown again, since a
		/// disposed editor ignores what is typed into it.
		/// </summary>
		public void Dispose()
		{
			if (_disposed)
				return;
			_disposed = true;
			foreach (var row in ShownRows)
				row.Editor?.Dispose();
		}

		/// <summary>
		/// Raised after a commit or cancel completed, so the host can re-resolve and re-show the
		/// detail view from current domain state.
		/// </summary>
		public event EventHandler EditCompleted;

		/// <summary>
		/// Whether a pointer press is in flight anywhere in this view. A host must not rebuild
		/// these controls while it is true: the release would reach a detached control and the
		/// click would do nothing.
		/// </summary>
		public bool IsInteractionInFlight => _pointerGestureActive || _openPickers > 0;

		/// <summary>
		/// Whether an editor holds text the domain has not been told about. A separate
		/// question from <see cref="IsInteractionInFlight"/>: this one must not defer the
		/// view's own completion, which is what discards the text, only an external refresh.
		/// </summary>
		public bool HasUnsubmittedText
			=> ShownRows.Select(row => row.Editor).OfType<IUnstagedTextHolder>()
				.Any(editor => editor.HasUnstagedText);

		/// <summary>
		/// Raised when the view goes idle again -- the click finished and no picker it
		/// opened is still up -- so a host holding a refresh can deliver it.
		/// </summary>
		public event EventHandler InteractionCompleted;

		/// <summary>
		/// Raised for an undo or redo key pressed in the view once the focused text box has
		/// nothing left to undo or redo and any open edit is closed, so the host can give it to
		/// FieldWorks' Undo or Redo. FieldWorks never sees keys typed into Avalonia otherwise
		/// (LT-22820). A handler that takes the key marks it handled.
		/// </summary>
		public event EventHandler<Avalonia.Input.KeyEventArgs> UndoRedoKeyUnhandled;

		// No Save/Cancel buttons: the view saves as you go. The footer carries only the
		// inline validation messages (a failed autosave is never silent).
		private Control CreateEditFooter()
		{
			_validationBlock = new TextBlock
			{
				Foreground = FwAvaloniaDensity.ValidationErrorBrush,
				TextWrapping = TextWrapping.Wrap,
				Margin = FwAvaloniaDensity.ValidationMessageMargin,
				IsVisible = false
			};
			AutomationProperties.SetAutomationId(_validationBlock, "DetailEditor.ValidationErrors");

			var footer = new StackPanel { Margin = FwAvaloniaDensity.SliceMargin };
			footer.Children.Add(_validationBlock);
			return footer;
		}

		private void OnSave()
		{
			// Validation seam: commit only when clean; deterministic messages are shown in place
			// (never a silent failed save).
			var errors = _editContext.Validate();
			if (errors.Count > 0)
			{
				_validationBlock.Text = string.Join(Environment.NewLine, errors);
				_validationBlock.IsVisible = true;
				return;
			}

			_validationBlock.IsVisible = false;
			_editContext.Commit();
			RaiseOrDeferEditCompleted();
		}

		private void OnCancel()
		{
			_validationBlock.IsVisible = false;
			// Text that was typed but never offered goes with the cancelled session. Left in
			// the editor, the next focus change would stage the very edit just cancelled.
			foreach (var vector in VectorRows)
				vector.DiscardUnstagedText();
			_editContext.Cancel();
			RaiseOrDeferEditCompleted();
		}

		// True between a pointer press and its release anywhere in this view.
		private bool _pointerGestureActive;
		// The window this view is in, while it is in one: the backstop for a release the view
		// itself never sees.
		private Avalonia.Input.InputElement _topLevel;
		// Pickers opened FROM this view. Their flyouts anchor to a control inside it, so a
		// rebuild destroys the anchor and the picker vanishes mid-choice.
		private int _openPickers;
		private bool _editCompletedHeld;
		// Set once this view commits or cancels an edit of its own. The re-show that follows
		// replaces the view, so the flag never outlives that edit.
		private bool _completedOwnEdit;
		// The expansion keys of the sections the user collapsed after that edit completed.
		private readonly HashSet<string> _collapsedAfterOwnEdit = new HashSet<string>();

		/// <summary>
		/// Raises the completion the host re-shows on -- unless a pointer gesture is in flight,
		/// in which case it waits for the release. The commit itself is NOT delayed; only the
		/// re-show is, because rebuilding mid-click destroys the control the press landed on.
		/// </summary>
		private void RaiseOrDeferEditCompleted()
		{
			_completedOwnEdit = true;
			if (IsInteractionInFlight)
			{
				_editCompletedHeld = true;
				return;
			}

			EditCompleted?.Invoke(this, EventArgs.Empty);
		}

		// One re-show per gesture however many commits it produced: the focus-loss autosave of
		// the field being left, and any commit by the control being clicked, coalesce into this.
		private void EndPointerGesture()
		{
			if (!_pointerGestureActive)
				return;
			_pointerGestureActive = false;
			DeliverWhenIdle();
		}

		/// <summary>
		/// A click that opens a popup is not finished when the button is released -- the user is
		/// still choosing. Rebuilding then would close it under them.
		/// </summary>
		public void PopupOpenChanged(bool open)
		{
			if (open)
			{
				_openPickers++;
				return;
			}

			if (_openPickers > 0)
				_openPickers--;
			DeliverWhenIdle();
		}

		private void DeliverWhenIdle()
		{
			if (IsInteractionInFlight)
				return;
			if (_editCompletedHeld)
			{
				_editCompletedHeld = false;
				EditCompleted?.Invoke(this, EventArgs.Empty);
			}

			// Always, even with no edit of our own: the commit's PropChanged may have left the
			// host holding a refresh that only this signal releases.
			InteractionCompleted?.Invoke(this, EventArgs.Empty);
		}

		/// <summary>
		/// Brings the shown rows in line with the recorded expansion state: builds and inserts
		/// each row that became visible, removes each row that became hidden, and sets each shown
		/// header's +/- box. Every other row is left as it is, so a toggle costs only the rows
		/// it shows or hides. A header owns every more-indented row up to the next row at its
		/// own indent or shallower, and a row is visible only while every owning header is
		/// expanded.
		/// </summary>
		private void ApplyVisibility()
		{
			var visible = DetailVisibility.ComputeVisibility(Model.Fields, GetRecordedExpansion);
			var removed = new List<ShownRow>();
			var position = 0;
			for (var i = 0; i < _rows.Length; i++)
			{
				var row = _rows[i];
				if (!visible[i])
				{
					if (row != null)
					{
						_form.Items.RemoveAt(position);
						_rows[i] = null;
						_rowFocusTargets.Remove(Model.Fields[i].RowAutomationId);
						foreach (var part in row.Parts)
							_rowIndexByPart.Remove(part);
						removed.Add(row);
					}
					continue;
				}

				if (row == null)
				{
					row = BuildRow(i, Model.Fields[i]);
					_rows[i] = row;
					_form.Items.Insert(position, row.Item);
				}
				else if (row.Header != null)
				{
					row.Header.IsExpanded = IsExpanded(Model.Fields[i]);
				}
				position++;
			}
			// A rebuilt header row, or a section whose fields were just shown or hidden, needs
			// its links decided again.
			UpdateHotlinks();

			// Only once the form has let go of them, so a focus loss their removal raises still
			// reaches their own handlers and stages what they hold.
			foreach (var row in removed)
			{
				row.Editor?.Dispose();
				if (row.Vector != null && ReferenceEquals(SelectedVector, row.Vector))
					SelectedVector = null;
			}
		}

		// A header's recorded expansion state prefers this session's own toggles over the
		// host-supplied persisted state, so a toggle applies immediately rather than
		// waiting on the host's round-trip.
		private bool? GetRecordedExpansion(string expansionKey) =>
			_expansionState.TryGetValue(expansionKey, out var v) ? (bool?)v : _getExpansionState?.Invoke(expansionKey);

		private bool IsExpanded(DetailField field) => GetRecordedExpansion(field.ExpansionKey) ?? field.IsInitiallyExpanded;

		private void RecordExpansion(DetailField header, bool expanded)
		{
			_expansionState[header.ExpansionKey] = expanded;
			_expansionChanged?.Invoke(header.ExpansionKey, expanded);
		}

		// The header itself stays, so it keeps its focus, its place in the view, and any
		// click that follows this one.
		private void ToggleSection(DetailField field, DetailSectionHeader header)
		{
			if (!header.CanToggle)
				return;
			var expanded = !IsExpanded(field);
			RecordExpansion(field, expanded);
			if (!expanded && _completedOwnEdit)
				_collapsedAfterOwnEdit.Add(field.ExpansionKey);
			ApplyVisibility();
		}

		/// <summary>
		/// Expands every collapsed section that hides a row of an object absent from the view
		/// <paramref name="previous"/>, recording each through the expansion hooks, so an object
		/// just inserted into a collapsed section is shown. A section the user collapsed in
		/// <paramref name="previous"/> after its own edit completed stays collapsed, as when
		/// typing into a section and then collapsing it. Does nothing when
		/// <paramref name="previous"/> is null.
		/// </summary>
		public void RevealObjectsAddedSince(DataTree previous)
		{
			if (previous == null)
				return;
			var headers = DetailVisibility.GetHeadersHidingNewObjects(previous.Model.Fields, Model.Fields,
				GetRecordedExpansion,
				header => previous._collapsedAfterOwnEdit.Contains(header.ExpansionKey));
			if (headers.Count == 0)
				return;
			foreach (var header in headers)
				RecordExpansion(header, true);
			ApplyVisibility();
		}

		// Builds one field's row. Its Form item carries the label cell in FormItem.Label
		// (value-side only fields), or goes NoLabel and spans full width (headers).
		private ShownRow BuildRow(int index, DetailField field)
		{
			var row = new ShownRow();
			var fieldContent = AddField(index, field, row);
			var content = ApplyRule(fieldContent.Content, index);
			if (fieldContent.Label != null)
				FormItem.SetLabel(content, fieldContent.Label);
			else
				FormItem.SetNoLabel(content, true);
			row.Item = content;
			row.Parts = new[] { fieldContent.Content, fieldContent.Label }.Where(part => part != null).ToArray();
			foreach (var part in row.Parts)
				_rowIndexByPart[part] = index;
			return row;
		}

		// The 1px inter-slice rule renders as a per-item bottom border; the last field
		// gets none.
		private Control ApplyRule(Control content, int index)
		{
			if (index >= Model.Fields.Count - 1)
				return content;

			var dock = new DockPanel();
			var rule = new Border { Background = FwAvaloniaDensity.SliceRuleBrush, Height = FwAvaloniaDensity.SliceRuleHeight };
			AutomationProperties.SetAutomationId(rule, $"SliceRule.{index}");
			DockPanel.SetDock(rule, Dock.Bottom);
			dock.Children.Add(rule);
			dock.Children.Add(content); // last child fills the remaining space (DockPanel.LastChildFill)
			return dock;
		}

		// The Form item content for one field, and its label (null for headers, which go NoLabel
		// and
		// span the full item width instead of reserving a label column).
		private struct FieldContent
		{
			public Control Content;
			public Control Label;
		}

		private FieldContent AddField(int row, DetailField field, ShownRow shown)
		{
			var automationId = field.RowAutomationId;
			var indent = new Thickness(field.Indent * 12, 0, 0, 0);

			// Section/group headers from full-layout composition span the full item width
			// (NoLabel),
			// the legacy tree's section rows.
			if (field.Kind == DetailFieldKind.Header)
			{
				var headerLabel = field.Label ?? field.Field ?? string.Empty;
				Control header;
				if (field.IsCollapsible)
				{
					var button = new DetailSectionHeader(headerLabel, field.CollapsedLabel,
						IsExpanded(field), _toggleableHeaders.Contains(row));
					button.SetLabelFontFamily(FwUiFont.UiElementFamily(Model.UiElementFontFamily));
					if (Model.UiElementFontSize > 0)
						button.SetLabelFontSize(Model.UiElementFontSize);
					button.Click += (s, e) => ToggleSection(field, button);
					shown.Header = button;
					header = button;
					// Chrome, not a field, same reasoning as the field-menu kebab (LT-22688).
					Avalonia.Input.KeyboardNavigation.SetIsTabStop(button, false);
				}
				else
				{
					var label = DetailSectionHeader.CreateLabel(headerLabel);
					label.FontFamily = FwUiFont.UiElementFamily(Model.UiElementFontFamily);
					if (Model.UiElementFontSize > 0)
						label.FontSize = Model.UiElementFontSize;
					// A null background only hit-tests the glyphs; the whole header area must
					// take the right-click.
					label.Background = FwAvaloniaDensity.TransparentBrush;
					AutomationProperties.SetName(label, field.Label ?? string.Empty);
					header = label;
				}

				header.Margin = new Thickness(indent.Left, 0, 0, FwAvaloniaDensity.FieldSpacing);
				AutomationProperties.SetAutomationId(header, automationId);

				// A header with hotlinks offers its commands as links at the right of its own
				// line while its section is the one being worked in.
				var headerLine = header;
				if (_hotlinkItems != null && !string.IsNullOrEmpty(field.HotlinksId))
				{
					shown.Hotlinks = new DetailHotlinkStrip(automationId);
					headerLine = new DetailHeaderLine(header, shown.Hotlinks);
				}

				// The header answers right-click with its slice menu; the hover
				// "..." field-menu button (in a thin gutter to the left of the header)
				// opens the section menu/hotlinks.
				var headerCell = WrapWithFieldMenu(headerLine, field, automationId, out var headerKebab);
				_rowFocusTargets[automationId] = (header, headerKebab);

				// Top-level sections get the heavy rule unless the layout gives them normal
				// weight.
				Control headerControl;
				if (field.Indent == 0 && row > 0 && !field.IsNormalWeight)
				{
					var withRule = new StackPanel();
					withRule.Children.Add(new Border
					{
						Height = FwAvaloniaDensity.SectionRuleHeight,
						Background = FwAvaloniaDensity.SectionRuleBrush,
						Margin = FwAvaloniaDensity.SectionRuleMargin
					});
					withRule.Children.Add(headerCell);
					headerControl = withRule;
				}
				else
				{
					headerControl = headerCell;
				}

				if (headerKebab != null)
					HoverReveal.Attach(new[] { headerCell }, new[] { headerKebab });
				ApplyRowTabIndex(headerControl, row);
				return new FieldContent { Content = headerControl, Label = null };
			}

			// Labels wrap and are capped to the label column so a long label never paints over
			// the value.
			var labelGutter = _menuRequested != null ? FieldMenuGutterWidth : 0;
			var labelReserved = indent.Left + 6 + labelGutter;
			var labelMaxWidth = Math.Max(0, _labelColumnWidth - labelReserved);
			var labelBlock = new TextBlock
			{
				Text = field.Label ?? field.Field ?? string.Empty,
				Margin = new Thickness(indent.Left, FwAvaloniaDensity.DetailEditorPadding.Top, 6, FwAvaloniaDensity.FieldSpacing),
				VerticalAlignment = VerticalAlignment.Top,
				TextAlignment = TextAlignment.Left, // legacy labels are left-aligned in the label panel
				// WrapWithOverflow (not Wrap) so a long word never breaks mid-word at this column
				// width.
				TextWrapping = TextWrapping.WrapWithOverflow,
				MaxWidth = labelMaxWidth,
				Foreground = FwAvaloniaDensity.LabelBrush,
				FontSize = FwAvaloniaDensity.LabelFontSize,
				// Ursa's FormItem template binds the label's weight to a bold DynamicResource;
				// this
				// local value wins for our own TextBlock and keeps labels regular, like legacy.
				FontWeight = FontWeight.Normal,
				// A null background only hit-tests the glyphs; the whole label area must
				// take the right-click for the slice menu.
				Background = FwAvaloniaDensity.TransparentBrush
			};
			shown.Label = labelBlock;
			shown.LabelReserved = labelReserved;
			AutomationProperties.SetAutomationId(labelBlock, automationId + ".Label");
			AutomationProperties.SetName(labelBlock, field.Label ?? field.Field ?? string.Empty);
			ToolTip.SetTip(labelBlock, field.Label ?? field.Field); // the label text is its own tip
			var editor = CreateEditor(field, automationId);
			ApplyValueFontSize(editor);
			if (editor is IDisposable disposable)
				shown.Editor = disposable;
			editor.Margin = new Thickness(0, 0, 0, FwAvaloniaDensity.FieldSpacing);

			// Every reachable control in a row shares its TabIndex, so Avalonia visits them in
			// visual order (editor first, then any affordance below) before moving to the next
			// row (LT-22688).
			ApplyRowTabIndex(editor, row);
			if (editor is FwReferenceVectorField vector)
			{
				shown.Vector = vector;
				vector.SelectionChanged += OnVectorSelectionChanged;
			}

			// The field's slice menu opens from the label cell's right-click or the
			// gutter "..." button; the editor's current item rides each request it raises.
			var labelCell = WrapWithFieldMenu(labelBlock, field, automationId, out var labelKebab,
				editor as IDetailItemSelection, editor);
			_rowFocusTargets[automationId] = (editor, labelKebab);

			// Hover-reveal: the WHOLE row (label cell + editor) is the hover/focus
			// surface for the field-options "..." and any editor affordance (chooser
			// gear, vector bars/launcher); both reveal together.
			var hoverSources = new Control[] { labelCell, editor };
			if (labelKebab != null)
				HoverReveal.Attach(hoverSources, new[] { labelKebab });
			if (editor is IHoverAffordanceProvider provider && provider.HoverAffordances.Count > 0)
			{
				HoverReveal.Attach(hoverSources, provider.HoverAffordances);
				// Sequences a row's own affordances (the chooser's configure gear, a
				// reference vector's add/gear buttons) right after its editor (LT-22688).
				foreach (var affordance in provider.HoverAffordances)
					Avalonia.Input.KeyboardNavigation.SetTabIndex(affordance, row);
			}

			return new FieldContent { Content = editor, Label = labelCell };
		}

		// One current item per view: selecting in one vector row clears every other row's, so
		// the item-relative commands always have a single target.
		private void OnVectorSelectionChanged(object sender, EventArgs e)
		{
			if (!(sender is FwReferenceVectorField source))
				return;
			if (source.SelectedItemIndex < 0)
			{
				if (ReferenceEquals(SelectedVector, source))
					SelectedVector = null;
				return;
			}
			var previous = SelectedVector;
			SelectedVector = source;
			if (previous != null && !ReferenceEquals(previous, source))
				previous.ClearSelection();
		}

		// The width of the left gutter holding the per-row field-options "..." button.
		// Reserved on every row (when a host bridge is present) so labels align whether
		// or not a row has a menu.
		private const double FieldMenuGutterWidth = 18;

		// The label cell answers context-menu requests with the row's slice menu; the
		// kebab opens its own menu or hotlinks. With no host bridge, content is unwrapped.
		private Control WrapWithFieldMenu(Control inner, DetailField field, string automationId,
			out Control kebab, IDetailItemSelection selection = null, Control editor = null)
		{
			kebab = null;
			if (_menuRequested == null)
				return inner;

			// Both the gutter rail and the wrapper carry a transparent background so the WHOLE column-0
			// cell (the empty gutter included) is one continuous hit-test/hover surface. Without it the
			// gutter is a dead zone: moving the pointer from the label toward the icon drops out of the
			// hover sources, the reveal collapses, and the icon is never clickable (the reported bug).
			var rail = new Border
			{
				Width = FieldMenuGutterWidth,
				VerticalAlignment = VerticalAlignment.Top,
				Background = FwAvaloniaDensity.TransparentBrush
			};
			var hasMenu = !string.IsNullOrEmpty(field.MenuId);
			var hasHotlinks = !string.IsNullOrEmpty(field.HotlinksId);
			if (hasMenu || hasHotlinks)
			{
				var button = DetailChrome.CreateKebabButton();
				// Mouse/right-click reachable only; never its own Tab stop (LT-22688).
				Avalonia.Input.KeyboardNavigation.SetIsTabStop(button, false);
				AutomationProperties.SetAutomationId(button, automationId + ".FieldMenu");
				AutomationProperties.SetName(button, FwAvaloniaStrings.FieldOptionsMenu);
				ToolTip.SetTip(button, FwAvaloniaStrings.FieldOptionsMenu);
				var kind = hasMenu ? DetailMenuKind.SliceMenu : DetailMenuKind.Hotlinks;
				// Click fires for keyboard activation (Enter/Space) once Tab focus reveals the
				// button; a pointer click is answered by the rail handlers below instead.
				button.Click += (s, e) =>
				{
					// No pointer position is available here, so the menu drops from the
					// icon rather than from wherever the mouse sits.
					_menuRequested(DetailMenuRequest.FromAnchor(button, field, kind, selection));
				};
				// The press is swallowed before the button can take focus from the row's
				// editor (as under SliceTreeNode's icon); the release raises the menu.
				var pressedOnButton = false;
				rail.AddHandler(Avalonia.Input.InputElement.PointerPressedEvent, (s, e) =>
				{
					if (!IsOn(button, e.Source) || !e.GetCurrentPoint(button).Properties.IsLeftButtonPressed)
						return;
					pressedOnButton = true;
					e.Handled = true;
					TakeRowFocus(rail, editor, button);
				}, Avalonia.Interactivity.RoutingStrategies.Tunnel);
				rail.AddHandler(Avalonia.Input.InputElement.PointerReleasedEvent, (s, e) =>
				{
					if (!pressedOnButton)
						return;
					pressedOnButton = false;
					e.Handled = true;
					_menuRequested(DetailMenuRequest.FromAnchor(button, field, kind, selection));
				}, Avalonia.Interactivity.RoutingStrategies.Tunnel);
				// A press whose release never arrives (capture lost mid-press) opens nothing.
				rail.AddHandler(Avalonia.Input.InputElement.PointerCaptureLostEvent,
					(s, e) => pressedOnButton = false, Avalonia.Interactivity.RoutingStrategies.Tunnel);
				rail.Child = button;
				kebab = button;
			}

			var wrapper = new DockPanel { Background = FwAvaloniaDensity.TransparentBrush };
			DockPanel.SetDock(rail, Dock.Left);
			wrapper.Children.Add(rail);
			wrapper.Children.Add(inner); // fills the width remaining after the gutter
			WireLabelContextMenu(wrapper, field, selection, editor, kebab);
			return wrapper;
		}

		// Whether an event source is the control or something drawn inside it.
		private static bool IsOn(Control control, object source)
			=> source is Visual visual
				&& (ReferenceEquals(visual, control)
					|| Avalonia.VisualTree.VisualExtensions.IsVisualAncestorOf(control, visual));

		// A label gesture focuses its row (Slice.TakeFocus), so the menu closes back onto it;
		// a vector row takes it on its button, since focusing an item would make it current.
		private static void TakeRowFocus(Control cell, Control editor, Control kebab)
		{
			if (editor == null)
				return;
			var focused = TopLevel.GetTopLevel(cell)?.FocusManager?.GetFocusedElement();
			if (IsOn(cell, focused) || IsOn(editor, focused))
				return;
			FocusTargetOf(editor, kebab)?.Focus();
		}

		// The control a row's gesture focuses: a vector row its button (focusing an item would
		// make it current), else the editor or its first focusable part; null when none.
		private static Control FocusTargetOf(Control editor, Control kebab)
		{
			if (editor == null)
				return null;
			if (editor is IDetailItemSelection)
				return kebab;
			if (editor.Focusable)
				return editor;
			return Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(editor).OfType<Control>()
				.FirstOrDefault(c => c.Focusable && c.IsEffectivelyEnabled && c.IsEffectivelyVisible);
		}

		/// <summary>
		/// Wires up the Label context menu for a slice; the request carries the row editor's
		/// current item when it keeps one, and the row takes focus first.
		/// </summary>
		private void WireLabelContextMenu(Control cell, DetailField field,
			IDetailItemSelection selection, Control editor, Control kebab)
		{
			cell.AddHandler(Control.ContextRequestedEvent, (s, e) =>
			{
				TakeRowFocus(cell, editor, kebab);
				_menuRequested(DetailMenuRequest.FromContextRequested(cell, e, field,
					DetailMenuKind.SliceMenu, selection));
				e.Handled = true;
			}, Avalonia.Interactivity.RoutingStrategies.Bubble);
		}

		// Shows the editor's data at the model's value size, the Normal style's, in place of the
		// surface font (LT-22811).
		private void ApplyValueFontSize(Control editor)
			=> FwSurfaceStyles.ApplyValueFontSize(editor, Model.ValueFontSize);

		// The field->control dispatch is shared with the browse in-cell editor through
		// SliceFactory. The detail pane passes its full callback set (per-WS keyboard, slice
		// menu, link, clipboard) and routes reference-vector gesture completion to its validation-gated
		// OnSave (the autosave). New DetailFieldKinds are added once, in the factory.
		private Control CreateEditor(DetailField field, string automationId)
			=> SliceFactory.Build(field, automationId, new SliceFactoryContext(
				editContext: _editContext,
				writingSystemFocused: _writingSystemFocused,
				menuRequested: _menuRequested,
				linkRequested: _linkRequested,
				clipboard: _clipboard,
				save: _editContext == null ? (Action)null : OnSave,
				// Legacy labels each alternative of a MultiStringSlice and leaves a StringSlice's
				// single value unlabelled, so the gutter follows the row's own kind.
				showWritingSystemAbbreviation: field.IsMultiStringRow,
				wsAbbrevColumnWidth: _wsAbbrevColumnWidth,
				cancel: _editContext == null ? (Action)null : OnCancel,
				textSelectionChanged: snapshot => TextSelectionChanged?.Invoke(snapshot)));
	}
}
