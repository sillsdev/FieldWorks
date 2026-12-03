// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SIL.FieldWorks.Common.Controls;
using SIL.FieldWorks.Common.FwAvalonia.Detail;
using SIL.FieldWorks.Common.FwAvalonia.ViewDefinition;
using SIL.FieldWorks.Common.FwUtils;
using SIL.FieldWorks.FdoUi;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;
using XCore;
using static SIL.FieldWorks.XWorks.DetailMenuTestSupport;

namespace SIL.FieldWorks.XWorks
{
	/// <summary>
	/// The value menu of a chooser row in the Avalonia detail view, on the product
	/// <see cref="RecordEditView"/>: the composer marks which rows are combo boxes, whose value
	/// opens the picker, and a reference row's chosen item gets the reference-choices menu
	/// through the same native authority as a vector row's item.
	/// </summary>
	[TestFixture]
	[Apartment(System.Threading.ApartmentState.STA)]
	public class ChooserItemMenuTests : XWorksAppTestBase
	{
		private PropertyTable m_propertyTable;
		private RecordEditView m_view;
		private List<ICmObject> m_createdObjects;
		private ILexEntry m_entry;

		protected override void Init()
		{
			m_application = new MockFwXApp(new MockFwManager { Cache = Cache }, null, null);
			m_configFilePath = Path.Combine(FwDirectoryFinder.CodeDirectory, m_application.DefaultConfigurationPathname);
			Cache.ProjectId.Path = Path.Combine(Path.GetTempPath(), Cache.ProjectId.Name,
				Cache.ProjectId.Name + ".junk");
		}

		[SetUp]
		public void SetUpWindow()
		{
			m_window = new MockFwXWindow(m_application, m_configFilePath);
			((MockFwXWindow)m_window).Init(Cache);
			m_propertyTable = m_window.PropTable;
			m_propertyTable.RemoveLocalAndGlobalSettings();
			m_window.LoadUI(m_configFilePath);
			TestLocalizationManagerBootstrap.EnsureInitialized();
			TestLocalizationManagerBootstrap.EnsureHelpTopicProvider(m_propertyTable);
			LayoutCache.InitializePartInventories(Cache.ProjectId.Name, m_application, Cache.ProjectId.Path);
			m_createdObjects = new List<ICmObject>();
			NonUndoableUnitOfWorkHelper.Do(Cache.ActionHandlerAccessor, () =>
			{
				var stem = GetMorphTypeOrCreateOne("stem");
				var noun = GetGrammaticalCategoryOrCreateOne("noun", Cache.LangProject.PartsOfSpeechOA);
				m_entry = AddLexeme(m_createdObjects, "chooser-entry", stem, "chooser gloss", noun);
			});
			m_propertyTable.SetProperty("UIMode", "New", true);
			m_propertyTable.SetPropertyPersistence("UIMode", false);
			LoadRecordEditView(m_propertyTable, "lexiconEdit");
			DrainMediatorAndIdleQueues();
			m_view = m_propertyTable.GetValue<object>("currentContentControlObject", null) as RecordEditView;
			Assert.That(m_view, Is.Not.Null, "expected the lexicon edit RecordEditView to load");
			m_view.Clerk.JumpToRecord(m_entry.Hvo);
			DrainMediatorAndIdleQueues();
		}

		[TearDown]
		public void TearDownWindow()
		{
			NonUndoableUnitOfWorkHelper.Do(Cache.ActionHandlerAccessor, () =>
			{
				foreach (var obj in Enumerable.Reverse(m_createdObjects))
				{
					if (obj.IsValidObject)
						obj.Delete();
				}
			});
			m_createdObjects = null;
			m_entry = null;
			m_view = null;
			m_propertyTable?.RemoveLocalAndGlobalSettings();
			m_propertyTable = null;
			if (m_window != null && !m_window.IsDisposed)
			{
				m_window.Dispose();
				m_window = null;
			}
		}

		private sealed class Chosen : IDetailItemSelection
		{
			public string SelectedItemKey { get; set; }
			public int SelectedItemIndex => -1;
		}

		private DetailField ChooserRow(string field)
		{
			var row = ShownRows(m_view).SingleOrDefault(f => f.Field == field && f.Kind == DetailFieldKind.Chooser);
			Assert.That(row, Is.Not.Null, "the entry shows a '{0}' chooser row", field);
			return row;
		}

		private static DetailMenuRequest ItemRequest(DetailField row, string key)
			=> DetailMenuRequest.FromAnchor(null, row, DetailMenuKind.ItemMenu, new Chosen { SelectedItemKey = key });

		// A chooser row on the given object and field, with the given value menu and chosen key.
		private static DetailField Row(ICmObject rowObject, string field, ChooserValueMenu menu, string key)
			=> new DetailField("row", field, field, null, DetailFieldKind.Chooser, EditorClassification.Known,
				field, null, HostRouting.Inherit, null, new List<DetailChoiceOption>(), key,
				objectHvo: rowObject.Hvo)
			{
				ValueMenu = menu
			};

		[Test]
		public void TheComposer_MarksGrammaticalInfo_AsOpeningItsPicker_AndMorphType_AsTheRowObjectsMenu()
		{
			Assert.That(ChooserRow("MorphoSyntaxAnalysis").ValueMenu, Is.EqualTo(ChooserValueMenu.Picker),
				"Grammatical Info. is a combo box");
			Assert.That(ChooserRow("MorphType").ValueMenu, Is.EqualTo(ChooserValueMenu.RowObject),
				"Morph Type draws its value as text of the allomorph");
		}

		[Test]
		public void TheMorphTypeRowsMenu_IsTheReferenceChoicesMenu_OfItsAllomorph_WithoutTheMediator()
		{
			var row = ChooserRow("MorphType");
			var window = m_propertyTable.GetValue<XWindow>("window");
			var spy = new MenuDisplaySpyColleague();
			window.Mediator.AddColleague(spy);
			try
			{
				var items = m_view.BuildReferenceItemMenu(ItemRequest(row, row.SelectedOptionKey), out var itemUi);
				using (itemUi)
				{
					Assert.That(itemUi, Is.Not.Null, "the row's allomorph resolves");
					Assert.That(itemUi.ContextMenuId, Is.EqualTo(ReferenceItemMenuAuthority.MenuId));
					Assert.That(spy.Asked, Is.False, "no leaf of the menu reaches the mediator");
					Assert.That(Outline(items), Is.EqualTo(new[]
					{
						"Show Lexeme Form in Concordance" + CmObjectUi.CtrlClickSuffix,
						"Show Entry in Concordance"
					}), "the allomorph's jumps, the first marked as the Ctrl+click default");
				}
			}
			finally
			{
				window.Mediator.RemoveColleague(spy);
			}
		}

		[Test]
		public void TheMorphTypeRowsCtrlClickDefault_IsItsFirstJump()
		{
			var row = ChooserRow("MorphType");
			var authority = m_view.CreateReferenceItemAuthority(ItemRequest(row, row.SelectedOptionKey), out var itemUi);
			using (itemUi)
			{
				Assert.That(itemUi, Is.Not.Null);
				XCoreMenuBridge.CreateMenuItems(m_propertyTable.GetValue<XWindow>("window"),
					new[] { itemUi.ContextMenuId }, authority);
				Assert.That(authority.DefaultActivation, Is.Not.Null, "Ctrl+click has a jump to run");
			}
		}

		// No jump applies to a pronunciation, so its empty Location row's menu offers nothing and
		// none is shown.
		[Test]
		public void AnEmptyLocationRowsMenu_OnItsPronunciation_OffersNothing()
		{
			ILexPronunciation pronunciation = null;
			NonUndoableUnitOfWorkHelper.Do(Cache.ActionHandlerAccessor, () =>
			{
				pronunciation = Cache.ServiceLocator.GetInstance<ILexPronunciationFactory>().Create();
				m_entry.PronunciationsOS.Add(pronunciation);
			});
			var row = Row(pronunciation, "Location", ChooserValueMenu.RowObject, null);

			var items = m_view.BuildReferenceItemMenu(ItemRequest(row, null), out var itemUi);
			using (itemUi)
			{
				Assert.That(itemUi, Is.Not.Null, "an empty row still resolves its own object");
				Assert.That(items, Is.Empty);
			}
		}

		[Test]
		public void AChosenItemRowsMenu_IsTheChosenItems()
		{
			var allomorph = m_entry.LexemeFormOA;
			var row = Row(allomorph, "MorphType", ChooserValueMenu.ChosenItem,
				allomorph.MorphTypeRA.Guid.ToString());

			var items = m_view.BuildReferenceItemMenu(ItemRequest(row, row.SelectedOptionKey), out var itemUi);
			using (itemUi)
			{
				Assert.That(itemUi, Is.Not.Null, "the chosen morph type resolves");
				Assert.That(Outline(items), Is.EqualTo(new[] { "Show in Morpheme Types list" + CmObjectUi.CtrlClickSuffix }),
					"the chosen item's jump");
			}
		}

		[Test]
		public void AChosenItemRow_WhoseReferenceNoLongerHoldsTheKey_ShowsNoMenu()
		{
			var row = Row(m_entry.LexemeFormOA, "MorphType", ChooserValueMenu.ChosenItem, Guid.NewGuid().ToString());

			var items = m_view.BuildReferenceItemMenu(ItemRequest(row, row.SelectedOptionKey), out var itemUi);

			Assert.That(itemUi, Is.Null, "a stale request resolves no item");
			Assert.That(items, Is.Empty);
		}
	}
}
