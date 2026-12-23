﻿// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using SIL.FieldWorks.Common.FwAvalonia;
using SIL.FieldWorks.Common.FwAvalonia.Seams;
using SIL.FieldWorks.Common.FwAvalonia.ViewDefinition;

namespace SIL.FieldWorks.Common.FwAvalonia.Detail
{
	/// <summary>
	/// FieldWorks-owned multi-writing-system text field over an IR-projected detail field
	/// (tasks 6.1/6.2): one compact row per writing-system alternative -- abbreviation gutter
	/// plus a
	/// text editor carrying the project WS font, right-to-left flow direction for RTL scripts, and
	/// per-WS keyboard activation on focus through the supplied callback (the same behavior legacy
	/// slices get from <c>EditingHelper.SetKeyboardForWs</c>). Write-through staging goes to the
	/// edit context when one is supplied; otherwise the field is read-only display.
	/// Multi-run/styled content IS editable here as plain-text-over-preserved-runs: the original
	/// TsString runs are projected into <see cref="DetailRichTextValue"/>, a keystroke replays the
	/// untouched runs around the edit, and the edit context rebuilds the TsString. A value is
	/// held
	/// read-only ONLY when that replay would corrupt it -- an embedded object the runs cannot
	/// rebuild,
	/// or a run carrying a TsString property the model does not round-trip
	/// (<see cref="DetailRichTextValue.CanEditRichText"/>); such a value shows the explanatory tooltip
	/// and stays full-fidelity in the classic view.
	/// Menus: a row whose layout binds a slice menu (`menu=`, e.g. the Lexeme Form's
	/// mnuDataTree-LexemeForm with Swap/Convert commands) surfaces it from the label cell: its
	/// right-click and its "..." field-options button. A row binding an in-string menu
	/// (`contextMenu=`) surfaces THAT one here, from the value box. Text rows draw
	/// NO gear; the gear is reserved for the "configure the supporting list" jump on
	/// chooser/vector rows and never opens a menu.
	/// Rich-text operations (character style, per-run writing-system retag, insert/edit external link,
	/// delete embedded object) are NOT always-visible inline controls: like the legacy detail slice, which
	/// shows only the abbreviation + value with such operations reached off-row, they are offered as items
	/// on the value box's right-click menu. A row with a bridged xCore ContextMenuId keeps that host menu as
	/// its single right-click menu (it owns the field commands and Avalonia items cannot merge into it),
	/// so the rich-text items are added only on rows WITHOUT a bridge. The abbreviation sits in its own
	/// fixed-width gutter so a bold value can never crowd or overlap it.
	/// </summary>
	public sealed class FwMultiWsTextField : StackPanel, IHoverAffordanceProvider, IDisposable
	{
		// Teardown registered as each handler/subscription is wired, so a recycled or
		// active-cell-deactivated field can detach EVERY handler (several capture closures over box,
		// currentRich, clipboard) and release its flyouts -- preventing the handler-closure leak
		// on the
		// editor path when VirtualizingStackPanel discards the container.
		private readonly CompositeDisposable _teardown = new CompositeDisposable();
		private readonly DetailValueStopGroup _valueStops = new DetailValueStopGroup();
		private bool _disposed;

		public FwMultiWsTextField(
			DetailField field,
			string automationId,
			IDetailEditContext editContext,
			Action<string> writingSystemFocused,
			Action<DetailMenuRequest> menuRequested = null,
			IFwClipboard clipboard = null,
			bool showWritingSystemAbbreviation = true,
			Action save = null,
			double? wsAbbrevColumnWidth = null,
			bool isDetailRow = false)
		{
			// Outside a detail row the field keeps roomier spacing.
			Spacing = isDetailRow ? FwAvaloniaDensity.FieldSpacing : FwAvaloniaDensity.RowSpacing;
			var padding = isDetailRow ? FwAvaloniaDensity.DetailEditorPadding : FwAvaloniaDensity.EditorPadding;
			AutomationProperties.SetAutomationId(this, automationId);
			AutomationProperties.SetName(this, field.Label ?? field.Field ?? automationId);
			var resolvedWsAbbrevColumnWidth = wsAbbrevColumnWidth ?? FwAvaloniaDensity.WsAbbrevWidth;

			_teardown.Add(_valueStops);
			foreach (var value in field.Values)
				AddValueRow(field, automationId, editContext, writingSystemFocused,
					menuRequested, clipboard, showWritingSystemAbbreviation, value, resolvedWsAbbrevColumnWidth, padding);
			// One Tab stop for the field; arrows move between its writing systems (LT-22688).
			_valueStops.ApplyTabStops();
		}

		// The widest abbreviation among the rows that DRAW a gutter, clamped to
		// [WsAbbrevWidth, WsAbbrevMaxWidth]. One width keeps the value column aligned;
		// a single-string row draws none, so it has no say.
		public static double ComputeWsAbbrevColumnWidth(DetailModel model)
		{
			if (model == null)
				return FwAvaloniaDensity.WsAbbrevWidth;

			var typeface = new Typeface(FwUiFont.UiFontFamily);
			double widest = 0;
			foreach (var abbrev in model.Fields.Where(f => f.IsMultiStringRow)
				.SelectMany(f => f.Values).Select(v => v.WsAbbrev)
				.Where(a => !string.IsNullOrEmpty(a)).Distinct())
			{
				var formatted = new FormattedText(abbrev, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
					typeface, FwAvaloniaDensity.WsAbbrevFontSize, FwAvaloniaDensity.PickerForegroundBrush);
				widest = Math.Max(widest, formatted.Width);
			}
			var needed = widest + FwAvaloniaDensity.WsAbbrevGutter;
			return Math.Max(FwAvaloniaDensity.WsAbbrevWidth, Math.Min(needed, FwAvaloniaDensity.WsAbbrevMaxWidth));
		}

		// Builds one writing-system row: the abbreviation gutter, the value editor (with its rich-text
		// editing/clipboard/menu wiring when the field is editable), and the two-column row layout. One
		// call per WS alternative; the shared per-row editor state (currentRich/lastStaged) lives here so
		// the value box's handlers and its context-menu Copy see the same mutations.
		private void AddValueRow(DetailField field, string automationId,
			IDetailEditContext editContext, Action<string> writingSystemFocused,
			Action<DetailMenuRequest> menuRequested, IFwClipboard clipboard,
			bool showWritingSystemAbbreviation, DetailWsValue value, double wsAbbrevColumnWidth,
			Thickness padding)
		{
				var currentRich = value.RichText;
				var abbrev = CreateWsAbbrev(value.WsAbbrev, wsAbbrevColumnWidth, padding.Top);

				// Values render flat with no box/fill, and go read-only with a tooltip
				// -- instead of corrupting on the first keystroke -- when a run carries
				// an ORC or non-round-trippable TsString property, or is audio.
				var valueIsReadOnly = editContext == null || !field.IsEditable || !value.CanEditRichText
					|| value.IsAudio;
				var box = CreateValueBox(field, value, valueIsReadOnly, padding);
				var valueStop = _valueStops.Add(box);

				WireGhostPrompt(box, field);

				var hasBridge = WireBridgeContextMenu(box, field, menuRequested);
				// Both edits AND the per-row automation id (which DetailFocusMemory keys focus
				// restore on) address the writing system by its unique IETF tag (WsTag): the
				// abbreviation is user-editable and can collide across writing systems. Tag-less
				// rows (tests/fakes using aliases like "vern") keep the abbreviation fallback.
				var wsKey = string.IsNullOrEmpty(value.WsTag) ? value.WsAbbrev : value.WsTag;
				AutomationProperties.SetAutomationId(box, automationId + "." + wsKey);
				AutomationProperties.SetName(box, (field.Label ?? automationId) + " " + value.WsAbbrev);

				// The rich-text operations for THIS writing-system row, each built as a right-click
				// CONTEXT-MENU item (not an always-visible inline control), gated on editable + non-lossy plus
				// per-op availability. Captured here so the local context menu can collect them after the
				// editable wiring below populates them. Character style (has available styles), per-run
				// writing-system retag (has available writing systems), external-link insert/edit and generic
				// ORC-delete (any editable non-lossy row).
				MenuItem styleMenuItem = null;
				MenuItem wsMenuItem = null;
				MenuItem linkMenuItem = null;
				MenuItem orcDeleteMenuItem = null;

				if (editContext != null && field.IsEditable && value.CanEditRichText)
				{
					int? selectionAnchor = null;
					EventHandler<KeyEventArgs> navKeyDown = (s, e) =>
					{
						_valueStops.OnKeyDown(valueStop, e);
						if (e.Handled)
							return;
						if ((e.KeyModifiers & KeyModifiers.Control) != 0)
							return;

						if (e.Key != Key.Left && e.Key != Key.Right)
						{
							if ((e.KeyModifiers & KeyModifiers.Shift) == 0)
								selectionAnchor = null;
							return;
						}

						var physicalLeft = e.Key == Key.Left;
						var hasShift = (e.KeyModifiers & KeyModifiers.Shift) != 0;
						var text = box.Text ?? string.Empty;
						var runs = currentRich?.Runs;

						if (!hasShift && box.SelectionStart != box.SelectionEnd)
						{
							var collapse = DetailBidirectionalTextNavigation.CollapseSelectionEdge(text, runs,
								box.SelectionStart, box.SelectionEnd, physicalLeft, value.RightToLeft);
							box.CaretIndex = collapse;
							box.SelectionStart = collapse;
							box.SelectionEnd = collapse;
							selectionAnchor = null;
							e.Handled = true;
							return;
						}

						var currentCaret = box.SelectionStart == box.SelectionEnd
							? box.CaretIndex
							: box.SelectionEnd;
						var nextCaret = DetailBidirectionalTextNavigation.MoveCaret(text, runs,
							currentCaret, physicalLeft, value.RightToLeft);

						if (hasShift)
						{
							if (!selectionAnchor.HasValue)
								selectionAnchor = box.SelectionStart == box.SelectionEnd
									? currentCaret
									: box.SelectionStart;

							// The moving edge (nextCaret) already lands on a whole
							// grapheme-cluster boundary
							// (MoveCaret steps by clusters) and the anchor is a cluster-aligned
							// caret/selection
							// edge, so the span [anchor..nextCaret] never splits a cluster. Set the caret FIRST:
							// Avalonia's CaretIndex setter clears the selection, so assigning SelectionStart/
							// SelectionEnd AFTER leaves the caret on the moving edge without
							// re-collapsing -- the
							// original order (selection then CaretIndex) collapsed the span to an empty caret,
							// which is why Shift+Arrow moved the caret with nothing selected.
							box.CaretIndex = nextCaret;
							box.SelectionStart = selectionAnchor.Value;
							box.SelectionEnd = nextCaret;
						}
						else
						{
							selectionAnchor = null;
							box.CaretIndex = nextCaret;
							box.SelectionStart = nextCaret;
							box.SelectionEnd = nextCaret;
						}

						e.Handled = true;
					};
					box.AddHandler(InputElement.KeyDownEvent, navKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
					_teardown.Add(() => box.RemoveHandler(InputElement.KeyDownEvent, navKeyDown));

					EventHandler<PointerReleasedEventArgs> pointerReleased = (s, e) =>
					{
						var text = box.Text ?? string.Empty;
						if (box.SelectionStart == box.SelectionEnd)
						{
							var normalizedCaret = DetailBidirectionalTextNavigation.NormalizeHitTestCaretIndex(text,
								box.CaretIndex);
							if (normalizedCaret != box.CaretIndex)
								box.CaretIndex = normalizedCaret;
							return;
						}

						var normalized = DetailBidirectionalTextNavigation.NormalizeSelectionToClusters(text,
							box.SelectionStart, box.SelectionEnd);
						if (normalized.Start == box.SelectionStart && normalized.End == box.SelectionEnd)
							return;

						box.SelectionStart = normalized.Start;
						box.SelectionEnd = normalized.End;
					};
					box.AddHandler(InputElement.PointerReleasedEvent, pointerReleased, Avalonia.Interactivity.RoutingStrategies.Bubble);
					_teardown.Add(() => box.RemoveHandler(InputElement.PointerReleasedEvent, pointerReleased));

					// TextChanged also fires when the template first applies the initial value, so a
					// last-staged guard keeps construction and no-op events from staging. The guard
					// only advances on a SUCCESSFUL stage: a failed TrySetText leaves lastStaged at
					// the last text the domain actually received, so further edits (including retyping
					// the same text) re-attempt instead of being suppressed forever.
					var lastStaged = value.Value ?? string.Empty;
					DetailRichTextValue pendingRichOverride = null;
					EventHandler<TextChangedEventArgs> textChanged = (s, e) =>
					{
						var text = box.Text ?? string.Empty;
						if (text == lastStaged)
							return;
						if (currentRich != null && currentRich.RequiresRichEditor)
						{
							var updatedRich = pendingRichOverride
								?? DetailRichTextEditAlgorithms.ApplyPlainTextEdit(currentRich, text);
							pendingRichOverride = null;
							if (editContext.TrySetRichText(field, wsKey, updatedRich))
							{
								lastStaged = text;
								currentRich = updatedRich;
							}
							return;
						}

						if (editContext.TrySetText(field, wsKey, text))
							lastStaged = text;
					};
					box.TextChanged += textChanged;
					_teardown.Add(() => box.TextChanged -= textChanged);

					// Character formatting over a selection: Ctrl+B/I/U toggle bold, italic,
					// and underline on the TextBox's current selection. Keyboard shortcuts
					// rather than a floating toolbar: they match the legacy Views editor
					// (FwEditingHelper's Ctrl+B/I/U), need no decorations in the dense detail
					// rows, and act on the same SelectionStart..SelectionEnd the bidi and
					// clipboard handlers already use. An edit is staged only for a non-empty
					// selection -- a collapsed caret does nothing, since there is no pending
					// format for the next insert -- and only for an editable, non-lossy
					// value (value.CanEditRichText).
					EventHandler<KeyEventArgs> formatKeyDown = (s, e) =>
					{
						if ((e.KeyModifiers & KeyModifiers.Control) == 0)
							return;

						DetailRunFormat which;
						switch (e.Key)
						{
							case Key.B: which = DetailRunFormat.Bold; break;
							case Key.I: which = DetailRunFormat.Italic; break;
							case Key.U: which = DetailRunFormat.Underline; break;
							default: return;
						}

						var selectionStart = Math.Min(box.SelectionStart, box.SelectionEnd);
						var selectionEnd = Math.Max(box.SelectionStart, box.SelectionEnd);
						if (selectionStart == selectionEnd)
						{
							// Collapsed caret: no span to format. Swallow so Ctrl+B/I/U never inserts a
							// control char into the value, but stage nothing.
							e.Handled = true;
							return;
						}

						// A row may carry only plain text (no projected rich value yet); synthesize a
						// single-run rich projection so the first formatting gesture has runs to split.
						var richSource = currentRich
							?? DetailRichTextEditAlgorithms.FromRuns(box.Text ?? string.Empty,
								new[] { new DetailTextRun(box.Text ?? string.Empty, value.WsTag) });

						// Toggle: if the entire selection already carries the attribute, turn it off.
						var turnOn = !DetailRichTextEditAlgorithms.SpanFullyHasFormat(
							richSource, selectionStart, selectionEnd, which);
						var formatted = DetailRichTextEditAlgorithms.ApplySpanFormatting(
							richSource, selectionStart, selectionEnd, which, turnOn);

						if (!ReferenceEquals(formatted, richSource)
							&& editContext.TrySetRichText(field, wsKey, formatted))
						{
							currentRich = formatted;
							lastStaged = box.Text ?? string.Empty;
						}

						e.Handled = true;
					};
					box.AddHandler(InputElement.KeyDownEvent, formatKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
					_teardown.Add(() => box.RemoveHandler(InputElement.KeyDownEvent, formatKeyDown));

					// Committing routes through ApplySpanNamedStyle + TrySetRichText -- the same
					// rich-text seam Ctrl+B/I/U uses -- and is only built off a bridged row when
					// the field actually has available styles.
					if (!hasBridge && field.AvailableNamedStyles != null && field.AvailableNamedStyles.Count > 0)
					{
						// The picker's option set: a clear-style entry (empty key) plus one option per
						// available character style (the style name is both key and display name).
						var styleOptions = new List<DetailChoiceOption>
						{
							new DetailChoiceOption(string.Empty, FwAvaloniaStrings.DefaultCharacterStyle)
						};
						foreach (var styleName in field.AvailableNamedStyles)
						{
							if (!string.IsNullOrEmpty(styleName))
								styleOptions.Add(new DetailChoiceOption(styleName, styleName));
						}

						var styleItem = new MenuItem { Header = FwAvaloniaStrings.CharacterStyle };
						var styleAutomationId = automationId + "." + wsKey + ".Style";
						AutomationProperties.SetAutomationId(styleItem, styleAutomationId);
						AutomationProperties.SetName(styleItem, FwAvaloniaStrings.CharacterStyle);

						var stylePicker = new FwOptionChooser(styleOptions, null, styleAutomationId);
						var styleFlyout = FwOptionChooser.CreateOptionFlyout(stylePicker,
							PlacementMode.BottomEdgeAlignedLeft);
						// The picker flyout the item opens, surfaced for automation/discovery.
						styleItem.Tag = styleFlyout;

						// The selection the gesture acts on, snapshotted when the picker opens (the click
						// moves focus off the TextBox; capturing here keeps the span the user had selected).
						var styleSpanStart = 0;
						var styleSpanEnd = 0;

						Action<DetailChoiceOption> styleCommitted = option =>
						{
							styleFlyout.Hide();

							// Prefer the snapshot taken when the picker opened; fall back to the live
							// selection (e.g. a test that sets the selection then calls ShowAt directly).
							var selectionStart = styleSpanStart;
							var selectionEnd = styleSpanEnd;
							if (selectionStart == selectionEnd)
							{
								selectionStart = Math.Min(box.SelectionStart, box.SelectionEnd);
								selectionEnd = Math.Max(box.SelectionStart, box.SelectionEnd);
							}

							if (selectionStart == selectionEnd)
								return; // no span: nothing to (re)style (no pending caret style)

							// A row may still carry only plain text (no projected rich value yet);
							// synthesize a single-run projection so the first style gesture has runs.
							var richSource = currentRich
								?? DetailRichTextEditAlgorithms.FromRuns(box.Text ?? string.Empty,
									new[] { new DetailTextRun(box.Text ?? string.Empty, value.WsTag) });

							// The clear-style entry carries an empty key -> null clears the named style.
							var styleName = string.IsNullOrEmpty(option?.Key) ? null : option.Key;
							var restyled = DetailRichTextEditAlgorithms.ApplySpanNamedStyle(
								richSource, selectionStart, selectionEnd, styleName);

							if (!ReferenceEquals(restyled, richSource)
								&& editContext.TrySetRichText(field, wsKey, restyled))
							{
								currentRich = restyled;
								lastStaged = box.Text ?? string.Empty;
							}
						};
						stylePicker.OptionCommitted += styleCommitted;
						EventHandler styleDismissed = (s2, e2) => styleFlyout.Hide();
						stylePicker.Dismissed += styleDismissed;

						// Choosing the menu item snapshots the selection (the menu closes and moves focus off
						// the TextBox, but SelectionStart..SelectionEnd persist), pre-selects the picker row
						// matching the selection's current common style (mixed/none -> the Default entry leads),
						// then opens the picker flyout anchored at the value box.
						EventHandler<Avalonia.Interactivity.RoutedEventArgs> styleClicked = (s2, e2) =>
						{
							styleSpanStart = Math.Min(box.SelectionStart, box.SelectionEnd);
							styleSpanEnd = Math.Max(box.SelectionStart, box.SelectionEnd);
							var current = currentRich == null
								? null
								: DetailRichTextEditAlgorithms.SpanNamedStyle(currentRich, styleSpanStart, styleSpanEnd);
							var index = string.IsNullOrEmpty(current)
								? 0
								: styleOptions.FindIndex(o => string.Equals(o.Key, current, StringComparison.Ordinal));
							stylePicker.OptionsList.SelectedIndex = index < 0 ? 0 : index;
							styleFlyout.ShowAt(box);
						};
						styleItem.Click += styleClicked;
						styleMenuItem = styleItem;
						_teardown.Add(() =>
						{
							stylePicker.OptionCommitted -= styleCommitted;
							stylePicker.Dismissed -= styleDismissed;
							styleItem.Click -= styleClicked;
							styleItem.Tag = null;
						});
					}

					// Retag the WRITING SYSTEM of a selection. The affordance is a small "Writing
					// System" button opening the shared FwOptionChooser (single-select) seeded with the
					// project's available writing systems (tag = key, display name = caption). It acts on the
					// TextBox's current SelectionStart..SelectionEnd; committing calls RetagSpanWritingSystem
					// and stages through TrySetRichText -- the same rich-text seam Ctrl+B/I/U and
					// the style
					// picker use. Built only when the field carries available writing systems; the whole block
					// is already gated on the editable, non-lossy value. There is no "clear" entry: a run must
					// always carry a writing system, so the picker offers only real project writing systems.
					if (!hasBridge && field.AvailableWritingSystems != null && field.AvailableWritingSystems.Count > 0)
					{
						var wsOptions = new List<DetailChoiceOption>();
						foreach (var wsOption in field.AvailableWritingSystems)
						{
							if (wsOption != null && !string.IsNullOrEmpty(wsOption.Tag))
								wsOptions.Add(new DetailChoiceOption(wsOption.Tag,
									string.IsNullOrEmpty(wsOption.DisplayName) ? wsOption.Tag : wsOption.DisplayName));
						}

						if (wsOptions.Count > 0)
						{
							var wsItem = new MenuItem { Header = FwAvaloniaStrings.WritingSystem };
							var wsAutomationId = automationId + "." + wsKey + ".WritingSystem";
							AutomationProperties.SetAutomationId(wsItem, wsAutomationId);
							AutomationProperties.SetName(wsItem, FwAvaloniaStrings.WritingSystem);

							var wsPicker = new FwOptionChooser(wsOptions, null, wsAutomationId);
							var wsFlyout = FwOptionChooser.CreateOptionFlyout(wsPicker,
								PlacementMode.BottomEdgeAlignedLeft);
							// The picker flyout the item opens, surfaced for automation/discovery.
							wsItem.Tag = wsFlyout;

							// The selection the gesture acts on, snapshotted when the picker opens (the click
							// moves focus off the TextBox; capturing here keeps the span the user had selected).
							var wsSpanStart = 0;
							var wsSpanEnd = 0;

							Action<DetailChoiceOption> wsCommitted = option =>
							{
								wsFlyout.Hide();

								var selectionStart = wsSpanStart;
								var selectionEnd = wsSpanEnd;
								if (selectionStart == selectionEnd)
								{
									selectionStart = Math.Min(box.SelectionStart, box.SelectionEnd);
									selectionEnd = Math.Max(box.SelectionStart, box.SelectionEnd);
								}

								if (selectionStart == selectionEnd)
									return; // no span: nothing to retag (no pending caret ws)
								if (string.IsNullOrEmpty(option?.Key))
									return; // a run must always carry a writing system

								// A row may still carry only plain text (no projected rich value yet);
								// synthesize a single-run projection so the first retag gesture has runs.
								var richSource = currentRich
									?? DetailRichTextEditAlgorithms.FromRuns(box.Text ?? string.Empty,
										new[] { new DetailTextRun(box.Text ?? string.Empty, value.WsTag) });

								var retagged = DetailRichTextEditAlgorithms.RetagSpanWritingSystem(
									richSource, selectionStart, selectionEnd, option.Key);

								if (!ReferenceEquals(retagged, richSource)
									&& editContext.TrySetRichText(field, wsKey, retagged))
								{
									currentRich = retagged;
									lastStaged = box.Text ?? string.Empty;
								}
							};
							wsPicker.OptionCommitted += wsCommitted;
							EventHandler wsDismissed = (s2, e2) => wsFlyout.Hide();
							wsPicker.Dismissed += wsDismissed;

							// Like the style item: snapshot the selection, pre-select the picker row matching the
							// selection's current common writing system (mixed -> the first entry leads), then
							// open the picker flyout anchored at the value box.
							EventHandler<Avalonia.Interactivity.RoutedEventArgs> wsClicked = (s2, e2) =>
							{
								wsSpanStart = Math.Min(box.SelectionStart, box.SelectionEnd);
								wsSpanEnd = Math.Max(box.SelectionStart, box.SelectionEnd);
								var current = currentRich == null
									? null
									: DetailRichTextEditAlgorithms.SpanWritingSystem(currentRich, wsSpanStart, wsSpanEnd);
								var index = string.IsNullOrEmpty(current)
									? -1
									: wsOptions.FindIndex(o => string.Equals(o.Key, current, StringComparison.Ordinal));
								wsPicker.OptionsList.SelectedIndex = index < 0 ? 0 : index;
								wsFlyout.ShowAt(box);
							};
							wsItem.Click += wsClicked;
							wsMenuItem = wsItem;
							_teardown.Add(() =>
							{
								wsPicker.OptionCommitted -= wsCommitted;
								wsPicker.Dismissed -= wsDismissed;
								wsItem.Click -= wsClicked;
								wsItem.Tag = null;
							});
						}
					}

						// External-link insert / edit prompt. A right-click menu item
						// "Insert/edit link..."
						// opens a flyout with a URL TextBox + Apply (the dialog-light prompt the decision calls
						// for). On open it snapshots the selection and, when that selection sits on an existing
						// link run, pre-fills the URL for editing. Apply over a real selection inserts/edits the
						// link through DetailRichTextEditAlgorithms and stages via TrySetRichText (the same seam
						// the style/ws pickers use). Built on every editable, non-lossy row that is not bridged
						// (link needs no host list).
						if (!hasBridge)
						{
							var urlBox = new TextBox
							{
								Watermark = FwAvaloniaStrings.LinkUrlPrompt,
								MinWidth = FwAvaloniaDensity.LinkUrlMinWidth,
								Padding = FwAvaloniaDensity.EditorPadding,
								MinHeight = 0
							};
							AutomationProperties.SetAutomationId(urlBox, automationId + "." + wsKey + ".Link.Url");
							AutomationProperties.SetName(urlBox, FwAvaloniaStrings.LinkUrlPrompt);
							var applyButton = new Button
							{
								Content = FwAvaloniaStrings.LinkApply,
								Padding = FwAvaloniaDensity.CompactButtonPadding,
								MinHeight = 0
							};
							AutomationProperties.SetAutomationId(applyButton, automationId + "." + wsKey + ".Link.Apply");
							AutomationProperties.SetName(applyButton, FwAvaloniaStrings.LinkApply);
							var linkPanel = new StackPanel
							{
								Orientation = Orientation.Horizontal,
								Spacing = FwAvaloniaDensity.LinkPromptGap,
								Children = { urlBox, applyButton }
							};
							var linkFlyout = new Flyout
							{
								Content = linkPanel,
								Placement = PlacementMode.BottomEdgeAlignedLeft
							};
							var linkItem = new MenuItem { Header = FwAvaloniaStrings.Link };
							AutomationProperties.SetAutomationId(linkItem, automationId + "." + wsKey + ".Link");
							AutomationProperties.SetName(linkItem, FwAvaloniaStrings.Link);
							// The link flyout the item opens, surfaced for automation/discovery.
							linkItem.Tag = linkFlyout;
							_teardown.Add(PopupReporting.Wire(linkFlyout));

							var linkSpanStart = 0;
							var linkSpanEnd = 0;
							EventHandler<Avalonia.Interactivity.RoutedEventArgs> linkOpened = (s2, e2) =>
							{
								linkSpanStart = Math.Min(box.SelectionStart, box.SelectionEnd);
								linkSpanEnd = Math.Max(box.SelectionStart, box.SelectionEnd);
								var existing = currentRich == null
									? -1
									: DetailRichTextEditAlgorithms.FirstOrcRunStart(currentRich, linkSpanStart, linkSpanEnd);
								urlBox.Text = string.Empty;
								if (existing >= 0 && currentRich != null)
								{
									var run = RunAt(currentRich, existing);
									if (run != null && run.OrcKind == DetailOrcKind.ExternalLink)
										urlBox.Text = run.HyperlinkUrl ?? string.Empty;
								}
								linkFlyout.ShowAt(box);
							};
							linkItem.Click += linkOpened;
							EventHandler<Avalonia.Interactivity.RoutedEventArgs> linkApply = (s2, e2) =>
							{
								linkFlyout.Hide();
								var url = urlBox.Text;
								if (string.IsNullOrEmpty(url))
									return; // a blank URL inserts/edits nothing

								var richSource = currentRich
									?? DetailRichTextEditAlgorithms.FromRuns(box.Text ?? string.Empty,
										new[] { new DetailTextRun(box.Text ?? string.Empty, value.WsTag) });

								var onLink = DetailRichTextEditAlgorithms.FirstOrcRunStart(richSource, linkSpanStart, linkSpanEnd);
								var run = onLink >= 0 ? RunAt(richSource, onLink) : null;
								DetailRichTextValue updated;
								if (run != null && run.OrcKind == DetailOrcKind.ExternalLink)
									updated = DetailRichTextEditAlgorithms.EditHyperlinkUrl(richSource, onLink, url);
								else
									updated = DetailRichTextEditAlgorithms.ApplyHyperlink(richSource, linkSpanStart, linkSpanEnd, url);

								if (!ReferenceEquals(updated, richSource)
									&& editContext.TrySetRichText(field, wsKey, updated))
								{
									currentRich = updated;
									lastStaged = box.Text ?? string.Empty;
								}
							};
							applyButton.Click += linkApply;
							linkMenuItem = linkItem;
							_teardown.Add(() =>
							{
								linkItem.Click -= linkOpened;
								applyButton.Click -= linkApply;
								linkItem.Tag = null;
							});
						}

						// Generic ORC delete. Removes the FIRST embedded object (ANY kind: link,
						// picture, footnote, other) overlapping the current selection. Picture/footnote
						// insert+edit are DEFERRED, but ANY ORC is deletable here so the new view is never
						// stuck with an object it cannot remove. A right-click menu item, off a bridged row.
						if (!hasBridge)
						{
							var deleteItem = new MenuItem { Header = FwAvaloniaStrings.DeleteEmbeddedObject };
							AutomationProperties.SetAutomationId(deleteItem, automationId + "." + wsKey + ".OrcDelete");
							AutomationProperties.SetName(deleteItem, FwAvaloniaStrings.DeleteEmbeddedObject);
							EventHandler<Avalonia.Interactivity.RoutedEventArgs> orcDelete = (s2, e2) =>
							{
								if (currentRich == null)
									return;
								var selStart = Math.Min(box.SelectionStart, box.SelectionEnd);
								var selEnd = Math.Max(box.SelectionStart, box.SelectionEnd);
								var orcStart = DetailRichTextEditAlgorithms.FirstOrcRunStart(currentRich, selStart, selEnd);
								if (orcStart < 0)
									return; // no ORC under the selection
								var updated = DetailRichTextEditAlgorithms.DeleteOrcRun(currentRich, orcStart);
								if (!ReferenceEquals(updated, currentRich)
									&& editContext.TrySetRichText(field, wsKey, updated))
								{
									currentRich = updated;
									box.Text = updated.PlainText;
									lastStaged = updated.PlainText;
								}
							};
							deleteItem.Click += orcDelete;
							orcDeleteMenuItem = deleteItem;
							_teardown.Add(() => deleteItem.Click -= orcDelete);
						}

					if (clipboard != null && currentRich != null && currentRich.CanEditRichText)
					{
						EventHandler<KeyEventArgs> clipboardKeyDown = (s, e) =>
						{
							if ((e.KeyModifiers & KeyModifiers.Control) == 0)
								return;

							if (e.Key == Key.C)
							{
								CopySelectionAsync(box, currentRich, clipboard).GetAwaiter().GetResult();
								e.Handled = true;
								return;
							}

							if (e.Key != Key.V)
								return;

							var payload = clipboard.GetText();
							if (payload == null)
								return;

							var existingText = box.Text ?? string.Empty;
							var selectionStart = Math.Min(box.SelectionStart, box.SelectionEnd);
							var selectionEnd = Math.Max(box.SelectionStart, box.SelectionEnd);
							var replacement = payload.PlainText ?? string.Empty;
							var newText = existingText.Remove(selectionStart, selectionEnd - selectionStart)
								.Insert(selectionStart, replacement);

							if (payload.RichText != null && selectionStart == 0 && selectionEnd == existingText.Length)
								pendingRichOverride = payload.RichText;
							else
								pendingRichOverride = DetailRichTextEditAlgorithms.ApplyPlainTextEdit(currentRich, newText);

							box.Text = newText;
							box.CaretIndex = selectionStart + replacement.Length;
							e.Handled = true;
						};
						box.AddHandler(InputElement.KeyDownEvent, clipboardKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
						_teardown.Add(() => box.RemoveHandler(InputElement.KeyDownEvent, clipboardKeyDown));
					}
				}

				WireWritingSystemKeyboard(box, value, writingSystemFocused);

				// The value box's right-click menu (legacy MultiStringSlice parity: operations live OFF the
				// row, not as always-visible inline controls). A non-bridged row carries a local
				// menu -- Copy
				// plus whatever rich-text operations its gate built (character style / writing-system retag /
				// insert-or-edit link / delete embedded object). A bridged row's host xCore menu is
				// authoritative and already wired above, so it gets no local menu here.
				if (!hasBridge)
				{
					var copyItem = new MenuItem { Header = FwAvaloniaStrings.Copy };
					EventHandler<Avalonia.Interactivity.RoutedEventArgs> copyClick = async (s2, e2) =>
						await CopySelectionAsync(box, currentRich, clipboard);
					copyItem.Click += copyClick;

					var contextMenu = DetailMenuFlyout.Configure(new MenuFlyout());
					_teardown.Add(PopupReporting.Wire(contextMenu));
					contextMenu.Items.Add(copyItem);
					var richTextOps = new[] { styleMenuItem, wsMenuItem, linkMenuItem, orcDeleteMenuItem }
						.Where(op => op != null).ToList();
					if (richTextOps.Count > 0)
						contextMenu.Items.Add(new Separator());
					foreach (var op in richTextOps)
						contextMenu.Items.Add(op);
					box.ContextFlyout = contextMenu;
					// The Copy closure and the rich-text items capture box/clipboard/pickers; drop the flyout so
					// a recycled cell does not retain them.
					_teardown.Add(() =>
					{
						copyItem.Click -= copyClick;
						box.ContextFlyout = null;
					});
				}

				// Per-run font display: differing runs render a read-along per-run-font TextBlock
				// swapping to the editable box on focus; a uniform value renders the bare box.
				var valueContent = CreateValueContentWithFontSwap(field, automationId, wsKey, box,
					currentRich, !valueIsReadOnly, valueStop);
				var rowPanel = CreateRowPanel(abbrev, valueContent, showWritingSystemAbbreviation, wsAbbrevColumnWidth);
				// Either menu then belongs to the field that was right-clicked; a bridged row's
				// abbreviation raises its menu too.
				_teardown.Add(DetailMenuFlyout.FocusOnRightPress(hasBridge ? rowPanel : valueContent, box));
				// The whole row opens the in-string menu. The box's tunnelling handler wins
				// inside the value.
				if (hasBridge)
				{
					WireInStringContextMenu(rowPanel, field, menuRequested,
						Avalonia.Interactivity.RoutingStrategies.Bubble);
				}
				Children.Add(rowPanel);
		}

		// A small raised blue abbreviation, a superscript-style label kept in its
		// own fixed gutter column (see the row Grid below) so a bold vernacular value can never crowd
		// or overlap it. ClipToBounds keeps an unusually long abbreviation inside the gutter width
		// rather than bleeding into the value column.
		// topMargin is the value's own top padding, so the two stay level.
		internal static TextBlock CreateWsAbbrev(string wsAbbrev, double wsAbbrevColumnWidth, double topMargin)
		{
			var abbrev = new TextBlock
			{
				Text = wsAbbrev,
				MinWidth = wsAbbrevColumnWidth,
				VerticalAlignment = VerticalAlignment.Top,
				Margin = new Thickness(0, topMargin, FwAvaloniaDensity.WsAbbrevGutter, 0),
				FontSize = FwAvaloniaDensity.WsAbbrevFontSize,
				Foreground = FwAvaloniaDensity.WsAbbrevBrush,
				ClipToBounds = true
			};
			// The gutter clips a long abbreviation, so the full text stays discoverable on hover.
			ToolTip.SetTip(abbrev, wsAbbrev);
			return abbrev;
		}

		// The flat value editor: a voice/audio or rich-content-lossy value is read-only and carries the
		// explanatory tooltip; project WS font, size, bold, and RTL flow ride the value's own metadata.
		private static TextBox CreateValueBox(DetailField field, DetailWsValue value, bool valueIsReadOnly,
			Thickness padding)
		{
			var box = new TextBox
			{
				Text = value.Value,
				Padding = padding,
				MinHeight = 0,
				AcceptsReturn = false,
				IsReadOnly = valueIsReadOnly,
				FlowDirection = value.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
				BorderThickness = new Thickness(0),
				Background = FwAvaloniaDensity.TransparentBrush,
				TextWrapping = TextWrapping.Wrap // long values wrap; the row grows vertically
			};
			FwSurfaceStyles.MarkValueText(box);
			// A voice/audio writing system has no sound player in this view yet, so the row
			// is read-only and says why (a distinct message from the rich-content read-only case).
			if (value.IsAudio)
				ToolTip.SetTip(box, FwAvaloniaStrings.AudioRecordingReadOnly);
			else if (!value.CanEditRichText)
				ToolTip.SetTip(box, FwAvaloniaStrings.EmbeddedObjectReadOnly);
			if (!string.IsNullOrEmpty(value.FontFamily))
				box.FontFamily = new FontFamily(value.FontFamily);
			if (value.FontSize > 0)
				box.FontSize = value.FontSize;
			if (value.Bold)
				box.FontWeight = FontWeight.Bold; // the value's own metadata asked for bold
			return box;
		}

		private void WireGhostPrompt(TextBox box, DetailField field)
		{
			if (!string.IsNullOrEmpty(field.GhostPrompt))
			{
				// The ghost add-prompt is a watermark: it disappears the moment the user
				// clicks in, and reappears only if they leave without typing.
				box.Watermark = field.GhostPrompt;
				EventHandler<GotFocusEventArgs> ghostGot = (s2, e2) => box.Watermark = string.Empty;
				EventHandler<Avalonia.Interactivity.RoutedEventArgs> ghostLost = (s2, e2) =>
				{
					if (string.IsNullOrEmpty(box.Text))
						box.Watermark = field.GhostPrompt;
				};
				box.GotFocus += ghostGot;
				box.LostFocus += ghostLost;
				_teardown.Add(() => { box.GotFocus -= ghostGot; box.LostFocus -= ghostLost; });
			}
		}

		// A row with a legacy `contextMenu=` binding shows the SAME xCore-defined
		// menu the legacy string view shows (MultiStringSlice.HandleRightMouseClickedEvent
		// path), routed through the host bridge. That host menu owns this field's commands, so it
		// stays the single right-click menu for a bridged row; the relocated rich-text operations
		// are offered on the LOCAL menu only for rows WITHOUT a bridge (built after the editor wiring).
		private bool WireBridgeContextMenu(TextBox box, DetailField field,
			Action<DetailMenuRequest> menuRequested)
		{
			var hasBridge = menuRequested != null && !string.IsNullOrEmpty(field.ContextMenuId);
			if (hasBridge)
			{
				// Exactly ONE menu -- drop the TextBox flyout (Cut/Copy/Paste) so
				// only the bridged menu shows. Tunnelling puts this handler ahead of
				// anything the box or the whole-row handler would open.
				box.ContextFlyout = null;
				WireInStringContextMenu(box, field, menuRequested,
					Avalonia.Interactivity.RoutingStrategies.Tunnel);
			}
			return hasBridge;
		}

		/// <summary>
		/// Raises the row's in-string menu request.
		/// </summary>
		/// <param name="surface">The region the request is answered on -- the value box or the
		/// whole row panel; also the anchor a keyboard-raised menu drops from.</param>
		/// <param name="field">The row supplying the <c>contextMenu=</c> binding.</param>
		/// <param name="menuRequested">The host bridge that shows the menu.</param>
		/// <param name="routes">Tunnel puts this ahead of an inner surface's own handler; the
		/// value box needs it so one right-click raises exactly one request.</param>
		private void WireInStringContextMenu(Control surface, DetailField field,
			Action<DetailMenuRequest> menuRequested, Avalonia.Interactivity.RoutingStrategies routes)
		{
			EventHandler<ContextRequestedEventArgs> handler = (s, e) =>
			{
				menuRequested(DetailMenuRequest.FromContextRequested(surface, e, field,
					DetailMenuKind.ContextMenu));
				e.Handled = true;
			};
			surface.AddHandler(Control.ContextRequestedEvent, handler, routes);
			_teardown.Add(() => surface.RemoveHandler(Control.ContextRequestedEvent, handler));
		}

		private void WireWritingSystemKeyboard(TextBox box, DetailWsValue value,
			Action<string> writingSystemFocused)
		{
			if (writingSystemFocused != null && !string.IsNullOrEmpty(value.WsTag))
			{
				// Per-WS keyboard switching (6.2): activate this writing system's keyboard when
				// its editor gains focus, exactly as legacy slices do per selection.
				var wsTag = value.WsTag;
				EventHandler<GotFocusEventArgs> wsFocus = (s, e) => writingSystemFocused(wsTag);
				box.GotFocus += wsFocus;
				_teardown.Add(() => box.GotFocus -= wsFocus);
			}
		}

		// Fixed two-column layout so the abbreviation and value never overlap: the raised WS
		// abbreviation sits in a definite-width gutter column, the value fills the rest. A browse cell
		// is single-writing-system per column, so the gutter is suppressed there (it would otherwise
		// show "vern"/"anal" in front of every cell, which the WinForms browse never does) and the
		// value spans the whole row.
		private static Grid CreateRowPanel(TextBlock abbrev, Control valueContent, bool showWritingSystemAbbreviation,
			double wsAbbrevColumnWidth)
		{
			var rowPanel = new Grid
			{
				// A null background only hit-tests the glyphs -- the whole row must
				// receive hover/right-click over the gaps too.
				Background = FwAvaloniaDensity.TransparentBrush
			};
			if (showWritingSystemAbbreviation)
			{
				rowPanel.ColumnDefinitions.Add(
					new ColumnDefinition(new GridLength(wsAbbrevColumnWidth, GridUnitType.Pixel)));
				rowPanel.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)));
				Grid.SetColumn(abbrev, 0);
				rowPanel.Children.Add(abbrev);
				Grid.SetColumn(valueContent, 1);
				rowPanel.Children.Add(valueContent);
			}
			else
			{
				rowPanel.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)));
				Grid.SetColumn(valueContent, 0);
				rowPanel.Children.Add(valueContent);
			}
			return rowPanel;
		}

		// The per-run font display + focus swap (shared shape with FwStructuredTextField). When the
		// value's runs warrant a per-run font display, wrap the editable box and a read-along TextBlock in a
		// Panel: the TextBlock (each run in its own ws/style font from the host map) shows while unfocused;
		// the box swaps in on focus / out on blur. A uniform value returns the bare box.
		private Control CreateValueContentWithFontSwap(DetailField field, string automationId,
			string wsKey, TextBox box, DetailRichTextValue currentRich, bool editable,
			DetailValueStopGroup.Stop valueStop)
		{
			if (currentRich == null || !DetailRichTextChrome.ShouldRenderPerRunFontDisplay(currentRich))
				return box;

			var rtl = box.FlowDirection == FlowDirection.RightToLeft;
			var display = DetailRichTextChrome.CreatePerRunFontDisplay(currentRich, field.WritingSystemFonts,
				automationId + "." + wsKey + ".Display", rtl);
			// The display stands in for the box, so it shows the value's own size and emphasis
			// (LT-22811).
			if (box.IsSet(TextBox.FontSizeProperty))
				display.FontSize = box.FontSize;
			if (box.IsSet(TextBox.FontWeightProperty))
				display.FontWeight = box.FontWeight;
			_valueStops.AttachDisplay(valueStop, display);

			// Exactly ONE of {display, box} occupies the row at a time (IsVisible collapses the other out
			// of layout, so they never overlap): the per-run-font display shows while unfocused; a pointer
			// press swaps in the editable box and focuses it. On blur the box collapses, the display returns.
			var panel = new Panel { Background = FwAvaloniaDensity.TransparentBrush };
			panel.Children.Add(display);
			panel.Children.Add(box);
			display.IsVisible = true;
			box.IsVisible = false;

			if (editable)
			{
				EventHandler<PointerPressedEventArgs> displayPressed = (s, e) =>
				{
					box.IsVisible = true;
					display.IsVisible = false;
					box.Focus();
				};
				display.AddHandler(InputElement.PointerPressedEvent, displayPressed,
					Avalonia.Interactivity.RoutingStrategies.Tunnel);
				// Makes `display` an ordinary tab stop; GotFocus swaps in the editable
				// `box` the same way the pointer-press handler above does, matching a
				// mouse click's entry point (LT-22688).
				display.Focusable = true;
				EventHandler<GotFocusEventArgs> displayGotFocus = (s, e) =>
				{
					box.IsVisible = true;
					display.IsVisible = false;
					box.Focus();
				};
				display.GotFocus += displayGotFocus;
				EventHandler<Avalonia.Interactivity.RoutedEventArgs> lost = (s, e) =>
				{
					box.IsVisible = false;
					display.IsVisible = true;
				};
				box.LostFocus += lost;
				_teardown.Add(() =>
				{
					display.RemoveHandler(InputElement.PointerPressedEvent, displayPressed);
					display.GotFocus -= displayGotFocus;
					box.LostFocus -= lost;
				});
			}

			return panel;
		}

		// The run that STARTS at plain-text offset start, or null.
		private static DetailTextRun RunAt(DetailRichTextValue rich, int start)
		{
			if (rich?.Runs == null)
				return null;
			var offset = 0;
			foreach (var run in rich.Runs)
			{
				if (offset == start)
					return run;
				offset += run.Text?.Length ?? 0;
			}
			return null;
		}

		/// <summary>Text rows have no hover-revealed affordances of their own.</summary>
		public IReadOnlyList<Control> HoverAffordances => Array.Empty<Control>();

		/// <summary>
		/// The count of still-attached handler/subscription teardowns -- zero after <see
		/// cref="Dispose"/>.
		/// Exposed so a recycling test can assert the editor released every handler it wired.
		/// </summary>
		public int AttachedHandlerCount => _teardown.Count;

		/// <summary>
		/// Detaches every wired handler (the navigation/clipboard KeyDown, pointer, TextChanged, ghost
		/// focus, context-menu, and WS-keyboard handlers) and drops the flyouts that retain closures over
		/// this cell, so the VirtualizingStackPanel can collect a recycled cell without leaking the editor
		/// path. Idempotent.
		/// </summary>
		public void Dispose()
		{
			if (_disposed)
				return;
			_disposed = true;
			_teardown.Dispose();
		}

		private static async System.Threading.Tasks.Task CopySelectionAsync(TextBox box,
			DetailRichTextValue richText, IFwClipboard clipboard)
		{
			var selectedText = box.SelectedText;
			var useWholeValue = string.IsNullOrEmpty(selectedText) || selectedText == (box.Text ?? string.Empty);

			if (clipboard != null)
			{
				clipboard.SetText(useWholeValue
					? new FwClipboardText(box.Text ?? string.Empty, richText?.RichXml, richText)
					: new FwClipboardText(selectedText ?? string.Empty));
				return;
			}

			var top = TopLevel.GetTopLevel(box);
			if (top?.Clipboard != null)
				await top.Clipboard.SetTextAsync(useWholeValue ? (box.Text ?? string.Empty) : (selectedText ?? string.Empty));
		}
	}

	/// <summary>
	/// GEAR = CONFIGURE: the shared gear semantics of the chooser and reference-vector rows.
	/// Clicking the gear DIRECTLY dispatches the list-editor jump -- the host's
	/// <see cref="DetailLinkRequest"/> callback rides the same path the legacy chooser dialog's
	/// "Edit the ... list" LinkLabel rides (ReallySimpleListChooser.AddLink kGotoLink ->
	/// FollowLink). NO flyout, NO context menu opens from the gear; option flyouts carry zero
	/// link items. The gear renders ONLY when a list-edit target resolved at compose time (the
	/// row carries at least one goto <see cref="DetailChooserLink"/>); the FIRST link wins when
	/// several resolved (rare). Rows without a resolvable list editor draw no gear at all.
	///
	/// The dispatch path matches legacy, but WHICH rows carry a link does not: the composer
	/// synthesizes one for any possibility-list row the layout left linkless, where legacy
	/// synthesizes only for <c>autoCustom</c>. That is a recorded APPROVED DIVERGENCE -- see
	/// <c>DetailComposer.CreateChooserLinks</c> for the reason and approver.
	/// </summary>
	internal static class DetailGearChrome
	{
		/// <summary>
		/// Builds the configure gear for a row, or null when no list-edit target resolves
		/// (no links on the row, or no host callback to dispatch through).
		/// </summary>
		internal static Button CreateConfigureGear(DetailField field, string automationId,
			Action<DetailLinkRequest> linkRequested)
		{
			if (linkRequested == null || field.ChooserLinks.Count == 0)
				return null;

			var link = field.ChooserLinks[0]; // first goto wins
			var gear = DetailChrome.CreateGearButton();
			AutomationProperties.SetAutomationId(gear, automationId + ".Settings");
			AutomationProperties.SetName(gear, string.Format(FwAvaloniaStrings.FieldSettingsFormat,
				field.Label ?? field.Field ?? automationId));
			ToolTip.SetTip(gear, link.Label);
			gear.Click += (s, e) =>
			{
				linkRequested(new DetailLinkRequest(field, link));
				e.Handled = true;
			};
			return gear;
		}
	}

	/// <summary>
	/// FieldWorks-owned chooser field: a button opening a flyout of service-backed options
	/// (the options come from the LCModel-sourced detail model, not the control). The flyout is the
	/// shared compact <see cref="FwOptionChooser"/> -- an AutoCompleteBox-based OPTIONS ONLY
	/// selector,
	/// no link items. Committing an
	/// option stages it through the edit context, closes the flyout, and returns focus to the button
	/// -- the popup-focus-return behavior the seam specs require. Without an edit context the
	/// chooser
	/// is a read-only display of the current selection.
	/// Styling: the button is transparent/borderless -- the value text reads flat like the
	/// WinForms combo box, and an editable row draws that combo's dropdown arrow after it. When
	/// the row's supporting list resolved a list-editor target (a composed goto
	/// <see cref="DetailChooserLink"/>), a hover-revealed CONFIGURE gear sits after the value and
	/// directly dispatches the host jump (<see cref="DetailGearChrome"/>) -- it never opens the
	/// options. Rows without a resolvable list editor draw no gear.
	/// A right-click or the context-menu key opens what <see cref="DetailField.ValueMenu"/>
	/// names: the picker on a combo row, else the host's item menu for the row. A right press
	/// focuses the chooser, so the context-menu key afterwards opens on this row.
	/// </summary>
	public sealed class FwChooserField : Button, IHoverAffordanceProvider, IDisposable
	{
		private string _selectedKey;
		private readonly TextBlock _valueText;
		private readonly Control _dropdownArrow;
		private readonly Button _gear;
		// Teardown for the input and picker subscriptions so a recycled chooser cell releases the
		// closures it wired and drops its option flyout.
		private readonly List<Action> _teardown = new List<Action>();
		private bool _disposed;

		/// <param name="gestureCompleted">Raised after a pick that actually staged, so the host
		/// commits it as one undoable step. Null for a read-only row.</param>
		/// <param name="menuRequested">The host bridge that shows the chosen item's menu on a
		/// reference row; null shows none.</param>
		public FwChooserField(
			DetailField field,
			string automationId,
			IDetailEditContext editContext,
			Action<DetailLinkRequest> linkRequested = null,
			Action gestureCompleted = null,
			Action<DetailMenuRequest> menuRequested = null)
		{
			_selectedKey = field.SelectedOptionKey;
			Padding = FwAvaloniaDensity.DetailEditorPadding;
			MinHeight = 0;
			// A valued chooser IS its text, so that is the target. An EMPTY one has no text to
			// wrap and collapsed to a sliver, so only that case fills the cell.
			VerticalAlignment = VerticalAlignment.Stretch;
			HorizontalContentAlignment = HorizontalAlignment.Left;
			VerticalContentAlignment = VerticalAlignment.Center;
			Background = FwAvaloniaDensity.TransparentBrush;
			BorderThickness = new Thickness(0);
			// A value wider than the cell is shortened with an ellipsis, so the arrow and gear
			// after it stay in view.
			_valueText = new TextBlock
			{
				Text = CurrentName(field),
				TextTrimming = TextTrimming.CharacterEllipsis,
				VerticalAlignment = VerticalAlignment.Center
			};
			FwSurfaceStyles.MarkValueText(_valueText);
			ApplyEmptyValueWidth();
			// The arrow marks exactly the rows a click opens a picker on, so one condition
			// decides both. Always shown, like the WinForms combo arrow; only the gear waits
			// for hover.
			var opensPicker = editContext != null && field.IsEditable;
			if (opensPicker)
				_dropdownArrow = DetailChrome.CreateDropdownArrow();
			// GEAR = CONFIGURE: only a resolved list-edit target draws the gear; clicking it
			// dispatches the jump directly (a nested Button handles its own click, so the
			// chooser's flyout does NOT open from a gear click).
			_gear = DetailGearChrome.CreateConfigureGear(field, automationId, linkRequested);
			// Value, arrow, gear from left to right. The arrow and gear are docked right and
			// sized first, and the value fills what is left of the cell.
			var content = new DockPanel { HorizontalSpacing = FwAvaloniaDensity.ChooserGearGap };
			if (_gear != null)
				content.Children.Add(DockRight(_gear));
			if (_dropdownArrow != null)
				content.Children.Add(DockRight(_dropdownArrow));
			content.Children.Add(_valueText);
			Content = content;
			// Read-only rows stay ENABLED because disabling the button would kill hover-reveal
			// and disable the nested configure gear, which is navigation, not editing; only the
			// value-editing flyout is withheld.
			AutomationProperties.SetAutomationId(this, automationId);
			AutomationProperties.SetName(this, field.Label ?? field.Field ?? automationId);

			// The gear (and only the gear) hides until hover; the button itself is a hover source.
			// The detail view widens the hover surface to the whole row (label included).
			HoverReveal.Attach(new Control[] { this }, HoverAffordances);

			WireFocusOnRightPress();
			if (field.ValueMenu == ChooserValueMenu.Picker)
				WirePickerOnContextRequest();
			else if (menuRequested != null)
				WireValueMenu(field, menuRequested);

			if (!opensPicker)
				return;

			// "+"/chooser click = OPTIONS ONLY: the one compact filterable picker, zero links.
			// Seeded with the row's current value so opening the list highlights what is chosen.
			var picker = new FwOptionChooser(field.Options, null, automationId,
				selectedKey: field.SelectedOptionKey);
			var flyout = FwOptionChooser.CreateOptionFlyout(picker, PlacementMode.BottomEdgeAlignedLeft);
			Flyout = flyout;

			Action<DetailChoiceOption> committed = option =>
			{
				// The options are the field's own DetailChoiceOption instances, so the committed
				// option's key is exact even when display names repeat across options.
				if (option.Key != _selectedKey && editContext.TrySetOption(field, option.Key))
				{
					_selectedKey = option.Key;
					_valueText.Text = option.Name;
					// The row now has a value of its own to hit, so it stops filling the cell.
					ApplyEmptyValueWidth();
					// Only a COMMITTED change moves the picker's highlight; a rejected edit
					// leaves the list still pointing at the value the row actually holds.
					picker.SelectByKey(option.Key);
					// A pick is a DISCRETE gesture, like a toggle: commit it now. Staging alone
					// leaves Undo nothing to revert until focus moves, and the session guard
					// spends that Undo settling the pending edit instead.
					gestureCompleted?.Invoke();
				}

				flyout.Hide();
				Focus(); // popup focus return: back to the launcher
			};
			EventHandler dismissed = (s, e) =>
			{
				flyout.Hide();
				Focus();
			};
			picker.OptionCommitted += committed;
			picker.Dismissed += dismissed;
			_teardown.Add(() =>
			{
				picker.OptionCommitted -= committed;
				picker.Dismissed -= dismissed;
				Flyout = null;
			});
		}

		// A right press focuses the chooser, so a menu or picker it opens hands focus back to
		// this row when closed by Esc or by a click that focuses nothing.
		private void WireFocusOnRightPress()
		{
			EventHandler<PointerPressedEventArgs> rightPress = (s, e) =>
			{
				if (e.GetCurrentPoint(this).Properties.IsRightButtonPressed && !IsFocused)
					Focus(NavigationMethod.Pointer);
			};
			AddHandler(PointerPressedEvent, rightPress, RoutingStrategies.Tunnel);
			_teardown.Add(() => RemoveHandler(PointerPressedEvent, rightPress));
		}

		// A combo row: the context-menu gesture opens the picker, as a left click does. A
		// read-only row has no picker and shows nothing.
		private void WirePickerOnContextRequest()
		{
			EventHandler<ContextRequestedEventArgs> openPicker = (s, e) =>
			{
				if (Flyout == null)
					return;
				Flyout.ShowAt(this);
				e.Handled = true;
			};
			AddHandler(ContextRequestedEvent, openPicker);
			_teardown.Add(() => RemoveHandler(ContextRequestedEvent, openPicker));
		}

		// A reference row: the context-menu gesture opens the item menu, and a Ctrl+click runs
		// its default jump instead of opening the picker. A row whose menu is the chosen
		// item's does neither while it is empty.
		private void WireValueMenu(DetailField field, Action<DetailMenuRequest> menuRequested)
		{
			var chosen = new ChosenItem(this);
			Func<bool> hasMenu = () => field.ValueMenu == ChooserValueMenu.RowObject
				|| !string.IsNullOrEmpty(_selectedKey);
			EventHandler<ContextRequestedEventArgs> itemMenu = (s, e) =>
			{
				if (!hasMenu())
					return;
				menuRequested(DetailMenuRequest.FromContextRequested(this, e, field,
					DetailMenuKind.ItemMenu, chosen));
				e.Handled = true;
			};
			// Tunnel, so the press is taken before the button's own handling starts a click.
			EventHandler<PointerPressedEventArgs> ctrlClick = (s, e) =>
			{
				if (!hasMenu() || IsOnGear(e.Source)
					|| !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed
					|| !e.KeyModifiers.HasFlag(KeyModifiers.Control))
				{
					return;
				}
				menuRequested(DetailMenuRequest.FromDefaultActivation(this, field, chosen));
				e.Handled = true;
			};
			AddHandler(ContextRequestedEvent, itemMenu);
			AddHandler(PointerPressedEvent, ctrlClick, RoutingStrategies.Tunnel);
			_teardown.Add(() =>
			{
				RemoveHandler(ContextRequestedEvent, itemMenu);
				RemoveHandler(PointerPressedEvent, ctrlClick);
			});
		}

		private bool IsOnGear(object source)
			=> _gear != null && source is Visual visual
				&& (ReferenceEquals(visual, _gear) || _gear.IsVisualAncestorOf(visual));

		// The chosen item as a menu request carries it. The row's Items are a vector's, so a
		// chooser's item has no index there.
		private sealed class ChosenItem : IDetailItemSelection
		{
			private readonly FwChooserField _chooser;

			public ChosenItem(FwChooserField chooser)
			{
				_chooser = chooser;
			}

			public string SelectedItemKey
				=> string.IsNullOrEmpty(_chooser._selectedKey) ? null : _chooser._selectedKey;

			public int SelectedItemIndex => -1;
		}

		// Only the empty row fills its cell; once it has text, the text is the target.
		private static Control DockRight(Control control)
		{
			DockPanel.SetDock(control, Dock.Right);
			return control;
		}

		private void ApplyEmptyValueWidth()
			=> HorizontalAlignment = string.IsNullOrEmpty(_valueText.Text)
				? HorizontalAlignment.Stretch
				: HorizontalAlignment.Left;

		/// <summary>The count of still-attached subscriptions -- zero after <see
		/// cref="Dispose"/>.</summary>
		public int AttachedHandlerCount => _teardown.Count;

		/// <summary>
		/// Detaches the input and picker subscriptions and drops the option flyout so a recycled
		/// chooser cell does not retain its closures. Idempotent.
		/// </summary>
		public void Dispose()
		{
			if (_disposed)
				return;
			_disposed = true;
			foreach (var detach in _teardown)
				detach();
			_teardown.Clear();
		}

		// Restyled appearance only -- the control keeps the Button theme (template,
		// flyout-on-click,
		// focus, automation peer), not a lookup by this derived type's key.
		protected override Type StyleKeyOverride => typeof(Button);

		/// <summary>The currently selected option key (staged or initial).</summary>
		public string SelectedKey => _selectedKey;

		/// <summary>The display text of the current selection (what the value TextBlock shows).</summary>
		public string ValueText => _valueText.Text;

		/// <summary>The dropdown arrow after the value, or null on a row that opens no
		/// picker.</summary>
		public Control DropdownArrow => _dropdownArrow;

		/// <summary>The configure gear (only when a list-edit target resolved); empty
		/// otherwise.</summary>
		public IReadOnlyList<Control> HoverAffordances
			=> _gear == null ? Array.Empty<Control>() : new Control[] { _gear };

		private static string CurrentName(DetailField field)
		{
			var selected = field.Options.FirstOrDefault(o => o.Key == field.SelectedOptionKey);
			return selected?.Name ?? string.Empty;
		}
	}

	/// <summary>
	/// A view that must not rebuild while a popup it opened is still up. Popups anchor to a
	/// control INSIDE the view, so a rebuild destroys the anchor and the popup vanishes.
	/// </summary>
	internal interface IDetailPopupSink
	{
		void PopupOpenChanged(bool open);
	}

	/// <summary>
	/// Reports a popup's open state to the detail view containing it. The sink is found from the
	/// flyout's own target rather than passed in, so every popup site reports with one call and
	/// none threads a callback down to it.
	/// </summary>
	internal static class PopupReporting
	{
		/// <summary>Wires open/close reporting; returns the teardown for it.</summary>
		public static Action Wire(FlyoutBase flyout)
		{
			if (flyout == null)
				return () => { };
			// Resolved on open and REMEMBERED: the target can be gone by the time Closed fires,
			// and an unmatched close would wedge the view as permanently busy.
			Action<bool> sink = null;
			EventHandler opened = (s, e) =>
			{
				sink = FindSink(flyout);
				sink?.Invoke(true);
			};
			EventHandler closed = (s, e) =>
			{
				sink?.Invoke(false);
				sink = null;
			};
			flyout.Opened += opened;
			flyout.Closed += closed;
			return () =>
			{
				// A flyout torn down while open still owes its close.
				sink?.Invoke(false);
				sink = null;
				flyout.Opened -= opened;
				flyout.Closed -= closed;
			};
		}

		private static Action<bool> FindSink(FlyoutBase flyout)
		{
			var visual = flyout.Target as Visual;
			while (visual != null)
			{
				if (visual is IDetailPopupSink sink)
					return sink.PopupOpenChanged;
				visual = visual.GetVisualParent();
			}

			return null;
		}
	}

	/// <summary>
	/// FieldWorks-owned editable reference-vector field: the current items rendered
	/// inline, each followed by the thin grey separator bar legacy reference slices draw
	/// (VwSeparatorBox), with the TRAILING bar fronting the add slot -- a "+" launcher whose
	/// flyout
	/// is the shared compact <see cref="FwOptionChooser"/> (AutoCompleteBox-based OPTIONS ONLY,
	/// zero link items): the
	/// possibility tree indented by <see cref="DetailChoiceOption.Depth"/> for enumerated lists,
	/// or the host search delegate's results for search-backed vectors (lexicons search, lists
	/// enumerate), both behind the same filter box and virtualized capped list.
	/// Clicking an item (any button) makes it the row's current item, shown with the
	/// selected-row brush and exposed through <see cref="IDetailItemSelection"/> so menu
	/// requests can carry it. Right-clicking an item raises the host's per-item menu when a
	/// bridge is supplied, else offers a local Remove; Backspace or Delete removes the focused
	/// item. Without an edit context the row is read-only display whose items still select.
	/// Hover-reveal polish: the separator bars, the "+" launcher, and -- only when the
	/// row's list resolved a list-editor target -- the CONFIGURE gear (which directly dispatches
	/// the host jump, never a flyout: <see cref="DetailGearChrome"/>) fade in on row hover; the
	/// items/text stay always visible.
	///
	/// APPROVED DIVERGENCE (approved by Zachary Burnham, 2026-09-02) -- the picker is ADD-ONLY.
	/// Items already in the field are passed as the chooser's unavailable keys, so they appear in
	/// the list greyed and un-toggleable rather than checked, and removal is the per-item
	/// right-click. Legacy's <c>SimpleListChooser</c> instead pre-CHECKS the current members and
	/// treats the dialog as setting the whole membership, so unticking removes.
	///
	/// Kept because "+" means add, which is what the symbol promises, and the row already carries
	/// its own remove. The greyed rows still show the user what is present, so nothing is hidden.
	/// Recorded so the next reader does not "fix" the picker to pre-check and call it parity.
	///
	/// An item the domain reports as invalid (ICmObject.CheckConstraints) is shown in the error
	/// colour, underlined, with the explanation as its tooltip. It is still a normal item --
	/// legacy STORES an invalid environment and marks it rather than refusing it.
	///
	/// CREATE-ON-TYPE (opt-in): a row whose edit context implements <see
	/// cref="IReferenceTextEditing"/> for it also lets the user mint a target object by typing
	/// into the picker's filter box -- the list offers a create row when the text matches
	/// nothing. This is what makes an environments row reach an environment the project does not
	/// own yet, which the picker alone cannot do. Every other vector row passes allowCreate:
	/// false and is unaffected.
	/// </summary>
	public sealed class FwReferenceVectorField : WrapPanel, IHoverAffordanceProvider,
		IDetailItemSelection, IDetailTextSelection, IUnstagedTextHolder, IDisposable
	{
		private readonly List<Control> _affordances = new List<Control>();
		// The editor the row's text commands act on: the current item's editor or the typed
		// slot, whichever was last pressed or focused; null on a row of read-only items.
		private TextBox _currentEditor;
		// While a menu gesture is in progress the editors do not commit on losing focus, since
		// the menu itself takes it; the gesture's end returns focus, or runs the held commit.
		private bool _menuGestureActive;
		private bool _refocusAfterGesture;
		private Action _heldCommit;
		private Func<bool> _endDismissWatch;
		// How many item menus are open; the current item stays highlighted while one is.
		private int _itemMenusOpen;
		// Teardown for the per-item select/Remove handlers, the add picker's subscriptions, the
		// gear click, and the option flyout, so a recycled vector cell releases every closure.
		private readonly List<Action> _teardown = new List<Action>();
		private readonly IReadOnlyList<DetailChoiceOption> _items;
		private readonly List<Control> _itemBlocks = new List<Control>();
		private readonly List<Func<bool>> _unstaged = new List<Func<bool>>();
		private readonly List<Action> _discardUnstaged = new List<Action>();
		private readonly List<Func<bool>> _stageUnstaged = new List<Func<bool>>();
		private int _selectedIndex = -1;
		private bool _disposed;

		/// <summary>
		/// <paramref name="gestureCompleted"/> (optional, like the other field callbacks): invoked
		/// after a SUCCESSFUL add/remove stage, so the host view can commit the gesture immediately
		/// -- legacy commits each chooser-dialog gesture as it lands, and the row's Items are a
		/// compose-time snapshot, so without a commit + re-show nothing visibly changes.
		/// Failed stages never fire it.
		/// <paramref name="menuRequested"/> (optional): the host bridge that shows the row's
		/// menus. When present, right-clicking an item raises a <see
		/// cref="DetailMenuKind.ItemMenu"/> request carrying that item instead of the local
		/// Remove flyout.
		/// </summary>
		public FwReferenceVectorField(
			DetailField field,
			string automationId,
			IDetailEditContext editContext,
			Action gestureCompleted = null,
			Action<DetailLinkRequest> linkRequested = null,
			Action<DetailMenuRequest> menuRequested = null)
		{
			// Wraps, like the one Views paragraph PhoneEnvReferenceView puts its items in:
			// a stack runs off the right edge, cutting the item the width ran out in.
			Orientation = Orientation.Horizontal;
			// A null background only hit-tests the glyphs -- the WHOLE row must receive
			// hover so the reveal affordances work over the gaps between items.
			Background = FwAvaloniaDensity.TransparentBrush;
			AutomationProperties.SetAutomationId(this, automationId);
			AutomationProperties.SetName(this, field.Label ?? field.Field ?? automationId);

			_items = field.Items;
			EventHandler<AvaloniaPropertyChangedEventArgs> focusWithinChanged = (s, e) =>
			{
				if (e.Property == IsKeyboardFocusWithinProperty)
					PaintSelection();
			};
			PropertyChanged += focusWithinChanged;
			_teardown.Add(() => PropertyChanged -= focusWithinChanged);
			var editable = editContext != null && field.IsEditable;
			// A row whose domain can reconcile typed text renders its items as editors rather
			// than labels, so an item already on the field can be changed and not only replaced.
			var textEditing = editContext as IReferenceTextEditing;
			var retypable = editable && textEditing != null
				&& textEditing.CanEditReferenceItemText(field);
			for (var index = 0; index < field.Items.Count; index++)
			{
				var item = field.Items[index];
				Control text;
				if (retypable)
				{
					// Flat -- no border, no fill -- because every other editor in this view
					// is, and an item reads as part of the row rather than a control in it.
					var box = new TextBox
					{
						Text = item.Name,
						VerticalAlignment = VerticalAlignment.Center,
						Margin = FwAvaloniaDensity.TrailingItemGap,
						Padding = FwAvaloniaDensity.DetailEditorPadding,
						MinWidth = 0,
						MinHeight = 0,
						BorderThickness = new Thickness(0),
						Background = FwAvaloniaDensity.TransparentBrush
					};
					FwSurfaceStyles.MarkValueText(box);
					// Held to the width its text measures, so the last character is not
					// cut, and kept in step while typing.
					FloorWidthToText(box);
					var itemKey = item.Key;
					// Staged when the edit FINISHES, not per keystroke: each stage reconciles
					// against the project, so "/", "/_", "/_a" would leave two junk objects
					// behind. This handler runs before the view's autosave.
					var original = item.Name;
					// What the domain has been offered, which is not what it accepted: a
					// refused edit is still finished, and holding the host open for one
					// would block every later refresh.
					var submitted = original;
					_unstaged.Add(() => box.Text != submitted);
					_discardUnstaged.Add(() => box.Text = submitted);
					// Whether the domain took the text; staging alone does not save it.
					Func<bool> stageText = () =>
					{
						var typed = box.Text;
						submitted = typed;
						return typed != original
							&& textEditing.TrySetReferenceItemText(field, itemKey, typed);
					};
					Action commitText = () =>
					{
						if (stageText())
							gestureCompleted?.Invoke();
					};
					_stageUnstaged.Add(() =>
					{
						if (box.Text == submitted)
							return false;
						stageText();
						return true;
					});
					EventHandler<Avalonia.Interactivity.RoutedEventArgs> commitOnBlur =
						(s2, e2) => CommitUnlessMenuGesture(commitText);
					box.LostFocus += commitOnBlur;
					EventHandler<KeyEventArgs> commitOnEnter = (s2, e2) =>
					{
						if (e2.Key != Key.Enter)
							return;
						e2.Handled = true;
						commitText();
					};
					box.KeyDown += commitOnEnter;
					_teardown.Add(() =>
					{
						box.LostFocus -= commitOnBlur;
						box.KeyDown -= commitOnEnter;
					});
					text = box;
				}
				else
				{
					text = new TextBlock
					{
						Text = item.Name,
						VerticalAlignment = VerticalAlignment.Center,
						Margin = FwAvaloniaDensity.TrailingItemGap,
						// A null background only hit-tests the glyphs -- the whole item must
						// take the right-click, or the Remove flyout only opens over ink.
						Background = FwAvaloniaDensity.TransparentBrush
					};
				}
				FwSurfaceStyles.MarkValueText(text);
				AutomationProperties.SetAutomationId(text, ItemAutomationId(automationId, item.Key));
				// Any button selects, so a right-click's menu acts on the item under the pointer;
				// focus selects too. The first item is a chip row's one Tab stop; the editors of
				// a retypable row are each a stop.
				var itemIndex = index;
				text.Focusable = true;
				KeyboardNavigation.SetIsTabStop(text, retypable || index == 0);
				EventHandler<GotFocusEventArgs> focusSelect = (s, e) =>
				{
					SelectItem(itemIndex);
					_currentEditor = text as TextBox;
				};
				text.GotFocus += focusSelect;
				EventHandler<PointerPressedEventArgs> select = (s, e) =>
				{
					SelectItem(itemIndex);
					_currentEditor = text as TextBox;
					if (_currentEditor != null)
						TakeEditorOnRightPress(_currentEditor, e);
					// Ctrl+click runs the item menu's default jump without showing the menu.
					if (menuRequested != null
						&& e.GetCurrentPoint(text).Properties.IsLeftButtonPressed
						&& e.KeyModifiers.HasFlag(KeyModifiers.Control))
					{
						menuRequested(DetailMenuRequest.FromDefaultActivation(text, field, this));
						e.Handled = true;
					}
				};
				// handledEventsToo: an editor marks the press handled to place its caret, so
				// an ordinary handler never runs and the press would select no item.
				text.AddHandler(InputElement.PointerPressedEvent, select,
					RoutingStrategies.Bubble, handledEventsToo: true);
				_itemBlocks.Add(text);
				_teardown.Add(() =>
				{
					text.RemoveHandler(InputElement.PointerPressedEvent, select);
					text.GotFocus -= focusSelect;
				});
				if (item.HasValidationMessage)
				{
					// No wavy underline exists here, so this is colour PLUS an underline --
					// colour alone would carry the whole signal. An editor takes the colour
					// only; its chrome owns the rest.
					if (text is TextBlock label)
					{
						label.Foreground = FwAvaloniaDensity.ValidationErrorBrush;
						label.TextDecorations = TextDecorations.Underline;
					}
					else if (text is TextBox editor)
					{
						editor.Foreground = FwAvaloniaDensity.ValidationErrorBrush;
					}

					ToolTip.SetTip(text, item.ValidationMessage);
					AutomationProperties.SetHelpText(text, item.ValidationMessage);
				}
				// Backspace and Delete remove the focused item -- but on an editor those keys
				// are text editing, and removal stays on the item menu.
				if (editable && !retypable)
				{
					EventHandler<KeyEventArgs> keyRemove = (s, e) =>
					{
						if (e.Key != Key.Back && e.Key != Key.Delete)
							return;
						e.Handled = true;
						if (editContext.TryRemoveReferenceItem(field, item.Key))
							gestureCompleted?.Invoke();
					};
					text.KeyDown += keyRemove;
					_teardown.Add(() => text.KeyDown -= keyRemove);
				}
				if (menuRequested != null)
				{
					// The press above already made this the current item, so the request's
					// selected item is the one under the pointer.
					WireBridgedMenu(text, DetailMenuKind.ItemMenu, field, menuRequested);
				}
				else if (editable)
				{
					var removeItem = new MenuItem { Header = FwAvaloniaStrings.Remove };
					var key = item.Key;
					EventHandler<Avalonia.Interactivity.RoutedEventArgs> removeClick = (s, e) =>
					{
						// Only a successful stage completes the gesture (commit + host re-show).
						if (editContext.TryRemoveReferenceItem(field, key))
							gestureCompleted?.Invoke();
					};
					removeItem.Click += removeClick;
					var itemText = text;
					var itemMenu = DetailMenuFlyout.Configure(new MenuFlyout { Items = { removeItem } });
					itemText.ContextFlyout = itemMenu;
					// A rebuild under the Remove menu dismisses it, like any other popup.
					var itemMenuTeardown = PopupReporting.Wire(itemMenu);
					EventHandler itemMenuOpened = (s, e) =>
					{
						_itemMenusOpen++;
						PaintSelection();
					};
					EventHandler itemMenuClosed = (s, e) =>
					{
						_itemMenusOpen = Math.Max(0, _itemMenusOpen - 1);
						PaintSelection();
					};
					itemMenu.Opened += itemMenuOpened;
					itemMenu.Closed += itemMenuClosed;
					_teardown.Add(() =>
					{
						removeItem.Click -= removeClick;
						itemMenu.Opened -= itemMenuOpened;
						itemMenu.Closed -= itemMenuClosed;
						itemMenuTeardown();
						itemText.ContextFlyout = null;
					});
				}
				Children.Add(text);
				AddSeparatorBar();
			}

			// Keyboard reach of the items: Left/Right step between them, Home/End jump to the
			// ends, Ctrl+Left/Right move the current item when the row can reorder.
			var canReorder = editable && field.CanReorderItems;
			EventHandler<KeyEventArgs> itemKeys = (s, e) =>
			{
				// Only a focused item answers; the launcher and gear keep their own keys.
				var index = _itemBlocks.FindIndex(block => ReferenceEquals(block, e.Source));
				if (index < 0)
					return;
				var arrow = e.Key == Key.Left || e.Key == Key.Right;
				// The physical key resolved along the vector, so a mirrored row still moves
				// toward the side the key names.
				var forward = (e.Key == Key.Right) != (FlowDirection == FlowDirection.RightToLeft);
				if (arrow && canReorder && e.KeyModifiers == KeyModifiers.Control)
				{
					// Only a successful stage completes the gesture (commit + host re-show).
					if (editContext.TryMoveReferenceItem(field, _items[index].Key, forward))
						gestureCompleted?.Invoke();
					e.Handled = true;
					return;
				}
				if (e.KeyModifiers != KeyModifiers.None)
					return;
				int target;
				if (arrow)
					target = forward ? index + 1 : index - 1;
				else if (e.Key == Key.Home)
					target = 0;
				else if (e.Key == Key.End)
					target = _itemBlocks.Count - 1;
				else
					return;
				FocusItemAt(target);
				e.Handled = true;
			};
			AddHandler(KeyDownEvent, itemKeys);
			_teardown.Add(() => RemoveHandler(KeyDownEvent, itemKeys));

			if (!editable)
			{
				// Read-only rows still get the hover-reveal affordances for their separator bars.
				HoverReveal.Attach(new Control[] { this }, _affordances);
				return;
			}

			// A trailing bar (added above for the last item; one leads the launcher when the
			// vector is empty) plus the chooser launcher.
			if (field.Items.Count == 0)
				AddSeparatorBar();

			var canCreate = textEditing != null && textEditing.CanCreateReferenceItem(field);
			if (canCreate)
			{
				// Typing a new one never has to go through the chooser:
				// PhoneEnvReferenceView keeps an always-present empty line at the end for
				// exactly this, and it is where an empty row offers somewhere to start.
				var newItem = new TextBox
				{
					VerticalAlignment = VerticalAlignment.Center,
					Margin = FwAvaloniaDensity.TrailingItemGap,
					Padding = FwAvaloniaDensity.DetailEditorPadding,
					MinWidth = FwAvaloniaDensity.NewItemSlotMinWidth,
					MinHeight = 0,
					BorderThickness = new Thickness(0),
					Background = FwAvaloniaDensity.TransparentBrush,
					Watermark = FwAvaloniaStrings.AddItem
				};
				FwSurfaceStyles.MarkValueText(newItem);
				// Keeps its empty width until what is typed needs more than that.
				FloorWidthToText(newItem, FwAvaloniaDensity.NewItemSlotMinWidth);
				AutomationProperties.SetAutomationId(newItem, automationId + ".New");
				AutomationProperties.SetName(newItem, FwAvaloniaStrings.AddItem);
				var submittedNew = string.Empty;
				_unstaged.Add(() => (newItem.Text ?? string.Empty) != submittedNew);
				_discardUnstaged.Add(() => newItem.Text = submittedNew);
				Func<bool> stageNew = () =>
				{
					var typed = newItem.Text;
					submittedNew = typed ?? string.Empty;
					return !string.IsNullOrWhiteSpace(typed)
						&& textEditing.TryCreateAndAddReferenceItem(field, typed);
				};
				Action commitNew = () =>
				{
					if (stageNew())
						gestureCompleted?.Invoke();
				};
				_stageUnstaged.Add(() =>
				{
					if ((newItem.Text ?? string.Empty) == submittedNew)
						return false;
					stageNew();
					return true;
				});
				EventHandler<Avalonia.Interactivity.RoutedEventArgs> newOnBlur =
					(s2, e2) => CommitUnlessMenuGesture(commitNew);
				newItem.LostFocus += newOnBlur;
				EventHandler<KeyEventArgs> newOnEnter = (s2, e2) =>
				{
					if (e2.Key != Key.Enter)
						return;
					e2.Handled = true;
					commitNew();
				};
				newItem.KeyDown += newOnEnter;
				// The slot names no item, so none stays current; it is still the editor the
				// menu's text commands act on, like PhoneEnvReferenceView's empty last line.
				EventHandler<GotFocusEventArgs> newClearsSelection = (s2, e2) =>
				{
					ClearSelection();
					_currentEditor = newItem;
				};
				newItem.GotFocus += newClearsSelection;
				// A right press names the slot as the menu's editor itself, rather than relying
				// on the focus change, so the request is right even if focus does not move.
				EventHandler<PointerPressedEventArgs> newOnRightPress = (s2, e2) =>
				{
					if (!e2.GetCurrentPoint(newItem).Properties.IsRightButtonPressed)
						return;
					ClearSelection();
					TakeEditorOnRightPress(newItem, e2);
				};
				newItem.AddHandler(InputElement.PointerPressedEvent, newOnRightPress,
					RoutingStrategies.Bubble, handledEventsToo: true);
				_teardown.Add(() =>
				{
					newItem.LostFocus -= newOnBlur;
					newItem.KeyDown -= newOnEnter;
					newItem.GotFocus -= newClearsSelection;
					newItem.RemoveHandler(InputElement.PointerPressedEvent, newOnRightPress);
				});
				if (menuRequested != null)
				{
					// A right-click on the slot opens the row's label menu, whose inserts type
					// into it, like PhoneEnvReferenceView's empty last line.
					WireBridgedMenu(newItem, DetailMenuKind.SliceMenu, field, menuRequested);
				}
				Children.Add(newItem);
				AddSeparatorBar();
			}

			// An undo started outside this view, from the menu or toolbar, stages typed text
			// through the context first; it would otherwise undo an earlier change instead.
			var registry = editContext as IPendingEditFlushRegistry;
			if (registry != null && _stageUnstaged.Count > 0)
			{
				var ownerKey = "reference/" + field.StableId;
				Func<bool> flush = StageUnstagedText;
				registry.AddPendingEditFlush(ownerKey, flush);
				_teardown.Add(() => registry.RemovePendingEditFlush(ownerKey, flush));
			}

			var addButton = new Button
			{
				Content = "+",
				Padding = FwAvaloniaDensity.IconButtonPadding,
				MinHeight = 0,
				MinWidth = 0,
				Background = FwAvaloniaDensity.TransparentBrush,
				BorderThickness = new Thickness(0),
				Foreground = FwAvaloniaDensity.WsAbbrevBrush
			};
			AutomationProperties.SetAutomationId(addButton, automationId + ".Add");
			AutomationProperties.SetName(addButton, FwAvaloniaStrings.AddItem);

			// "+" = OPTIONS ONLY: the one compact filterable picker -- static options enumerate
			// (with Depth hierarchy), search-backed vectors ride the host search delegate.
			// No link items ever ride this flyout. The vector add slot opens in MULTI-SELECT mode
			// (checkboxes + an "Add" button): the user checks several candidates and commits the
			// whole set in ONE edit-context batch, one undoable step. Atomic choosers
			// (FwChooserField) stay single-select.
			//
			// Current members ride as UNAVAILABLE keys, not as checked ones: this picker adds,
			// and removal is the per-item right-click. That is an approved divergence from
			// legacy's set-the-membership chooser, deliberately: "+" means add, and the row owns
			// removal. Create-on-type is opt-in per row: only a context that can mint the target
			// object offers it (environments find-or-create a PhEnvironment from the typed
			// string). Every other vector row passes allowCreate: false and behaves exactly as
			// before.
			var picker = new FwOptionChooser(field.Options, field.SearchOptions, automationId,
				field.Items.Select(i => i.Key), multiSelect: true, allowCreate: canCreate,
				normalizeName: field.NormalizeOptionName);
			var flyout = FwOptionChooser.CreateOptionFlyout(picker, PlacementMode.BottomEdgeAlignedLeft);
			addButton.Flyout = flyout;
			// Commit the whole checked set as ONE batch: every staged add rides the SAME open edit
			// context (the host commits once via gestureCompleted), so the multi-add is one undoable
			// step. A batch with at least one successful stage completes the gesture; an all-rejected
			// batch (every key a duplicate/invalid) leaves the row unchanged, like single add.
			Action<IReadOnlyList<DetailChoiceOption>> committedSet = options =>
			{
				var anyAdded = false;
				foreach (var option in options)
				{
					if (editContext.TryAddReferenceItem(field, option.Key))
						anyAdded = true;
				}
				flyout.Hide();
				addButton.Focus(); // popup focus return, like the chooser
				if (anyAdded)
					gestureCompleted?.Invoke();
			};
			EventHandler dismissed = (s, e) =>
			{
				flyout.Hide();
				addButton.Focus();
			};
			// The create row commits on its own, outside the checked batch: it is one new item,
			// and a failed create leaves the row untouched rather than completing the gesture.
			Action<string> created = text =>
			{
				var added = canCreate && textEditing.TryCreateAndAddReferenceItem(field, text);
				flyout.Hide();
				addButton.Focus();
				if (added)
					gestureCompleted?.Invoke();
			};
			picker.OptionsCommitted += committedSet;
			picker.CreateRequested += created;
			picker.Dismissed += dismissed;
			_teardown.Add(() =>
			{
				picker.OptionsCommitted -= committedSet;
				picker.CreateRequested -= created;
				picker.Dismissed -= dismissed;
				addButton.Flyout = null;
			});
			Children.Add(addButton);
			_affordances.Add(addButton);

			// GEAR = CONFIGURE (only when the row's list resolved a list-editor target): clicking
			// dispatches the host jump directly -- it does NOT open the add flyout.
			var gearButton = DetailGearChrome.CreateConfigureGear(field, automationId, linkRequested);
			if (gearButton != null)
			{
				Children.Add(gearButton);
				_affordances.Add(gearButton);
			}

			// Bars, launcher, and gear hide until hover; the whole field panel is a hover source
			// (the detail view widens the surface to the row's label too). Items stay always visible.
			HoverReveal.Attach(new Control[] { this }, _affordances);
		}

		/// <summary>The separator bars, "+" launcher, and configure gear reveal on row hover.</summary>
		public IReadOnlyList<Control> HoverAffordances => _affordances;

		private const string ItemAutomationIdInfix = ".Item.";

		/// <summary>The automation id of the item with this option key in the row with this
		/// automation id.</summary>
		public static string ItemAutomationId(string rowAutomationId, string itemKey)
			=> rowAutomationId + ItemAutomationIdInfix + itemKey;

		/// <summary>Whether an automation id names an item of the row with this automation
		/// id.</summary>
		public static bool IsItemAutomationId(string rowAutomationId, string automationId)
			=> rowAutomationId != null && automationId != null
				&& automationId.StartsWith(rowAutomationId + ItemAutomationIdInfix, StringComparison.Ordinal);

		/// <summary>The option key of the selected item; null when none is selected.</summary>
		public string SelectedItemKey => _selectedIndex < 0 ? null : _items[_selectedIndex].Key;

		/// <summary>The index of the selected item in the field's Items; -1 when none.</summary>
		public int SelectedItemIndex => _selectedIndex;

		/// <summary>Whether an item editor or the typed slot is current.</summary>
		public bool HasTextEditor => !_disposed && _currentEditor != null;

		/// <summary>The current editor's text; null without an editor.</summary>
		public string EditorText => HasTextEditor ? _currentEditor.Text ?? string.Empty : null;

		/// <summary>The current editor's selection anchor; -1 without an editor.</summary>
		public int EditorSelectionAnchor => HasTextEditor ? _currentEditor.SelectionStart : -1;

		/// <summary>The current editor's selection end, the caret; -1 without an
		/// editor.</summary>
		public int EditorSelectionEnd => HasTextEditor ? _currentEditor.SelectionEnd : -1;

		/// <summary>
		/// Replaces the span <paramref name="selectionAnchor"/>..<paramref name="selectionEnd"/>
		/// of the current editor's text with <paramref name="text"/> and leaves the caret
		/// <paramref name="caretBack"/> characters before the end of it. The editor commits
		/// later, as it does after typing; false without an editor.
		/// </summary>
		public bool ReplaceEditorText(int selectionAnchor, int selectionEnd, string text, int caretBack)
		{
			if (!HasTextEditor || text == null)
				return false;
			var box = _currentEditor;
			var current = box.Text ?? string.Empty;
			var start = Math.Max(0, Math.Min(Math.Min(selectionAnchor, selectionEnd), current.Length));
			var end = Math.Max(start, Math.Min(Math.Max(selectionAnchor, selectionEnd), current.Length));
			box.Text = current.Substring(0, start) + text + current.Substring(end);
			var caret = Math.Max(start, start + text.Length - caretBack);
			// The CaretIndex setter collapses the selection; the ends are then set to match.
			box.CaretIndex = caret;
			box.SelectionStart = caret;
			box.SelectionEnd = caret;
			// The editor now holds pending text, so focus returns to it: at the gesture's end,
			// or now when the menu has already closed, as it does under a modal chooser.
			if (_menuGestureActive)
				_refocusAfterGesture = true;
			else if (!box.IsFocused)
				box.Focus();
			return true;
		}

		/// <summary>Holds the editors' commit-on-blur while a menu gesture is in
		/// progress.</summary>
		public void BeginMenuGesture()
		{
			_menuGestureActive = true;
			_refocusAfterGesture = HasTextEditor && _currentEditor.IsFocused;
			_endDismissWatch?.Invoke();
			_endDismissWatch = DetailMenuFlyout.WatchForDismissingPress(HasTextEditor ? _currentEditor : null);
			PaintSelection();
		}

		/// <summary>
		/// Ends the menu gesture; focus returns to the editor when the menu took it, it held
		/// focus when the gesture began, or a command wrote to it. A click that dismissed the
		/// menu and focused another control keeps that focus, and the editor commits as it
		/// would have on losing focus to that click.
		/// </summary>
		public void EndMenuGesture()
		{
			if (!_menuGestureActive)
				return;
			_menuGestureActive = false;
			var focusedElsewhere = _endDismissWatch?.Invoke() ?? false;
			_endDismissWatch = null;
			var heldCommit = _heldCommit;
			_heldCommit = null;
			var refocus = _refocusAfterGesture && !focusedElsewhere;
			_refocusAfterGesture = false;
			if (refocus && HasTextEditor)
				_currentEditor.Focus();
			else if (focusedElsewhere && !_disposed)
				heldCommit?.Invoke();
			PaintSelection();
		}

		// A right press does not focus a TextBox by itself, so the press makes it the current
		// editor, focuses it and puts the caret at the pointer, as PhoneEnvReferenceView does.
		private void TakeEditorOnRightPress(TextBox box, PointerPressedEventArgs e)
		{
			if (!e.GetCurrentPoint(box).Properties.IsRightButtonPressed)
				return;
			_currentEditor = box;
			if (!box.IsFocused)
				box.Focus();
			PlaceCaretAtPointer(box, e);
		}

		// TextBox applies this rule on the right RELEASE, after the request has snapshotted the
		// selection, so it is applied on the press; a press inside a range keeps the range.
		internal static void PlaceCaretAtPointer(TextBox box, PointerPressedEventArgs e)
		{
			var presenter = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(box)
				.OfType<Avalonia.Controls.Presenters.TextPresenter>().FirstOrDefault();
			if (presenter == null)
				return;
			var anchor = box.SelectionStart;
			var end = box.SelectionEnd;
			presenter.MoveCaretToPoint(e.GetPosition(presenter));
			var hit = presenter.CaretIndex;
			var insideRange = anchor != end && hit >= Math.Min(anchor, end) && hit <= Math.Max(anchor, end);
			var newAnchor = insideRange ? anchor : hit;
			var newEnd = insideRange ? end : hit;
			box.CaretIndex = newEnd;
			box.SelectionStart = newAnchor;
			box.SelectionEnd = newEnd;
		}

		// Exactly one menu on an editor: the theme's Cut/Copy/Paste flyout is dropped, as the
		// in-string editors drop it, and a right-click raises the host's menu for the row.
		private void WireBridgedMenu(Control editor, DetailMenuKind kind, DetailField field,
			Action<DetailMenuRequest> menuRequested)
		{
			editor.ContextFlyout = null;
			EventHandler<ContextRequestedEventArgs> bridged = (s, e) =>
			{
				menuRequested(DetailMenuRequest.FromContextRequested(editor, e, field, kind, this));
				e.Handled = true;
			};
			editor.AddHandler(ContextRequestedEvent, bridged);
			_teardown.Add(() => editor.RemoveHandler(ContextRequestedEvent, bridged));
		}

		// An editor's blur during a menu gesture is the menu taking focus, not the user leaving
		// the editor, so the commit waits for the gesture's end.
		private void CommitUnlessMenuGesture(Action commit)
		{
			if (_menuGestureActive)
			{
				_refocusAfterGesture = true;
				_heldCommit = commit;
				return;
			}
			commit();
		}

		/// <summary>Makes the item with this option key current; false when no item has
		/// it.</summary>
		public bool SelectItem(string key)
		{
			for (var i = 0; i < _items.Count; i++)
			{
				if (!string.Equals(_items[i].Key, key, StringComparison.Ordinal))
					continue;
				SelectItem(i);
				return true;
			}
			return false;
		}

		/// <summary>
		/// Makes the item at this index current, clamped to the row's items; false when the row
		/// is empty.
		/// </summary>
		public bool SelectItemAt(int index)
		{
			if (_itemBlocks.Count == 0)
				return false;
			SelectItem(Math.Max(0, Math.Min(index, _itemBlocks.Count - 1)));
			return true;
		}

		/// <summary>
		/// Makes the item at this index current, clamped to the row's items, and gives it
		/// keyboard focus; false when the row is empty.
		/// </summary>
		public bool FocusItemAt(int index)
		{
			if (!SelectItemAt(index))
				return false;
			_itemBlocks[_selectedIndex].Focus();
			return true;
		}

		/// <summary>Raised after the current item changes, including when it is
		/// cleared.</summary>
		public event EventHandler SelectionChanged;

		/// <summary>Leaves the row with no current item.</summary>
		public void ClearSelection() => SelectItem(-1);

		// Exactly one item is current at a time; the highlight moves with it.
		private void SelectItem(int index)
		{
			if (index == _selectedIndex)
				return;
			// An editable item shows its own focus, so only a read-only one is painted.
			if (_selectedIndex >= 0 && _itemBlocks[_selectedIndex] is TextBlock previous)
				previous.Background = FwAvaloniaDensity.TransparentBrush;
			_selectedIndex = index;
			PaintSelection();
			SelectionChanged?.Invoke(this, EventArgs.Empty);
		}

		// The current item is highlighted only while the user is working in the row: focus is
		// inside it, or one of its menus is open. It stays current when the highlight is off.
		private void PaintSelection()
		{
			if (_selectedIndex < 0 || !(_itemBlocks[_selectedIndex] is TextBlock current))
				return;
			var shown = IsKeyboardFocusWithin || _menuGestureActive || _itemMenusOpen > 0;
			current.Background = shown
				? FwAvaloniaDensity.SelectedRowBrush
				: FwAvaloniaDensity.TransparentBrush;
		}

		/// <summary>
		/// The count of still-attached subscriptions/handlers -- zero after <see
		/// cref="Dispose"/>.
		/// Exposed so a recycling test can assert the editor released every handler it wired.
		/// </summary>
		public int AttachedHandlerCount => _teardown.Count;

		/// <summary>
		/// Detaches the per-item select and Remove handlers and the add picker's subscriptions
		/// and drops the option flyout so a recycled reference-vector cell does not retain its
		/// closures. Idempotent. The host (DataTree / EditableCellHost) already disposes
		/// IDisposable editors on teardown, so wiring IDisposable here is enough.
		/// </summary>
		public void Dispose()
		{
			if (_disposed)
				return;
			_disposed = true;
			foreach (var detach in _teardown)
				detach();
			_teardown.Clear();
		}

		// The width a TextBox derives from its own content falls short of what it draws,
		// cutting the end off. This is the width the text measures.
		private void FloorWidthToText(TextBox box, double emptyWidth = 0)
		{
			Action measure = () =>
			{
				var text = box.Text ?? string.Empty;
				var typeface = new Typeface(box.FontFamily, box.FontStyle, box.FontWeight);
				var measured = new FormattedText(text, CultureInfo.CurrentCulture,
					FlowDirection.LeftToRight, typeface, box.FontSize, null);
				box.MinWidth = Math.Max(emptyWidth,
					measured.WidthIncludingTrailingWhitespace
						+ box.Padding.Left + box.Padding.Right);
			};
			// Font size and family arrive with the theme, so the first measure waits for
			// the box to be in the tree.
			EventHandler<VisualTreeAttachmentEventArgs> onAttached = (s, e) => measure();
			EventHandler<TextChangedEventArgs> onTextChanged = (s, e) => measure();
			box.AttachedToVisualTree += onAttached;
			box.TextChanged += onTextChanged;
			_teardown.Add(() =>
			{
				box.AttachedToVisualTree -= onAttached;
				box.TextChanged -= onTextChanged;
			});
		}

		// The legacy VwSeparatorBox: a ~2px, font-height, light grey vertical bar after each item
		// (and fronting the add slot) -- the affordance that marks where content can be added.
		/// <summary>
		/// Whether an editor on this row holds text the domain has not been told about.
		/// Staging waits for the edit to finish, so between the first keystroke and that
		/// finish a rebuild would discard what was typed.
		/// </summary>
		public bool HasUnstagedText => _unstaged.Any(dirty => dirty());

		/// <summary>
		/// Drops text an editor holds but has not offered to the domain, restoring what it
		/// last showed. A cancelled edit must leave nothing behind for the next focus change
		/// to stage.
		/// </summary>
		public void DiscardUnstagedText()
		{
			foreach (var discard in _discardUnstaged)
				discard();
		}

		/// <summary>
		/// Stages any text an editor holds on the edit session, without saving it, so Undo can
		/// close that edit first instead of undoing an earlier change. The caller saves the
		/// session. Does nothing once disposed.
		/// </summary>
		/// <returns>Whether an editor held text, whether or not the domain accepted it.</returns>
		public bool StageUnstagedText()
		{
			if (_disposed)
				return false;
			var held = false;
			foreach (var stage in _stageUnstaged)
				held |= stage();
			return held;
		}

		private void AddSeparatorBar()
		{
			var bar = CreateSeparatorBar();
			Children.Add(bar);
			_affordances.Add(bar);
		}

		/// <summary>The thin vertical bar drawn between the items of an inline list.</summary>
		internal static Border CreateSeparatorBar()
		{
			return new Border
			{
				Width = FwAvaloniaDensity.SeparatorBarWidth,
				Height = FwAvaloniaDensity.IconGlyphSize,
				Background = FwAvaloniaDensity.SliceRuleBrush,
				Margin = FwAvaloniaDensity.SeparatorBarMargin,
				VerticalAlignment = VerticalAlignment.Center
			};
		}
	}

	/// <summary>
	/// FieldWorks-owned launcher-style row: the field's current value as read-only text plus a
	/// trailing launcher button, drawn as the SAME hover-revealed settings gear the chooser and
	/// reference vector draw. The button invokes a host-injected callback (a plain delegate; this
	/// layer stays LCModel-free). Without a callback the gear renders DISABLED with an explanatory
	/// tooltip -- the value still shows, the affordance is visibly unavailable once hover reveals
	/// it.
	/// </summary>
	public sealed class FwDialogLauncherField : DockPanel, IHoverAffordanceProvider
	{
		private readonly Action _launch;
		private readonly Button _button;

		public FwDialogLauncherField(string value, string label, Action launch)
		{
			_launch = launch;
			Value = value ?? string.Empty;
			LastChildFill = true;
			// A null background only hit-tests the glyphs -- the WHOLE row must receive hover
			// so the gear reveal works over the gaps.
			Background = FwAvaloniaDensity.TransparentBrush;
			AutomationProperties.SetName(this, label ?? string.Empty);

			// The legacy ButtonLauncher launch affordance, docked at the row's end like m_panel
			// --
			// drawn as the shared settings gear, hover-revealed like the chooser/vector ones.
			_button = DetailChrome.CreateGearButton();
			_button.IsEnabled = launch != null;
			AutomationProperties.SetName(_button, FwAvaloniaStrings.LaunchDialog);
			if (launch == null)
			{
				// Degraded mode: no host dialog service -- the gear shows but cannot launch.
				ToolTip.SetTip(_button, FwAvaloniaStrings.LauncherUnavailable);
			}
			_button.Click += (s, e) => Launch();

			var text = new TextBlock
			{
				Text = value ?? string.Empty,
				VerticalAlignment = VerticalAlignment.Center,
				TextWrapping = TextWrapping.Wrap,
				Margin = FwAvaloniaDensity.TrailingGap,
				Background = FwAvaloniaDensity.TransparentBrush // the value text is the hover surface
			};
			FwSurfaceStyles.MarkValueText(text);
			AutomationProperties.SetName(text, label ?? string.Empty);

			DockPanel.SetDock(_button, Dock.Right);
			Children.Add(_button);
			Children.Add(text);

			// The gear hides until hover; the whole row panel is a hover source (the detail view
			// widens the surface to the row's label too, via IHoverAffordanceProvider).
			HoverReveal.Attach(new Control[] { this }, HoverAffordances);
		}

		/// <summary>The launch gear is the row's only hover-revealed affordance.</summary>
		public IReadOnlyList<Control> HoverAffordances => new[] { (Control)_button };

		/// <summary>The displayed value text (the legacy launcher view's rendering).</summary>
		public string Value { get; }

		/// <summary>Whether a launcher callback was injected (the button is enabled).</summary>
		public bool CanLaunch => _launch != null;

		/// <summary>The button-click path; a no-op without an injected callback.</summary>
		public void Launch() => _launch?.Invoke();
	}
	/// <summary>
	/// A boolean row (legacy <c>CheckBoxSlice</c>): one checkbox in the value column, with the
	/// row's own label as its caption, so no yes/no text is drawn. The toggle stages through <see
	/// cref="IDetailEditContext.TrySetOption"/> as the literal "true"/"false" -- a boolean is a
	/// two-state choice, so it reuses the option path rather than widening the edit seam. A null
	/// edit context yields a read-only checkbox, like every other row.
	///
	/// The toggle COMMITS rather than only staging: it is one discrete gesture, and legacy's
	/// CheckBoxSlice writes it as it lands. Staging alone would leave the box visibly ticked with
	/// nothing on the undo stack until focus moved elsewhere.
	/// </summary>
	public sealed class FwBooleanField : CheckBox
	{
		// Avalonia keys a ControlTheme on the EXACT type, so a subclass resolves none of its own.
		// Without this the row gets no template: no box drawn, no input taken.
		protected override Type StyleKeyOverride => typeof(CheckBox);

		private readonly DetailField _field;
		private readonly IDetailEditContext _editContext;
		// Guards the programmatic IsChecked assignment in the constructor from being read back as
		// a user toggle and staged as an edit.
		private bool _wiring;
		private readonly Action _gestureCompleted;

		/// <param name="gestureCompleted">
		/// Invoked after a SUCCESSFUL toggle so the host commits it immediately, exactly as the
		/// reference vector's add/remove does. Null on a host that drives its own commit; the
		/// toggle then only stages.
		/// </param>
		public FwBooleanField(DetailField field, string automationId, IDetailEditContext editContext,
			Action gestureCompleted = null)
		{
			_field = field;
			_editContext = editContext;
			_gestureCompleted = gestureCompleted;

			_wiring = true;
			IsChecked = bool.TryParse(field?.SelectedOptionKey, out var value) && value;
			_wiring = false;

			Padding = FwAvaloniaDensity.DetailEditorPadding;
			MinHeight = 0;
			HorizontalAlignment = HorizontalAlignment.Left;
			VerticalAlignment = VerticalAlignment.Center;
			IsEnabled = field != null && field.IsEditable && editContext != null;

			AutomationProperties.SetAutomationId(this, automationId ?? string.Empty);
			AutomationProperties.SetName(this, field?.Label ?? string.Empty);

			IsCheckedChanged += OnIsCheckedChanged;
		}

		private void OnIsCheckedChanged(object sender, Avalonia.Interactivity.RoutedEventArgs e)
		{
			if (_wiring || _editContext == null)
				return;

			var staged = _editContext.TrySetOption(_field,
				IsChecked == true ? bool.TrueString : bool.FalseString);
			if (staged)
			{
				// Only a successful toggle completes the gesture; a refused one leaves the
				// session untouched rather than committing a change the model rejected.
				_gestureCompleted?.Invoke();
				return;
			}

			// The edit was refused; put the box back rather than showing a state the model does
			// not have.
			_wiring = true;
			IsChecked = !(IsChecked == true);
			_wiring = false;
		}
	}
}
