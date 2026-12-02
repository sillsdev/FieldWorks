// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;
using NUnit.Framework;

namespace SIL.FieldWorks.ParatextLexiconPlugin
{
	/// <summary>
	/// Tests that the plugin's marshaling target stays bound to the thread that constructed
	/// the plugin, whatever windows open or close on that thread (LT-22928).
	/// </summary>
	[TestFixture]
	[Apartment(ApartmentState.STA)]
	public class ParatextLexiconPluginLcmUITests
	{
		private ParatextLexiconPluginLcmUI m_ui;

		[TearDown]
		public void TearDown()
		{
			(m_ui as IDisposable)?.Dispose();
			m_ui = null;
		}

		[Test]
		public void SynchronizeInvoke_NoFormOpen_RunsWorkOnConstructingThread()
		{
			Assert.That(Application.OpenForms.Count, Is.EqualTo(0), "precondition: no open forms");

			m_ui = new ParatextLexiconPluginLcmUI();
			ISynchronizeInvoke target = m_ui.SynchronizeInvoke;

			Assert.That(target, Is.Not.Null);
			Assert.That(m_ui.SynchronizeInvoke, Is.SameAs(target));
			Assert.That(RunFromWorkerThread(target), Is.EqualTo(Thread.CurrentThread.ManagedThreadId));
		}

		[Test]
		public void SynchronizeInvoke_FormActiveAtConstructionCloses_StaysUsable()
		{
			ISynchronizeInvoke target;
			using (var form = new Form { ShowInTaskbar = false })
			{
				form.Show();
				Application.DoEvents();
				m_ui = new ParatextLexiconPluginLcmUI();
				target = m_ui.SynchronizeInvoke;
				form.Close();
			}
			Application.DoEvents();

			Assert.That(target, Is.Not.Null);
			Assert.That(m_ui.SynchronizeInvoke, Is.SameAs(target));
			Assert.That(RunFromWorkerThread(target), Is.EqualTo(Thread.CurrentThread.ManagedThreadId));
		}

		/// <summary>
		/// Marshals a call through <paramref name="target"/> from a worker thread while this
		/// thread pumps messages, and returns the managed thread id the call ran on.
		/// </summary>
		private static int RunFromWorkerThread(ISynchronizeInvoke target)
		{
			int ranOnThreadId = -1;
			Exception workerError = null;
			var worker = new Thread(() =>
			{
				try
				{
					Assert.That(target.InvokeRequired, Is.True);
					ranOnThreadId = (int)target.Invoke(
						(Func<int>)(() => Thread.CurrentThread.ManagedThreadId), null);
				}
				catch (Exception e)
				{
					workerError = e;
				}
			});
			worker.Start();

			Stopwatch timer = Stopwatch.StartNew();
			while (worker.IsAlive && timer.Elapsed < TimeSpan.FromSeconds(10))
			{
				Application.DoEvents();
				Thread.Sleep(10);
			}
			Assert.That(worker.IsAlive, Is.False, "the marshaled call never ran");
			if (workerError != null)
				throw new AssertionException("the marshaled call failed: " + workerError);
			return ranOnThreadId;
		}
	}
}
