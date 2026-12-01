// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System;
using System.Drawing;
using System.Windows.Forms;
using SIL.FieldWorks.Common.Controls;

namespace SIL.FieldWorks.FdoUi
{
	/// <summary>
	/// Keeps a status bar panel showing a highlighted notice, with an explanatory tooltip,
	/// for as long as <see cref="FwLcmUI.IsSavingPaused"/> is true, and empty otherwise
	/// (LT-22929).
	/// </summary>
	public sealed class SavingPausedStatusPanel : IDisposable
	{
		private readonly FwLcmUI m_ui;
		private readonly StatusBarTextBox m_panel;
		private bool m_disposed;

		/// <summary>
		/// Shows the current state in <paramref name="panel"/> and keeps it up to date until
		/// disposed. The panel must already belong to its status bar.
		/// </summary>
		public SavingPausedStatusPanel(FwLcmUI ui, StatusBarTextBox panel)
		{
			m_ui = ui;
			m_panel = panel;
			m_ui.SavingPausedChanged += HandleSavingPausedChanged;
			ShowState();
		}

		private void HandleSavingPausedChanged(object sender, EventArgs e)
		{
			StatusBar bar = m_panel.Parent;
			if (bar != null && bar.InvokeRequired)
			{
				// A save while the project closes can report a conflict from a worker thread.
				if (bar.IsHandleCreated && !bar.IsDisposed)
					bar.BeginInvoke((Action)ShowState);
				return;
			}
			ShowState();
		}

		private void ShowState()
		{
			if (m_disposed || m_panel.IsDisposed)
				return;
			bool paused = m_ui.IsSavingPaused;
			m_panel.BackBrush = paused ? Brushes.Orange : Brushes.Transparent;
			m_panel.TextForReal = paused ? FdoUiStrings.ksSavingPaused : string.Empty;
			m_panel.ToolTipText = paused ? FdoUiStrings.ksSavingPausedToolTip : string.Empty;
		}

		/// <summary>
		/// Stops updating the panel.
		/// </summary>
		public void Dispose()
		{
			if (m_disposed)
				return;
			m_disposed = true;
			m_ui.SavingPausedChanged -= HandleSavingPausedChanged;
		}
	}
}
