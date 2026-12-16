// Copyright (c) 2015 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml;
using System.Windows.Forms;
using SIL.FieldWorks.Common.FwUtils;
using SIL.LCModel;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Infrastructure;
using SIL.FieldWorks.Common.Controls;
using SIL.FieldWorks.Common.ViewsInterfaces;
using SIL.FieldWorks.Common.Framework.DetailControls;
using SIL.FieldWorks.Common.RootSites;
using SIL.FieldWorks.LexText.Controls;
using SIL.FieldWorks.FdoUi;
using SIL.LCModel.DomainServices;
using SIL.Utils;
using XCore;

namespace SIL.FieldWorks.XWorks.MorphologyEditor
{
	/// <summary>
	/// This class class represents a rule formula control. It is not intended to be
	/// used directly. Specific phonological/morphological rules should extend this
	/// class. It is not abstract so that it can be modified in Windows Form designer. It
	/// is a button launcher with a rule formula view and a rule insertion control.
	///
	/// It handles selection, deletion, insertion, and cursor movement for a rule formula.
	/// Rules that extend this class override the methods that provide information about the
	/// various table cells in the rule and the data contained in each cell.
	/// </summary>
	public class RuleFormulaControl : ButtonLauncher, IPatternControl
	{
		protected enum RuleInsertType
		{
			Phoneme,
			NaturalClass,
			WordBoundary,
			MorphemeBoundary,
			Features,
			Variable,
			Index,
			SetMappingFeatures,
			SetMappingNaturalClass,
			Column
		};

		private static string GetOptionString(RuleInsertType type)
		{
			switch (type)
			{
				case RuleInsertType.MorphemeBoundary:
					return MEStrings.ksRuleMorphBdryOpt;

				case RuleInsertType.NaturalClass:
					return MEStrings.ksRuleNCOpt;

				case RuleInsertType.Phoneme:
					return MEStrings.ksRulePhonemeOpt;

				case RuleInsertType.WordBoundary:
					return MEStrings.ksRuleWordBdryOpt;

				case RuleInsertType.Features:
					return MEStrings.ksRuleFeaturesOpt;

				case RuleInsertType.Variable:
					return MEStrings.ksRuleVarOpt;

				case RuleInsertType.Index:
					return MEStrings.ksRuleIndexOpt;

				case RuleInsertType.SetMappingFeatures:
					return MEStrings.ksSetFeaturesOpt;

				case RuleInsertType.SetMappingNaturalClass:
					return MEStrings.ksSetNaturalClassOpt;

				case RuleInsertType.Column:
					return MEStrings.ksRuleColOpt;
			}

			return null;
		}

		protected class InsertOption
		{
			private readonly RuleInsertType m_type;

			public InsertOption(RuleInsertType type)
			{
				m_type = type;
			}

			public RuleInsertType Type
			{
				get { return m_type; }
			}

			public override string ToString()
			{
				return GetOptionString(m_type);
			}
		}

		protected InsertionControl m_insertionControl;
		protected PatternView m_view;

		public RuleFormulaControl()
		{
			InitializeComponent();
		}

		public RuleFormulaControl(XmlNode configurationNode)
		{
			m_configurationNode = configurationNode;
			InitializeComponent();
		}

		public RootSite RootSite
		{
			get
			{
				CheckDisposed();
				return m_view;
			}
		}

		public InsertionControl InsertionControl
		{
			get
			{
				CheckDisposed();
				return m_insertionControl;
			}
		}

		public override bool SliceIsCurrent
		{
			set
			{
				CheckDisposed();
				base.SliceIsCurrent = value;
				if (value)
					m_view.Select();
			}
		}

		protected override Mediator Mediator
		{
			get
			{
				return m_mediator;
			}
		}

		/// <summary>
		/// Indicates that a PhSimpleContextNC with a PhNCFeatures is currently selected.
		/// </summary>
		public bool IsFeatsNCContextCurrent
		{
			get
			{
				CheckDisposed();
				var ctxt = CurrentContext;
				if (ctxt  != null && ctxt.ClassID == PhSimpleContextNCTags.kClassId)
				{
					var ncCtxt = (IPhSimpleContextNC) ctxt;
					if (ncCtxt.FeatureStructureRA != null)
						return ncCtxt.FeatureStructureRA.ClassID == PhNCFeaturesTags.kClassId;
				}
				return false;
			}
		}

		/// <summary>
		/// Indicates that a PhSimpleContextNC is currently selected.
		/// </summary>
		public bool IsNCContextCurrent
		{
			get
			{
				CheckDisposed();
				var ctxt = CurrentContext;
				if (ctxt != null && ctxt.ClassID == PhSimpleContextNCTags.kClassId)
				{
					var ncCtxt = (IPhSimpleContextNC) ctxt;
					return ncCtxt.FeatureStructureRA != null;
				}
				return false;
			}
		}

		/// <summary>
		/// Indicates that a PhSimpleContextSeg is currently selected.
		/// </summary>
		public bool IsPhonemeContextCurrent
		{
			get
			{
				CheckDisposed();
				var ctxt = CurrentContext;
				if (ctxt != null && ctxt.ClassID == PhSimpleContextSegTags.kClassId)
				{
					var segCtxt = (IPhSimpleContextSeg) ctxt;
					return segCtxt.FeatureStructureRA != null;
				}
				return false;
			}
		}

		/// <summary>
		/// Gets the currently selected simple context.
		/// </summary>
		/// <value>The current context hvo.</value>
		public IPhSimpleContext CurrentContext
		{
			get
			{
				CheckDisposed();
				var obj = CurrentObject;
				if (obj == null)
					return null;
				if (obj.ClassID == PhIterationContextTags.kClassId)
				{
					var iterCtxt = (IPhIterationContext) obj;
					return iterCtxt.MemberRA as IPhSimpleContext;
				}
				return obj as IPhSimpleContext;
			}
		}

		public ICmObject CurrentObject
		{
			get
			{
				CheckDisposed();
				SelectionHelper sel = SelectionHelper.Create(m_view);
				ICmObject obj = GetCmObject(sel, SelectionHelper.SelLimitType.Anchor);
				ICmObject endObj = GetCmObject(sel, SelectionHelper.SelLimitType.End);
				if (obj != endObj || obj == null || endObj == null)
					return null;
				return obj;
			}
		}

		public override void Initialize(LcmCache cache, ICmObject obj, int flid, string fieldName, IPersistenceProvider persistProvider,
			Mediator mediator, PropertyTable propertyTable, string displayNameProperty, string displayWs)
		{
			CheckDisposed();

			base.Initialize(cache, obj, flid, fieldName, persistProvider, mediator, propertyTable, displayNameProperty, displayWs);

			m_mainControl = m_view;

			m_view.SelectionChanged += SelectionChanged;
			m_view.RemoveItemsRequested += RemoveItemsRequested;
			m_view.ContextMenuRequested += ContextMenuRequested;

			m_insertionControl.Insert += m_insertionControl_Insert;
		}

		private static int ToCellId(object ctxt)
		{
			return (int?) ctxt ?? -1;
		}

		private static object ToContextObject(int cellId)
		{
			if (cellId == -1)
				return null;
			return cellId;
		}

		public object GetContext(SelectionHelper sel)
		{
			return ToContextObject(GetCell(sel));
		}

		public object GetContext(SelectionHelper sel, SelectionHelper.SelLimitType limit)
		{
			return ToContextObject(GetCell(sel, limit));
		}

		public object GetItem(SelectionHelper sel, SelectionHelper.SelLimitType limit)
		{
			return GetCmObject(sel, limit);
		}

		public int GetItemContextIndex(object ctxt, object obj)
		{
			return GetItemCellIndex(ToCellId(ctxt), (ICmObject) obj);
		}

		public SelLevInfo[] GetLevelInfo(object ctxt, int index)
		{
			return GetLevelInfo(ToCellId(ctxt), index);
		}

		public int GetContextCount(object ctxt)
		{
			return GetCellCount(ToCellId(ctxt));
		}

		public object GetNextContext(object ctxt)
		{
			return ToContextObject(GetNextCell(ToCellId(ctxt)));
		}

		public object GetPrevContext(object ctxt)
		{
			return ToContextObject(GetPrevCell(ToCellId(ctxt)));
		}

		public int GetFlid(object ctxt)
		{
			return GetFlid(ToCellId(ctxt));
		}

		protected int GetCell(SelectionHelper sel)
		{
			if (sel == null)
				return -1;

			int cellId = GetCell(sel, SelectionHelper.SelLimitType.Anchor);

			if (sel.IsRange && cellId != -1)
			{
				int endCellId = GetCell(sel, SelectionHelper.SelLimitType.End);
				if (cellId != endCellId)
					return -1;
			}
			return cellId;
		}

		protected virtual int GetCell(SelectionHelper sel, SelectionHelper.SelLimitType limit)
		{
			throw new NotImplementedException();
		}

		protected virtual ICmObject GetCmObject(SelectionHelper sel, SelectionHelper.SelLimitType limit)
		{
			throw new NotImplementedException();
		}

		protected virtual int GetCellCount(int cellId)
		{
			throw new NotImplementedException();
		}

		protected virtual int GetItemCellIndex(int cellId, ICmObject obj)
		{
			throw new NotImplementedException();
		}

		protected virtual SelLevInfo[] GetLevelInfo(int cellId, int index)
		{
			throw new NotImplementedException();
		}

		protected virtual int GetNextCell(int cellId)
		{
			throw new NotImplementedException();
		}

		protected virtual int GetPrevCell(int cellId)
		{
			throw new NotImplementedException();
		}

		protected virtual int GetFlid(int cellId)
		{
			throw new NotImplementedException();
		}

		private int InsertNC(IPhNaturalClass nc, SelectionHelper sel, out int cellIndex)
		{
			IPhSimpleContextNC ctxt;
			return InsertNC(nc, sel, out cellIndex, out ctxt);
		}

		/// <summary>
		/// Inserts an item from a natural class.
		/// </summary>
		/// <param name="nc">The natural class.</param>
		/// <param name="sel">The selection.</param>
		/// <param name="cellIndex">Index of the new item.</param>
		/// <param name="ctxt">The new context.</param>
		/// <returns>
		/// The ID of the cell that the item was inserted into
		/// </returns>
		protected virtual int InsertNC(IPhNaturalClass nc, SelectionHelper sel, out int cellIndex, out IPhSimpleContextNC ctxt)
		{
			throw new NotImplementedException();
		}

		/// <summary>
		/// Inserts an item from a phoneme.
		/// </summary>
		/// <param name="phoneme">The phoneme.</param>
		/// <param name="sel">The selection.</param>
		/// <param name="cellIndex">Index of the new item.</param>
		/// <returns>
		/// The ID of the cell that the item was inserted into
		/// </returns>
		protected virtual int InsertPhoneme(IPhPhoneme phoneme, SelectionHelper sel, out int cellIndex)
		{
			throw new NotImplementedException();
		}

		/// <summary>
		/// Inserts an item from a boundary.
		/// </summary>
		/// <param name="bdry">The boundary.</param>
		/// <param name="sel">The sel.</param>
		/// <param name="cellIndex">Index of the new item.</param>
		/// <returns>
		/// The ID of the cell that the item was inserted into
		/// </returns>
		protected virtual int InsertBdry(IPhBdryMarker bdry, SelectionHelper sel, out int cellIndex)
		{
			throw new NotImplementedException();
		}

		/// <summary>
		/// Inserts a new column.
		/// </summary>
		/// <param name="sel">The selection.</param>
		/// <returns>The ID of the new cell</returns>
		protected virtual int InsertColumn(SelectionHelper sel)
		{
			throw new NotImplementedException();
		}

		/// <summary>
		/// Inserts an item from the specified rule mapping index.
		/// </summary>
		/// <param name="index">The rule mapping index.</param>
		/// <param name="sel">The selection.</param>
		/// <param name="cellIndex">Index of the new item.</param>
		/// <returns>The ID of the cell that the item was inserted into</returns>
		protected virtual int InsertIndex(int index, SelectionHelper sel, out int cellIndex)
		{
			throw new NotImplementedException();
		}

		public virtual void SetMappingFeatures(SelectionHelper sel)
		{
			throw new NotImplementedException();
		}

		public virtual void SetMappingNaturalClass(SelectionHelper sel)
		{
			throw new NotImplementedException();
		}



		/// <summary>
		/// Inserts the variable (PhVariable).
		/// </summary>
		/// <param name="sel">The selection.</param>
		/// <param name="cellIndex">Index of the new item.</param>
		/// <returns>The ID of the cell that the item was inserted into</returns>
		protected virtual int InsertVariable(SelectionHelper sel, out int cellIndex)
		{
			throw new NotImplementedException();
		}

		/// <summary>
		/// Removes items based on the specified selection and direction.
		/// </summary>
		/// <param name="sel">The selection.</param>
		/// <param name="forward">if <c>true</c> delete button was used, otherwise backspace was used</param>
		/// <param name="cellIndex">Index of the item before the removed items.</param>
		/// <returns>The ID of the cell that was removed from</returns>
		protected virtual int RemoveItems(SelectionHelper sel, bool forward, out int cellIndex)
		{
			throw new NotImplementedException();
		}

		/// <summary>
		/// Updates the environment.
		/// </summary>
		/// <param name="env">The environment.</param>
		/// <returns>The ID of the cell that the environment was updated in</returns>
		protected virtual int UpdateEnvironment(IPhEnvironment env)
		{
			throw new NotImplementedException();
		}

		protected virtual string FeatureChooserHelpTopic
		{
			get
			{
				throw new NotImplementedException();
			}
		}

		protected virtual string RuleName
		{
			get
			{
				throw new NotImplementedException();
			}
		}

		protected virtual string ContextMenuID
		{
			get
			{
				throw new NotImplementedException();
			}
		}

		/// <summary>
		/// Handle launching of the environment chooser.
		/// </summary>
		/// <remarks>
		/// Subclasses should override this method, if the SimpleListChooser is not suitable.
		/// </remarks>
		protected override void HandleChooser()
		{
			// get all valid environments
			var candidates = new HashSet<ICmObject>();
			foreach (var env in m_cache.LangProject.PhonologicalDataOA.EnvironmentsOS)
			{
				ConstraintFailure failure;
				if (env.CheckConstraints(PhEnvironmentTags.kflidStringRepresentation, false, out failure))
					candidates.Add(env);
			}

			string displayWs = "analysis vernacular";
			IPhEnvironment selectedEnv = null;
			if (m_configurationNode != null)
			{
				XmlNode node = m_configurationNode.SelectSingleNode("deParams");
				if (node != null)
					displayWs = XmlUtils.GetAttributeValue(node, "ws", "analysis vernacular").ToLower();
			}

			var labels = ObjectLabel.CreateObjectLabels(m_cache, candidates.OrderBy(e => e.ShortName), null, displayWs);

			using (var chooser = new SimpleListChooser(m_persistProvider, labels,
				m_fieldName, m_propertyTable.GetValue<IHelpTopicProvider>("HelpTopicProvider")))
			{
				chooser.Cache = m_cache;
				chooser.TextParamHvo = m_cache.LangProject.PhonologicalDataOA.Hvo;
				chooser.SetHelpTopic(Slice.GetChooserHelpTopicID(Slice.HelpTopicID));
				chooser.InitializeExtras(m_configurationNode, m_mediator, m_propertyTable);

				DialogResult res = chooser.ShowDialog();
				if (res != DialogResult.Cancel)
				{
					chooser.HandleAnyJump();

					if (chooser.ChosenOne != null)
						selectedEnv = chooser.ChosenOne.Object as IPhEnvironment;
				}
			}

			// return focus to the view
			m_view.Select();
			if (selectedEnv != null)
			{
				int cellId = -1;
				UndoableUnitOfWorkHelper.Do(MEStrings.ksRuleUndoUpdateEnv, MEStrings.ksRuleRedoUpdateEnv, selectedEnv, () =>
				{
					cellId = UpdateEnvironment(selectedEnv);
				});

				ReconstructView(cellId, -1, true);
			}
		}

		/// <summary>
		/// Handles the Insert event of the m_insertionControl control.
		/// </summary>
		/// <param name="sender">The source of the event.</param>
		/// <param name="e">The <see cref="InsertEventArgs"/> instance containing the event data.</param>
		private void m_insertionControl_Insert(object sender, InsertEventArgs e)
		{
			var option = (InsertOption) e.Option;

			var undo = string.Format(MEStrings.ksRuleUndoInsert, option);
			var redo = string.Format(MEStrings.ksRuleRedoInsert, option);

			SelectionHelper sel = SelectionHelper.Create(m_view);
			if (sel == null)
			{
				// The selection can become invalid because of an undo (see LT-20588).
				m_insertionControl.UpdateOptionsDisplay();
				return;
			}
			int cellId = -1;
			int cellIndex = -1;
			switch (option.Type)
			{
				case RuleInsertType.Phoneme:
					IEnumerable<IPhPhoneme> phonemes = m_cache.LangProject.PhonologicalDataOA.PhonemeSetsOS[0].PhonemesOC.OrderBy(ph => ph.ShortName);
					ICmObject phonemeObj = DisplayChooser(MEStrings.ksRulePhonemeOpt, MEStrings.ksRulePhonemeChooserLink,
						"phonemeEdit", "RulePhonemeFlatList", phonemes);
					var phoneme = phonemeObj as IPhPhoneme;
					if (phoneme == null)
						return;
					UndoableUnitOfWorkHelper.Do(undo, redo, m_cache.ActionHandlerAccessor, () =>
						{
							cellId = InsertPhoneme(phoneme, sel, out cellIndex);
						});
					break;

				case RuleInsertType.NaturalClass:
					// show all natural classes that are not auto generated
					IEnumerable<IPhNaturalClass> natClasses = m_cache.LangProject.PhonologicalDataOA.NaturalClassesOS.Where(natc => !IsAutoGeneratedNaturalClass(natc))
						.OrderBy(natc => natc.ShortName);
					ICmObject ncObj = DisplayChooser(MEStrings.ksRuleNCOpt, MEStrings.ksRuleNCChooserLink,
						"naturalClassedit", "RuleNaturalClassFlatList", natClasses);
					var nc = ncObj as IPhNaturalClass;
					if (nc == null)
						return;
					UndoableUnitOfWorkHelper.Do(undo, redo, m_cache.ActionHandlerAccessor, () =>
						{
							cellId = InsertNC(nc, sel, out cellIndex);
						});
					break;

				case RuleInsertType.Features:
					using (var featChooser = new PhonologicalFeatureChooserDlg())
					{
						SetupPhonologicalFeatureChoooserDlg(featChooser);
						featChooser.SetHelpTopic(FeatureChooserHelpTopic);
						DialogResult res = featChooser.ShowDialog();
						if (res == DialogResult.OK)
						{
							UndoableUnitOfWorkHelper.Do(undo, redo, m_cache.ActionHandlerAccessor, () =>
								{
									IPhNCFeatures featNC = m_cache.ServiceLocator.GetInstance<IPhNCFeaturesFactory>().Create();
									m_cache.LangProject.PhonologicalDataOA.NaturalClassesOS.Add(featNC);
									featNC.Name.SetUserWritingSystem(string.Format(MEStrings.ksRuleNCFeatsName, RuleName));
									featNC.FeaturesOA = m_cache.ServiceLocator.GetInstance<IFsFeatStrucFactory>().Create();
									IPhSimpleContextNC ctxt;
									cellId = InsertNC(featNC, sel, out cellIndex, out ctxt);
									featChooser.Context = ctxt;
									featChooser.UpdateFeatureStructure();
								});
						}
						else if (res != DialogResult.Cancel)
						{
							featChooser.HandleJump();
						}
					}
					break;

				case RuleInsertType.WordBoundary:
					IPhBdryMarker wordBdry = m_cache.ServiceLocator.GetInstance<IPhBdryMarkerRepository>().GetObject(LangProjectTags.kguidPhRuleWordBdry);
					UndoableUnitOfWorkHelper.Do(undo, redo, m_cache.ActionHandlerAccessor, () =>
						{
							cellId = InsertBdry(wordBdry, sel, out cellIndex);
						});
					break;

				case RuleInsertType.MorphemeBoundary:
					IPhBdryMarker morphBdry = m_cache.ServiceLocator.GetInstance<IPhBdryMarkerRepository>().GetObject(LangProjectTags.kguidPhRuleMorphBdry);
					UndoableUnitOfWorkHelper.Do(undo, redo, m_cache.ActionHandlerAccessor, () =>
						{
							cellId = InsertBdry(morphBdry, sel, out cellIndex);
						});
					break;

				case RuleInsertType.Index:
					// put the clicked index in the data field
					UndoableUnitOfWorkHelper.Do(undo, redo, m_cache.ActionHandlerAccessor, () =>
						{
							cellId = InsertIndex((int) e.Suboption, sel, out cellIndex);
						});
					break;

				case RuleInsertType.Column:
					UndoableUnitOfWorkHelper.Do(undo, redo, m_cache.ActionHandlerAccessor, () =>
						{
							cellId = InsertColumn(sel);
						});
					break;

				case RuleInsertType.Variable:
					UndoableUnitOfWorkHelper.Do(undo, redo, m_cache.ActionHandlerAccessor, () =>
						{
							cellId = InsertVariable(sel, out cellIndex);
						});
					break;

				case RuleInsertType.SetMappingFeatures:
					SetMappingFeatures(sel);
					break;

				case RuleInsertType.SetMappingNaturalClass:
					SetMappingNaturalClass(sel);
					break;

			}

			m_view.Select();
			if (cellId != -1)
			{
				// reconstruct the view and place the cursor after the newly added item
				ReconstructView(cellId, cellIndex, false);
			}
		}

		protected virtual void SetupPhonologicalFeatureChoooserDlg(PhonologicalFeatureChooserDlg featChooser)
		{
			featChooser.SetDlgInfo(m_cache, m_mediator, m_propertyTable);
		}

		protected ICmObject DisplayChooser(string fieldName, string linkText, string toolName, string guiControl, IEnumerable<ICmObject> candidates)
		{
			ICmObject obj = null;

			IEnumerable<ObjectLabel> labels = ObjectLabel.CreateObjectLabels(m_cache, candidates);

			using (var chooser = new SimpleListChooser(m_persistProvider, labels, fieldName, m_propertyTable.GetValue<IHelpTopicProvider>("HelpTopicProvider")))
			{
				chooser.Cache = m_cache;
				chooser.TextParamHvo = m_cache.LangProject.PhonologicalDataOA.Hvo;
				Guid guidTextParam = m_cache.LangProject.PhonologicalDataOA.Guid;
				chooser.AddLink(linkText, ReallySimpleListChooser.LinkType.kGotoLink,
					new FwLinkArgs(toolName, guidTextParam));
				chooser.ReplaceTreeView(m_mediator, m_propertyTable, guiControl);
				chooser.SetHelpTopic(FeatureChooserHelpTopic);

				DialogResult res = chooser.ShowDialog();
				if (res != DialogResult.Cancel)
				{
					chooser.HandleAnyJump();

					if (chooser.ChosenOne != null)
						obj = chooser.ChosenOne.Object;
				}
			}

			return obj;
		}

		protected int InsertContextInto(IPhSimpleContext ctxt, SelectionHelper sel, ILcmOwningSequence<IPhSimpleContext> seq)
		{
			ICmObject[] ctxts = seq.Cast<ICmObject>().ToArray();
			int index = GetInsertionIndex(ctxts, sel);
			// if the current selection is a range remove the items we are overwriting
			if (sel.IsRange)
			{
				var indices = GetIndicesToRemove(ctxts, sel);
				foreach (int idx in indices)
				{
					var c = (IPhSimpleContext) ctxts[idx];
					c.PreRemovalSideEffects();
					seq.Remove(c);
				}
			}
			seq.Insert(index, ctxt);
			return index;
		}

		protected int InsertContextInto(IPhSimpleContext ctxt, SelectionHelper sel, IPhSequenceContext seqCtxt)
		{
			m_cache.LangProject.PhonologicalDataOA.ContextsOS.Add(ctxt);

			ICmObject[] ctxts = seqCtxt.MembersRS.Cast<ICmObject>().ToArray();
			int index = GetInsertionIndex(ctxts, sel);
			seqCtxt.MembersRS.Insert(index, ctxt);
			// if the current selection is a range remove the items we are overwriting
			if (sel.IsRange)
			{
				var indices = GetIndicesToRemove(ctxts, sel);
				foreach (int idx in indices)
				{
					var c = (IPhPhonContext) ctxts[idx];
					c.PreRemovalSideEffects();
					m_cache.LangProject.PhonologicalDataOA.ContextsOS.Remove(c);
				}
			}
			return index;
		}

		protected virtual int GetInsertionIndex(ICmObject[] objs, SelectionHelper sel)
		{
			if (objs.Length == 0)
			{
				return 0;
			}
			ICmObject curObj = GetCmObject(sel, SelectionHelper.SelLimitType.Top);
			int ich = sel.GetIch(SelectionHelper.SelLimitType.Top);
			for (int i = 0; i < objs.Length; i++)
			{
				// if the current ich is 0, then we can safely assume we are at the beginning of
				// the current item, so insert before it, otherwise we are in the middle in which
				// case the entire item is selected or at the end, so we insert after
				if (objs[i] == curObj)
					return ich == 0 ? i : i + 1;
			}
			return objs.Length;
		}

		private void RemoveItemsRequested(object sender, RemoveItemsRequestedEventArgs e)
		{
			SelectionHelper sel = SelectionHelper.Create(m_view);
			int cellId = -1;
			int cellIndex = -1;
			UndoableUnitOfWorkHelper.Do(MEStrings.ksRuleUndoRemove, MEStrings.ksRuleRedoRemove, m_cache.ActionHandlerAccessor, () =>
			{
				cellId = RemoveItems(sel, e.Forward, out cellIndex);
			});

			// if the no cell is returned, then do not reconstruct
			if (cellId != -1 && cellId != -2)
				// if the cell index is -1 that means that we removed the first item in this cell,
				// so we move the cursor to the beginning of the first item after the removed items,
				// instead of the end of the item before the removed items.
				ReconstructView(cellId, cellIndex, cellIndex == -1);
		}

		protected bool RemoveContextsFrom(bool forward, SelectionHelper sel, ILcmOwningSequence<IPhSimpleContext> seq,
			bool preRemovalSideEffects, out int index)
		{
			index = -1;
			bool reconstruct = true;
			ICmObject[] ctxts = seq.Cast<ICmObject>().ToArray();
			// if the selection is a range remove all items in the selection
			if (sel.IsRange)
			{
				int[] indices = GetIndicesToRemove(ctxts, sel);
				// return index of the item before the removed items
				if (indices.Length > 0)
					index = indices[0] - 1;
				foreach (int idx in indices)
				{
					// Sometimes when deleting a range, DeleteUnderlyingObject() takes out
					// parts of the rule before this loop gets to it. [LT-9775]
					if (ctxts[idx].IsValidObject)
						ProcessIndicesSimpleContext(seq, ctxts, preRemovalSideEffects, idx);
				}
			}
			else
			{
				int idx = GetIndexToRemove(ctxts, sel, forward);
				if (idx > -1)
				{
					// return index of the item before the removed items
					index = idx - 1;
					ProcessIndicesSimpleContext(seq, ctxts, preRemovalSideEffects, idx);
				}
				else
				{
					// if the backspace button is pressed at the beginning of a cell or the delete
					// button is pressed at the end of a cell, don't do anything
					reconstruct = false;
				}
			}
			return reconstruct;
		}

		private void ProcessIndicesSimpleContext(ILcmOwningSequence<IPhSimpleContext> seq, ICmObject[] ctxts, bool preRemovalSideEffects,
			int idx)
		{
			if (ctxts == null || idx > ctxts.Length - 1 || idx < 0)
				return;

			var c = (IPhSimpleContext) ctxts[idx];
			if (preRemovalSideEffects)
				c.PreRemovalSideEffects();
			seq.Remove(c);
		}

		protected bool RemoveContextsFrom(bool forward, SelectionHelper sel, IPhSequenceContext seqCtxt,
			bool preRemovalSideEffects, out int index)
		{
			index = -1;
			bool reconstruct = true;
			ICmObject[] ctxts = seqCtxt.MembersRS.Cast<ICmObject>().ToArray();
			// if the selection is a range remove all items in the selection
			if (sel.IsRange)
			{
				int[] indices = GetIndicesToRemove(ctxts, sel);
				// return index of the item before the removed items
				if (indices.Length > 0)
					index = indices[0] - 1;

				foreach (int idx in indices)
				{
					// Sometimes when deleting a range, DeleteUnderlyingObject() takes out
					// parts of the rule before this loop gets to it. [LT-9775]
					if (ctxts[idx].IsValidObject)
						ProcessIndicesSeqContext(ctxts, preRemovalSideEffects, idx);
					}
			}
			else
			{
				int idx = GetIndexToRemove(ctxts, sel, forward);
				if (idx > -1)
				{
					// return index of the item before the removed items
					index = idx - 1;
					ProcessIndicesSeqContext(ctxts, preRemovalSideEffects, idx);
				}
				else
				{
					// if the backspace button is pressed at the beginning of a cell or the delete
					// button is pressed at the end of a cell, don't do anything
					reconstruct = false;
				}
			}

			return reconstruct;
		}

		private void ProcessIndicesSeqContext(ICmObject[] ctxts, bool preRemovalSideEffects, int idx)
		{
			if (ctxts == null || idx > ctxts.Length - 1 || idx < 0)
				return;

			var c = (IPhPhonContext) ctxts[idx];
			if (preRemovalSideEffects)
				c.PreRemovalSideEffects();
			m_cache.LangProject.PhonologicalDataOA.ContextsOS.Remove(c);
		}

		protected int[] GetIndicesToRemove(ICmObject[] objs, SelectionHelper sel)
		{
			ICmObject beginObj = GetCmObject(sel, SelectionHelper.SelLimitType.Top);
			ICmObject endObj = GetCmObject(sel, SelectionHelper.SelLimitType.Bottom);

			var remove = new List<int>();
			bool inRange = false;
			for (int i = 0; i < objs.Length; i++)
			{
				if (objs[i] == beginObj)
				{
					remove.Add(i);
					if (beginObj == endObj)
						break;
					inRange = true;
				}
				else if (objs[i] == endObj)
				{
					remove.Add(i);
					inRange = false;
				}
				else if (inRange)
				{
					remove.Add(i);
				}
			}
			return remove.ToArray();
		}

		protected int GetIndexToRemove(ICmObject[] objs, SelectionHelper sel, bool forward)
		{
			ICmObject obj = GetCmObject(sel, SelectionHelper.SelLimitType.Top);
			for (int i = 0; i < objs.Length; i++)
			{
				if (objs[i] == obj)
				{
					var tss = sel.GetTss(SelectionHelper.SelLimitType.Anchor);
					// if the current ich is at the end of the current string, then we can safely assume
					// we are at the end of the current item, so remove it or the next item based on what
					// key was pressed, otherwise we are in the middle in which
					// case the entire item is selected, or at the beginning, so we remove it or the previous
					// item based on what key was pressed
					if (sel.IchAnchor == tss.Length)
					{
						if (forward)
							return i == objs.Length ? -1 : i + 1;
						return i;
					}
					if (forward)
						return i == objs.Length ? -1 : i;
					return i - 1;
				}
			}

			return -1;
		}

		/// <summary>
		/// The distinct objects that use <paramref name="natClass"/>: phonological rules and
		/// affix processes whose contexts refer to it, then environments whose text names its
		/// abbreviation. When several classes share an abbreviation, environments naming it
		/// are credited only to the classes the parsers resolve it to: the last class with the
		/// abbreviation in the project's natural class list (HermitCrab) and the first
		/// segment-based class with it (XAmple). Allomorphs are not included, since an
		/// allomorph uses a natural class through an environment that names it. The users are
		/// found as the sequence is read, so reading only part of it does only part of the
		/// search.
		/// </summary>
		internal static IEnumerable<ICmObject> GetUsers(IPhNaturalClass natClass)
		{
			var users = new HashSet<ICmObject>();
			var visited = new HashSet<ICmObject>();

			// Search for phonological rules and affix processes that use the NC.
			foreach (ICmObject referrer in natClass.ReferringObjects)
			{
				foreach (ICmObject rule in OwningRules(referrer, visited))
				{
					// A rule may refer to the same NC more than once,
					// but it is still a single user of the NC.
					// Hence, a referring rule is returned only the first time it is found.
					if (users.Add(rule))
						yield return rule;
				}
			}

			// Search for environments that use the NC.
			if (!HasAbbreviation(natClass))
				// Environments name a class only by abbreviation, so one without an abbreviation
				// can't be named; BestAnalysisAlternative would give "***" for it.
				yield break;
			string abbr = natClass.Abbreviation.BestAnalysisAlternative.Text;

			IPhPhonData phonData = natClass.Cache.LangProject.PhonologicalDataOA;

			List<IPhNaturalClass> sharingAbbr = phonData.NaturalClassesOS
				.Where(nc => nc.Abbreviation.BestAnalysisAlternative.Text == abbr).ToList();

			// A shared abbreviation names only the classes the parsers resolve it to:
			// HermitCrab takes the last class with it, XAmple the first segment-based one.
			if (sharingAbbr.Count > 1)
			{
				bool isHermitCrabClass = sharingAbbr.LastOrDefault() == natClass;
				bool isXAmpleClass =
					sharingAbbr.OfType<IPhNCSegments>().FirstOrDefault() == natClass;
				if (!isHermitCrabClass && !isXAmpleClass)
					yield break;
			}

			foreach (IPhEnvironment env in phonData.EnvironmentsOS)
			{
				// A referring environment is a single user of an NC,
				// regardless of how many times it references the NC;
				// so it is returned only the first time it is found.
				if (NamesNaturalClass(env.StringRepresentation?.Text, abbr) && users.Add(env))
					yield return env;
			}
		}

		/// <summary>
		/// The number of distinct phonological rules, affix processes and environments that use
		/// <paramref name="natClass"/>.
		/// </summary>
		internal static int CountUsages(IPhNaturalClass natClass)
		{
			return GetUsers(natClass).Count();
		}

		// A natural class token in environment text: "[abbr]" or the indexed form "[abbr^n]".
		private static readonly Regex s_naturalClassToken =
			new Regex(@"\[\s*([^\]\^]+?)\s*(?:\^\s*\d+\s*)?\]");

		/// <summary>
		/// True when <paramref name="text"/> contains a natural class token, "[abbr]" or
		/// "[abbr^n]", whose abbreviation is exactly <paramref name="abbr"/>. Spaces inside the
		/// brackets are ignored; the comparison is case-sensitive.
		/// </summary>
		internal static bool NamesNaturalClass(string text, string abbr)
		{
			if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(abbr))
				return false;
			foreach (Match match in s_naturalClassToken.Matches(text))
			{
				if (match.Groups[1].Value == abbr)
					return true;
			}
			return false;
		}

		/// <summary>
		/// True when two or more distinct phonological rules, affix processes or environments
		/// use <paramref name="natClass"/>, counted as <see cref="GetUsers"/> finds them.
		/// </summary>
		internal static bool HasMoreThanOneUser(IPhNaturalClass natClass)
		{
			// GetUsers search stops at the second user instead of looping through all users.
			return GetUsers(natClass).Skip(1).Any();
		}

		/// <summary>
		/// The phonological rules and affix processes that own <paramref name="obj"/>, or that
		/// own a phonological context referring to it, directly or through other contexts.
		/// A rule may be returned more than once. Objects already in <paramref name="visited"/>
		/// are skipped, and each object examined is added to it.
		/// </summary>
		private static IEnumerable<ICmObject> OwningRules(ICmObject obj,
			HashSet<ICmObject> visited)
		{
			// Skip this object if we've already seen it.
			if (!visited.Add(obj))
				yield break;

			// IPhSegmentRule covers regular or metathesis rules; IMoAffixProcess covers APRs
			ICmObject rule = (ICmObject)obj.OwnerOfClass<IPhSegmentRule>()
							 ?? obj.OwnerOfClass<IMoAffixProcess>();
			if (rule != null)
				yield return rule;

			// If the object isn't a phonological context, any other referring objects are
			// not rules (they may be environments, allomorphs, etc).
			if (!(obj is IPhPhonContext))
				yield break;

			// If the object is a phonological context, we need to check the referrers of
			// its referrers for other rules.
			foreach (ICmObject referrer in obj.ReferringObjects)
			{
				foreach (ICmObject referrerRule in OwningRules(referrer, visited))
					yield return referrerRule;
			}
		}

		/// <summary>
		/// Brings the "shared" prefix on a generated natural class name in line with how many
		/// users the class has (see <see cref="HasMoreThanOneUser"/>): a generated name is
		/// prefixed while the class has more than one user and unprefixed otherwise. Only the
		/// name alternative that <see cref="IsFeatureBasedNCUserDefined(IPhNCFeatures)"/> reads
		/// is changed. A name the user has altered, or the name of a class the user has given an
		/// abbreviation, is left alone. Must be called inside a unit of work.
		/// </summary>
		/// <returns>True if the name was changed.</returns>
		internal static bool SyncSharedPrefix(IPhNCFeatures natClass)
		{
			if (natClass == null)
				return false;

			string ncName = GetNCName(natClass, out int wsName);

			if (!IsAutoGeneratedName(ncName, out bool hasSharedPrefix, out string unprefixedName))
				return false;

			// A class the user has given an abbreviation is theirs; its name is left as it is.
			if (HasAbbreviation(natClass))
				return false;

			bool isShared = HasMoreThanOneUser(natClass);
			if (isShared == hasSharedPrefix)
				return false;

			string newName;
			if (isShared)
			{
				// Shared but not prefixed: add the shared prefix in the interface language.
				string sharedFormat = MEStrings.ksRuleNCSharedNameFormat;
				if (sharedFormat.IndexOf("{0}", StringComparison.Ordinal) < 0)
					return false; // a prefix without the name would lose the name
				newName = string.Format(sharedFormat, ncName);
			}
			else
			{
				// Not shared but has shared prefix: remove the prefix, whatever its language.
				newName = unprefixedName;
			}

			// Update the NC name. Write the new name back to the writing system the name was
			// read from.
			natClass.Name.set_String(wsName, TsStringUtils.MakeString(newName, wsName));
			return true;
		}

		/// <summary>
		/// Applies <see cref="SyncSharedPrefix"/> to every feature-based natural class in the
		/// project. Must be called inside a unit of work.
		/// </summary>
		/// <returns>True if any name was changed.</returns>
		internal static bool SyncSharedPrefixes(LcmCache cache)
		{
			var phonData = cache.LangProject.PhonologicalDataOA;
			if (phonData == null)
				return false;

			bool changed = false;
			foreach (IPhNCFeatures natClass in phonData.NaturalClassesOS.OfType<IPhNCFeatures>())
				changed |= SyncSharedPrefix(natClass);
			return changed;
		}

		/// <summary>
		/// The name that decides whether a natural class is auto-generated: its user writing
		/// system name, or the alternative that read falls back to. <paramref name="ws"/> is
		/// the writing system the name came from. Returns null, with <paramref name="ws"/> 0,
		/// when the class has no name in any writing system.
		/// </summary>
		private static string GetNCName(IPhNaturalClass natClass, out int ws)
		{
			ws = 0;
			var name = natClass.Name;
			// With no name in any writing system, the read gives the "***" placeholder, not
			// empty text.
			if (name == null || !name.AvailableWritingSystemIds.Any(
				id => !string.IsNullOrEmpty(name.get_String(id).Text)))
				return null;
			var tssName = name.UserDefaultWritingSystem;
			if (tssName == null)
				return null;
			ws = TsStringUtils.GetWsAtOffset(tssName, 0);
			return tssName.Text;
		}

		/// <summary>
		/// Returns a bool representing whether the currently selected feature-based
		/// natural class simple context is user defined.
		/// </summary>
		/// <comments>
		/// A user-defined natural class either has no name, has a name assigned by the user,
		/// has an abbreviation assigned by the user, or has a generated name but the class
		/// is used by more than one phonological rule, affix process or environment.
		/// Natural classes are auto-generated when a user assigns phonological features,
		/// and they receive auto-generated names of a specific form.
		/// </comments>
		/// <returns>
		/// Returns false if the natural class is not feature based,
		/// or if it has no abbreviation, and it has an auto-generated name
		/// and is used by at most one phonological rule, affix process or environment.
		/// Returns true otherwise (including if the class has no name).
		/// </returns>
		public bool IsFeatureBasedNCUserDefined()
		{
			// If the class is not feature based, return false.
			if (!IsFeatsNCContextCurrent){ return false; }

			var ctxt = (IPhSimpleContextNC) CurrentContext;
			return IsFeatureBasedNCUserDefined((IPhNCFeatures)ctxt.FeatureStructureRA);
		}

		/// <summary>
		/// Reports whether a feature-based natural class is user defined.
		/// Returns true if the class has no name or a name that was not auto-generated,
		/// if the class has an abbreviation, or if <see cref="HasMoreThanOneUser"/> is true.
		/// Returns false otherwise, including if <paramref name="natClass"/> is null.
		/// </summary>
		public static bool IsFeatureBasedNCUserDefined(IPhNCFeatures natClass)
		{
			if (natClass == null)
				return false;

			// If the NC name is not auto generated, then the class is user defined.
			// A user defined NC may have no name, an auto-generated NC always has a
			// generated name.
			string ncName = GetNCName(natClass, out _);

			// Check for a generated name, in the user interface language or in English.
			// e.g. In English, the name would be "Created automatically for rule "{0}""
			if (!IsAutoGeneratedName(ncName, out _, out _))
				return true;

			// A generated class the user has given an abbreviation is treated as user defined.
			if (HasAbbreviation(natClass))
				return true;

			// A generated class with more than one user has been linked to them by the user,
			// so it is treated as user defined.
			return HasMoreThanOneUser(natClass);
		}

		/// <summary>
		/// True when <paramref name="natClass"/> has a non-blank abbreviation in any
		/// writing system.
		/// </summary>
		private static bool HasAbbreviation(IPhNaturalClass natClass)
		{
			var abbr = natClass.Abbreviation;
			return abbr != null && abbr.AvailableWritingSystemIds.Any(
				ws => !string.IsNullOrWhiteSpace(abbr.get_String(ws).Text));
		}

		/// <summary>
		/// Reports whether <paramref name="ncName"/> is exactly a name generated from
		/// <paramref name="format"/>, the format string used to name auto-generated natural
		/// classes (its rule name placeholder is "{0}"). Returns false for a null or empty name,
		/// and for a format with no placeholder, since generated names can't be recognized
		/// from it.
		/// </summary>
		internal static bool IsAutoGeneratedName(string ncName, string format)
		{
			return TryMatchFormat(ncName, format, out _);
		}

		/// <summary>
		/// Reports whether <paramref name="ncName"/> is a generated name, either exactly as
		/// generated from one of <paramref name="formats"/> or wrapped once in one of
		/// <paramref name="sharedFormats"/>, the prefixes for a generated class used by more
		/// than one rule. <paramref name="hasSharedPrefix"/> is true only for the wrapped form,
		/// and <paramref name="unprefixedName"/> is the generated name without any prefix,
		/// or null when the name is not a generated one.
		/// </summary>
		/// <param name="ncName">A Natural Class name. The method checks whether it is
		/// auto-generated.</param>
		/// <param name="formats">A list containing the generated name in the interface language,
		/// as well as in English, the fallback language.</param>
		/// <param name="sharedFormats">A list containing the shared prefix format in the
		/// interface language, as well as in English, the fallback language.</param>
		/// <param name="hasSharedPrefix">A bool indicating whether the NC name includes the
		/// sharedFormat prefix or not.</param>
		/// <param name = "unprefixedName">The generated name without any sharedPrefix.
		/// Given in the interface language if possible, or English as a fallback.</param>
		internal static bool IsAutoGeneratedName(string ncName, IEnumerable<string> formats,
			IEnumerable<string> sharedFormats, out bool hasSharedPrefix,
			out string unprefixedName)
		{
			// Shared formats are tried first: when a prefix sits where a generated format has no
			// fixed text, a prefixed name also fits that format, read as a longer rule name.
			foreach (string sharedFormat in sharedFormats)
			{
				if (TryMatchFormat(ncName, sharedFormat, out string inner)
					&& formats.Any(format => TryMatchFormat(inner, format, out _)))
				{
					hasSharedPrefix = true;
					unprefixedName = inner;
					return true;
				}
			}
			hasSharedPrefix = false;
			unprefixedName = formats.Any(format => TryMatchFormat(ncName, format, out _))
				? ncName : null;
			return unprefixedName != null;
		}

		/// <summary>
		/// Reports whether <paramref name="ncName"/> is a generated name, prefixed or not,
		/// using the generated name and prefix formats in the user interface language
		/// and in the English fallback.
		/// <paramref name="hasSharedPrefix"/> and <paramref name="unprefixedName"/> are as in
		/// <see cref="IsAutoGeneratedName(string, IEnumerable{string}, IEnumerable{string},
		/// bool, string)">
		/// the overload that takes the formats.
		/// </summary>
		private static bool IsAutoGeneratedName(string ncName, out bool hasSharedPrefix,
			out string unprefixedName)
		{
			return IsAutoGeneratedName(ncName,
				LocalizedWithEnglishFallback(nameof(MEStrings.ksRuleNCFeatsName),
					MEStrings.ksRuleNCFeatsName),
				LocalizedWithEnglishFallback(nameof(MEStrings.ksRuleNCSharedNameFormat),
					MEStrings.ksRuleNCSharedNameFormat),
				out hasSharedPrefix, out unprefixedName);
		}

		/// <summary>
		/// Returns <paramref name="localized"/>, followed by the English text of the
		/// same resource when it differs. Names written while a string was untranslated,
		/// or under another interface language, are in English.
		/// </summary>
		private static string[] LocalizedWithEnglishFallback(string resourceName, string localized)
		{
			string english =
				MEStrings.ResourceManager.GetString(resourceName, CultureInfo.InvariantCulture);
			return english == null || english == localized
				? new[] { localized }
				: new[] { localized, english };
		}

		/// <summary>
		/// Reports whether <paramref name="text"/> is exactly <paramref name="format"/> with some
		/// text in its "{0}" placeholder, and returns that text in <paramref name="filler"/>.
		/// Returns false for null or empty text, a null format, or a format with no placeholder.
		/// </summary>
		private static bool TryMatchFormat(string text, string format, out string filler)
		{
			filler = null;
			if (string.IsNullOrEmpty(text) || format == null)
				return false;

			// Different languages put the placeholder before or after the fixed text, so the text
			// on both sides of it is checked.
			int placeholderIndex = format.IndexOf("{0}", StringComparison.Ordinal);
			if (placeholderIndex < 0)
				return false;
			string preStub = format.Substring(0, placeholderIndex);
			string postStub = format.Substring(placeholderIndex + 3);

			// The whole text must be the fixed text around the placeholder; an altered name is
			// the user's.
			if (text.Length < preStub.Length + postStub.Length
				|| !text.StartsWith(preStub, StringComparison.Ordinal)
				|| !text.EndsWith(postStub, StringComparison.Ordinal))
				return false;
			filler = text.Substring(preStub.Length,
				text.Length - preStub.Length - postStub.Length);
			return true;
		}

		/// <summary>
		/// True for feature-based natural classes generated automatically for a rule.
		/// Phoneme-based classes are never auto-generated.
		/// </summary>
		public static bool IsAutoGeneratedNaturalClass(IPhNaturalClass nc)
		{
			return nc is IPhNCFeatures featNC && !IsFeatureBasedNCUserDefined(featNC);
		}

		/// <summary>
		/// Sets the phonological features for the currently selected natural class simple context with
		/// a feature-based natural class.
		/// </summary>
		public void SetContextFeatures()
		{
			SelectionHelper sel = SelectionHelper.Create(m_view);
			bool reconstruct;

			using (var featChooser = new PhonologicalFeatureChooserDlg())
			{
				var ctxt = (IPhSimpleContextNC) CurrentContext;
				var natClass = (IPhNCFeatures) ctxt.FeatureStructureRA;
				featChooser.Title = MEStrings.ksRuleFeatsChooserTitle;
				if (m_obj is IPhSegRuleRHS)
				{
					featChooser.ShowFeatureConstraintValues = true;
					if (natClass.FeaturesOA != null)
					{
						var rule = m_obj as IPhSegRuleRHS;
						featChooser.SetDlgInfo(m_cache, Mediator, m_propertyTable, rule.OwningRule, ctxt);
					}
					else
						featChooser.SetDlgInfo(m_cache, Mediator, m_propertyTable, natClass, PhNCFeaturesTags.kflidFeatures);
				}
				else
				{
					if (natClass.FeaturesOA != null)
						featChooser.SetDlgInfo(m_cache, Mediator, m_propertyTable, natClass.FeaturesOA);
					else
						featChooser.SetDlgInfo(m_cache, Mediator, m_propertyTable);
				}
				// FWR-2405: Setting the Help topic requires that the Mediator be already set!
				featChooser.SetHelpTopic("khtpChoose-Grammar-PhonRules-SetPhonologicalFeatures");
				DialogResult res = featChooser.ShowDialog();
				if (res != DialogResult.Cancel)
					featChooser.HandleJump();
				reconstruct = res == DialogResult.OK;
			}

			m_view.Select();
			if (reconstruct)
			{
				m_view.RootBox.Reconstruct();
				sel.RestoreSelectionAndScrollPos();
			}
		}

		private void ContextMenuRequested(object sender, ContextMenuRequestedEventArgs e)
		{
			e.Selection.Install();
			ICmObject obj = CurrentObject;

			if (obj != null)
			{
				// we only bother to display the context menu if an item is selected
				using (var ui = new CmObjectUi(obj))
				{
					e.Handled = ui.HandleRightClick(Mediator, m_propertyTable, this, true, ContextMenuID);
				}
			}
		}

		private void SelectionChanged(object sender, EventArgs eventArgs)
		{
			// since the context has changed update the display options on the insertion control
			m_insertionControl.UpdateOptionsDisplay();
		}

		/// <summary>
		/// Reconstructs the view and moves the cursor the specified position.
		/// </summary>
		/// <param name="cellId">The cell id.</param>
		/// <param name="cellIndex">Index of the item in the cell.</param>
		/// <param name="initial">if <c>true</c> move the cursor to the beginning of the specified item, otherwise it is moved to the end</param>
		protected void ReconstructView(int cellId, int cellIndex, bool initial)
		{
			m_view.RootBox.Reconstruct();
			m_view.SelectAt(cellId, cellIndex, initial, true, true);
		}

		internal static bool IsWordBoundary(IPhContextOrVar ctxt)
		{
			if (ctxt == null)
				return false;

			if (ctxt.ClassID == PhSimpleContextBdryTags.kClassId)
			{
				var bdryCtxt = (IPhSimpleContextBdry) ctxt;
				if (bdryCtxt.FeatureStructureRA.Guid == LangProjectTags.kguidPhRuleWordBdry)
					return true;
			}
			return false;
		}

		internal static bool IsMorphBoundary(IPhContextOrVar ctxt)
		{
			if (ctxt == null)
				return false;

			if (ctxt.ClassID == PhSimpleContextBdryTags.kClassId)
			{
				var bdryCtxt = (IPhSimpleContextBdry) ctxt;
				if (bdryCtxt.FeatureStructureRA.Guid == LangProjectTags.kguidPhRuleMorphBdry)
					return true;
			}
			return false;
		}

		#region Component Designer generated code

		private void InitializeComponent()
		{
			this.m_view = new SIL.FieldWorks.LexText.Controls.PatternView();
			this.m_insertionControl = new InsertionControl();
			this.m_panel.SuspendLayout();
			this.SuspendLayout();
			//
			// m_panel
			//
			this.m_panel.Location = new System.Drawing.Point(225, 0);
			this.m_panel.Size = new System.Drawing.Size(22, 20);
			//
			// m_btnLauncher
			//
			this.m_btnLauncher.Dock = System.Windows.Forms.DockStyle.Bottom;
			this.m_btnLauncher.Size = new System.Drawing.Size(22, 20);
			//
			// m_view
			//
			this.m_view.BackColor = System.Drawing.SystemColors.Window;
			this.m_view.Dock = System.Windows.Forms.DockStyle.Left;
			this.m_view.DoSpellCheck = false;
			this.m_view.Group = null;
			this.m_view.IsTextBox = false;
			this.m_view.Location = new System.Drawing.Point(0, 0);
			this.m_view.Mediator = null;
			this.m_view.Name = "m_view";
			this.m_view.ReadOnlyView = false;
			this.m_view.ScrollMinSize = new System.Drawing.Size(0, 0);
			this.m_view.ScrollPosition = new System.Drawing.Point(0, 0);
			this.m_view.ShowRangeSelAfterLostFocus = false;
			this.m_view.Size = new System.Drawing.Size(226, 20);
			this.m_view.SizeChangedSuppression = false;
			this.m_view.TabIndex = 3;
			this.m_view.WritingSystemFactory = null;
			this.m_view.WsPending = -1;
			this.m_view.Zoom = 1F;
			//
			// m_insertionControl
			//
			this.m_insertionControl.Dock = System.Windows.Forms.DockStyle.Bottom;
			this.m_insertionControl.Location = new System.Drawing.Point(0, 20);
			this.m_insertionControl.Name = "m_insertionControl";
			this.m_insertionControl.Size = new System.Drawing.Size(247, 23);
			this.m_insertionControl.TabIndex = 2;
			//
			// RuleFormulaControl
			//
			this.Controls.Add(this.m_view);
			this.Controls.Add(this.m_insertionControl);
			this.Name = "RuleFormulaControl";
			this.Size = new System.Drawing.Size(247, 43);
			this.Controls.SetChildIndex(this.m_insertionControl, 0);
			this.Controls.SetChildIndex(this.m_view, 0);
			this.Controls.SetChildIndex(this.m_panel, 0);
			this.m_panel.ResumeLayout(false);
			this.ResumeLayout(false);

		}
		#endregion
	}
}
