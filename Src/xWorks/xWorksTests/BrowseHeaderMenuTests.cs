// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System.Linq;
using System.Windows.Forms;
using System.Xml;
using NUnit.Framework;
using SIL.FieldWorks.Common.Controls;
using SIL.FieldWorks.Common.Widgets;
using SIL.FieldWorks.Filters;
using SIL.LCModel;
using SIL.Utils;
using XCore;

namespace SIL.FieldWorks.XWorks
{
	/// <summary>
	/// The menu on a list's column header. Its two sort commands act on the column whose
	/// header was right-clicked, in that list only.
	/// </summary>
	[TestFixture]
	public class BrowseHeaderMenuTests : XWorksAppTestBase
	{
		private const string SortedFromEnd = "CmdSortedFromEnd";
		private const string SortedByLength = "CmdSortedByLength";

		private MockFwXWindow m_mockWindow;
		// The Phonological Rules list of the main window, which is always sorted.
		private BrowseViewer m_rules;
		// The list of the natural-class chooser, which starts with no sort.
		private FlatListView m_chooserList;
		private BrowseViewer m_naturalClasses;
		private int m_rulesSorts;
		private int m_naturalClassesSorts;

		protected override void Init()
		{
			m_application = new MockFwXApp(new MockFwManager { Cache = Cache }, null, null);
		}

		[SetUp]
		public void OpenPhonologicalRulesAndAChooserList()
		{
			m_mockWindow = new MockFwXWindow(m_application, m_configFilePath);
			m_window = m_mockWindow;
			m_mockWindow.Init(Cache);
			m_mockWindow.PropTable.RemoveLocalAndGlobalSettings();
			m_mockWindow.ProcessPendingItems();
			m_mockWindow.LoadUI(m_configFilePath);
			m_mockWindow.ActivateTool("PhonologicalRuleEdit");
			m_rules = FindViewer(m_mockWindow);
			Assert.That(m_rules, Is.Not.Null, "the tool shows its rules in a list");
			Assert.That(m_rules.Sorter, Is.Not.Null, "a list of the main window is always sorted");

			// No column of the chooser's list allows sorting by length, so this copy of its
			// definition lets one.
			var definition = m_mockWindow.PropTable.GetValue<XmlNode>("WindowConfiguration").SelectSingleNode(
				"controls/parameters/guicontrol[@id='RuleNaturalClassFlatList']/parameters").CloneNode(true);
			((XmlElement)definition.SelectSingleNode("columns/column[@label='Abbreviation']"))
				.SetAttribute("cansortbylength", "true");
			m_chooserList = new FlatListView();
			m_chooserList.Initialize(Cache, FontHeightAdjuster.StyleSheetFromPropertyTable(m_mockWindow.PropTable),
				m_mockWindow.Mediator, m_mockWindow.PropTable, definition, Enumerable.Empty<ICmObject>());
			m_naturalClasses = m_chooserList.Controls.OfType<BrowseViewer>().Single();
			Assert.That(m_naturalClasses.Sorter, Is.Null, "the chooser's list starts with no sort");

			m_rulesSorts = m_naturalClassesSorts = 0;
			m_rules.SorterChanged += (sender, e) => m_rulesSorts++;
			m_naturalClasses.SorterChanged += (sender, e) => m_naturalClassesSorts++;
		}

		[TearDown]
		public void CloseWindow()
		{
			m_chooserList?.Dispose();
			m_chooserList = null;
			m_naturalClasses = null;
			m_rules = null;
			m_mockWindow.PropTable.RemoveLocalAndGlobalSettings();
			m_mockWindow.Mediator.RemoveColleague(m_mockWindow);
			m_mockWindow.Dispose();
			m_mockWindow = null;
			m_window = null;
		}

		[Test]
		public void SortedFromEnd_SetsItsColumn_AndSortsTheListAgain()
		{
			Assert.That(HeaderMenuItem(m_rules, "Name", SortedFromEnd).GetDisplayProperties().Checked, Is.False);

			HeaderMenuItem(m_rules, "Name", SortedFromEnd).OnClick(null, null);

			Assert.That(Comparer(m_rules, "Name").SortedFromEnd, Is.True);
			Assert.That(Comparer(m_rules, "Description").SortedFromEnd, Is.False, "another column keeps its setting");
			Assert.That(m_rulesSorts, Is.EqualTo(1));
			Assert.That(HeaderMenuItem(m_rules, "Name", SortedFromEnd).GetDisplayProperties().Checked, Is.True);
		}

		[Test]
		public void SortedFromEnd_OnAListWithNoSort_SetsItsColumnWithoutSorting()
		{
			HeaderMenuItem(m_naturalClasses, "Name", SortedFromEnd).OnClick(null, null);

			Assert.That(Comparer(m_naturalClasses, "Name").SortedFromEnd, Is.True);
			Assert.That(m_naturalClasses.Sorter, Is.Null);
			Assert.That(m_naturalClassesSorts, Is.EqualTo(0));
			Assert.That(HeaderMenuItem(m_naturalClasses, "Name", SortedFromEnd).GetDisplayProperties().Checked, Is.True);
		}

		[Test]
		public void SortedFromEnd_InOneList_LeavesTheOtherListOfTheWindowAlone()
		{
			HeaderMenuItem(m_naturalClasses, "Name", SortedFromEnd).OnClick(null, null);
			m_mockWindow.ProcessPendingItems();

			Assert.That(m_rules.FilterBar.ColumnInfo.Select(column => Comparer(column).SortedFromEnd), Has.All.False);
			Assert.That(m_rulesSorts, Is.EqualTo(0));
			Assert.That(m_mockWindow.PropTable.PropertyExists("SortedFromEnd"), Is.False, "the command sets no property");
		}

		[Test]
		public void SortedByLength_IsOfferedOnlyOnAColumnThatAllowsIt()
		{
			var refused = HeaderMenuItem(m_naturalClasses, "Name", SortedByLength).GetDisplayProperties();
			var offered = HeaderMenuItem(m_naturalClasses, "Abbreviation", SortedByLength).GetDisplayProperties();

			Assert.That(refused.Visible, Is.False);
			Assert.That(offered.Visible, Is.True);
			Assert.That(offered.Enabled, Is.True);
			Assert.That(offered.Checked, Is.False);

			HeaderMenuItem(m_naturalClasses, "Abbreviation", SortedByLength).OnClick(null, null);

			Assert.That(Comparer(m_naturalClasses, "Abbreviation").SortedByLength, Is.True);
			Assert.That(HeaderMenuItem(m_naturalClasses, "Abbreviation", SortedByLength).GetDisplayProperties().Checked,
				Is.True);
		}

		// The header menu's item for a command, with the menu raised as a right-click on the
		// header of the named column raises it.
		private CommandChoice HeaderMenuItem(BrowseViewer list, string columnLabel, string commandId)
		{
			var menu = m_mockWindow.GetChoiceGroupForMenu("mnuBrowseHeader");
			menu.IsRaisedOnTarget = true;
			menu.TargetAuthority = new BrowseViewer.HeaderMenuAuthority(list, Column(list, columnLabel));
			menu.PopulateNow();
			return menu.Cast<CommandChoice>().Single(item => item.CommandObject.Id == commandId);
		}

		private static FilterSortItem Column(BrowseViewer list, string label)
		{
			return list.FilterBar.ColumnInfo.Single(
				column => XmlUtils.GetOptionalAttributeValue(column.Spec, "label") == label);
		}

		private static StringFinderCompare Comparer(BrowseViewer list, string columnLabel)
			=> Comparer(Column(list, columnLabel));

		private static StringFinderCompare Comparer(FilterSortItem column)
			=> (StringFinderCompare)((GenRecordSorter)column.Sorter).Comparer;

		private static BrowseViewer FindViewer(Control parent)
		{
			foreach (Control child in parent.Controls)
			{
				var viewer = child as BrowseViewer ?? FindViewer(child);
				if (viewer != null)
					return viewer;
			}
			return null;
		}
	}
}
