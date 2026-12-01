// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System;
using System.Windows.Forms;
using NUnit.Framework;
using SIL.FieldWorks.Common.Controls;
using SIL.LCModel;
using SIL.LCModel.Core.KernelInterfaces;

namespace SIL.FieldWorks.FdoUi
{
	/// <summary>
	/// Tests that FwLcmUI keeps track of whether saving is paused after a conflicting save
	/// (LT-22929), and that the status bar panel reflects that state.
	/// </summary>
	[TestFixture]
	public class FwLcmUITests
	{
		private ScriptedLcmUI m_ui;

		[SetUp]
		public void SetUp()
		{
			m_ui = new ScriptedLcmUI();
		}

		[Test]
		public void IsSavingPaused_InitiallyFalse()
		{
			Assert.That(m_ui.IsSavingPaused, Is.False);
		}

		[Test]
		public void ConflictingSave_UserDelays_PausesSavingAndRaisesChangedOnce()
		{
			int changes = 0;
			m_ui.SavingPausedChanged += (s, e) => changes++;
			m_ui.UserChoosesRefresh = false;

			bool revert = m_ui.ConflictingSave();

			Assert.That(revert, Is.False);
			Assert.That(m_ui.IsSavingPaused, Is.True);
			Assert.That(changes, Is.EqualTo(1));
		}

		[Test]
		public void ConflictingSave_UserDelaysTwice_RaisesChangedOnlyOnce()
		{
			int changes = 0;
			m_ui.SavingPausedChanged += (s, e) => changes++;
			m_ui.UserChoosesRefresh = false;

			m_ui.ConflictingSave();
			m_ui.ConflictingSave();

			Assert.That(m_ui.IsSavingPaused, Is.True);
			Assert.That(changes, Is.EqualTo(1));
		}

		[Test]
		public void ConflictingSave_UserRefreshesNow_DoesNotPauseSaving()
		{
			int changes = 0;
			m_ui.SavingPausedChanged += (s, e) => changes++;
			m_ui.UserChoosesRefresh = true;

			bool revert = m_ui.ConflictingSave();

			Assert.That(revert, Is.True);
			Assert.That(m_ui.IsSavingPaused, Is.False);
			Assert.That(changes, Is.EqualTo(0));
		}

		[Test]
		public void ConflictingSave_UserRefreshesNowAfterDelaying_EndsPause()
		{
			m_ui.UserChoosesRefresh = false;
			m_ui.ConflictingSave();
			m_ui.UserChoosesRefresh = true;

			m_ui.ConflictingSave();

			Assert.That(m_ui.IsSavingPaused, Is.False);
		}

		[Test]
		public void RefreshUndoStacks_WhilePaused_RefreshesAndEndsPause()
		{
			m_ui.UserChoosesRefresh = false;
			m_ui.ConflictingSave();
			var undoStackManager = new RecordingUndoStackManager();
			int changes = 0;
			m_ui.SavingPausedChanged += (s, e) => changes++;

			m_ui.RefreshUndoStacks(undoStackManager);

			Assert.That(undoStackManager.RefreshCount, Is.EqualTo(1));
			Assert.That(m_ui.IsSavingPaused, Is.False);
			Assert.That(changes, Is.EqualTo(1));
		}

		[Test]
		public void EndSavingPause_WhenNotPaused_DoesNotRaiseChanged()
		{
			int changes = 0;
			m_ui.SavingPausedChanged += (s, e) => changes++;

			m_ui.EndSavingPause();

			Assert.That(changes, Is.EqualTo(0));
		}

		[Test]
		public void SavingPausedStatusPanel_FollowsPausedState()
		{
			using (var bar = new StatusBar())
			using (var panel = new StatusBarTextBox(bar))
			{
				bar.Panels.Add(panel);
				using (new SavingPausedStatusPanel(m_ui, panel))
				{
					Assert.That(panel.Text, Is.Empty, "Nothing shows while saving works.");

					m_ui.UserChoosesRefresh = false;
					m_ui.ConflictingSave();
					Assert.That(panel.Text, Is.Not.Empty);
					Assert.That(panel.ToolTipText, Is.Not.Empty);

					m_ui.RefreshUndoStacks(new RecordingUndoStackManager());
					Assert.That(panel.Text, Is.Empty);
					Assert.That(panel.ToolTipText, Is.Empty);
				}
			}
		}

		[Test]
		public void SavingPausedStatusPanel_CreatedWhilePaused_ShowsNotice()
		{
			m_ui.UserChoosesRefresh = false;
			m_ui.ConflictingSave();
			using (var bar = new StatusBar())
			using (var panel = new StatusBarTextBox(bar))
			{
				bar.Panels.Add(panel);
				using (new SavingPausedStatusPanel(m_ui, panel))
					Assert.That(panel.Text, Is.Not.Empty);
			}
		}

		[Test]
		public void SavingPausedStatusPanel_AfterDispose_IgnoresStateChanges()
		{
			using (var bar = new StatusBar())
			using (var panel = new StatusBarTextBox(bar))
			{
				bar.Panels.Add(panel);
				new SavingPausedStatusPanel(m_ui, panel).Dispose();

				m_ui.UserChoosesRefresh = false;
				m_ui.ConflictingSave();

				Assert.That(panel.Text, Is.Empty);
			}
		}

		/// <summary>
		/// An FwLcmUI whose conflicting-save answer is set by the test instead of a dialog.
		/// </summary>
		private sealed class ScriptedLcmUI : FwLcmUI
		{
			public ScriptedLcmUI() : base(null, null)
			{
			}

			public bool UserChoosesRefresh { get; set; }

			protected override bool AskUserToRevertConflictingChanges()
			{
				return UserChoosesRefresh;
			}
		}

		/// <summary>
		/// Counts calls to Refresh; every other member is unused by these tests.
		/// </summary>
		private sealed class RecordingUndoStackManager : IUndoStackManager
		{
			public int RefreshCount { get; private set; }

			public void Refresh()
			{
				RefreshCount++;
			}

			public IActionHandler CreateUndoStack() => throw new NotSupportedException();
			public void SetCurrentStack(IActionHandler stack) => throw new NotSupportedException();
			public void DisposeStack(IActionHandler stack) => throw new NotSupportedException();
			public bool HasUnsavedChanges => false;
			public void Save() => throw new NotSupportedException();
			public void StopSaveTimer() => throw new NotSupportedException();
			public event EventHandler<SaveEventArgs> OnSave { add { } remove { } }
		}
	}
}
