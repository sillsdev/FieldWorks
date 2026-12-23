// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System.Threading;
using System.Windows.Forms;
using NUnit.Framework;

namespace SIL.FieldWorks.XWorks
{
	/// <summary>
	/// How an <see cref="XhtmlRecordDocView"/> treats a record that comes while the view is
	/// hidden: it loads nothing then, and loads the current record once when it becomes
	/// visible.
	/// </summary>
	[TestFixture]
	[Apartment(ApartmentState.STA)]
	public class XhtmlRecordDocViewVisibilityTests
	{
		private Panel m_pane;
		private TestRecordDocView m_view;

		[SetUp]
		public void SetUp()
		{
			m_pane = new Panel();
			m_view = new TestRecordDocView();
			m_pane.Controls.Add(m_view);
		}

		[TearDown]
		public void TearDown()
		{
			m_pane.Dispose();
		}

		[Test]
		public void RecordShownWhileVisible_IsLoadedAtOnce()
		{
			// SUT
			m_view.ShowTheRecord();

			Assert.That(m_view.Loads, Is.EqualTo(1));
		}

		[Test]
		public void RecordsShownWhileHidden_AreLoadedOnceWhenTheViewBecomesVisible()
		{
			m_pane.Visible = false;
			m_view.ShowTheRecord();
			m_view.ShowTheRecord();
			Assert.That(m_view.Loads, Is.EqualTo(0), "a hidden view loads nothing");

			// SUT
			m_pane.Visible = true;

			Assert.That(m_view.Loads, Is.EqualTo(1));
		}

		[Test]
		public void ViewShownAgain_WithNoRecordWhileHidden_LoadsNothingMore()
		{
			m_view.ShowTheRecord();
			m_pane.Visible = false;

			// SUT
			m_pane.Visible = true;

			Assert.That(m_view.Loads, Is.EqualTo(1));
		}

		[Test]
		public void ViewShownASecondTime_DoesNotLoadTheSameRecordAgain()
		{
			m_pane.Visible = false;
			m_view.ShowTheRecord();
			m_pane.Visible = true;
			m_pane.Visible = false;

			// SUT
			m_pane.Visible = true;

			Assert.That(m_view.Loads, Is.EqualTo(1));
		}

		// A view that is past Init as far as ShowRecord can tell, and counts its loads.
		private sealed class TestRecordDocView : XhtmlRecordDocView
		{
			internal int Loads { get; private set; }

			internal TestRecordDocView()
			{
				m_fullyInitialized = true;
			}

			internal void ShowTheRecord()
			{
				ShowRecord();
			}

			protected override void LoadRecord()
			{
				Loads++;
			}
		}
	}
}
