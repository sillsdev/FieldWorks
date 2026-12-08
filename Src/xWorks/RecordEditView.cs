// Copyright (c) 2003-2017 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Printing;
using System.Linq;
using System.Windows.Forms;
using System.Xml;
using SIL.FieldWorks.Common.FwAvalonia;
using SIL.FieldWorks.Common.FwAvalonia.Detail;
using SIL.FieldWorks.Common.FwAvalonia.Seams;
using SIL.FieldWorks.Common.FwAvalonia.ViewDefinition;
using SIL.FieldWorks.Common.Framework.DetailControls;
// Bare DataTree in this file means the legacy WinForms tree; the Avalonia twin stays qualified.
using DataTree = SIL.FieldWorks.Common.Framework.DetailControls.DataTree;
using SIL.LCModel;
using SIL.LCModel.Utils;
using XCore;
using System.Collections.Generic;
using SIL.FieldWorks.Common.Widgets;
using SIL.FieldWorks.Common.FwUtils;
using static SIL.FieldWorks.Common.FwUtils.FwUtils;
using SIL.FieldWorks.Common.RootSites;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.PlatformUtilities;
using SIL.Reporting;
using SIL.Utils;

namespace SIL.FieldWorks.XWorks
{
	/// <summary>
	/// RecordEditView implements a RecordView (view showing one object at a time from a sequence)
	/// in which the single object is displayed using a DataTree configured using XDEs.
	/// It requires that the XML configuration node have the attribute 'templatePath' (in addition
	/// to 'field' as required by RecordView to specify the list of objects). This tells it where
	/// to start looking for XDEs. This path is relative to the FW root directory (DistFiles in
	/// a development system), e.g., "IText\XDEs".
	/// This version uses the DetailControls version of DataTree, and will eventually replace the
	/// original.
	/// </summary>
	public partial class RecordEditView : RecordView, IVwNotifyChange, IFocusablePanePortion, IPrepareToGoAway
	{
		#region Data members

		/// <summary>
		/// Mode string for DataTree to use at top level.
		/// </summary>
		protected string m_rootMode;
		/// <summary>
		/// handles creating the context menus for the data tree and funneling commands to the data tree.
		/// </summary>
		private DTMenuHandler m_menuHandler;

		/// <summary>
		/// indicates that when descendant objects are displayed they should be displayed within the context
		/// of its root object
		/// </summary>
		private bool m_showDescendantInRoot;

		private ImageList buttonImages;
		protected Panel m_panel;
		protected DataTree m_dataEntryForm;
		private IContainer components = null;
		private string m_layoutName;
		private string m_layoutChoiceField;
		private string m_titleField;
		private string m_titleStr;
		private string m_printLayout;
		private bool m_dataTreeInitialized;

		//// <summary>
		//// used to associate menu commands with the slice that sent them
		//// </summary>
		//protected Slice m_sourceOfMenuCommandSlice=null;

		#endregion // Data members

		#region Construction and Removal
		/// <summary>
		/// Initializes a new instance of the <see cref="RecordEditView"/> class.
		/// </summary>
		public RecordEditView()
			: this(new DataTree())
		{
		}

		protected RecordEditView(DataTree dataEntryForm)
		{
			// This must be called before InitializeComponent()
			SetUIFramework(UIFramework.Legacy);
			m_dataEntryForm = dataEntryForm;
			m_lexicalEditControlFactory = new EditControlFactory(
				() => m_dataEntryForm,
				() => new DetailHostControl());
			m_dataEntryForm.CurrentSliceChanged += m_dataEntryForm_CurrentSliceChanged;

			// This call is required by the Windows.Forms Form Designer.
			InitializeComponent();

			AccNameDefault = "RecordEditView";		// default accessibility name
		}

		/// ------------------------------------------------------------------------------------
		/// <summary>
		/// Initialize this as an IxCoreColleague
		/// </summary>
		/// <param name="mediator"></param>
		/// <param name="propertyTable"></param>
		/// <param name="configurationParameters"></param>
		/// ------------------------------------------------------------------------------------
		public override void Init(Mediator mediator, PropertyTable propertyTable, XmlNode configurationParameters)
		{
			CheckDisposed();

			InitBase(mediator, propertyTable, configurationParameters);

			m_showDescendantInRoot = XmlUtils.GetOptionalBooleanAttributeValue(configurationParameters, "showDescendantInRoot", false);

			// retrieve persisted clerk index and set it.
			int idx = m_propertyTable.GetIntProperty(Clerk.PersistedIndexProperty, -1, PropertyTable.SettingsGroup.LocalSettings);
			int lim = Clerk.ListSize;
			if (idx >= 0 && idx < lim)
			{
				int idxOld = Clerk.CurrentIndex;
				try
				{
					Clerk.JumpToIndex(idx);
				}
				catch
				{
					if (lim > idxOld && lim > 0)
						Clerk.JumpToIndex(idxOld >= 0 ? idxOld : 0);
				}
			}

			// If possible make it use the style sheet appropriate for its main window.
			SetUIFramework(ResolveConfiguredUIFramework());
			if (!ShouldUseAvaloniaLexiconEdit)
				m_dataEntryForm.StyleSheet = FontHeightAdjuster.StyleSheetFromPropertyTable(m_propertyTable);
			m_fullyInitialized = true;

			Subscriber.Subscribe(EventConstants.ConsideringClosing, ConsideringClosing, m_propertyTable.GetWindow());
			Subscriber.Subscribe(EventConstants.JumpToField, JumpToField, m_propertyTable.GetWindow());
			Subscriber.Subscribe(PropertyConstants.PropertyChanged(PropertyConstants.ShowHiddenFields),
				ShowHiddenFieldsMenuItemToggled, m_propertyTable.GetWindow());
			Subscriber.PrefixSubscribe(PropertyConstants.PropertyChanged(PropertyConstants.ShowHiddenFieldsSpecificPrefix),
				ShowHiddenFieldsChanged, m_propertyTable.GetWindow());
			Clerk.RecordWantsKeyboard += OnRecordWantsKeyboard;
		}

		/// -----------------------------------------------------------------------------------
		/// <summary>
		/// Clean up any resources being used.
		/// </summary>
		/// <param name="disposing"><c>true</c> to release both managed and unmanaged
		/// resources; <c>false</c> to release only unmanaged resources.
		/// </param>
		/// -----------------------------------------------------------------------------------
		protected override void Dispose(bool disposing)
		{
			//Debug.WriteLineIf(!disposing, "****************** " + GetType().Name + " 'disposing' is false. ******************");
			// Must not be run more than once.
			if (IsDisposed)
				return;

			if (disposing)
			{
				Subscriber.Unsubscribe(EventConstants.ConsideringClosing, ConsideringClosing);
				Subscriber.Unsubscribe(EventConstants.JumpToField, JumpToField);
				Subscriber.Unsubscribe(PropertyConstants.PropertyChanged(PropertyConstants.ShowHiddenFields),
					ShowHiddenFieldsMenuItemToggled);
				Subscriber.PrefixUnsubscribe(PropertyConstants.PropertyChanged(PropertyConstants.ShowHiddenFieldsSpecificPrefix),
					ShowHiddenFieldsChanged);
				if (ExistingClerk != null)
					ExistingClerk.RecordWantsKeyboard -= OnRecordWantsKeyboard;

				if (components != null)
					components.Dispose();
				if (m_dataEntryForm != null)
				{
					m_dataEntryForm.CurrentSliceChanged -= m_dataEntryForm_CurrentSliceChanged;
					// Always Dispose, even pre-init (skipping would leak it): Control.Dispose() is safe unshown.
					m_dataEntryForm.Dispose();
				}
				TearDownAvaloniaEntryForm();
				m_menuHandler?.Dispose();
				if (!string.IsNullOrEmpty(m_titleField))
					Cache.DomainDataByFlid.RemoveNotification(this);
			}
			m_dataEntryForm = null;
			m_avaloniaEntryForm = null;
			m_avaloniaRefreshController = null;

			base.Dispose(disposing);
		}

		#endregion // Construction and Removal

		#region Message Handlers

		public override bool OnRecordNavigation(object argument)
		{
			CheckDisposed();

			if(!m_fullyInitialized)
				return false;
			if (RecordNavigationInfo.GetSendingClerk(argument) != Clerk)
				return false;

			// persist Clerk's CurrentIndex in a db specific way
			string propName = Clerk.PersistedIndexProperty;
			m_propertyTable.SetProperty(propName, Clerk.CurrentIndex, PropertyTable.SettingsGroup.LocalSettings, false);
			m_propertyTable.SetPropertyPersistence(propName, true, PropertyTable.SettingsGroup.LocalSettings);
			var window = m_propertyTable.GetValue<XWindow>("window");

			try
			{
				window.SuspendIdleProcessing();
				ShowRecord(argument as RecordNavigationInfo);
			}
			finally
			{
				window.ResumeIdleProcessing();
			}

			// Selection bridge: the real mediator broadcast delivered a record navigation
			// for this host's clerk, so let bridge subscribers (the Avalonia view) follow it.
			m_recordNavigationContext?.NotifyCurrentRecordChanged();
			return true;	//we handled this.
		}

		private void ConsideringClosing(object obj)
		{
			CheckDisposed();

			if (!(obj is CancelEventArgs args))
			{
				Debug.Assert(false, "Received unexpected object type.");
				return;
			}
			// Return if the close has already been canceled by another Subscriber.
			if (args.Cancel)
			{
				return;
			}
			args.Cancel = !PrepareToGoAway();
		}

		/// <summary>
		/// From IxCoreContentControl
		/// </summary>
		/// <returns>true if ok to go away</returns>
		public override bool PrepareToGoAway()
		{
			CheckDisposed();

			// Auto-save (14.4): leaving the tool/area settles any open fenced session the same way
			// legacy slices save as the user moves on. Unconditional (the helper no-ops when no
			// session is open), so a session that survived a framework flip still settles safely.
			SettleDetailEdits();
			if (!ShouldUseAvaloniaLexiconEdit && m_dataEntryForm != null)
			{
				m_dataEntryForm.PrepareToGoAway();
			}
			return base.PrepareToGoAway();
		}

		private void m_dataEntryForm_CurrentSliceChanged(object sender, EventArgs e)
		{
			if (!m_showDescendantInRoot)
				return;

			if (m_dataEntryForm.Descendant != null && Clerk.CurrentObject != m_dataEntryForm.Descendant)
				// if the user has clicked on a different descendant's slice, update the currently
				// selected record (we want to keep the browse view in sync), but do not change the
				// focus
				Clerk.JumpToRecord(m_dataEntryForm.Descendant.Hvo, true);
		}

		// View > Show Hidden Fields was chosen and no command authority answered: the WinForms
		// detail view of the main window flips its tool's setting.
		private void ShowHiddenFieldsMenuItemToggled(object newValue)
		{
			if (ShouldUseAvaloniaLexiconEdit || !IsShowingDataTree || !IsInOwningWindow)
				return;
			ToggleShowHiddenFields();
		}

		// A tool's Show Hidden Fields setting changed: the detail view that follows that
		// setting shows or hides its hidden fields.
		private void ShowHiddenFieldsChanged(string message, object newValue)
		{
			var property = message.Substring(PropertyConstants.ChangedMessagePrefix.Length);
			if (ShouldUseAvaloniaLexiconEdit)
			{
				if (property == ShowHiddenFieldsProperty)
					RefreshAvaloniaDetail();
			}
			else if (IsShowingDataTree && newValue is bool showHiddenFields)
			{
				m_dataEntryForm.ShowHiddenFieldsChanged(property, showHiddenFields);
			}
		}

		private bool IsShowingDataTree => m_dataTreeInitialized && m_dataEntryForm != null && m_dataEntryForm.Visible;

		/// <summary>
		/// The property that says whether a record's hidden fields show: this tool's own, and
		/// Lexicon Edit's for an entry, which a pop-up tool window shows over any tool.
		/// </summary>
		private string ShowHiddenFieldsPropertyFor(ICmObject shownRecord)
		{
			return PropertyConstants.ShowHiddenFieldsSpecificPrefix
				+ (shownRecord is ILexEntry ? LexiconEditTool : CurrentTool);
		}

		// The name of the Show Hidden Fields setting for the record now shown.
		private string ShowHiddenFieldsProperty => ShowHiddenFieldsPropertyFor(ResolveShownRecord(Clerk?.CurrentObject));

		public void OnPropertyChanged(string name)
		{
			CheckDisposed();

			if (name != UIFrameworkResolver.UIModePropertyName
				&& name != UIFrameworkResolver.UIModeDisabledToolsPropertyName)
				return;

			var newFramework = ResolveConfiguredUIFramework();
			var oldFramework = m_activeUIFramework;
			if (newFramework == oldFramework)
				return;

			// Settle any open fenced session BEFORE flipping frameworks -- without this, flipping
			// UIMode mid-edit would let Clerk.SaveOnChangeRecord force-commit invalid staged state.
			SettleDetailEdits();
			SetUIFramework(newFramework);
			// Flipping AWAY from Avalonia tears down its PropChanged/undo/deactivate
			// listeners and host NOW (symmetric with RecordBrowseView), not deferred to Dispose
			// -- so the
			// refresh controller does not keep walking the notification bus for the view's remaining life.
			// TearDownAvaloniaEntryForm nulls the host + controller, so a later flip back to New rebuilds them.
			if (oldFramework == UIFramework.Avalonia && newFramework != UIFramework.Avalonia)
				TearDownAvaloniaEntryForm();
			ShowRecord(new RecordNavigationInfo(Clerk, Clerk.SuppressSaveOnChangeRecord, false, true));
		}

		#endregion // Message Handlers

		#region Other methods

		protected override void SetInfoBarText()
		{
			if (m_informationBar == null)
				return;

			// See if we have an AlternativeTitle string table id for an alternate title.
			string titleStr = null;
			if (!string.IsNullOrEmpty(m_titleStr))
			{
				titleStr = m_titleStr;
			}
			else if (!string.IsNullOrEmpty(m_titleField))
			{
				ICmObject curObj = Clerk.CurrentObject;
				if (curObj != null)
				{
					int flid = Cache.MetaDataCacheAccessor.GetFieldId2(curObj.ClassID, m_titleField, true);
					int hvo = Cache.DomainDataByFlid.get_ObjectProp(curObj.Hvo, flid);
					if (hvo != 0)
					{
						ICmObject titleObj = Cache.ServiceLocator.GetObject(hvo);
						titleStr = titleObj.ShortName;
					}
				}
			}

			if (!string.IsNullOrEmpty(titleStr))
				((IPaneBar) m_informationBar).Text = titleStr;
			else
				base.SetInfoBarText();
		}

		/// <summary>
		/// Schedules the record to be shown when the application is idle.
		/// </summary>
		/// <param name="rni">The record navigation info.</param>
		protected override void ShowRecord(RecordNavigationInfo rni)
		{
			if (!rni.SkipShowRecord)
			{
				m_mediator.IdleQueue.Add(IdleQueuePriority.High, ShowRecordOnIdle, rni);
			}
		}

		/// <summary>
		/// Shows the record.
		/// </summary>
		protected override void ShowRecord()
		{
			ShowRecord(new RecordNavigationInfo(Clerk, Clerk.SuppressSaveOnChangeRecord, false, false));
		}

		// The record the view shows for a clerk object: a showDescendantInRoot tool displays
		// the subrecord's owning root, so every show/refresh path resolves through this.
		private ICmObject ResolveShownRecord(ICmObject obj)
		{
			if (obj == null || !m_showDescendantInRoot)
				return obj;
			while (obj.Owner != Clerk.OwningObject)
				obj = obj.Owner;
			return obj;
		}

		/// <summary>
		/// Shows the record on idle. This is where the record is actually shown.
		/// </summary>
		/// <param name="parameter">The parameter.</param>
		bool ShowRecordOnIdle(object parameter)
		{
			if (IsDisposed)
				return true;

			base.ShowRecord();
			int msStart = Environment.TickCount;
			Debug.Assert(m_dataEntryForm != null);

			var rni = (RecordNavigationInfo) parameter;
			ForgetShownRecordIfLeaving();
			// Auto-save (14.4) must run BEFORE the clerk's save-on-change-record:
			// RecordClerk.SaveOnChangeRecord force-EndUndoTasks any open undo task wholesale
			// (LT-16673), which would commit invalid staged state past the validation gate.
			// Unconditional: a no-op while legacy is active (no fenced session can be open).
			SettleDetailEdits();
			bool oldSuppressSaveOnChangeRecord = Clerk.SuppressSaveOnChangeRecord;
			Clerk.SuppressSaveOnChangeRecord = rni.SuppressSaveOnChangeRecord;
			PrepCacheForNewRecord();
			Clerk.SuppressSaveOnChangeRecord = oldSuppressSaveOnChangeRecord;

			if (Clerk.CurrentObject == null || Clerk.SuspendLoadingRecordUntilOnJumpToRecord)
			{
				if (ShouldUseAvaloniaLexiconEdit)
				{
					// Active-host contract: do not touch the legacy DataTree while Avalonia is active.
					// The record may be gone (deleted elsewhere); cancel rather than orphan the session.
					m_detailEditContext.Clear();
					SetShownRecord(null, null);
					EnsureAvaloniaEntryFormActive();
					m_avaloniaEntryForm.Clear();
					// A WinForms DataTree left from before a switch to the New UI must not
					// keep slices over a possibly deleted record.
					if (m_dataTreeInitialized && m_dataEntryForm != null)
						m_dataEntryForm.Reset();
				}
				else
				{
					// Switching from New with no record leaves the tree uninitialized.
					EnsureDataTreeInitialized();
					EnsureDataTreeVisible();
					m_dataEntryForm.Hide();
					m_dataEntryForm.Reset();	// in case user deleted the object it was based upon.
				}
				return true;
			}
			try
			{
				// Active-host contract: when Avalonia is active we do NOT initialize
				// or drive the legacy DataTree. Only the active framework's UI is created and shown.
				if (ShouldUseAvaloniaLexiconEdit)
				{
					EnsureAvaloniaEntryFormActive();
				}
				else
				{
					EnsureDataTreeInitialized();
					EnsureDataTreeVisible();
				}

				// Enhance: Maybe do something here to allow changing the templates without the starting the application.
				ICmObject obj = ResolveShownRecord(Clerk.CurrentObject);

				if (ShouldUseAvaloniaLexiconEdit && m_avaloniaEntryForm != null)
				{
					// Sections 6/7: the product route composes the COMPLETE entry view from the live
					// compiled layouts (full cross-object walk, headers, ifdata) and falls back to the
					// fixed first slice only if composition fails; both are editable through the fenced
					// LCModel session (6.8/6.10) with refresh propagation (3.15).
					ShowAvaloniaEntry(obj);
				}
				else
				{
					m_dataEntryForm.ShowObject(obj, m_layoutName, m_layoutChoiceField, Clerk.CurrentObject, ShouldSuppressFocusChange(rni));
					JumpToPendingFieldOnceShown(obj);
				}
			}
			catch (Exception error)
			{
				//don't really need to make the program stop just because we could not show this record.
				IApp app = m_propertyTable.GetValue<IApp>("App");
				ErrorReporter.ReportException(error, app.SettingsKey, m_propertyTable.GetValue<IFeedbackInfoProvider>("FeedbackInfoProvider").SupportEmailAddress,
					null, false);
			}
			int msEnd = Environment.TickCount;
			Debug.WriteLineIf(RuntimeSwitches.RecordTimingSwitch.TraceInfo, "ShowRecord took " + (msEnd - msStart) + " ms", RuntimeSwitches.RecordTimingSwitch.DisplayName);
			return true;
		}

		/// <summary>
		/// If this is not the focused pane in a multipane suppress, or if the navigation info requested
		/// a suppression of the focus change then return true (suppress)
		/// </summary>
		/// <param name="rni"></param>
		/// <returns></returns>
		private bool ShouldSuppressFocusChange(RecordNavigationInfo rni)
		{
			return !IsFocusedPane || rni.SuppressFocusChange;
		}

		// This plus the name of the vector gives a unique context for the DataTree control
		// parameters (e.g. "lexicon.basicEdit.DataTree"). The null-attribute shape
		// ("<vector>..DataTree", double dot) is deliberate: these strings key users' persisted
		// DataTree state, so changing the shape silently resets their layout.
		private string DataTreePersistContext
		{
			get
			{
				var persistContext = XmlUtils.GetOptionalAttributeValue(m_configurationParameters, "persistContext");
				return persistContext != ""
					? m_vectorName + "." + persistContext + ".DataTree"
					: m_vectorName + ".DataTree";
			}
		}

		private void EnsureDataTreeInitialized()
		{
			if (m_dataTreeInitialized)
				return;

			// The WinForms DataTree is built only while the WinForms view is active; the New UI
			// never builds or drives one.
			m_activeHostContract.AssertLegacyDataTreeDriveAllowed();

			m_dataEntryForm.PersistenceProvder = new PersistenceProvider(m_mediator, m_propertyTable, DataTreePersistContext);

			// A view that started in the New UI skipped the stylesheet in Init; the tree needs
			// it before ShowObject builds slices.
			if (m_dataEntryForm.StyleSheet == null)
				m_dataEntryForm.StyleSheet = FontHeightAdjuster.StyleSheetFromPropertyTable(m_propertyTable);

			SetupSliceFilter();
			m_dataEntryForm.Dock = DockStyle.Fill;
			m_dataEntryForm.SmallImages = m_propertyTable.GetValue<ImageCollection>("smallImages");
			string sDatabase = Cache.ProjectId.Name;
			m_dataEntryForm.Initialize(Cache, true, Inventory.GetInventory("layouts", sDatabase),
				Inventory.GetInventory("parts", sDatabase));
			m_dataEntryForm.Init(m_mediator, m_propertyTable, m_configurationParameters);
			if (m_dataEntryForm.AccessibilityObject != null)
				m_dataEntryForm.AccessibilityObject.Name = "RecordEditView.DataTree";

			m_menuHandler = DTMenuHandler.Create(m_dataEntryForm, m_configurationParameters);
			m_menuHandler.Init(m_mediator, m_propertyTable, m_configurationParameters);
			m_dataEntryForm.SetContextMenuHandler(m_menuHandler.ShowSliceContextMenu);

			AttachDataTreeToPanel();

			m_dataTreeInitialized = true;
		}

		private void EnsureDataTreeVisible()
		{
			SyncActiveHostContract();

			AttachDataTreeToPanel();
			m_avaloniaEntryForm?.Hide();
			m_dataEntryForm.Show();
			m_dataEntryForm.BringToFront();
		}

		private void AttachDataTreeToPanel()
		{
			if (m_dataEntryForm == null || m_panel == null)
				return;

			if (!m_panel.Controls.Contains(m_dataEntryForm))
				m_panel.Controls.Add(m_dataEntryForm);
		}

		private void DetachDataTreeFromPanel()
		{
			if (m_dataEntryForm == null || m_panel == null)
				return;

			m_dataEntryForm.Hide();
			if (m_panel.Controls.Contains(m_dataEntryForm))
				m_panel.Controls.Remove(m_dataEntryForm);
		}

		/// ------------------------------------------------------------------------------------
		/// <summary>
		/// Base method saves any time you switch between records.
		/// </summary>
		/// ------------------------------------------------------------------------------------
		protected virtual void PrepCacheForNewRecord()
		{
			Clerk.SaveOnChangeRecord();
		}

		/// <summary>
		/// Read in the parameters to determine which collection we are editing.
		/// </summary>
		protected override void ReadParameters()
		{
			base.ReadParameters();

			m_layoutName = XmlUtils.GetOptionalAttributeValue(m_configurationParameters, "layout");
			m_layoutChoiceField = XmlUtils.GetOptionalAttributeValue(m_configurationParameters, "layoutChoiceField");
			m_titleField = XmlUtils.GetAttributeValue(m_configurationParameters, "titleField");
			if (!string.IsNullOrEmpty(m_titleField))
				Cache.DomainDataByFlid.AddNotification(this);
			string titleId = XmlUtils.GetAttributeValue(m_configurationParameters, "altTitleId");
			if (titleId != null)
				m_titleStr = StringTable.Table.GetString(titleId, "AlternativeTitles");
			m_printLayout = XmlUtils.GetAttributeValue(m_configurationParameters, "printLayout");
		}

		protected override void SetupDataContext()
		{
			Debug.Assert(m_configurationParameters != null);

			base.SetupDataContext();

			// InitBase() calls SetupDataContext() before RecordEditView.Init() resolves
			// the framework, so resolve it too, or init falls back to the ctor default
			// (WinForms), violating the host contract for Avalonia.
			SetUIFramework(ResolveConfiguredUIFramework());

			// The record list bar must update regardless of which framework is active.
			Clerk.UpdateRecordTreeBarIfNeeded();

			// Active-host contract: initialize only the active framework's UI; the inactive one is
			// not instantiated or driven. The legacy DataTree is initialized here only when Legacy is active;
			// the Avalonia entry form is created lazily in ShowRecordOnIdle so its construction stays on the
			// idle path (the inactive legacy DataTree is never built).
			if (!ShouldUseAvaloniaLexiconEdit)
			{
				EnsureDataTreeInitialized();
				EnsureDataTreeVisible();
			}
			else
			{
				DetachDataTreeFromPanel();
			}
		}

		/// <summary>
		/// a slice filter is used to hide some slices.
		/// </summary>
		/// <remarks> this will set up a filter even if you do not specify a filter path, since
		/// some filtering is done by the FDO classes (CmObject.IsFieldRelevant)
		/// </remarks>
		/// <example>
		///		to set up a slice filter,kids the relative path in the filterPath attribute of the parameters:
		///		<control assemblyPath="xWorks.dll" class="SIL.FieldWorks.XWorks.RecordEditView">
		///			<parameters field="Entries" templatePath="LexEd\XDEs" filterPath="LexEd\basicFilter.xml">
		///			...
		///</example>
		private void SetupSliceFilter()
		{
			try
			{
				string filterPath = XmlUtils.GetOptionalAttributeValue(m_configurationParameters, "filterPath");
				if (filterPath!= null)
				{
					if (!Platform.IsWindows)
					{
						// TODO-Linux: fix the data
						filterPath = filterPath.Replace(@"\", "/");
					}

					var document = new XmlDocument();
					document.Load(FwDirectoryFinder.GetCodeFile(filterPath));
					m_dataEntryForm.SliceFilter = new SliceFilter(document);
				}
				else //just set up a minimal filter
					m_dataEntryForm.SliceFilter = new SliceFilter();
			}
			catch (Exception e)
			{
				// SIL.Utils-qualified: the SIL.Reporting using (Logger) also exports a ConfigurationException.
				throw new SIL.Utils.ConfigurationException ("Could not load the filter.", m_configurationParameters, e);
			}
		}

		#endregion // Other methods

		/// <summary>
		/// get our DataTree for testing
		/// </summary>
		public DataTree DatTree
		{
			get
			{
				CheckDisposed();

				return m_dataEntryForm;
			}
		}

		/// <summary>
		/// subclasses should override if they have more targets
		/// </summary>
		/// <returns></returns>
		protected override void GetMessageAdditionalTargets(List<IxCoreColleague> collector)
		{
			if(!m_fullyInitialized)
				return;

			// The DataTree and its menu handler answer commands only while the WinForms view is
			// active. A tree left from before a switch to the New UI answers nothing.
			if (ShouldUseAvaloniaLexiconEdit || !m_dataTreeInitialized)
				return;

			if (m_dataEntryForm != null)
				collector.Add(m_dataEntryForm);

			if (m_menuHandler != null)
				collector.Add(m_menuHandler);
		}

		#region IxCoreCtrlTabProvider implementation

		public override Control PopulateCtrlTabTargetCandidateList(List<Control> targetCandidates)
		{
			if (targetCandidates == null)
				throw new ArgumentNullException("targetCandidates");

			if (ShouldUseAvaloniaLexiconEdit && m_avaloniaEntryForm != null)
			{
				targetCandidates.Add(m_avaloniaEntryForm);
				return m_avaloniaEntryForm.ContainsFocus ? m_avaloniaEntryForm : null;
			}

			// when switching panes, we want to give the focus to the CurrentSlice(if any)
			if (m_dataEntryForm != null && m_dataEntryForm.CurrentSlice != null)
			{
				targetCandidates.Add(m_dataEntryForm.CurrentSlice);
				return m_dataEntryForm.CurrentSlice.ContainsFocus ? m_dataEntryForm.CurrentSlice : null;
			}

			return base.PopulateCtrlTabTargetCandidateList(targetCandidates);
		}

		#endregion  IxCoreCtrlTabProvider implementation

		#region Component Designer generated code
		/// -----------------------------------------------------------------------------------
		/// <summary>
		/// Required method for Designer support - do not modify
		/// the contents of this method with the code editor.
		/// </summary>
		/// -----------------------------------------------------------------------------------
		private void InitializeComponent()
		{
			this.components = new System.ComponentModel.Container();
			System.Resources.ResourceManager resources = new System.Resources.ResourceManager(typeof(RecordEditView));
			this.buttonImages = new System.Windows.Forms.ImageList(this.components);
			this.m_panel = new System.Windows.Forms.Panel();
			this.m_dataEntryForm.AccessibilityObject.Name = "RecordEditView.DataTree";
			this.SuspendLayout();
			//
			// m_informationBar
			//
			//this.m_informationBar.DockPadding.All = 5;
			//this.m_informationBar.Name = "m_informationBar";
			//
			// buttonImages
			//
			this.buttonImages.ImageSize = new System.Drawing.Size(16, 16);
			this.buttonImages.ImageStream = ((System.Windows.Forms.ImageListStreamer)(resources.GetObject("buttonImages.ImageStream")));
			this.buttonImages.TransparentColor = System.Drawing.Color.Fuchsia;
			//
			// m_panel
			//
			this.m_panel.Controls.Add(this.m_dataEntryForm);
			this.m_panel.Dock = System.Windows.Forms.DockStyle.Fill;
			this.m_panel.Location = new System.Drawing.Point(0, 0);
			this.m_panel.Name = "m_panel";
			this.m_panel.Size = new System.Drawing.Size(752, 150);
			this.m_panel.TabIndex = 2;
			this.m_panel.AccessibilityObject.Name = "Panel";
			//
			// m_dataEntryForm
			//
			this.m_dataEntryForm.Dock = System.Windows.Forms.DockStyle.Fill;
			this.m_dataEntryForm.Location = new System.Drawing.Point(0, 0);
			this.m_dataEntryForm.Name = "m_dataEntryForm";
			this.m_dataEntryForm.PersistenceProvder = null;
			this.m_dataEntryForm.Size = new System.Drawing.Size(752, 150);
			this.m_dataEntryForm.SliceFilter = null;
			this.m_dataEntryForm.SmallImages = null;
			this.m_dataEntryForm.StyleSheet = null;
			this.m_dataEntryForm.TabIndex = 3;
			//
			// RecordEditView
			//
			//this.Controls.Add(this.m_informationBar);
			this.Controls.Add(this.m_panel);
			this.Name = "RecordEditView";
			this.Controls.SetChildIndex(this.m_panel, 0);
			//this.Controls.SetChildIndex(this.m_informationBar, 0);
			this.ResumeLayout(false);

		}
		#endregion

		public void PropChanged(int hvo, int tag, int ivMin, int cvIns, int cvDel)
		{
			// if the title field property changed, update the pane bar text
			if (!string.IsNullOrEmpty(m_titleField))
			{
				ICmObject curObj = Clerk.CurrentObject;
				if (curObj != null)
				{
					int flid = Cache.MetaDataCacheAccessor.GetFieldId2(curObj.ClassID, m_titleField, true);
					if (hvo == curObj.Hvo && tag == flid)
						SetInfoBarText();
				}
			}
		}

		#region Print methods

		public bool OnPrint(object args)
		{
			CheckDisposed();

			if (m_printLayout == null || Clerk.CurrentObject == null)
				return false;
			// Don't bother; this edit view does not specify a print layout, or there's nothing to print.

			var area = m_propertyTable.GetStringProperty("areaChoice", null);
			string toolId;
			switch (area)
			{
				case "notebook":
					toolId = "notebookDocument";
					break;
				case "lexicon":
					toolId = "lexiconDictionary";
					break;
				default:
					return false;
			}
			var docViewConfig = FindToolInXMLConfig(toolId);
			if (docViewConfig == null)
				return false;
			var innerControlNode = GetToolInnerControlNodeWithRightLayout(docViewConfig);
			if (innerControlNode == null)
				return false;
			using (var docView = CreateDocView(innerControlNode))
			{
				if (docView == null)
					return false;

				using (var pd = new PrintDocument())
				using (var dlg = new PrintDialog())
				{
					dlg.Document = pd;
					dlg.AllowSomePages = true;
					dlg.AllowSelection = false;
					dlg.PrinterSettings.FromPage = 1;
					dlg.PrinterSettings.ToPage = 1;
					if (dlg.ShowDialog() == DialogResult.OK)
					{
						// REVIEW: .NET does not appear to handle the collation setting correctly
						// so for now, we do not support non-collated printing.  Forcing the setting
						// seems to work fine.
						dlg.Document.PrinterSettings.Collate = true;
						docView.PrintFromDetail(pd, Clerk.CurrentObject.Hvo);
					}
				}
				return true;
			}
		}

		private XmlNode GetToolInnerControlNodeWithRightLayout(XmlNode docViewConfig)
		{
			var paramNode = docViewConfig.SelectSingleNode("control//parameters[@layout = \"" + m_printLayout + "\"]");
			if (paramNode == null)
				return null;
			return paramNode.ParentNode;
		}

		private XmlNode FindToolInXMLConfig(string docToolValue)
		{
			// At this point m_configurationParameters holds the RecordEditView parameter node.
			// We need to find the tool that has a value attribute matching our input
			// parameter (docToolValue).
			var path = ".//tools/tool[@value = \""+docToolValue+"\"]";
			return m_configurationParameters.OwnerDocument.SelectSingleNode(path);
		}

		private XmlDocView CreateDocView(XmlNode parentConfigNode)
		{
			Debug.Assert(parentConfigNode != null,
				"Can't create a view without the XML control configuration.");
			XmlDocView docView;
			try
			{
				docView = (XmlDocView)DynamicLoader.CreateObjectUsingLoaderNode(parentConfigNode);
			}
			catch (Exception)
			{
				return null;
			}
			// TODO: Not right yet!
			docView.Init(m_mediator, m_propertyTable, parentConfigNode.SelectSingleNode("parameters"));
			return docView;
		}

		#endregion

		public bool IsFocusedPane
		{
			get;
			set;
		}
	}
}
