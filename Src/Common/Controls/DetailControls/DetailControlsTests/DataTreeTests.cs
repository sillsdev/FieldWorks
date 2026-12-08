// Copyright (c) 2016 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using System.Xml;
using NUnit.Framework;
using SIL.LCModel.Core.Text;
using SIL.FieldWorks.Common.FwUtils;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Infrastructure;
using SIL.LCModel.Utils;
using XCore;

namespace SIL.FieldWorks.Common.Framework.DetailControls
{
	/// <summary></summary>
	[TestFixture]
	public class DataTreeTests : MemoryOnlyBackendProviderRestoredForEachTestTestBase
	{
		private Inventory m_parts;
		private Inventory m_layouts;

		private ILexEntry m_entry; // test object.
		private Mediator m_mediator;
		private PropertyTable m_propertyTable;
		private DataTree m_dtree;
		private Form m_parent;

		private sealed class ScrollTestDataTree : DataTree
		{
			protected override void OnPaint(PaintEventArgs e)
			{
			}
		}

		private CustomFieldForTest m_customField;
		#region Fixture Setup and Teardown
		internal static Inventory GenerateParts()
		{
			string partDirectory = Path.Combine(FwDirectoryFinder.SourceDirectory,
				@"Common/Controls/DetailControls/DetailControlsTests");

			var keyAttrs = new Dictionary<string, string[]>();
			keyAttrs["part"] = new[] {"id"};

			var parts = new Inventory(new string[] {partDirectory},
				"*Parts.xml", "/PartInventory/bin/*", keyAttrs, "DetailTreeTests", Path.GetTempPath());

			return parts;
		}

		internal static Inventory GenerateLayouts()
		{
			string partDirectory = Path.Combine(FwDirectoryFinder.SourceDirectory,
				@"Common/Controls/DetailControls/DetailControlsTests");

			Dictionary<string, string[]> keyAttrs = new Dictionary<string, string[]>();
			keyAttrs["layout"] = new[] {"class", "type", "name" };
			keyAttrs["group"] = new[] {"label"};
			keyAttrs["part"] = new[] {"ref"};

			var layouts = new Inventory(new[] {partDirectory},
				"*.fwlayout", "/LayoutInventory/*", keyAttrs, "DetailTreeTests", Path.GetTempPath());

			return layouts;
		}

		/// ------------------------------------------------------------------------------------
		/// <summary>
		/// Setups this instance.
		/// </summary>
		/// ------------------------------------------------------------------------------------
		public override void FixtureSetup()
		{
			base.FixtureSetup();

			m_layouts = GenerateLayouts();
			m_parts = GenerateParts();
		}
		#endregion

		private static DataTree CreateScrollableDataTree(Form parent)
		{
			var dataTree = new ScrollTestDataTree();
			parent.Size = new Size(400, 200);
			dataTree.Dock = DockStyle.Fill;
			parent.Controls.Add(dataTree);

			for (int i = 0; i < 12; i++)
			{
				var slice = new Slice(new Panel { Dock = DockStyle.Fill })
				{
					Visible = true,
					Size = new Size(360, 50),
					Location = new Point(0, i * 50)
				};
				dataTree.Controls.Add(slice);
				slice.Install(dataTree);
			}

			parent.Show();
			Application.DoEvents();
			return dataTree;
		}

		#region Test setup and teardown
		/// ------------------------------------------------------------------------------------
		/// <summary>
		/// Create DataTree and parent form
		/// </summary>
		/// ------------------------------------------------------------------------------------
		public override void TestSetup()
		{
			base.TestSetup();

			m_customField = new CustomFieldForTest(Cache, "testField", "testField", LexEntryTags.kClassId,
				CellarPropertyType.String, Guid.Empty);
			// base.TestSetup() may already start a unit-of-work; avoid nesting NonUndoable tasks.
			m_entry = Cache.ServiceLocator.GetInstance<ILexEntryFactory>().Create();
			m_entry.CitationForm.VernacularDefaultWritingSystem = TsStringUtils.MakeString("rubbish", Cache.DefaultVernWs);
			// We set both alternatives because currently the default part for Bibliography uses vernacular,
			// but I think this will probably get fixed. Anyway, this way the test is robust.
			m_entry.Bibliography.SetAnalysisDefaultWritingSystem("My rubbishy bibliography");
			m_entry.Bibliography.SetVernacularDefaultWritingSystem("My rubbishy bibliography");

			m_dtree = new DataTree();
			m_mediator = new Mediator();
			m_propertyTable = new PropertyTable(m_mediator);
			m_dtree.Init(m_mediator, m_propertyTable, null);
			m_parent = new Form();
			m_parent.Controls.Add(m_dtree);
		}

		/// ------------------------------------------------------------------------------------
		/// <summary>
		/// Close and dispose DataTree and parent form
		/// </summary>
		/// ------------------------------------------------------------------------------------
		public override void TestTearDown()
		{
			if (m_customField != null && Cache != null && Cache.MainCacheAccessor.MetaDataCache != null)
			{
				m_customField.Dispose();
				m_customField = null;
			}

			// m_dtree gets disposed from m_parent because it's part of its Controls
			if (m_parent != null)
			{
				m_parent.Close();
				m_parent.Dispose();
			}
			if (m_propertyTable != null)
			{
				m_propertyTable.Dispose();
				m_propertyTable = null;
			}
			if (m_mediator != null)
			{
				m_mediator.Dispose();
				m_mediator = null;
			}

			base.TestTearDown();
		}
		#endregion

		/// <summary></summary>
		[Test]
		public void OneStringAttr()
		{
			m_dtree.Initialize(Cache, false, m_layouts, m_parts);
			m_dtree.ShowObject(m_entry, "CfOnly", null, m_entry, false);
			Assert.That(m_dtree.Controls.Count, Is.EqualTo(1));
			Assert.That((m_dtree.Controls[0] as Slice).Label, Is.EqualTo("CitationForm"));
			// Enhance JohnT: there are more things we could test about this slice,
			// such as the presence and contents and initial selection of the view,
			// but this round of tests is mainly aimed at the process of interpreting
			// layouts and parts to get slices.
		}

		/// <summary></summary>
		[Test]
		public void TwoStringAttr()
		{
			m_dtree.Initialize(Cache, false, m_layouts, m_parts);
			m_dtree.ShowObject(m_entry, "CfAndBib", null, m_entry, false);
			Assert.That(m_dtree.Controls.Count, Is.EqualTo(2));
			Assert.That((m_dtree.Controls[0] as Slice).Label, Is.EqualTo("CitationForm"));
			Assert.That((m_dtree.Controls[1] as Slice).Label, Is.EqualTo("Bibliography"));
		}

		[Test]
		public void ShowHiddenFieldsChanged_ForTheTreesOwnProperty_ShowsTheHiddenFields()
		{
			m_dtree.Initialize(Cache, false, m_layouts, m_parts);
			m_dtree.ShowObject(m_entry, "CfOnly", null, m_entry, false);
			Assert.That(m_dtree.Controls.Count, Is.EqualTo(1), "precondition: Bibliography is hidden");

			// SUT: a tree showing an entry follows Lexicon Edit's property.
			m_dtree.ShowHiddenFieldsChanged(PropertyConstants.ShowHiddenFieldsSpecificPrefix + "lexiconEdit", true);

			Assert.That(m_dtree.ShowingAllFields, Is.True);
			Assert.That(m_dtree.Controls.Count, Is.EqualTo(2));
			Assert.That((m_dtree.Controls[1] as Slice).Label, Is.EqualTo("Bibliography"));
		}

		[Test]
		public void ShowHiddenFieldsChanged_ForAnotherToolsProperty_ChangesNothing()
		{
			m_dtree.Initialize(Cache, false, m_layouts, m_parts);
			m_dtree.ShowObject(m_entry, "CfOnly", null, m_entry, false);

			// SUT
			m_dtree.ShowHiddenFieldsChanged(PropertyConstants.ShowHiddenFieldsSpecificPrefix + "interlinearEdit", true);

			Assert.That(m_dtree.ShowingAllFields, Is.False);
			Assert.That(m_dtree.Controls.Count, Is.EqualTo(1));
		}

		[Test]
		public void CfAndBib_SemanticSliceBaselineCapturesStableBindingsAndFocusOrder()
		{
			m_dtree.Initialize(Cache, false, m_layouts, m_parts);
			m_dtree.ShowObject(m_entry, "CfAndBib", null, m_entry, false);
			Assert.That(m_dtree.Controls.Count, Is.EqualTo(2));

			AssertSemanticSlice(
				m_dtree.Controls[0] as Slice,
				0,
				"CitationForm",
				"CitationForm",
				LexEntryTags.kflidCitationForm,
				"multistring",
				null);
			AssertSemanticSlice(
				m_dtree.Controls[1] as Slice,
				1,
				"Bibliography",
				"Bibliography",
				LexEntryTags.kflidBibliography,
				"multistring",
				"ifdata");
		}

		/// <summary>
		/// Captures the normalized semantic snapshot that the Avalonia first-slice parity path
		/// must reproduce, and proves the snapshot is
		/// deterministic across realizations. Every expected value here is already proven by
		/// <see cref="CfAndBib_SemanticSliceBaselineCapturesStableBindingsAndFocusOrder"/>; this test
		/// only locks the reusable snapshot format used by parity comparison.
		/// </summary>
		[Test]
		public void SemanticSnapshot_CfAndBib_IsStableAndCapturesAvaloniaParityBaseline()
		{
			m_dtree.Initialize(Cache, false, m_layouts, m_parts);
			m_dtree.ShowObject(m_entry, "CfAndBib", null, m_entry, false);
			Assert.That(m_dtree.Controls.Count, Is.EqualTo(2));

			int cfFlid = Cache.MetaDataCacheAccessor.GetFieldId2(LexEntryTags.kClassId, "CitationForm", true);
			int bibFlid = Cache.MetaDataCacheAccessor.GetFieldId2(LexEntryTags.kClassId, "Bibliography", true);
			string expected =
				$"#0 | label=CitationForm | field=CitationForm | flid={cfFlid} | editor=multistring | vis= | a11y=CitationForm" + Environment.NewLine +
				$"#1 | label=Bibliography | field=Bibliography | flid={bibFlid} | editor=multistring | vis=ifdata | a11y=Bibliography" + Environment.NewLine;

			string snapshot = BuildSemanticSnapshot();
			Assert.That(snapshot, Is.EqualTo(expected), "Avalonia parity baseline (semantic snapshot) changed.");

			// Determinism: realizing the same object again must yield a byte-for-byte identical snapshot,
			// which is the property the Avalonia parity comparison relies on.
			m_dtree.ShowObject(m_entry, "CfAndBib", null, m_entry, false);
			Assert.That(BuildSemanticSnapshot(), Is.EqualTo(snapshot),
				"Semantic snapshot must be deterministic across realizations.");
		}

		/// <summary></summary>
		[Test]
		public void LabelAbbreviations()
		{
			m_dtree.Initialize(Cache, false, m_layouts, m_parts);
			m_dtree.ShowObject(m_entry, "Abbrs", null, m_entry, false);

			Assert.That(m_dtree.Controls.Count, Is.EqualTo(3));
			// 1) Test that labels that are not in "LabelAbbreviations" stringTable
			//		are abbreviated by being truncated to 4 characters.
			Assert.That((m_dtree.Controls[0] as Slice).Label, Is.EqualTo("CitationForm"));
			string abbr1 = StringTable.Table.GetString((m_dtree.Controls[0] as Slice).Label, "LabelAbbreviations");
			Assert.That(abbr1, Is.EqualTo("*" + (m_dtree.Controls[0] as Slice).Label + "*"));	// verify it's not in the table.
			Assert.That((m_dtree.Controls[0] as Slice).Abbreviation, Is.EqualTo("Cita"));		// verify truncation took place.
			// 2) Test that a label in "LabelAbbreviations" defaults to its string table entry.
			Assert.That((m_dtree.Controls[1] as Slice).Label, Is.EqualTo("Citation Form"));
			string abbr2 = StringTable.Table.GetString((m_dtree.Controls[1] as Slice).Label, "LabelAbbreviations");
			Assert.That(abbr2 == "*" + (m_dtree.Controls[1] as Slice).Label + "*", Is.False); // verify it IS in the table
			Assert.That((m_dtree.Controls[1] as Slice).Abbreviation, Is.EqualTo(abbr2));		// should be identical
			// 3) Test that a label with an "abbr" attribute overrides default abbreviation.
			Assert.That((m_dtree.Controls[2] as Slice).Label, Is.EqualTo("Citation Form"));
			Assert.That((m_dtree.Controls[2] as Slice).Abbreviation, Is.EqualTo("!?"));
			Assert.That(abbr2 == (m_dtree.Controls[2] as Slice).Abbreviation, Is.False);
		}

		private void AssertSemanticSlice(
			Slice slice,
			int focusOrder,
			string label,
			string field,
			int flid,
			string editor,
			string visibility)
		{
			Assert.That(slice, Is.Not.Null, "Expected a realized slice at focus order {0}.", focusOrder);
			Assert.That(m_dtree.Controls.IndexOf(slice), Is.EqualTo(focusOrder));
			Assert.That(slice.Label, Is.EqualTo(label));
			Assert.That(slice.Object.Hvo, Is.EqualTo(m_entry.Hvo));
			Assert.That(slice.Object.ClassID, Is.EqualTo(LexEntryTags.kClassId));
			Assert.That(slice.ConfigurationNode.Attributes["field"].Value, Is.EqualTo(field));
			Assert.That(Cache.MetaDataCacheAccessor.GetFieldId2(LexEntryTags.kClassId, field, true), Is.EqualTo(flid));
			Assert.That(slice.ConfigurationNode.Attributes["editor"].Value, Is.EqualTo(editor));
			Assert.That(slice.CallerNode.Attributes["visibility"]?.Value, Is.EqualTo(visibility));
			Assert.That(slice.Expansion, Is.EqualTo(DataTree.TreeItemState.ktisFixed));
			Assert.That(slice.Control.AccessibleName, Is.EqualTo(label));
		}

		/// <summary>
		/// Builds a deterministic, normalized semantic snapshot of the currently realized slices.
		/// One line per slice: focus order, label, field, flid, editor kind, visibility, and
		/// accessibility name. This is the reusable format the Avalonia parity comparison keys on.
		/// </summary>
		private string BuildSemanticSnapshot()
		{
			var sb = new System.Text.StringBuilder();
			for (int i = 0; i < m_dtree.Controls.Count; i++)
			{
				var slice = m_dtree.Controls[i] as Slice;
				if (slice == null)
					continue;
				string field = slice.ConfigurationNode?.Attributes?["field"]?.Value ?? "";
				int flid = string.IsNullOrEmpty(field)
					? 0
					: Cache.MetaDataCacheAccessor.GetFieldId2(slice.Object.ClassID, field, true);
				string editor = slice.ConfigurationNode?.Attributes?["editor"]?.Value ?? "";
				string vis = slice.CallerNode?.Attributes?["visibility"]?.Value ?? "";
				string a11y = slice.Control?.AccessibleName ?? "";
				sb.AppendLine($"#{i} | label={slice.Label} | field={field} | flid={flid} | editor={editor} | vis={vis} | a11y={a11y}");
			}
			return sb.ToString();
		}

		/// <summary></summary>
		[Test]
		public void IfDataEmpty()
		{
			string anaWsText = m_entry.Bibliography.AnalysisDefaultWritingSystem.Text;
			string vernWsText = m_entry.Bibliography.VernacularDefaultWritingSystem.Text;
			try
			{
				m_entry.Bibliography.SetAnalysisDefaultWritingSystem("");
				m_entry.Bibliography.SetVernacularDefaultWritingSystem("");
				m_dtree.Initialize(Cache, false, m_layouts, m_parts);
				m_dtree.ShowObject(m_entry, "CfAndBib", null, m_entry, false);
				Assert.That(m_dtree.Controls.Count, Is.EqualTo(1));
				Assert.That((m_dtree.Controls[0] as Slice).Label, Is.EqualTo("CitationForm"));
			}
			finally
			{
				m_entry.Bibliography.SetAnalysisDefaultWritingSystem(anaWsText);
				m_entry.Bibliography.SetVernacularDefaultWritingSystem(vernWsText);
			}
		}

		/// <summary></summary>
		[Test]
		public void NestedExpandedPart()
		{
			m_dtree.Initialize(Cache, false, m_layouts, m_parts);
			m_dtree.ShowObject(m_entry, "Nested-Expanded", null, m_entry, false);
			Assert.That(m_dtree.Controls.Count, Is.EqualTo(3));
			Assert.That((m_dtree.Controls[0] as Slice).Label, Is.EqualTo("Header"));
			Assert.That((m_dtree.Controls[1] as Slice).Label, Is.EqualTo("Citation form"));
			Assert.That((m_dtree.Controls[2] as Slice).Label, Is.EqualTo("Bibliography"));
			Assert.That((m_dtree.Controls[1] as Slice).Indent, Is.EqualTo(0)); // was 1, but indent currently suppressed.
		}

		/// <summary>Remove duplicate custom field placeholder parts</summary>
		[Test]
		public void RemoveDuplicateCustomFields()
		{
			m_dtree.Initialize(Cache, false, m_layouts, m_parts);
			m_dtree.ShowObject(m_entry, "Normal", null, m_entry, false);
			var template = m_dtree.GetTemplateForObjLayout(m_entry, "Normal", null);
			var expected = "<layout class=\"LexEntry\" type=\"detail\" name=\"Normal\"><part ref=\"CitationForm\" /><part ref=\"Senses\" visibility=\"ifdata\" param=\"GlossSn\" expansion=\"expanded\" /><part ref=\"_CustomFieldPlaceholder\" customFields=\"here\" /><part ref=\"Custom\" param=\"testField\" /></layout>";
			Assert.That(expected, Is.EqualTo(template.OuterXml), "Exactly one part with a _CustomFieldPlaceholder ref attribute should exist.");
		}

		[Test]
		public void BadCustomFieldPlaceHoldersAreCorrected()
		{
			m_dtree.Initialize(Cache, false, m_layouts, m_parts);
			m_dtree.ShowObject(m_entry, "NoRef", null, m_entry, false);
			var template = m_dtree.GetTemplateForObjLayout(m_entry, "NoRef", null);
			var expected = "<layout class=\"LexEntry\" type=\"detail\" name=\"NoRef\"><part customFields=\"here\" ref=\"_CustomFieldPlaceholder\" /><part ref=\"Custom\" param=\"testField\" /></layout>";
			Assert.That(expected, Is.EqualTo(template.OuterXml), "The previously empty ref on the customFields=\"here\" part should be _CustomFieldPlaceholder.");
		}

		/// <summary></summary>
		[Test]
		[Ignore("Collapsed nodes are currently not implemented")]
		public void NestedCollapsedPart()
		{
			m_dtree.Initialize(Cache, false, m_layouts, m_parts);
			m_dtree.ShowObject(m_entry, "Nested-Collapsed", null, m_entry, false);
			Assert.That(m_dtree.Controls.Count, Is.EqualTo(1));
			Assert.That((m_dtree.Controls[0] as Slice).Label, Is.EqualTo("Header"));
		}

		// LT-22848: a delete postpones the rebuild, so the deleted object's slice is still
		// listed. Focusing it in a tree never shown builds a view that looks the object up.
		[Test]
		public void SelectFirstPossibleSlice_SkipsTheSliceOfADeletedObject_InATreeNeverShown()
		{
			var senseFactory = Cache.ServiceLocator.GetInstance<ILexSenseFactory>();
			var deletedSense = senseFactory.Create();
			m_entry.SensesOS.Add(deletedSense);
			deletedSense.Gloss.SetAnalysisDefaultWritingSystem("cat");
			deletedSense.ScientificName = TsStringUtils.MakeString("Felis catus", Cache.DefaultAnalWs);
			var survivingSense = senseFactory.Create();
			m_entry.SensesOS.Add(survivingSense);
			survivingSense.Gloss.SetAnalysisDefaultWritingSystem("dog");
			m_dtree.Initialize(Cache, false, m_layouts, m_parts);
			m_dtree.ShowObject(m_entry, "OptSensesEty", null, m_entry, false);
			Slice deletedSlice = null;
			var closeSlices = new List<Slice>();
			foreach (var slice in m_dtree.Slices)
			{
				if (slice is StringSlice && slice.Object == deletedSense)
					deletedSlice = slice;
			}
			Assert.That(deletedSlice, Is.Not.Null, "precondition: the sense's ScientificName shows in a string slice");
			closeSlices.Add(deletedSlice);
			closeSlices.AddRange(m_dtree.Slices);

			m_entry.SensesOS.Remove(deletedSense);
			Assert.That(deletedSlice.IsDisposed, Is.False,
				"precondition: inside the open unit of work the tree has not rebuilt yet");

			Assert.That(() => m_dtree.SelectFirstPossibleSlice(closeSlices), Throws.Nothing,
				"choosing the next slice must not build the deleted object's view");
			Assert.That(m_dtree.CurrentSlice, Is.Not.SameAs(deletedSlice),
				"the deleted object's slice never becomes current");
		}

		[Test]
		public void GetGuidForJumpToTool_UsesRootObject_WhenNoCurrentSlice()
		{
			m_dtree.Initialize(Cache, false, m_layouts, m_parts);
			m_dtree.ShowObject(m_entry, "OptSensesEty", null, m_entry, false);
			Assert.That(m_dtree.CurrentSlice == null, "may be OK to automatically select a slice...but this test will need rewriting");
			var doc = new XmlDocument();
			doc.LoadXml(
			@"<command id='CmdRootEntryJumpToConcordance' label='Show Entry in Concordance' message='JumpToTool'>
				<parameters tool='concordance' className='LexEntry'/>
			</command>");
			using (var cmd = new Command(null, doc.DocumentElement))
			{
				string tool;
				var guid = m_dtree.GetGuidForJumpToTool(cmd, true, out tool);
				Assert.That(guid, Is.EqualTo(m_dtree.Root.Guid));
			}
		}

		[Test]
		public void GetWheelScrollPixels_UsesSystemWheelSettings()
		{
			m_dtree.Bounds = new Rectangle(0, 0, 200, 100);

			int delta = SystemInformation.MouseWheelScrollDelta;
			int scrollLines = SystemInformation.MouseWheelScrollLines;
			int expectedPixels;
			if (scrollLines == 0)
			{
				expectedPixels = 0;
			}
			else if (scrollLines == int.MaxValue)
			{
				expectedPixels = m_dtree.ClientRectangle.Height;
			}
			else
			{
				expectedPixels = (int)Math.Round((double)scrollLines * m_dtree.Font.Height,
					MidpointRounding.AwayFromZero);
			}

			Assert.That(DataTree.GetWheelScrollPixels(m_dtree, delta), Is.EqualTo(expectedPixels));
			Assert.That(DataTree.GetWheelScrollPixels(m_dtree, -delta), Is.EqualTo(-expectedPixels));
		}

		[Test]
		public void TryGetWheelScrollPosition_ReturnsFalse_WhenAlreadyAtTop()
		{
			m_dtree.Bounds = new Rectangle(0, 0, 200, 100);
			m_dtree.AutoScrollMinSize = new Size(200, 1000);
			m_dtree.AutoScrollPosition = new Point(0, 0);

			int newY;
			bool handled = DataTree.TryGetWheelScrollPosition(m_dtree,
				SystemInformation.MouseWheelScrollDelta, out newY);

			Assert.That(handled, Is.False);
			Assert.That(newY, Is.EqualTo(0));
		}

		[Test]
		public void CanRedirectWheelMessage_ReturnsFalse_WhenDataTreeHidden()
		{
			m_parent.Show();
			m_dtree.Show();
			Assert.That(m_dtree.IsHandleCreated, Is.True);

			m_dtree.Hide();

			Assert.That(DataTree.CanRedirectWheelMessage(m_dtree), Is.False);
		}

		[Test]
		public void TryHandleWheelScroll_UpdatesScrollPosition_WhenScrollingIsPossible()
		{
			using (var parent = new Form())
			{
				var dataTree = CreateScrollableDataTree(parent);
				dataTree.AutoScrollPosition = new Point(0, 0);

				bool handled = DataTree.TryHandleWheelScroll(dataTree, -SystemInformation.MouseWheelScrollDelta);

				Assert.That(handled, Is.True);
				Assert.That(-dataTree.AutoScrollPosition.Y, Is.GreaterThan(0));
			}
		}

		[Test]
		public void TryScrollOwningDataTree_ScrollsContainingDataTree_FromDateSliceHostedControl()
		{
			using (var parent = new Form())
			{
				var dataTree = CreateScrollableDataTree(parent);
				dataTree.AutoScrollPosition = new Point(0, 0);

				using (var host = new Panel())
				using (var control = new RichTextBox())
				{
					host.Bounds = new Rectangle(0, 0, 150, 20);
					control.Dock = DockStyle.Fill;
					host.Controls.Add(control);
					dataTree.Controls.Add(host);
					host.Show();
					control.Show();
					Application.DoEvents();

					bool handled = DateSlice.TryScrollOwningDataTree(control,
						-SystemInformation.MouseWheelScrollDelta);

					Assert.That(handled, Is.True);
					Assert.That(-dataTree.AutoScrollPosition.Y, Is.GreaterThan(0));
				}
			}
		}

		/// <summary></summary>
		[Test]
		public void OwnedObjects()
		{
			m_dtree.Initialize(Cache, false, m_layouts, m_parts);
			m_dtree.ShowObject(m_entry, "OptSensesEty", null, m_entry, false);
			// With no etymology or senses, this view contains nothing at all.
			Assert.That(m_dtree.Controls.Count, Is.EqualTo(0));
			m_parent.Close();
			m_parent.Dispose();
			m_parent = null;

			ILexSense sense1 = Cache.ServiceLocator.GetInstance<ILexSenseFactory>().Create();
			m_entry.SensesOS.Add(sense1);
			ILexSense sense2 = Cache.ServiceLocator.GetInstance<ILexSenseFactory>().Create();
			m_entry.SensesOS.Add(sense2);
			Cache.MainCacheAccessor.SetString(sense2.Hvo,
				LexSenseTags.kflidScientificName,
				TsStringUtils.MakeString("blah blah", Cache.DefaultAnalWs));

			m_mediator.Dispose();
			m_mediator = new Mediator();
			m_propertyTable.Dispose();
			m_propertyTable = new PropertyTable(m_mediator);
			m_parent = new Form();
			m_dtree = new DataTree();
			m_dtree.Init(m_mediator, m_propertyTable, null);
			m_parent.Controls.Add(m_dtree);
			m_dtree.Initialize(Cache, false, m_layouts, m_parts);
			m_dtree.ShowObject(m_entry, "OptSensesEty", null, m_entry, false);
			// With two senses, we get a header slice, a gloss slice for
			// sense 1 (not optional), and both gloss and Scientific name
			// slices for sense 2.
			Assert.That(m_dtree.Controls.Count, Is.EqualTo(3));
			//Assert.That((m_dtree.Controls[0] as Slice).Label, Is.EqualTo("Senses"));
			Assert.That((m_dtree.Controls[0] as Slice).Label, Is.EqualTo("Gloss"));
			Assert.That((m_dtree.Controls[1] as Slice).Label, Is.EqualTo("Gloss"));
			Assert.That((m_dtree.Controls[2] as Slice).Label, Is.EqualTo("ScientificName"));
			m_parent.Close();
			m_parent.Dispose();
			m_parent = null;

			var etymology = Cache.ServiceLocator.GetInstance<ILexEtymologyFactory>().Create();
			m_entry.EtymologyOS.Add(etymology);

			m_mediator.Dispose();
			m_mediator = new Mediator();
			m_propertyTable.Dispose();
			m_propertyTable = new PropertyTable(m_mediator);
			m_parent = new Form();
			m_dtree = new DataTree();
			m_dtree.Init(m_mediator, m_propertyTable, null);
			m_parent.Controls.Add(m_dtree);
			m_dtree.Initialize(Cache, false, m_layouts, m_parts);
			m_dtree.ShowObject(m_entry, "OptSensesEty", null, m_entry, false);
			// Adding an etymology gets us just no more slices so far,
			// because it doesn't have a form or source
			Assert.That(m_dtree.Controls.Count, Is.EqualTo(3));
			m_parent.Close();
			m_parent.Dispose();
			m_parent = null;

			etymology.LanguageNotes.AnalysisDefaultWritingSystem = TsStringUtils.MakeString("source language", Cache.DefaultAnalWs);
			etymology.Form.VernacularDefaultWritingSystem = TsStringUtils.MakeString("rubbish", Cache.DefaultVernWs);

			m_mediator.Dispose();
			m_mediator = new Mediator();
			m_propertyTable.Dispose();
			m_propertyTable = new PropertyTable(m_mediator);
			m_parent = new Form();
			m_dtree = new DataTree();
			m_dtree.Init(m_mediator, m_propertyTable, null);
			m_parent.Controls.Add(m_dtree);
			m_dtree.Initialize(Cache, false, m_layouts, m_parts);
			m_dtree.ShowObject(m_entry, "OptSensesEty", null, m_entry, false);
			// When the etymology has something we get two more.
			Assert.That(m_dtree.Controls.Count, Is.EqualTo(5));
			Assert.That((m_dtree.Controls[3] as Slice).Label, Is.EqualTo("Form"));
			Assert.That((m_dtree.Controls[4] as Slice).Label, Is.EqualTo("Source Language Notes"));
		}
	}
}
