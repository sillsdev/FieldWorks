// Copyright (c) 2013-2017 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System.Drawing;
using NUnit.Framework;
using SIL.FieldWorks.Common.Controls;
using SIL.LCModel;
using SIL.LCModel.Utils;

namespace XMLViewsTests
{
	/// <summary/>
	[TestFixture]
	public class DhListViewTests : MemoryOnlyBackendProviderTestBase
	{
		/// <summary/>
		[SetUp]
		public void SetUp()
		{
		}

		/// <summary/>
		[TearDown]
		public void TearDown()
		{
		}

		/// <summary/>
		public class FakeDhListView : DhListView
		{
			/// <summary/>
			public bool m_hasCheckBoxColumn = true;

			/// <summary/>
			public override bool HasCheckBoxColumn
			{
				get
				{
					return m_hasCheckBoxColumn;
				}
			}

			/// <summary/>
			public FakeDhListView(BrowseViewer bv) : base(bv)
			{
			}
		}

		/// <summary/>
		[Test]
		public void Basic()
		{
			using (var view = new DhListView(null))
			{
				Assert.That(view, Is.Not.Null);
			}
		}

		/// <summary/>
		[Test]
		public void IsThisColumnChangeAllowable_Callable()
		{
			using (var view = new FakeDhListView(null))
			{
				ReflectionHelper.GetBoolResult(view, "IsThisColumnChangeAllowable", new object[] {0, 0, 0});
			}
		}

		/// <summary>
		/// Helper for unit tests
		/// </summary>
		static void IsThisColumnChangeAllowable_Helper(int columnIndex, int currentWidth, int requestedWidth, bool hasCheckMarkColumn, bool expected)
		{
			bool actual;
			using (var view = new FakeDhListView(null))
			{
				view.m_hasCheckBoxColumn = hasCheckMarkColumn;
				actual = ReflectionHelper.GetBoolResult(view, "IsThisColumnChangeAllowable", new object[] { columnIndex, currentWidth, requestedWidth });
			}
			Assert.That(actual, Is.EqualTo(expected));
		}

		/// <summary/>
		[Test]
		public void IsThisColumnChangeAllowable_HavingCheckMarkColumn_MeansItIsImmutableAndChangeRejected()
		{
			int column = 0;
			int currentWidth = 50;
			int requestedWidth = 100;
			bool hasCheckMarkColumn = true;
			bool expected = false;

			IsThisColumnChangeAllowable_Helper(column, currentWidth, requestedWidth, hasCheckMarkColumn, expected);
		}

		/// <summary/>
		[Test]
		public void IsThisColumnChangeAllowable_NotHavingCheckMarkColumn_SoColumn0ShouldBeMutable()
		{
			int column = 0;
			int currentWidth = 50;
			int requestedWidth = 100;
			bool hasCheckMarkColumn = false;
			bool expected = true;

			IsThisColumnChangeAllowable_Helper(column, currentWidth, requestedWidth, hasCheckMarkColumn, expected);
		}

		/// <summary/>
		[Test]
		public void IsThisColumnChangeAllowable_MutableColumn_Allowed()
		{
			int column = 1;
			int currentWidth = 50;
			int requestedWidth = 100;
			bool hasCheckMarkColumn = true;
			bool expected = true;

			IsThisColumnChangeAllowable_Helper(column, currentWidth, requestedWidth, hasCheckMarkColumn, expected);
		}


		/// <summary/>
		[Test]
		public void IsThisColumnChangeAllowable_TooSmallWidth_Rejected()
		{
			int column = 1;
			int currentWidth = 50;
			int requestedWidth = 10;
			bool hasCheckMarkColumn = true;
			bool expected = false;

			IsThisColumnChangeAllowable_Helper(column, currentWidth, requestedWidth, hasCheckMarkColumn, expected);
		}


		/// <summary/>
		[Test]
		public void IsThisColumnChangeAllowable_BigEnoughWidth_Acceptable()
		{
			int column = 1;
			int currentWidth = 50;
			int requestedWidth = 100;
			bool hasCheckMarkColumn = true;
			bool expected = true;

			IsThisColumnChangeAllowable_Helper(column, currentWidth, requestedWidth, hasCheckMarkColumn, expected);
		}

		/// <summary/>
		[Test]
		public void IsThisColumnChangeAllowable_TooSmallWidthButBiggerThanCurrent_Allowed()
		{
			int column = 1;
			int currentWidth = 5;
			int requestedWidth = 10;
			bool hasCheckMarkColumn = true;
			bool expected = true;

			IsThisColumnChangeAllowable_Helper(column, currentWidth, requestedWidth, hasCheckMarkColumn, expected);
		}

		/// <summary>Equal to current is okay too. Otherwise the column is difficult to
		/// grow in size if starts off too small.</summary>
		[Test]
		public void IsThisColumnChangeAllowable_TooSmallWidthButEqualToCurrent_Allowed()
		{
			int column = 1;
			int currentWidth = 5;
			int requestedWidth = 5;
			bool hasCheckMarkColumn = true;
			bool expected = true;

			IsThisColumnChangeAllowable_Helper(column, currentWidth, requestedWidth, hasCheckMarkColumn, expected);
		}

		/// <summary>
		/// Dragging a header changes only where its column is displayed, so a point is matched
		/// against the columns as displayed.
		/// </summary>
		[TestCase(150, ExpectedResult = 0)]
		[TestCase(220, ExpectedResult = 1)]
		[TestCase(300, ExpectedResult = 2)]
		[TestCase(400, ExpectedResult = -1)]
		public int GetColumnIndexFromMousePosition_AfterAColumnDrag_GivesTheDisplayedPosition(int x)
		{
			using (var view = new DhListView(null))
			{
				view.Columns.Add("A", 50);
				view.Columns.Add("B", 100);
				// Displayed as C, A, B.
				view.Columns.Add("C", 200).DisplayIndex = 0;

				return (int)ReflectionHelper.GetResult(view, "GetColumnIndexFromMousePosition", new Point(x, 0));
			}
		}
	}
}