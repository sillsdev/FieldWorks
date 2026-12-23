// Copyright (c) 2016-2017 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using Gecko;
using SIL.FieldWorks.Common.FwUtils;
using static SIL.FieldWorks.Common.FwUtils.FwUtils;
using SIL.LCModel;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.Utils;
using SIL.Windows.Forms.HtmlBrowser;
using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using System.Xml;
using XCore;
using static SIL.FieldWorks.XWorks.DictionaryConfigurationController;

namespace SIL.FieldWorks.XWorks
{
	/// <summary>
	/// XhtmlRecordDocView implements a RecordView (view showing one object at a time from a sequence)
	/// in which the single object is displayed using generated XHTML in a (Gecko) browser.
	/// </summary>
	public class XhtmlRecordDocView : RecordView, IVwNotifyChange
	{
		private XWebBrowser m_mainView;
		internal string m_configObjectName;
		private DictionaryPublicationDecorator m_pubDecorator;
		// True when a record came while this view was hidden and is still to be shown.
		private bool m_showRecordWhenVisible;

		public DictionaryPublicationDecorator PublicationDecorator
		{
			get
			{
				if (m_pubDecorator == null)
				{
					m_pubDecorator = new DictionaryPublicationDecorator(Cache, Clerk.VirtualListPublisher, Clerk.VirtualFlid);
				}
				var pubName = GetCurrentPublication();
				if (xWorksStrings.AllEntriesPublication == pubName)
				{
					// A null publication means show everything
					m_pubDecorator.Publication = null;
				}
				else
				{
					// look up the publication object

					var pub = (from item in Cache.LangProject.LexDbOA.PublicationTypesOA.PossibilitiesOS
							   where item.Name.UserDefaultWritingSystem.Text == pubName
							   select item).FirstOrDefault();
					if (pub != null && pub != m_pubDecorator.Publication)
					{
						// change the publication if it is different from the current one
						m_pubDecorator.Publication = pub;
					}
				}
				return m_pubDecorator;
			}
		}

		public override void Init(Mediator mediator, PropertyTable propertyTable, XmlNode configurationParameters)
		{
			CheckDisposed();

			InitBase(mediator, propertyTable, configurationParameters);
			m_mainView = new XWebBrowser(XWebBrowser.BrowserType.GeckoFx);
			m_mainView.Dock = DockStyle.Fill;
			m_mainView.Location = new Point(0, 0);
			m_mainView.IsWebBrowserContextMenuEnabled = false;
			Controls.Add(m_mainView);
			var browser = m_mainView.NativeBrowser as GeckoWebBrowser;
			if (browser != null)
				browser.DomClick += OnDomClick;
			m_fullyInitialized = true;
			// Add ourselves as a listener for changes to the item we are displaying
			Clerk.VirtualListPublisher.AddNotification(this);
			Subscriber.Subscribe(EventConstants.DictionaryConfigured, RefreshPreviewContent, m_propertyTable.GetWindow());
		}

		protected override void Dispose(bool disposing)
		{
			// Must not be run more than once.
			if (IsDisposed)
				return;

			if (disposing)
			{
				Subscriber.Unsubscribe(EventConstants.DictionaryConfigured, RefreshPreviewContent);
			}
			base.Dispose(disposing);
		}

		/// <summary>
		/// Regenerate the preview for the current record. Subscribed to the Pub/Sub
		/// DictionaryConfigured event so the preview reflects configuration changes.
		/// </summary>
		private void RefreshPreviewContent(object _)
		{
			ShowRecord();
		}

		/// <summary>
		/// Read in the parameters to determine which sequence/collection we are editing.
		/// </summary>
		protected override void ReadParameters()
		{
			base.ReadParameters();
			var backColorName = XmlUtils.GetOptionalAttributeValue(m_configurationParameters,
				"backColor", "Window");
			BackColor = Color.FromName(backColorName);
			m_configObjectName = XmlUtils.GetOptionalAttributeValue(m_configurationParameters, "configureObjectName", null);
		}

		private string GetCurrentPublication()
		{
			// Returns the current publication and use '$$all_entries$$' if none has yet been set
			return m_propertyTable.GetStringProperty("SelectedPublication",
			 xWorksStrings.AllEntriesPublication);
		}

		/// <summary>
		/// Handle a mouse click in the web browser displaying the xhtml.
		/// </summary>
		private void OnDomClick(object sender, DomMouseEventArgs e)
		{
			XhtmlDocView.CloseContextMenuIfOpen();
			var browser = m_mainView.NativeBrowser as GeckoWebBrowser;
			if (browser == null)
				return;
			var element = browser.DomDocument.ElementFromPoint(e.ClientX, e.ClientY);
			if (element == null || element.TagName == "html")
				return;
			if (e.Button == GeckoMouseButton.Left)
			{
				XhtmlDocView.HandleDomLeftClick(Clerk, m_propertyTable,e, element);
			}
			else if (e.Button == GeckoMouseButton.Right)
			{
				XhtmlDocView.HandleDomRightClick(browser, e, element, m_propertyTable, m_mediator);
			}
		}

		/// <summary>
		/// Enable the 'File Print...' menu option for the LexEdit dictionary preview
		/// </summary>
		public bool OnDisplayPrint(object parameter, UIItemDisplayProperties display)
		{
			display.Enabled = display.Visible = true;
			return true;
		}

		/// <summary>
		/// Handle the 'File Print...' menu item click (defined in the Lexicon areaConfiguration.xml)
		/// </summary>
		/// <param name="commandObject"></param>
		/// <returns></returns>
		public bool OnPrint(object commandObject)
		{
			XhtmlDocView.PrintPage(m_mainView);
			return true;
		}

		protected override void ShowRecord()
		{
			if (!m_fullyInitialized || IsDisposed)
				return;
			// A hidden view shows the current record when it next becomes visible.
			m_showRecordWhenVisible = !Visible;
			if (Visible)
				LoadRecord();
		}

		protected override void OnVisibleChanged(EventArgs e)
		{
			base.OnVisibleChanged(e);
			if (m_showRecordWhenVisible && Visible)
				ShowRecord();
		}

		/// <summary>
		/// Generates the current record's XHTML and loads it into the browser. Apart from
		/// ShowRecord so a test can count the loads without creating a browser.
		/// </summary>
		protected virtual void LoadRecord()
		{
			if (m_mainView.IsDisposed)
				return;
			base.ShowRecord();
			var cmo = Clerk.CurrentObject;
			// Don't steal focus
			Enabled = false;
			m_mainView.DocumentCompleted += EnableRecordDocView;
			if (cmo != null && cmo.Hvo > 0)
			{
				// Pass in cmo for popup lexical entry editor.
				var configurationFile = DictionaryConfigurationListener.GetCurrentConfiguration(m_propertyTable, false, null, cmo);
				if (String.IsNullOrEmpty(configurationFile))
				{
					m_mainView.DocumentText = String.Format("<html><body><p>{0}</p></body></html>",
						xWorksStrings.ksNoConfiguration);
					return;
				}
				if (!XhtmlDocView.IsObjectVisible(cmo.Hvo, Cache, m_propertyTable, out ExclusionReasonCode xrc))
				{
					string caption;
					string helpTopic;
					string warning = XhtmlDocView.GetExclusionWarning(xrc, out caption, out helpTopic);
					m_mainView.DocumentText = String.Format("<html><body><p>{0}</p></body></html>", warning);
					return;
				}
				var configuration = new DictionaryConfigurationModel(configurationFile, Cache);
				PublicationDecorator.Refresh();
				var xhtmlPath = LcmXhtmlGenerator.SavePreviewHtmlWithStyles(new [] { cmo.Hvo }, Clerk, PublicationDecorator, configuration, m_propertyTable, isLexEditPreviewOnly: true);
				m_mainView.Url = new Uri(xhtmlPath);
				m_mainView.Refresh(WebBrowserRefreshOption.Completely);
			}
			else
			{
				m_mainView.DocumentText = "<html><body></body></html>";
			}
		}

		private void EnableRecordDocView(object sender, WebBrowserDocumentCompletedEventArgs e)
		{
			Enabled = true;
			m_mainView.DocumentCompleted -= EnableRecordDocView;
		}

		/// <summary>
		/// If the item we are showing changes update the view.
		/// </summary>
		public void PropChanged(int hvo, int tag, int ivMin, int cvIns, int cvDel)
		{
			if (ClerkIsDisposed() || Clerk == null || m_mainView == null || m_mediator == null || hvo != Clerk.CurrentObjectHvo)
				return;

			var gb = m_mainView.NativeBrowser as GeckoWebBrowser;
			if (gb != null && gb.Document != null)
			{
				gb.Document.Body.SetAttribute("style", "background-color:#DEDEDE");
			}
			if (!m_mediator.IdleQueue.Contains(ShowRecordOnIdle))
			{
				m_mediator.IdleQueue.Add(IdleQueuePriority.High, ShowRecordOnIdle);
			}
		}

		private bool ShowRecordOnIdle(object arg)
		{
			if (IsDisposed)
				return true; // no longer necessary to refresh the view
			var ui = Cache.ServiceLocator.GetInstance<ILcmUI>();
			if (ui != null && DateTime.Now - ui.LastActivityTime < TimeSpan.FromMilliseconds(400))
				return false; // Don't interrupt a user who is busy typing. Wait for a pause to refresh the view.
			ShowRecord();
			return true;
		}
	}
}
