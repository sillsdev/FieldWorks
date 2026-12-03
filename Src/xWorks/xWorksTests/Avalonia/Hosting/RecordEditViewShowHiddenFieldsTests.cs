// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Xml;
using NUnit.Framework;
using SIL.FieldWorks.Common.Controls;
using SIL.FieldWorks.Common.FwUtils;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;
using XCore;
using static SIL.FieldWorks.Common.FwUtils.FwUtils;

namespace SIL.FieldWorks.XWorks
{
	/// <summary>
	/// How the product <see cref="RecordEditView"/> follows Show Hidden Fields in both UI
	/// modes: it hears the change message of a tool's setting in its own main window and
	/// re-shows only for the setting its record follows, and in the WinForms mode the view in
	/// the main window flips its tool's setting when the View menu item is chosen.
	/// </summary>
	[TestFixture]
	[Apartment(System.Threading.ApartmentState.STA)]
	public class RecordEditViewShowHiddenFieldsTests : XWorksAppTestBase
	{
		private const string LexiconEditSetting = PropertyConstants.ShowHiddenFieldsSpecificPrefix + "lexiconEdit";
		private const string OtherToolSetting = PropertyConstants.ShowHiddenFieldsSpecificPrefix + "posEdit";

		private PropertyTable m_propertyTable;
		private List<ICmObject> m_createdObjects;

		protected override void Init()
		{
			m_application = new MockFwXApp(new MockFwManager { Cache = Cache }, null, null);
			m_configFilePath = Path.Combine(FwDirectoryFinder.CodeDirectory, m_application.DefaultConfigurationPathname);
			// The layout and parts inventory is keyed by the project path.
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
			LayoutCache.InitializePartInventories(Cache.ProjectId.Name, m_application, Cache.ProjectId.Path);
			m_createdObjects = new List<ICmObject>();
			NonUndoableUnitOfWorkHelper.Do(Cache.ActionHandlerAccessor, () =>
			{
				// The WinForms tree's hidden Status row of a sense needs its list.
				if (Cache.LangProject.StatusOA == null)
					Cache.LangProject.StatusOA = Cache.ServiceLocator.GetInstance<ICmPossibilityListFactory>().Create();
				AddLexeme(m_createdObjects, "hidden-entry", GetMorphTypeOrCreateOne("stem"), "hidden gloss",
					GetGrammaticalCategoryOrCreateOne("noun", Cache.LangProject.PartsOfSpeechOA));
			});
		}

		[TearDown]
		public void TearDownWindow()
		{
			NonUndoableUnitOfWorkHelper.Do(Cache.ActionHandlerAccessor, () =>
			{
				foreach (var entry in m_createdObjects.OfType<ILexEntry>().Where(e => e.IsValidObject))
					entry.Delete();
			});
			m_createdObjects = null;
			m_propertyTable?.RemoveLocalAndGlobalSettings();
			m_propertyTable = null;
			if (m_window != null && !m_window.IsDisposed)
			{
				m_window.Dispose();
				m_window = null;
			}
		}

		[Test]
		public void NewUi_ChangeOfThisToolsSetting_ReshowsTheViewAtOnce()
		{
			var view = LoadLexiconEdit("New");
			var shows = view.DetailShowCount;

			// SUT
			SetAndPublish(LexiconEditSetting, m_window);

			Assert.That(view.DetailShowCount, Is.EqualTo(shows + 1));
		}

		[Test]
		public void NewUi_ChangeOfAnotherToolsSetting_DoesNotReshowTheView()
		{
			var view = LoadLexiconEdit("New");
			var shows = view.DetailShowCount;

			// SUT
			SetAndPublish(OtherToolSetting, m_window);

			Assert.That(view.DetailShowCount, Is.EqualTo(shows));
		}

		[Test]
		public void NewUi_ChangeInAnotherWindow_DoesNotReshowTheView()
		{
			var view = LoadLexiconEdit("New");
			var shows = view.DetailShowCount;

			// SUT
			SetAndPublish(LexiconEditSetting, new OtherWindow());

			Assert.That(view.DetailShowCount, Is.EqualTo(shows));
		}

		[Test]
		public void NewUi_AnEntryShownOverAnotherTool_FollowsLexiconEditsSetting()
		{
			var view = LoadLexiconEdit("New");
			// A pop-up tool window shows an entry while the main window is in another tool.
			m_propertyTable.SetProperty("currentContentControl", "lexiconDictionary", false);
			var shows = view.DetailShowCount;

			// SUT
			SetAndPublish(PropertyConstants.ShowHiddenFieldsSpecificPrefix + "lexiconDictionary", m_window);
			Assert.That(view.DetailShowCount, Is.EqualTo(shows), "the other tool's setting is not the entry's");
			var rows = DetailMenuTestSupport.ShownRows(view).Count;

			// SUT
			SetAndPublish(LexiconEditSetting, m_window);

			Assert.That(view.DetailShowCount, Is.EqualTo(shows + 1));
			Assert.That(DetailMenuTestSupport.ShownRows(view), Has.Count.GreaterThan(rows), "the view shows the hidden fields");
		}

		[Test]
		public void WinForms_ViewMenuItem_FlipsThisToolsSetting_AndTheTreeFollowsAtOnce()
		{
			var view = LoadLexiconEdit("Legacy");
			ShowWindow();
			var spy = new PropertyChangeSpy();
			m_window.Mediator.AddColleague(spy);
			try
			{
				// SUT
				ViewMenuItem().OnClick(null, EventArgs.Empty);

				Assert.That(m_propertyTable.GetBoolProperty(LexiconEditSetting, false,
					PropertyTable.SettingsGroup.LocalSettings), Is.True);
				Assert.That(view.DatTree.ShowingAllFields, Is.True, "the tree shows the hidden fields before the click returns");
				DrainMediatorAndIdleQueues();
				Assert.That(spy.Names.Where(name => name.Contains(PropertyConstants.ShowHiddenFields)), Is.Empty,
					"the Mediator is told of neither property");
			}
			finally
			{
				m_window.Mediator.RemoveColleague(spy);
			}
		}

		[Test]
		public void WinForms_ChangeOfThisToolsSetting_TheTreeFollows_ButNotAnotherTools()
		{
			var view = LoadLexiconEdit("Legacy");
			ShowWindow();

			// SUT
			SetAndPublish(OtherToolSetting, m_window);
			Assert.That(view.DatTree.ShowingAllFields, Is.False, "another tool's setting is not this tree's");

			// SUT
			SetAndPublish(LexiconEditSetting, new OtherWindow());
			Assert.That(view.DatTree.ShowingAllFields, Is.False, "another window's change is not heard");

			// SUT
			SetAndPublish(LexiconEditSetting, m_window);
			Assert.That(view.DatTree.ShowingAllFields, Is.True);
		}

		[Test]
		public void WinForms_ViewMenuItem_IsIgnoredByAViewOutsideTheMainWindow()
		{
			var view = LoadLexiconEdit("Legacy");
			ShowWindow();
			// A pop-up tool window holds a view that shares the main window's property table.
			using (var popup = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(-32000, -32000),
				ShowInTaskbar = false })
			{
				popup.Controls.Add(view);
				popup.Show();
				Application.DoEvents();
				Assert.That(view.DatTree.Visible, Is.True, "precondition: the view's tree is shown");

				// SUT
				ViewMenuItem().OnClick(null, EventArgs.Empty);

				Assert.That(m_propertyTable.GetBoolProperty(LexiconEditSetting, false,
					PropertyTable.SettingsGroup.LocalSettings), Is.False);
				Assert.That(view.DatTree.ShowingAllFields, Is.False);
			}
		}

		// Loads Lexicon Edit in the UI mode and shows the test entry.
		private RecordEditView LoadLexiconEdit(string uiMode)
		{
			m_propertyTable.SetProperty("UIMode", uiMode, true);
			m_propertyTable.SetPropertyPersistence("UIMode", false);
			DetailMenuTestSupport.LoadRecordEditView(m_propertyTable, "lexiconEdit");
			DrainMediatorAndIdleQueues();
			var view = m_propertyTable.GetValue<object>("currentContentControlObject", null) as RecordEditView;
			Assert.That(view, Is.Not.Null, "expected the lexicon edit RecordEditView to load");
			view.Clerk.JumpToIndex(0);
			DrainMediatorAndIdleQueues();
			Assert.That(view.Clerk.CurrentObject, Is.Not.Null, "expected a current entry");
			return view;
		}

		// A WinForms tree counts as shown only once its window is; the window stays off screen.
		private void ShowWindow()
		{
			m_window.StartPosition = FormStartPosition.Manual;
			m_window.Location = new Point(-32000, -32000);
			m_window.ShowInTaskbar = false;
			m_window.Show();
			DrainMediatorAndIdleQueues();
		}

		// Stores the value and announces it, as the toggle of a pane-bar check box does.
		private void SetAndPublish(string property, IPubSubScope window)
		{
			m_propertyTable.SetProperty(property, true, PropertyTable.SettingsGroup.LocalSettings, false);
			Publisher.Publish(new PublisherParameterObject(PropertyConstants.PropertyChanged(property), true, window));
		}

		// The View menu's Show Hidden Fields item, as the menu builds it.
		private ChoiceBase ViewMenuItem()
		{
			var node = m_propertyTable.GetValue<XmlNode>("WindowConfiguration").SelectSingleNode(
				string.Format("//menu[@id='View']/item[@boolProperty='{0}']", PropertyConstants.ShowHiddenFields));
			Assert.That(node, Is.Not.Null, "the configuration has the View menu item");
			return ChoiceBase.Make(m_window.Mediator, m_propertyTable, node, null, null);
		}

		/// <summary>Another main window as far as Pub/Sub can tell.</summary>
		private sealed class OtherWindow : IPubSubScope
		{
		}

		/// <summary>Records every OnPropertyChanged name the Mediator delivers.</summary>
		private sealed class PropertyChangeSpy : IxCoreColleague
		{
			public List<string> Names { get; } = new List<string>();
			public void Init(Mediator mediator, PropertyTable propertyTable, XmlNode configurationParameters) { }
			public IxCoreColleague[] GetMessageTargets() => new IxCoreColleague[] { this };
			public bool ShouldNotCall => false;
			public int Priority => (int)ColleaguePriority.Medium;
			public void OnPropertyChanged(string name) => Names.Add(name);
		}
	}
}
