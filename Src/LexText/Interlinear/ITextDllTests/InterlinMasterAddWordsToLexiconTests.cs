// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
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
	/// How an InterlinMaster follows the Add Words to Lexicon setting: it listens in its own
	/// main window and tells the Gloss tab's document only while that tab is showing.
	/// </summary>
	[TestFixture]
	public class InterlinMasterAddWordsToLexiconTests : MemoryOnlyBackendProviderTestBase
	{
		private const string GlossDocument = "m_idcGloss";
		private const string AnalyzeDocument = "m_idcAnalyze";
		private static readonly string s_changeMessage =
			PropertyConstants.PropertyChanged(PropertyConstants.ITexts_AddWordsToLexicon);

		private IStText m_text;
		private Mediator m_mediator;
		private PropertyTable m_propertyTable;
		private TestInterlinMaster m_master;
		private RecordClerk m_clerk;
		private StubWindow m_window;
		private StubWindow m_otherWindow;

		[OneTimeSetUp]
		public override void FixtureSetup()
		{
			base.FixtureSetup();
			NonUndoableUnitOfWorkHelper.Do(Cache.ActionHandlerAccessor, () =>
			{
				m_text = Cache.ServiceLocator.GetInstance<IStTextFactory>().Create();
				Cache.ServiceLocator.GetInstance<ITextFactory>().Create().ContentsOA = m_text;
				m_text.AddNewTextPara(null).Contents =
					TsStringUtils.MakeString(string.Empty, Cache.DefaultVernWs);
			});
		}

		[SetUp]
		public override void TestSetup()
		{
			base.TestSetup();
			m_mediator = new Mediator();
			m_propertyTable = new PropertyTable(m_mediator);
			m_propertyTable.SetProperty("cache", Cache, false);
			m_window = new StubWindow();
			m_otherWindow = new StubWindow();
			m_propertyTable.SetProperty("window", m_window, false);
			m_master = new TestInterlinMaster(m_mediator, m_propertyTable, m_text);
			m_clerk = m_master.Clerk;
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
		public void SettingChange_WhileTheGlossTabShows_PutsItsLinesInTheNewMode()
		{
			m_master.StartOnTab(InterlinMaster.TabPageSelection.Gloss);
			var glossLines = m_master.SetUpLines(GlossDocument, InterlinLineChoices.InterlinMode.Gloss);
			m_master.SubscribeToMessages();
			StoreSetting(true);

			// SUT
			Publisher.Publish(new PublisherParameterObject(s_changeMessage, true, m_window));

			Assert.That(glossLines.Mode, Is.EqualTo(InterlinLineChoices.InterlinMode.GlossAddWordsToLexicon));

			StoreSetting(false);

			// SUT
			Publisher.Publish(new PublisherParameterObject(s_changeMessage, false, m_window));

			Assert.That(glossLines.Mode, Is.EqualTo(InterlinLineChoices.InterlinMode.Gloss));
		}

		[Test]
		public void SettingChange_InAnotherWindow_LeavesTheLinesAlone()
		{
			m_master.StartOnTab(InterlinMaster.TabPageSelection.Gloss);
			var glossLines = m_master.SetUpLines(GlossDocument, InterlinLineChoices.InterlinMode.Gloss);
			m_master.SubscribeToMessages();
			StoreSetting(true);

			// SUT
			Publisher.Publish(new PublisherParameterObject(s_changeMessage, true, m_otherWindow));

			Assert.That(glossLines.Mode, Is.EqualTo(InterlinLineChoices.InterlinMode.Gloss));
		}

		[Test]
		public void SettingChange_WhileTheAnalyzeTabShows_LeavesBothDocumentsAlone()
		{
			m_master.StartOnTab(InterlinMaster.TabPageSelection.Interlinearizer);
			var glossLines = m_master.SetUpLines(GlossDocument, InterlinLineChoices.InterlinMode.Gloss);
			var analyzeLines = m_master.SetUpLines(AnalyzeDocument, InterlinLineChoices.InterlinMode.Analyze);
			m_master.SubscribeToMessages();
			StoreSetting(true);

			// SUT
			Publisher.Publish(new PublisherParameterObject(s_changeMessage, true, m_window));

			Assert.That(analyzeLines.Mode, Is.EqualTo(InterlinLineChoices.InterlinMode.Analyze));
			Assert.That(glossLines.Mode, Is.EqualTo(InterlinLineChoices.InterlinMode.Gloss),
				"the Gloss tab reads the setting when it is next shown");
		}

		[Test]
		public void DisposedMaster_ListensNoLonger()
		{
			m_master.SubscribeToMessages();
			Assert.That(Subscriber.Subscriptions[s_changeMessage], Has.Count.EqualTo(1), "precondition");

			// SUT
			m_master.Dispose();

			Assert.That(Subscriber.Subscriptions.ContainsKey(s_changeMessage), Is.False);
		}

		// Stores the value as the toggle does, telling nobody.
		private void StoreSetting(bool value)
		{
			m_propertyTable.SetProperty(PropertyConstants.ITexts_AddWordsToLexicon, value, false);
		}

		/// <summary>
		/// A main window as far as the property table and Pub/Sub can tell; a Form because the
		/// view looks for its style sheet on one.
		/// </summary>
		internal sealed class StubWindow : Form, IxWindow
		{
			public Mediator Mediator => null;
			public PropertyTable PropTable => null;
			public void SuspendIdleProcessing() { }
			public void ResumeIdleProcessing() { }
			public void SuspendWindowSizePersistence() { }
			public void ResumeWindowSizePersistence() { }
		}

		/// <summary>
		/// An InterlinMaster on a test clerk whose current text is <paramref name="stText"/>.
		/// </summary>
		internal sealed class TestInterlinMaster : InterlinMaster
		{
			private readonly IStText m_stText;

			internal TestInterlinMaster(Mediator mediator, PropertyTable propertyTable, IStText stText)
			{
				m_mediator = mediator;
				m_propertyTable = propertyTable;
				m_stText = stText;
				var configuration = new XmlDocument();
				configuration.LoadXml("<root><clerks><clerk id=\"interlinearTexts\"/></clerks>"
					+ "<parameters clerk=\"interlinearTexts\"/></root>");
				m_configurationParameters = configuration.SelectSingleNode("root/parameters");
				Clerk = new TestClerk(mediator, propertyTable, stText);
			}

			protected internal override IStText RootStText => m_stText;

			/// <summary>
			/// Puts the view on <paramref name="tab"/> before the tab control has a handle, so
			/// no tab event fires; then creates the handles.
			/// </summary>
			internal void StartOnTab(TabPageSelection tab)
			{
				m_propertyTable.SetProperty("InterlinearTab", tab.ToString(), false);
				m_tabCtrl.SelectedIndex = (int)tab;
				CreateControl();
			}

			/// <summary>
			/// Sets up the lines of the document named <paramref name="documentName"/> in
			/// <paramref name="mode"/>, as showing its tab does, and returns them.
			/// </summary>
			internal InterlinLineChoices SetUpLines(string documentName, InterlinLineChoices.InterlinMode mode)
			{
				var document = Descendants(this).OfType<InterlinDocForAnalysis>().Single(d => d.Name == documentName);
				document.Cache = Cache;
				document.PropertyTable = m_propertyTable;
				document.Vc = new InterlinDocForAnalysisVc(Cache);
				return document.SetupLineChoices("TestLines_" + documentName, "OldTestLines_" + documentName, mode);
			}

			/// <summary>
			/// Puts the current text in the Baseline pane, as showing its tab does, and
			/// returns the pane.
			/// </summary>
			internal RawTextPane ShowTextInBaseline()
			{
				var pane = Descendants(this).OfType<RawTextPane>().Single();
				pane.Cache = Cache;
				pane.Init(m_mediator, m_propertyTable, m_configurationParameters);
				pane.SetRoot(m_stText.Hvo);
				return pane;
			}

			private static IEnumerable<Control> Descendants(Control parent)
			{
				foreach (Control child in parent.Controls)
				{
					yield return child;
					foreach (var descendant in Descendants(child))
						yield return descendant;
				}
			}
		}

		private sealed class TestClerk : InterlinearTextsRecordClerk
		{
			private readonly IStText m_stText;

			internal TestClerk(Mediator mediator, PropertyTable propertyTable, IStText stText)
			{
				m_mediator = mediator;
				m_propertyTable = propertyTable;
				m_stText = stText;
			}

			public override int CurrentObjectHvo => m_stText.Hvo;

			/// <summary>The base releases a record list this clerk never had.</summary>
			protected override void Dispose(bool disposing)
			{
				if (m_list != null)
					base.Dispose(disposing);
			}
		}
	}
}
