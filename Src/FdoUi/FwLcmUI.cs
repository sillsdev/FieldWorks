// Copyright (c) 2013-2014 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System;
using System.ComponentModel;
using System.IO;
using System.Windows.Forms;
using SIL.FieldWorks.Common.FwUtils;
using SIL.FieldWorks.FdoUi.Dialogs;
using SIL.LCModel;
using SIL.LCModel.Utils;
using SIL.PlatformUtilities;
using SIL.Utils;

namespace SIL.FieldWorks.FdoUi
{
	/// <summary>
	/// The implementation of ILcmUI for FieldWorks apps.
	/// </summary>
	public class FwLcmUI : ILcmUI
	{
		private readonly IHelpTopicProvider m_helpTopicProvider;
		private readonly ISynchronizeInvoke m_synchronizeInvoke;
		private readonly UserActivityMonitor m_activityMonitor;

		public FwLcmUI(IHelpTopicProvider helpTopicProvider, ISynchronizeInvoke synchronizeInvoke)
		{
			m_helpTopicProvider = helpTopicProvider;
			m_synchronizeInvoke = synchronizeInvoke;
			m_activityMonitor = new UserActivityMonitor();
			m_activityMonitor.StartMonitoring();
		}

		/// <summary>
		/// Gets the object that is used to invoke methods on the main UI thread.
		/// </summary>
		public ISynchronizeInvoke SynchronizeInvoke
		{
			get { return m_synchronizeInvoke; }
		}

		/// <summary>
		/// Check with user regarding conflicting changes
		/// </summary>
		/// <returns>True if user wishes to revert to saved state. False otherwise.</returns>
		public bool ConflictingSave()
		{
			bool revert = AskUserToRevertConflictingChanges();
			SetSavingPaused(!revert);
			return revert;
		}

		/// <summary>
		/// Shows the conflicting-save dialog and returns true when the user chooses to Refresh
		/// now, false when they choose to delay.
		/// </summary>
		protected virtual bool AskUserToRevertConflictingChanges()
		{
			using (var dlg = new ConflictingSaveDlg())
			{
				DialogResult result = dlg.ShowDialog();
				return result != DialogResult.OK;
			}
		}

		/// <summary>
		/// True while saving is paused: the user delayed the Refresh in the conflicting-save
		/// dialog, so no changes are saved until the project is refreshed (LT-22929).
		/// </summary>
		public bool IsSavingPaused { get; private set; }

		/// <summary>
		/// Raised whenever <see cref="IsSavingPaused"/> changes. It may be raised on a thread
		/// other than the UI thread.
		/// </summary>
		public event EventHandler SavingPausedChanged;

		/// <summary>
		/// Refreshes the undo stacks, which reverts unsaved changes that conflict with changes
		/// saved by another program, and ends any paused-saving state.
		/// </summary>
		public void RefreshUndoStacks(IUndoStackManager undoStackManager)
		{
			undoStackManager.Refresh();
			EndSavingPause();
		}

		/// <summary>
		/// Ends the paused-saving state, for use once the reported conflict has been resolved or
		/// discarded, such as after a Refresh or when the project is closed.
		/// </summary>
		public void EndSavingPause()
		{
			SetSavingPaused(false);
		}

		private void SetSavingPaused(bool paused)
		{
			if (IsSavingPaused == paused)
				return;
			IsSavingPaused = paused;
			SavingPausedChanged?.Invoke(this, EventArgs.Empty);
		}

		/// <summary>
		/// Check with user regarding which files to use
		/// </summary>
		/// <returns></returns>
		public FileSelection ChooseFilesToUse()
		{
			using (var dlg = new FilesToRestoreAreOlder(m_helpTopicProvider))
			{
				if (dlg.ShowDialog() == DialogResult.OK)
				{
					if (dlg.fKeepFilesThatAreNewer)
					{
						return FileSelection.OkKeepNewer;
					}
					if (dlg.fOverWriteThatAreNewer)
					{
						return FileSelection.OkUseOlder;
					}
				}
				return FileSelection.Cancel;
			}
		}

		/// <summary>
		/// Check with user regarding restoring linked files in the project folder or original path
		/// </summary>
		/// <returns>True if user wishes to restore linked files in project folder. False to leave them in the original location.</returns>
		public bool RestoreLinkedFilesInProjectFolder()
		{
			using (var dlg = new RestoreLinkedFilesToProjectsFolder(m_helpTopicProvider))
			{
				return dlg.ShowDialog() == DialogResult.OK && dlg.fRestoreLinkedFilesToProjectFolder;
			}
		}

		/// <summary>
		/// Cannot restore linked files to original path.
		/// Check with user regarding restoring linked files in the project folder or not at all
		/// </summary>
		/// <returns>OkYes to restore to project folder, OkNo to skip restoring linked files, Cancel otherwise</returns>
		public YesNoCancel CannotRestoreLinkedFilesToOriginalLocation()
		{
			using (var dlgCantWriteFiles = new CantRestoreLinkedFilesToOriginalLocation(m_helpTopicProvider))
			{
				if (dlgCantWriteFiles.ShowDialog() == DialogResult.OK)
				{
					if (dlgCantWriteFiles.fRestoreLinkedFilesToProjectFolder)
					{
						return YesNoCancel.OkYes;
					}
					if (dlgCantWriteFiles.fDoNotRestoreLinkedFiles)
					{
						return YesNoCancel.OkNo;
					}
				}
				return YesNoCancel.Cancel;
			}
		}

		/// <summary>
		/// Displays the message.
		/// </summary>
		/// <param name="type">The type.</param>
		/// <param name="message">The message.</param>
		/// <param name="caption">The caption.</param>
		/// <param name="helpTopic">The help topic.</param>
		public void DisplayMessage(MessageType type, string message, string caption, string helpTopic)
		{
			var icon = MessageBoxIcon.Information;
			switch (type)
			{
				case MessageType.Error:
					icon = MessageBoxIcon.Error;
					break;
				case MessageType.Info:
					icon = MessageBoxIcon.Information;
					break;
				case MessageType.Warning:
					icon = MessageBoxIcon.Warning;
					break;
			}
			m_synchronizeInvoke.Invoke(() =>
				{
					if (Platform.IsMono)
					{
						// Mono doesn't support Help
						MessageBox.Show(message, caption, MessageBoxButtons.OK, icon);
					}
					else if (string.IsNullOrEmpty(helpTopic))
						MessageBox.Show(message, caption, MessageBoxButtons.OK, icon);
					else
						MessageBox.Show(message, caption, MessageBoxButtons.OK, icon, MessageBoxDefaultButton.Button1,
							0, m_helpTopicProvider.HelpFile, HelpNavigator.Topic, helpTopic);
				});
		}

		/// <summary>
		/// Displays the circular reference breaker report.
		/// </summary>
		public void DisplayCircularRefBreakerReport(string report, string caption)
		{
			var icon = MessageBoxIcon.Information;
			m_synchronizeInvoke.Invoke(() => MessageBox.Show(report, caption, MessageBoxButtons.OK, icon));
		}

		/// <summary>
		/// show a dialog or output to the error log, as appropriate.
		/// </summary>
		/// <param name="error">the exception you want to report</param>
		/// <param name="isLethal">set to <c>true</c> if the error is lethal, otherwise
		/// <c>false</c>.</param>
		public void ReportException(Exception error, bool isLethal)
		{
			m_synchronizeInvoke.Invoke(() => ErrorReporter.ReportException(error, null, null, null, isLethal));
		}

		/// <summary>
		/// Gets the last time that there was user activity.
		/// </summary>
		public DateTime LastActivityTime
		{
			get { return m_activityMonitor.LastActivityTime; }
		}

		/// <summary>
		/// Reports duplicate guids to the user
		/// </summary>
		/// <param name="errorText">The error text.</param>
		public void ReportDuplicateGuids(string errorText)
		{
			m_synchronizeInvoke.Invoke(() => ErrorReporter.ReportDuplicateGuids(FwRegistryHelper.FieldWorksRegistryKey, "FLExErrors@sil.org", null, errorText));
		}

		/// <summary>
		/// Ask user if they wish to restore an XML project from a backup project file.
		/// </summary>
		/// <param name="projectPath">The project path.</param>
		/// <param name="backupPath">The backup path.</param>
		/// <returns></returns>
		/// <exception cref="System.NotImplementedException"></exception>
		public bool OfferToRestore(string projectPath, string backupPath)
		{
			return m_synchronizeInvoke.Invoke(() => MessageBox.Show(
				String.Format(FdoUiStrings.kstidOfferToRestore, projectPath, File.GetLastWriteTime(projectPath),
				backupPath, File.GetLastWriteTime(backupPath)),
				FdoUiStrings.kstidProblemOpeningFile, MessageBoxButtons.YesNo,
				MessageBoxIcon.Error) == DialogResult.Yes);
		}

		/// <summary>
		/// Present a message to the user and allow the options to Retry or Cancel
		/// </summary>
		/// <param name="msg">The message.</param>
		/// <param name="caption">The caption.</param>
		/// <returns>True to retry.  False otherwise</returns>
		public bool Retry(string msg, string caption)
		{
			return m_synchronizeInvoke.Invoke(() => MessageBox.Show(msg, caption,
				MessageBoxButtons.RetryCancel, MessageBoxIcon.None) == DialogResult.Retry);
		}
	}
}
