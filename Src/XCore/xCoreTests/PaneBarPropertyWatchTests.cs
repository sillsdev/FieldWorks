// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using System.Xml;
using NUnit.Framework;
using SIL.FieldWorks.Common.FwUtils;
using static SIL.FieldWorks.Common.FwUtils.FwUtils;

namespace XCore
{
	/// <summary>
	/// How a <see cref="PaneBar"/> keeps a check box in step with its boolean property: it
	/// listens, in its own main window, for the change message of each check box it shows.
	/// </summary>
	[TestFixture]
	[Apartment(ApartmentState.STA)]
	public class PaneBarPropertyWatchTests
	{
		private const string WatchedProperty = PropertyConstants.ShowHiddenFieldsSpecificPrefix + "someTool";
		private static readonly string s_changeMessage = PropertyConstants.PropertyChanged(WatchedProperty);

		private Mediator m_mediator;
		private PropertyTable m_propertyTable;
		private PaneBar m_paneBar;
		private readonly StubMainWindow m_window = new StubMainWindow();
		private readonly StubMainWindow m_otherWindow = new StubMainWindow();

		[SetUp]
		public void SetUp()
		{
			m_mediator = new Mediator();
			m_propertyTable = new PropertyTable(m_mediator) { LocalSettingsId = "TestLocal" };
			m_propertyTable.SetProperty("window", m_window, false);
			m_paneBar = new PaneBar();
			m_paneBar.Init(null, null, m_mediator, m_propertyTable);
			m_paneBar.AddGroup(MakeGroup());
		}

		[TearDown]
		public void TearDown()
		{
			if (!m_paneBar.IsDisposed)
				m_paneBar.Dispose();
			m_propertyTable.Dispose();
			m_mediator.Dispose();
		}

		[Test]
		public void PropertyChange_InTheBarsWindow_RedrawsItsCheckBox()
		{
			SetWatchedProperty(true);
			Assert.That(CheckBox().Checked, Is.False, "precondition: nothing has told the bar yet");

			// SUT
			Publisher.Publish(new PublisherParameterObject(s_changeMessage, true, m_window));

			Assert.That(CheckBox().Checked, Is.True);
		}

		[Test]
		public void PropertyChange_InAnotherWindow_LeavesTheCheckBoxAlone()
		{
			SetWatchedProperty(true);

			// SUT
			Publisher.Publish(new PublisherParameterObject(s_changeMessage, true, m_otherWindow));

			Assert.That(CheckBox().Checked, Is.False);
		}

		[Test]
		public void ReloadedBar_ListensOnce_AndADisposedBarNotAtAll()
		{
			// SUT
			m_paneBar.AddGroup(MakeGroup());

			Assert.That(Subscriber.Subscriptions[s_changeMessage], Has.Count.EqualTo(1));
			SetWatchedProperty(true);
			Publisher.Publish(new PublisherParameterObject(s_changeMessage, true, m_window));
			Assert.That(CheckBox().Checked, Is.True, "the reloaded bar's check box listens");

			// SUT
			m_paneBar.Dispose();

			Assert.That(Subscriber.Subscriptions.ContainsKey(s_changeMessage), Is.False);
		}

		// Stores the value as the toggle does, telling nobody.
		private void SetWatchedProperty(bool value)
		{
			m_propertyTable.SetProperty(WatchedProperty, value, PropertyTable.SettingsGroup.LocalSettings, false);
		}

		// A pane bar's group holding one check-box item.
		private ChoiceGroup MakeGroup()
		{
			var doc = new XmlDocument();
			doc.LoadXml(string.Format("<menu id=\"PaneBar-Test\" label=\"\"><item label=\"Show Hidden Fields\""
				+ " boolProperty=\"{0}\" defaultVisible=\"true\" settingsGroup=\"local\"/></menu>", WatchedProperty));
			var group = new ChoiceGroup(m_mediator, m_propertyTable, null, doc.DocumentElement, null);
			group.Add(new BoolPropertyChoice(m_mediator, m_propertyTable, doc.DocumentElement.FirstChild, null, group));
			return group;
		}

		private CheckBox CheckBox()
		{
			return Descendants(m_paneBar).OfType<CheckBox>().Single();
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
}
