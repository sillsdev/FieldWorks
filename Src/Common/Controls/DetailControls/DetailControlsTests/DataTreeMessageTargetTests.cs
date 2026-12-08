// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System.Windows.Forms;
using NUnit.Framework;
using XCore;

namespace SIL.FieldWorks.Common.Framework.DetailControls
{
	/// <summary>
	/// Message targeting for a hidden <see cref="DataTree"/>: it stays out of the colleague
	/// chain, so a tree its host has hidden answers no command.
	/// </summary>
	[TestFixture]
	public class DataTreeMessageTargetTests
	{
		private DataTree m_dtree;
		private Mediator m_mediator;
		private PropertyTable m_propertyTable;
		private Form m_parent;

		[SetUp]
		public void SetUp()
		{
			m_dtree = new DataTree();
			m_mediator = new Mediator();
			m_propertyTable = new PropertyTable(m_mediator);
			m_dtree.Init(m_mediator, m_propertyTable, null);
			// Parented but never shown.
			m_parent = new Form();
			m_parent.Controls.Add(m_dtree);
		}

		[TearDown]
		public void TearDown()
		{
			m_parent?.Dispose();
			m_parent = null;
			m_dtree = null; // owned by the form
			m_propertyTable?.Dispose();
			m_propertyTable = null;
			m_mediator?.Dispose();
			m_mediator = null;
		}

		[Test]
		public void HiddenTree_WithNoCurrentSlice_IsNotAMessageTarget()
		{
			Assert.That(m_dtree.Visible, Is.False, "precondition: the tree is not shown");

			Assert.That(m_dtree.GetMessageTargets(), Is.Empty,
				"a hidden tree keeps out of the colleague chain");
		}

		[Test]
		public void ViewMenusShowHiddenFields_IsAnsweredByATreeInTheMainWindow()
		{
			using (var mainWindow = new MainWindowStub())
			{
				m_propertyTable.SetProperty("window", mainWindow, false);
				m_propertyTable.SetPropertyDispose("window", false);
				mainWindow.Controls.Add(m_dtree);
				var display = new UIItemDisplayProperties(null, "Show Hidden Fields", false, null, false);

				Assert.That(m_dtree.OnDisplayShowHiddenFields(null, ref display), Is.True);
				Assert.That(display.Visible, Is.True);

				m_parent.Controls.Add(m_dtree);
			}
		}

		[Test]
		public void ViewMenusShowHiddenFields_IsLeftAlone_ByATreeInAnotherWindowOfThePropertyTable()
		{
			using (var mainWindow = new MainWindowStub())
			{
				m_propertyTable.SetProperty("window", mainWindow, false);
				m_propertyTable.SetPropertyDispose("window", false);
				var display = new UIItemDisplayProperties(null, "Show Hidden Fields", false, null, false);

				// The tree sits in m_parent, as a pop-up tool window holds one.
				Assert.That(m_dtree.OnDisplayShowHiddenFields(null, ref display), Is.False);
				Assert.That(display.Visible, Is.False);
			}
		}

		/// <summary>A main window as far as the property table can tell.</summary>
		private sealed class MainWindowStub : Form, IxWindow
		{
			public Mediator Mediator => null;
			public PropertyTable PropTable => null;
			public void SuspendIdleProcessing() { }
			public void ResumeIdleProcessing() { }
			public void SuspendWindowSizePersistence() { }
			public void ResumeWindowSizePersistence() { }
		}
	}
}
