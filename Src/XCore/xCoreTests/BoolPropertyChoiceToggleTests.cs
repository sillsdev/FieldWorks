// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System;
using System.Collections.Generic;
using System.Xml;
using NUnit.Framework;
using SIL.FieldWorks.Common.FwUtils;
using static SIL.FieldWorks.Common.FwUtils.FwUtils;

namespace XCore
{
	/// <summary>
	/// How <see cref="BoolPropertyChoice.OnClick"/> tells listeners about the property it
	/// toggles: through Pub/Sub, in its own window, whatever the property.
	/// </summary>
	[TestFixture]
	public class BoolPropertyChoiceToggleTests
	{
		private const string ToolProperty = PropertyConstants.ShowHiddenFieldsSpecificPrefix + "someTool";
		private const string ShowDictionaryPreview = "Show_DictionaryPubPreview";
		private const string InventedProperty = "toggledThing";

		private static readonly string[] s_properties =
		{
			ToolProperty, PropertyConstants.ShowHiddenFields, PropertyConstants.ITexts_AddWordsToLexicon,
			PropertyConstants.ShowFailingItems_lexiconClassifiedDictionary, PropertyConstants.ShowInvisibleSpaces,
			PropertyConstants.ClickInvisibleSpace, ShowDictionaryPreview, InventedProperty
		};

		private Mediator m_mediator;
		private PropertyTable m_propertyTable;
		private PropertyChangeSpy m_spy;
		private readonly StubMainWindow m_window = new StubMainWindow();
		private readonly StubMainWindow m_otherWindow = new StubMainWindow();
		private readonly List<object> m_heard = new List<object>();
		private readonly List<object> m_heardInOtherWindow = new List<object>();

		[SetUp]
		public void SetUp()
		{
			m_mediator = new Mediator();
			m_spy = new PropertyChangeSpy();
			m_mediator.AddColleague(m_spy);
			// With a local settings id, listeners are told the property's own name.
			m_propertyTable = new PropertyTable(m_mediator) { LocalSettingsId = "TestLocal" };
			m_propertyTable.SetProperty("window", m_window, false);
			m_heard.Clear();
			m_heardInOtherWindow.Clear();
			foreach (var property in s_properties)
			{
				Subscriber.Subscribe(PropertyConstants.PropertyChanged(property), Hear, m_window);
				Subscriber.Subscribe(PropertyConstants.PropertyChanged(property), HearInOtherWindow, m_otherWindow);
			}
		}

		[TearDown]
		public void TearDown()
		{
			foreach (var property in s_properties)
			{
				Subscriber.Unsubscribe(PropertyConstants.PropertyChanged(property), Hear);
				Subscriber.Unsubscribe(PropertyConstants.PropertyChanged(property), HearInOtherWindow);
			}
			m_mediator.RemoveColleague(m_spy);
			m_propertyTable.Dispose();
			m_mediator.Dispose();
		}

		[Test]
		public void Toggle_OfAToolsShowHiddenFields_PublishesEachNewValueInItsOwnWindow()
		{
			var choice = MakeChoice(ToolProperty, "settingsGroup=\"local\"");

			// SUT
			choice.OnClick(null, EventArgs.Empty);
			choice.OnClick(null, EventArgs.Empty);

			Assert.That(m_heard, Is.EqualTo(new object[] { true, false }));
			Assert.That(m_heardInOtherWindow, Is.Empty);
			Assert.That(m_propertyTable.GetBoolProperty(ToolProperty, true, PropertyTable.SettingsGroup.LocalSettings),
				Is.False, "the property holds the last value published");
			DrainMediator();
			Assert.That(m_spy.Names, Is.Empty, "the Mediator is not told of the toggle as well");
		}

		[Test]
		public void Toggle_OfTheViewMenusShowHiddenFields_PublishesInItsOwnWindow()
		{
			var choice = MakeChoice(PropertyConstants.ShowHiddenFields, string.Empty);

			// SUT
			choice.OnClick(null, EventArgs.Empty);

			Assert.That(m_heard, Is.EqualTo(new object[] { true }));
			Assert.That(m_heardInOtherWindow, Is.Empty);
			DrainMediator();
			Assert.That(m_spy.Names, Is.Empty, "the Mediator is not told of the toggle as well");
		}

		[TestCase(PropertyConstants.ITexts_AddWordsToLexicon)]
		[TestCase(PropertyConstants.ShowFailingItems_lexiconClassifiedDictionary)]
		[TestCase(PropertyConstants.ShowInvisibleSpaces)]
		[TestCase(PropertyConstants.ClickInvisibleSpace)]
		public void Toggle_OfAViewSetting_PublishesEachNewValueInItsOwnWindow(string property)
		{
			var choice = MakeChoice(property, "settingsGroup=\"local\"");

			// SUT
			choice.OnClick(null, EventArgs.Empty);
			choice.OnClick(null, EventArgs.Empty);

			Assert.That(m_heard, Is.EqualTo(new object[] { true, false }));
			Assert.That(m_heardInOtherWindow, Is.Empty);
			DrainMediator();
			Assert.That(m_spy.Names, Is.Empty, "the Mediator is not told of the toggle as well");
		}

		[TestCase(ShowDictionaryPreview)]
		[TestCase(InventedProperty)]
		public void Toggle_OfAnItemWithNoSettingsGroup_PublishesEachNewValueInItsOwnWindow(string property)
		{
			var choice = MakeChoice(property, string.Empty);

			// SUT
			choice.OnClick(null, EventArgs.Empty);
			choice.OnClick(null, EventArgs.Empty);

			Assert.That(m_heard, Is.EqualTo(new object[] { true, false }));
			Assert.That(m_heardInOtherWindow, Is.Empty);
			DrainMediator();
			Assert.That(m_spy.Names, Is.Empty, "the Mediator is not told of the toggle as well");
		}

		// The choice a menu or pane bar builds for a boolProperty item.
		private BoolPropertyChoice MakeChoice(string property, string otherAttributes)
		{
			var doc = new XmlDocument();
			doc.LoadXml(string.Format("<item label=\"Toggle\" boolProperty=\"{0}\" {1}/>", property, otherAttributes));
			return new BoolPropertyChoice(m_mediator, m_propertyTable, doc.DocumentElement, null, null);
		}

		private void DrainMediator()
		{
			for (var i = 0; m_mediator.JobItems > 0; i++)
			{
				Assert.That(i, Is.LessThan(100), "Mediator queue did not drain");
				m_mediator.ProcessItem();
			}
		}

		private void Hear(object newValue)
		{
			m_heard.Add(newValue);
		}

		private void HearInOtherWindow(object newValue)
		{
			m_heardInOtherWindow.Add(newValue);
		}
	}
}
