// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System;
using System.Threading;
using System.Windows.Forms;
using System.Xml;
using NUnit.Framework;

namespace XCore
{
	/// <summary>
	/// How a <see cref="MultiPane"/> follows the boolean property that shows or hides its
	/// first pane: it listens, in its own main window, for a toggle of that property.
	/// </summary>
	[TestFixture]
	[Apartment(ApartmentState.STA)]
	public class MultiPaneFirstPaneTests
	{
		private const string FirstPaneId = "previewPane";
		private const string FirstPaneProperty = "Show_" + FirstPaneId;

		private Mediator m_mediator;
		private PropertyTable m_propertyTable;
		private MultiPane m_multiPane;
		private int m_firstPaneChanges;

		[SetUp]
		public void SetUp()
		{
			m_mediator = new Mediator();
			m_propertyTable = MakePropertyTable(m_mediator);
			m_multiPane = MakeMultiPane(m_mediator, m_propertyTable, FirstPaneId);
			m_firstPaneChanges = 0;
			m_multiPane.ShowFirstPaneChanged += (sender, e) => m_firstPaneChanges++;
		}

		[TearDown]
		public void TearDown()
		{
			m_multiPane.Dispose();
			m_propertyTable.Dispose();
			m_mediator.Dispose();
		}

		[Test]
		public void Toggle_HidesThenShowsTheFirstPane()
		{
			var toggle = MakeToggle(m_mediator, m_propertyTable, FirstPaneProperty);
			Assert.That(m_multiPane.Panel1Collapsed, Is.False, "precondition: the property starts true");

			// SUT
			toggle.OnClick(null, EventArgs.Empty);

			Assert.That(m_multiPane.Panel1Collapsed, Is.True);
			Assert.That(m_firstPaneChanges, Is.EqualTo(1));

			// SUT
			toggle.OnClick(null, EventArgs.Empty);

			Assert.That(m_multiPane.Panel1Collapsed, Is.False);
			Assert.That(m_firstPaneChanges, Is.EqualTo(2));
		}

		[Test]
		public void Toggle_ReachesEveryPaneBuiltOnTheWindowsPropertyTable()
		{
			// A pop-up tool window builds its pane on its main window's property table.
			using (var popupPane = MakeMultiPane(m_mediator, m_propertyTable, FirstPaneId))
			{
				// SUT
				MakeToggle(m_mediator, m_propertyTable, FirstPaneProperty).OnClick(null, EventArgs.Empty);

				Assert.That(m_multiPane.Panel1Collapsed, Is.True);
				Assert.That(popupPane.Panel1Collapsed, Is.True);
			}
		}

		[Test]
		public void Toggle_InAnotherWindow_LeavesThePaneAlone()
		{
			using (var otherMediator = new Mediator())
			using (var otherPropertyTable = MakePropertyTable(otherMediator))
			{
				// SUT
				MakeToggle(otherMediator, otherPropertyTable, FirstPaneProperty).OnClick(null, EventArgs.Empty);

				Assert.That(otherPropertyTable.GetBoolProperty(FirstPaneProperty, true), Is.False,
					"the other window's property was toggled");
			}
			Assert.That(m_multiPane.Panel1Collapsed, Is.False);
			Assert.That(m_firstPaneChanges, Is.EqualTo(0));
		}

		[Test]
		public void Toggle_OfAnotherPanesProperty_LeavesThePaneAlone()
		{
			m_propertyTable.SetProperty("Show_otherPane", true, PropertyTable.SettingsGroup.LocalSettings, false);

			// SUT
			MakeToggle(m_mediator, m_propertyTable, "Show_otherPane").OnClick(null, EventArgs.Empty);

			Assert.That(m_multiPane.Panel1Collapsed, Is.False);
			Assert.That(m_firstPaneChanges, Is.EqualTo(0));
		}

		[Test]
		public void DisposedPane_DoesNotListen()
		{
			// SUT
			m_multiPane.Dispose();

			MakeToggle(m_mediator, m_propertyTable, FirstPaneProperty).OnClick(null, EventArgs.Empty);
			Assert.That(m_firstPaneChanges, Is.EqualTo(0));
		}

		// A main window's property table, holding the first-pane property as an area's
		// default properties define it: true, in the local settings.
		private static PropertyTable MakePropertyTable(Mediator mediator)
		{
			var propertyTable = new PropertyTable(mediator) { LocalSettingsId = "TestLocal" };
			propertyTable.SetProperty("window", new StubMainWindow(), false);
			propertyTable.SetProperty(FirstPaneProperty, true, PropertyTable.SettingsGroup.LocalSettings, false);
			return propertyTable;
		}

		// A pane of two controls whose first control's parameters have the given id.
		private static MultiPane MakeMultiPane(Mediator mediator, PropertyTable propertyTable, string firstPaneId)
		{
			const string loader = "<dynamicloaderinfo assemblyPath=\"xCoreTests.dll\" class=\"XCore.StubPane\"/>";
			var doc = new XmlDocument();
			doc.LoadXml(string.Format("<parameters area=\"lexicon\" id=\"TestMultiPane\">"
				+ "<control>{0}<parameters id=\"{1}\"/></control><control>{0}<parameters/></control></parameters>",
				loader, firstPaneId));
			var multiPane = new MultiPane();
			multiPane.Init(mediator, propertyTable, doc.DocumentElement);
			return multiPane;
		}

		// The choice a menu builds for the item that shows or hides a first pane.
		private static BoolPropertyChoice MakeToggle(Mediator mediator, PropertyTable propertyTable, string property)
		{
			var doc = new XmlDocument();
			doc.LoadXml(string.Format("<item label=\"Show First Pane\" boolProperty=\"{0}\"/>", property));
			return new BoolPropertyChoice(mediator, propertyTable, doc.DocumentElement, null, null);
		}
	}

	/// <summary>A control a <see cref="MultiPane"/> can host as one of its two panes.</summary>
	internal sealed class StubPane : UserControl, IxCoreColleague, IXCoreUserControl
	{
		public string AccName => "StubPane";
		public void Init(Mediator mediator, PropertyTable propertyTable, XmlNode configurationParameters) { }
		public IxCoreColleague[] GetMessageTargets() => new IxCoreColleague[] { this };
		public bool ShouldNotCall => IsDisposed;
		public int Priority => (int)ColleaguePriority.Medium;
	}
}
