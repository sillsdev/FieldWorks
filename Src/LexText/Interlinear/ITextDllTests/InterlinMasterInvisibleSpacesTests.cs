// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System;
using System.Xml;
using NUnit.Framework;
using SIL.FieldWorks.Common.FwUtils;
using static SIL.FieldWorks.Common.FwUtils.FwUtils;
using SIL.FieldWorks.XWorks;
using SIL.LCModel;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Infrastructure;
using XCore;

namespace SIL.FieldWorks.IText
{
	/// <summary>
	/// How an InterlinMaster's Baseline pane follows the Invisible Spaces and Click Inserts
	/// Invisible Space menu items, from the click in its main window to the redrawn text.
	/// </summary>
	[TestFixture]
	public class InterlinMasterInvisibleSpacesTests : MemoryOnlyBackendProviderTestBase
	{
		private IStText m_text;
		private Mediator m_mediator;
		private PropertyTable m_propertyTable;
		private InterlinMasterAddWordsToLexiconTests.TestInterlinMaster m_master;
		private RecordClerk m_clerk;
		private RawTextPane m_pane;
		private InterlinMasterAddWordsToLexiconTests.StubWindow m_window;
		private InterlinMasterAddWordsToLexiconTests.StubWindow m_otherWindow;

		[OneTimeSetUp]
		public override void FixtureSetup()
		{
			base.FixtureSetup();
			NonUndoableUnitOfWorkHelper.Do(Cache.ActionHandlerAccessor, () =>
			{
				m_text = Cache.ServiceLocator.GetInstance<IStTextFactory>().Create();
				Cache.ServiceLocator.GetInstance<ITextFactory>().Create().ContentsOA = m_text;
				m_text.AddNewTextPara(null).Contents =
					TsStringUtils.MakeString("xxxa xxxb xxxc.", Cache.DefaultVernWs);
			});
		}

		[SetUp]
		public override void TestSetup()
		{
			base.TestSetup();
			m_mediator = new Mediator();
			m_propertyTable = new PropertyTable(m_mediator) { LocalSettingsId = "TestLocal" };
			m_propertyTable.SetProperty("cache", Cache, false);
			m_window = new InterlinMasterAddWordsToLexiconTests.StubWindow();
			m_otherWindow = new InterlinMasterAddWordsToLexiconTests.StubWindow();
			m_propertyTable.SetProperty("window", m_window, false);
			m_master = new InterlinMasterAddWordsToLexiconTests.TestInterlinMaster(m_mediator, m_propertyTable, m_text);
			m_clerk = m_master.Clerk;
			m_master.StartOnTab(InterlinMaster.TabPageSelection.RawText);
			m_pane = m_master.ShowTextInBaseline();
			m_master.SubscribeToMessages();
		}

		[TearDown]
		public override void TestTearDown()
		{
			if (!m_master.IsDisposed)
				m_master.Dispose();
			m_clerk.Dispose();
			m_propertyTable.Dispose();
			m_window.Dispose();
			m_otherWindow.Dispose();
			m_mediator.Dispose();
			base.TestTearDown();
		}

		[Test]
		public void InvisibleSpaces_EachClick_ShowsOrHidesTheSpacesBeforeItReturns()
		{
			Assert.That(SpacesShown, Is.False, "precondition");

			// SUT
			ClickMenuItem(PropertyConstants.ShowInvisibleSpaces);

			Assert.That(SpacesShown, Is.True);

			// SUT
			ClickMenuItem(PropertyConstants.ShowInvisibleSpaces);

			Assert.That(SpacesShown, Is.False);
		}

		[Test]
		public void ClickInsertsInvisibleSpace_TurnedOn_ShowsTheSpacesBeforeItReturns()
		{
			// SUT
			ClickMenuItem(PropertyConstants.ClickInvisibleSpace);

			Assert.That(SpacesShown, Is.True);
			Assert.That(m_propertyTable.GetBoolProperty(PropertyConstants.ShowInvisibleSpaces, false), Is.True);
		}

		[TestCase(PropertyConstants.ShowInvisibleSpaces)]
		[TestCase(PropertyConstants.ClickInvisibleSpace)]
		public void SettingChange_InAnotherWindow_LeavesThePaneAlone(string property)
		{
			m_propertyTable.SetProperty(property, true, false);

			// SUT
			Publisher.Publish(new PublisherParameterObject(PropertyConstants.PropertyChanged(property), true,
				m_otherWindow));

			Assert.That(SpacesShown, Is.False);
		}

		[TestCase(PropertyConstants.ShowInvisibleSpaces)]
		[TestCase(PropertyConstants.ClickInvisibleSpace)]
		public void DisposedMaster_ListensNoLonger(string property)
		{
			var message = PropertyConstants.PropertyChanged(property);
			Assert.That(Subscriber.Subscriptions[message], Has.Count.EqualTo(1), "precondition");

			// SUT
			m_master.Dispose();

			Assert.That(Subscriber.Subscriptions.ContainsKey(message), Is.False);
		}

		private bool SpacesShown => ((ShowSpaceDecorator)m_pane.RootBox.DataAccess).ShowSpaces;

		// Clicks the item the View or Insert menu builds for the property.
		private void ClickMenuItem(string property)
		{
			var doc = new XmlDocument();
			doc.LoadXml($"<item label=\"Toggle\" boolProperty=\"{property}\" settingsGroup=\"local\"/>");
			new BoolPropertyChoice(m_mediator, m_propertyTable, doc.DocumentElement, null, null)
				.OnClick(null, EventArgs.Empty);
		}
	}
}
