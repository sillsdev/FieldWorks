// Copyright (c) 2015-2018 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Core.WritingSystems;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.FieldWorks.Common.FwUtils;
using SIL.FieldWorks.Common.ViewsInterfaces;
using SIL.FieldWorks.Common.RootSites;
using SIL.FieldWorks.FdoUi;
using SIL.FieldWorks.Resources;
using SIL.LCModel;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Infrastructure;
using System.IO;
using SIL.LCModel.Core.Phonology;

namespace SIL.FieldWorks.IText
{
	/// <summary>
	/// View constructor for InterlinView. Just to get something working, currently
	/// it is just a literal.
	/// </summary>
	public class InterlinVc : FwBaseVc, IDisposable
	{
		#region Constants and other similar ints.

		internal int krgbNoteLabel = 100 + (100 << 8) + (100 << 16); // equal amounts of three colors produces a gray.
		internal const int kfragInterlinPara = 100000;
		protected internal const int kfragBundle = 100001;
		internal const int kfragMorphBundle = 100002;
		internal const int kfragAnalysis = 100003;
		internal const int kfragPostfix = 100004;
		internal const int kfragMorphForm = 100005;
		internal const int kfragPrefix = 100006;
		internal const int kfragCategory = 100007;
		internal const int kfragAnalysisSummary = 100009;
		internal const int kfragAnalysisMorphs = 100010;
		//internal const int kfragSummary = 100011;
		internal const int kfragSenseName = 100012;
		internal const int kfragSingleInterlinearAnalysisWithLabels = 100013; // Recycle int for: internal const int kfragMissingGloss = 100013;
		internal const int kfragDefaultSense = 100014; // Recycle int for: internal const int kfragMissingSenseobj = 100014;
		internal const int kfragBundleMissingSense = 100015;
		internal const int kfragAnalysisMissingPos = 100016;
		internal const int kfragMsa = 100017;
		//internal const int kfragMorphs = 100018;
		internal const int kfragMissingWholeAnalysis = 100019;
		internal const int kfragAnalysisMissingGloss = 100021;
		internal const int kfragWordformForm = 100022;
		internal const int kfragWordGlossGuess = 100023;
		//internal const int kfragText = 100024;
		internal const int kfragTxtSection = 100025;
		internal const int kfragStText = 100026;
		internal const int kfragParaSegment = 100027;
		internal const int kfragSegFf = 100028;
		internal const int kfragWordGloss = 100029;
		internal const int kfragIsolatedAnalysis = 100030;
		internal const int kfragMorphType = 100031;
		internal const int kfragPossibiltyAnalysisName = 100032;
		//internal const int kfragEmptyFreeTransPrompt = 100033;
		public const int kfragSingleInterlinearAnalysisWithLabelsLeftAlign = 100034;
		/// <summary>
		/// Bundle of all the freeform annotations, displayed as a fake property of 'this' to reduce
		/// what we have to regenerate when doing special prompts (Press Enter to ...).
		/// </summary>
		private const int kfragFreeformBundle = 100035;
		// These ones are special: we select one ws by adding its index in to this constant.
		// So a good-sized range of kfrags after this must be unused for each one.
		// This one is used for isolated wordforms (e.g., in Words area) using the current list of
		// analysis writing systems.
		internal const int kfragWordGlossWs = 1001000;
		// For this ones the flid and ws are determined by figuring the index and applying it to the line choice array
		internal const int kfragLineChoices = 1002000;
		// For this we follow kflidWfiAnalysis_Category and then use the ws and StringFlid indicated
		// by the offset.
		internal const int kfragAnalysisCategoryChoices = 1003000;
		// Display a morph form (including prefix/suffix info) in the WS indicated by the line choices.
		internal const int kfragMorphFormChoices = 1004000;
		// Display a group of Wss for the same Freeform annotation, starting with the ws indicated by the
		// index obtained from the offset from kfragSegFfchoices, and continuing for as many adjacent
		// specs as have the same flid.
		internal const int kfragSegFfChoices = 1005000;
		// Constants used to identify 'fake' properties to DisplayVariant.
		internal const int ktagGlossAppend = -50;
		internal const int ktagGlossPrepend = -49;
		//internal const int ktagAnalysisMissing = -51;
		//internal const int ktagSummary = -52;
		internal const int ktagBundleMissingSense = -53;
		//internal const int ktagMissingGloss = -54;
		internal const int ktagAnalysisMissingPos = -55;
		internal const int ktagMissingWholeAnalysis = -56;
		internal const int ktagAnalysisMissingGloss = -57;
		// And constants used for the 'fake' properties that break paras into
		// segments and provide defaults for wordforms
		// These two used to be constants but were made variables with dummy virtual handlers so that
		// ClearInfoAbout can clear them out.
		internal const int ktagSegmentFree = -61;
		internal const int ktagSegmentLit = -62;
		internal const int ktagSegmentNote = -63;
		internal const int ktagAnalysisStatus = -64;
		internal const int ktagMediaFile = -65;
		// flids for paragraph annotation sequences.
		internal int ktagSegmentForms;

		bool m_fIsAddingRealFormToView; // indicates we are in the context of adding real form string to the vwEnv.

		#endregion Constants and other similar ints.

		#region Data members

		protected bool m_fShowDefaultSense; // Use false to preserve prior behavior.
		protected bool m_fHaveOpenedParagraph; // Use false to preserve prior behavior.
		protected WritingSystemManager m_wsManager;
		protected ISegmentRepository m_segRepository;
		protected ICmObjectRepository m_coRepository;
		protected IWfiMorphBundleRepository m_wmbRepository;
		protected IWfiAnalysisRepository m_analRepository;
		protected int m_wsVernForDisplay;
		private int m_icurLine; // Keeps track of current interlinear line (see MaxStringWidthForChartColumn)

		protected int m_wsAnalysis;
		protected int m_wsUi;
		internal WsListManager m_WsList;
		private ITsString m_tssMissingVernacular; // A string in a Vernacular WS is missing
		private ITsString m_tssMissingAnalysis; // A string in an Analysis WS is missing
		private ITsString m_tssMissingGlossAppend;
		private ITsString m_tssMissingGlossPrepend;
		private ITsString m_tssEmptyAnalysis;  // Shown on analysis language lines when we want nothing at all to appear.
		private ITsString m_tssEmptyVern;
		private ITsString m_tssEmptyPara;
		private ITsString m_tssSpace;
		private ITsString m_tssDefaultSpace; // Space character in the default user ws.
		private ITsString m_tssEmptyString;
		private ITsString m_tssCommaSpace;
		private ITsString m_tssDefaultColon;
		private ITsString m_tssPendingGlossAffix; // LexGloss line GlossAppend or GlossPrepend
		private int m_mpBundleHeight; // millipoint height of interlinear bundle.
		private bool m_fRtl;
		private readonly IDictionary<ILgWritingSystem, ITsString> m_mapWsDirTss = new Dictionary<ILgWritingSystem, ITsString>();
		// AnnotationDefns we need
		private int m_hvoAnnDefNote;
		private MoMorphSynAnalysisUi.MsaVc m_msaVc;
		private InterlinLineChoices m_lineChoices;
		protected IVwStylesheet m_stylesheet;
		private IParaDataLoader m_loader;
		private readonly int m_selfFlid;

		private int m_leftPadding;
		private ComPictureWrapper m_PlayArrowPic;

		#endregion Data members

		/// ------------------------------------------------------------------------------------
		/// <summary>
		/// Initializes a new instance of the <see cref="InterlinVc"/> class.
		/// </summary>
		/// <remarks>We use the default analysis writing system as the default, even though
		/// this view displays data in multiple writing systems. It's pretty arbitrary in this
		/// case, but we need a valid WS because if we get an ORC, we have to create a Ts String
		/// using some writing system.</remarks>
		/// <param name="cache">The cache.</param>
		/// ------------------------------------------------------------------------------------
		public InterlinVc(LcmCache cache) : base(cache.DefaultAnalWs)
		{
			Cache = cache;
			m_wsManager = m_cache.ServiceLocator.WritingSystemManager;
			m_segRepository = m_cache.ServiceLocator.GetInstance<ISegmentRepository>();
			m_coRepository = m_cache.ServiceLocator.GetInstance<ICmObjectRepository>();
			m_wmbRepository = m_cache.ServiceLocator.GetInstance<IWfiMorphBundleRepository>();
			m_analRepository = m_cache.ServiceLocator.GetInstance<IWfiAnalysisRepository>();
			StTxtParaRepository = m_cache.ServiceLocator.GetInstance<IStTxtParaRepository>();
			m_wsAnalysis = cache.DefaultAnalWs;
			m_wsUi = cache.LanguageWritingSystemFactoryAccessor.UserWs;
			GuessCache = new InterlinViewDataCache(m_cache);
			PreferredVernWs = cache.DefaultVernWs;
			m_selfFlid = m_cache.MetaDataCacheAccessor.GetFieldId2(CmObjectTags.kClassId, "Self", false);
			m_tssMissingAnalysis = TsStringUtils.MakeString(ITextStrings.ksStars, m_wsAnalysis);
			m_tssMissingGlossAppend = TsStringUtils.MakeString(MorphServices.kDefaultSeparatorLexEntryInflTypeGlossAffix + ITextStrings.ksStars, m_wsAnalysis);
			m_tssMissingGlossPrepend = TsStringUtils.MakeString("", m_wsAnalysis);
			m_tssEmptyAnalysis = TsStringUtils.EmptyString(m_wsAnalysis);
			m_tssMissingVernacular = TsStringUtils.MakeString(ITextStrings.ksStars, cache.DefaultVernWs);
			m_WsList = new WsListManager(m_cache);
			m_tssEmptyPara = TsStringUtils.MakeString(ITextStrings.ksEmptyPara, m_wsAnalysis);
			m_tssEmptyString = TsStringUtils.MakeString(string.Empty, m_wsAnalysis);
			m_tssSpace = TsStringUtils.MakeString(" ", m_wsAnalysis);
			// Space and colon are needed in the default user ws for the media line. (Default user ws is needed in this line to match the ws used for labels.)
			m_tssDefaultSpace = TsStringUtils.MakeString(" ", cache.DefaultUserWs);
			m_tssDefaultColon = TsStringUtils.MakeString(":", cache.DefaultUserWs);
			m_msaVc = new MoMorphSynAnalysisUi.MsaVc(m_cache);

			// This usually gets overridden, but ensures default behavior if not.
			m_lineChoices = InterlinLineChoices.DefaultChoices(m_cache.LangProject,
				WritingSystemServices.kwsVernInParagraph, WritingSystemServices.kwsAnal);
			// This used to be a constant but was made variables with dummy virtual handlers so that
			// ClearInfoAbout can clear them out.
			// load guesses
			ktagSegmentForms = SegmentTags.kflidAnalyses;
			GetSegmentLevelTags(cache);
			LangProjectHvo = m_cache.LangProject.Hvo;
			m_PlayArrowPic = OLECvt.ConvertImageToComPicture(ResourceHelper.InterlinPlayArrow);
		}

		internal InterlinViewDataCache GuessCache { get; set; }

		private IStTxtParaRepository StTxtParaRepository { get; set; }

		/// <summary>
		/// Keeps track of the current interlinear line in a bundle being displayed.
		/// </summary>
		public int CurrentLine
		{
			get { return m_icurLine; }
		}

		/// <summary>
		/// Normally gets some virtual property tags we need for stuff above the bundle level.
		/// Code that is only using fragments at or below bundle may override this to do nothing,
		/// and then need not set up the virtual property handlers. See ConstChartVc.
		/// </summary>
		/// <param name="cache"></param>
		protected virtual void GetSegmentLevelTags(LcmCache cache)
		{
		}

		/// <summary>
		/// Answer true if the specified word can be analyzed. This is a further check after
		/// ensuring it has an InstanceOf. It is equivalent to the check made in case kfragBundle of
		/// Display(), but that already has access to the writing system of the Wordform.
		/// GJM - Jan 19,'10 Added check to see if this occurrence is Punctuation: Punctuation cannot be analyzed.
		/// </summary>
		internal bool CanBeAnalyzed(AnalysisOccurrence occurrence)
		{
			return !(occurrence.Analysis is IPunctuationForm) &&
				WritingSystemServices.GetAllWritingSystems(m_cache, "all vernacular", null, 0, 0).Contains(occurrence.BaselineWs);
		}

		internal IVwStylesheet StyleSheet
		{
			get
			{
				CheckDisposed();
				return m_stylesheet;
			}
			set
			{
				CheckDisposed();
				m_stylesheet = value;
			}
		}

		#region Disposable stuff
		#if DEBUG
		/// <summary/>
		~InterlinVc()
		{
			Dispose(false);
		}
		#endif

		/// <summary>
		/// Throw if the IsDisposed property is true
		/// </summary>
		public void CheckDisposed()
		{
			if (IsDisposed)
				throw new ObjectDisposedException(GetType().ToString(), "This object is being used after it has been disposed: this is an Error.");
		}

		/// <summary/>
		public bool IsDisposed { get; private set; }

		/// <inheritdoc />
		public void Dispose()
		{
			Dispose(true);
			GC.SuppressFinalize(this);
		}

		/// <summary/>
		protected virtual void Dispose(bool fDisposing)
		{
			Debug.WriteLineIf(!fDisposing, "****** Missing Dispose() call for " + GetType() + " *******");
			if (fDisposing && !IsDisposed)
			{
				// dispose managed and unmanaged objects
				// Dispose managed resources here.
				m_WsList?.Dispose();
				m_PlayArrowPic?.Dispose();
			}

			// Dispose unmanaged resources here, whether disposing is true or false.
			m_msaVc = null;
			m_cache = null;

			m_tssMissingVernacular = null;
			m_tssMissingAnalysis = null;
			m_tssMissingGlossAppend = null;
			m_tssMissingGlossPrepend = null;
			m_tssEmptyAnalysis = null;
			m_tssEmptyVern = null;
			m_tssEmptyPara = null;
			m_tssSpace = null;
			m_tssCommaSpace = null;
			m_WsList = null;
			m_PlayArrowPic = null;

			IsDisposed = true;
		}
		#endregion

		public InterlinLineChoices LineChoices
		{
			get
			{
				CheckDisposed();
				return m_lineChoices;
			}
			set
			{
				CheckDisposed();
				m_lineChoices = value;
			} // Note: caller responsible to Reconstruct if needed!
		}

		/// <summary>
		/// The direction of the paragraph.
		/// </summary>
		public bool RightToLeft
		{
			get
			{
				CheckDisposed();
				return m_fRtl;
			}
		}

		/// <summary>
		/// Gets or sets the left padding for a single interlin analysis that is always left-aligned.
		/// </summary>
		/// <value>The left padding.</value>
		public int LeftPadding
		{
			get
			{
				CheckDisposed();
				return m_leftPadding;
			}

			set
			{
				CheckDisposed();
				m_leftPadding = value;
			}
		}

		/// <summary>
		/// Indicates we are in the context of adding real form string to the vwEnv
		/// Made public for DiscourseExporter
		/// </summary>
		public bool IsDoingRealWordForm
		{
			get
			{
				CheckDisposed();
				return m_fIsAddingRealFormToView;
			}
			set
			{
				CheckDisposed();
				m_fIsAddingRealFormToView = value;
			}
		}

		/// <summary>
		/// Call this to clear the temporary cache of analyses. Minimally do this when
		/// data changes. Ideally no more often than necessary.
		/// </summary>
		public void ResetAnalysisCache()
		{
			if (m_loader != null)
			{
				CheckDisposed();
				m_loader.ResetGuessCache(IsParsingDevMode());
			}
		}

		internal bool IsParsingDevMode()
		{
			if (RootSite?.GetMaster() == null)
				return false;
			return RootSite.GetMaster().IsParsingDevMode();
		}

		internal AnalysisGuessServices GuessServices
		{
			get
			{
				if (m_loader != null && m_loader.GuessServices != null)
					return m_loader.GuessServices;
				return new AnalysisGuessServices(m_cache, IsParsingDevMode());
			}
		}

		public bool UpdatingOccurrence(IAnalysis oldAnalysis, IAnalysis newAnalysis)
		{
			if (m_loader != null)
			{
				CheckDisposed();
				return m_loader.UpdatingOccurrence(oldAnalysis, newAnalysis);
			}
			return false;
		}

		private ITsString CommaSpaceString
		{
			get
			{
				if (m_tssCommaSpace == null)
					m_tssCommaSpace = TsStringUtils.MakeString(", ", m_wsAnalysis);
				return m_tssCommaSpace;
			}
		}

		public WsListManager ListManager
		{
			get
			{
				CheckDisposed();
				return m_WsList;
			}
		}

		/// <summary>
		/// Background color indicating a guess that has been approved by a human for use somewhere.
		/// </summary>
		public static int ApprovedGuessColor
		{
			get { return (int)CmObjectUi.RGB(150, 255, 255); }
		}

		/// <summary>
		/// Background color indicating there are multiple possible human approved guesses
		/// </summary>
		public static int MultipleApprovedGuessColor
		{
			get { return (int)CmObjectUi.RGB(255, 255, 50); }
		}

		/// <summary>
		/// Background color for a guess that no human has ever endorsed directly.
		/// </summary>
		public static int MachineGuessColor
		{
			get { return (int)CmObjectUi.RGB(234, 220, 186); }
		}

		/// <summary/>
		internal InterlinDocRootSiteBase RootSite { get; set; }

		/// <summary>
		/// Clients, can supply a real vernacular alternative ws to be used for this display
		/// for lines where we can't find an appropriate one. If none is provide, we'll use cache.DefaultVernWs.
		/// </summary>
		public int PreferredVernWs
		{
			get
			{
				CheckDisposed();
				return m_wsVernForDisplay;
			}
			private set
			{
				if (value <= 0)
					throw new ArgumentException($"Expected a real vernacular ws (got {value}).");
				if (m_wsVernForDisplay == value)
					return; // already set up
				m_wsVernForDisplay = value;
				m_tssEmptyVern = TsStringUtils.EmptyString(value);
				m_fRtl = m_wsManager.Get(value).RightToLeftScript;
				m_tssMissingVernacular = TsStringUtils.MakeString(ITextStrings.ksStars, value);
			}
		}

		// Controls whether to display the default sense (true), or the normal '***' row.
		public bool ShowDefaultSense
		{
			get
			{
				CheckDisposed();
				return m_fShowDefaultSense;
			}
			set
			{
				CheckDisposed();
				m_fShowDefaultSense = value;
			}
		}

		virtual protected int LabelRGBFor(int choiceIndex)
		{
			return LabelRGBFor(m_lineChoices.EnabledLineSpecs[choiceIndex]);
		}

		virtual protected int LabelRGBFor(InterlinLineSpec spec)
		{
			return m_lineChoices.LabelRGBFor(spec);
		}

		/// <summary>
		/// Called right before adding a string or opening a flow object, sets its color.
		/// </summary>
		/// <param name="vwenv"></param>
		/// <param name="color"></param>
		protected virtual void SetColor(IVwEnv vwenv, int color)
		{
			vwenv.set_IntProperty((int)FwTextPropType.ktptForeColor,
				(int)FwTextPropVar.ktpvDefault, color);
		}

		/// <summary>
		/// Add the specified string in the specified color to the display, using the UI Writing system.
		/// </summary>
		/// <param name="vwenv"></param>
		/// <param name="color"></param>
		/// <param name="str"></param>
		protected void AddColoredString(IVwEnv vwenv, int color, string str)
		{
			SetColor(vwenv, color);
			vwenv.AddString(TsStringUtils.MakeString(str, m_wsUi));
		}

		/// <summary>
		/// Set the background color that we use to indicate a guess.
		/// </summary>
		private void SetGuessing(IVwEnv vwenv, int bgColor)
		{
			vwenv.set_IntProperty((int)FwTextPropType.ktptBackColor,
				(int)FwTextPropVar.ktpvDefault,
				bgColor);
			UsingGuess = true;
		}

		private int GetGuessColor(ICmObject obj)
		{
			IWfiAnalysis wa;
			if (IsParsingDevMode())
			{
				// Parser approval takes precedence over User approval.
				wa = (obj is IWfiGloss) ? ((IWfiGloss)obj).Analysis : obj as IWfiAnalysis;
				if (wa != null)
				{
					Opinions opinion = wa.GetAgentOpinion(wa.Cache.LangProject.DefaultParserAgent);
					if (opinion == Opinions.approves)
						return MachineGuessColor;
				}
				return ApprovedGuessColor;
			}
			// User approval takes precedence over Parser approval.
			if (obj is IWfiGloss)
				return ApprovedGuessColor;
			wa = obj as IWfiAnalysis;
			if (wa != null)
			{
				Opinions opinion = wa.GetAgentOpinion(wa.Cache.LangProject.DefaultUserAgent);
				if (opinion == Opinions.approves)
					return ApprovedGuessColor;
			}
			return MachineGuessColor;
		}

		public bool UsingGuess { get; set; }

		/// <summary>
		/// Get a guess for the given word or analysis.
		/// </summary>
		/// <param name="analysis"></param>
		/// <returns></returns>
		internal int GetGuess(IAnalysis analysis, AnalysisOccurrence occurrence)
		{
			if (GuessCache.get_IsPropInCache(occurrence, InterlinViewDataCache.AnalysisMostApprovedFlid,
				(int)CellarPropertyType.ReferenceAtomic, 0))
			{
				var hvoResult = GuessCache.get_ObjectProp(occurrence, InterlinViewDataCache.AnalysisMostApprovedFlid);
				if(hvoResult != 0 && Cache.ServiceLocator.IsValidObjectId(hvoResult))
					return hvoResult;  // may have been cleared by setting to zero, or the Decorator could have stale data
			}
			return analysis.Hvo;
		}

		// Set the properties that make the labels like "Note" 'in a fainter font" than the main text.
		private void SetNoteLabelProps(IVwEnv vwenv)
		{
			SetColor(vwenv, krgbNoteLabel);
		}

		public override void Display(IVwEnv vwenv, int hvo, int frag)
		{
			CheckDisposed();
			if (hvo == 0)
				return;		// Can't do anything without an hvo (except crash -- see LT-9348).

#if DEBUG
			//TimeRecorder.Begin("Display");
#endif
			switch (frag)
			{
			case kfragStText:	// new root object for InterlinDocChild.
				PreferredVernWs = WritingSystemServices.ActualWs(m_cache, WritingSystemServices.kwsVernInParagraph, hvo, StTextTags.kflidParagraphs);
				vwenv.AddLazyVecItems(StTextTags.kflidParagraphs, this, kfragInterlinPara);
				break;
			case kfragInterlinPara: // Whole StTxtPara. This can be the root fragment in DE view.
				if (vwenv.DataAccess.get_VecSize(hvo, StTxtParaTags.kflidSegments) == 0)
				{
					vwenv.NoteDependency(new[] { hvo }, new[] { StTxtParaTags.kflidSegments }, 1);
					vwenv.AddString(m_tssEmptyPara);
				}
				else
				{
					// no need to calculate wsVernInParagraph at the paragraph level; we must recalculate for each word.
					vwenv.AddLazyVecItems(StTxtParaTags.kflidSegments, this, kfragParaSegment);
				}
				break;
			case kfragParaSegment:
				// Don't put anything in this segment if it is a 'label' segment (typically containing a verse
				// number for TE).
				var seg = m_segRepository.GetObject(hvo);
				if (seg.IsLabel)
					break;
				// This puts ten points between segments. There's always 5 points below each line of interlinear;
				// if there are no freeform annotations another 5 points makes 10 between segments.
				// If there are freeforms, we need the full 10 points after the last of them.
				var haveFreeform = seg.FreeTranslation != null || seg.LiteralTranslation != null || seg.NotesOS.Count > 0;
				vwenv.set_IntProperty((int)FwTextPropType.ktptMarginBottom,
					(int)FwTextPropVar.ktpvMilliPoint, !haveFreeform ? 5000 : 10000);
				vwenv.OpenDiv();
				// Enhance JohnT: determine what the overall direction of the paragraph should
				// be and set it.
				if (m_mpBundleHeight == 0)
				{
					// First time...figure it out.
					int dmpx, dmpyAnal, dmpyVern;
					vwenv.get_StringWidth(m_tssEmptyAnalysis, null, out dmpx, out dmpyAnal);
					vwenv.get_StringWidth(m_tssEmptyVern, null, out dmpx, out dmpyVern);
					m_mpBundleHeight = dmpyAnal * 4 + dmpyVern * 3;
				}
				// The interlinear bundles are not editable.
				vwenv.set_IntProperty((int)FwTextPropType.ktptEditable,
					(int)FwTextPropVar.ktpvEnum, (int)TptEditable.ktptNotEditable);
				if (RightToLeft)
				{
					vwenv.set_IntProperty((int)FwTextPropType.ktptRightToLeft,
						(int)FwTextPropVar.ktpvEnum, (int)FwTextToggleVal.kttvForceOn);
					vwenv.set_IntProperty((int)FwTextPropType.ktptAlign,
						(int)FwTextPropVar.ktpvEnum, (int) FwTextAlign.ktalRight);
				}
				vwenv.set_IntProperty((int)FwTextPropType.ktptSpellCheck, (int)FwTextPropVar.ktpvEnum,
					(int)SpellingModes.ksmDoNotCheck);
				vwenv.OpenParagraph();
				AddSegmentReference(vwenv, hvo);	// Calculate and display the segment reference.
				AddLabelPile(vwenv, m_cache);
				vwenv.AddObjVecItems(SegmentTags.kflidAnalyses, this, kfragBundle);
				// JohnT, 1 Feb 2008. Took this out as I can see no reason for it; AddObjVecItems handles
				// the dependency already. Adding it just means that any change to the forms list
				// regenerates a higher level than needed, which contributes to a great deal of scrolling
				// and flashing (LT-7470).
				// Originally added by Eric in revision 72 on the trunk as part of handling phrases.
				// Eric can't see any reason we need it now, either. If you find a need to re-insert it,
				// please document carefully the reasons it is needed and what bad consequences follow
				// from removing it.
				//vwenv.NoteDependency(new int[] { hvo }, new int[] { ktagSegmentForms }, 1);
				vwenv.CloseParagraph();
				// We'd get the same visual effect from just calling AddFreeformAnnotations here. But then a regenerate
				// such as happens when hiding or showing a prompt has to redisplay the whole segment. This initially
				// makes it lazy, then the lazy stuff gets expanded. In the process we may get undesired scrolling (LT-12248).
				// So we insert another layer of object, allowing just the freeforms to be regenerated.
				var flidSelf = Cache.MetaDataCacheAccessor.GetFieldId2(CmObjectTags.kClassId, "Self", false);
				vwenv.AddObjProp(flidSelf, this, kfragFreeformBundle);
				vwenv.CloseDiv();
				break;
			case kfragFreeformBundle:
				AddFreeformAnnotations(vwenv, hvo);
				break;
			case kfragBundle: // One annotated word bundle; hvo is the IAnalysis object.
				// checking AllowLayout (especially in context of Undo/Redo make/break phrase)
				// helps prevent us from rebuilding the display until we've finished
				// reconstructing the data and cache. Otherwise we can crash.
				if (RootSite != null && !RootSite.AllowLayout)
					return;
				AddWordBundleInternal(hvo, vwenv);
				break;
			case kfragIsolatedAnalysis: // This one is used for an isolated HVO that is surely an analysis.
			{
				var wa = m_analRepository.GetObject(hvo);
				vwenv.AddObj(wa.Owner.Hvo, this, kfragWordformForm);
				vwenv.AddObj(hvo, this, kfragAnalysisMorphs);

				int chvoGlosses = wa.MeaningsOC.Count;
				for (int i = 0; i < m_WsList.AnalysisWsIds.Length; ++i)
				{
					SetColor(vwenv, LabelRGBFor(m_lineChoices.IndexInEnabled(InterlinLineChoices.kflidWordGloss,
						m_WsList.AnalysisWsIds[i])));
					if (chvoGlosses == 0)
					{
						// There are no glosses, display something indicating it is missing.
						vwenv.AddProp(ktagAnalysisMissingGloss, this, kfragAnalysisMissingGloss);
					}
					else
					{
						vwenv.AddObjVec(WfiAnalysisTags.kflidMeanings, this, kfragWordGlossWs + i);
					}
				}
				AddAnalysisPos(vwenv, hvo, hvo, -1);
			}
				break;
			case kfragAnalysisMorphs:
				int cmorphs = 0;
				ICmObject co = m_coRepository.GetObject(hvo);
				if (co is IWfiAnalysis)
					cmorphs = (co as IWfiAnalysis).MorphBundlesOS.Count;
				// We really want a variable for this...there have been pathological cases where
				// m_fHaveOpenedParagraph changed during the construction of the paragraph, and we want to be
				// sure to close the paragraph if we opened it.
				var openedParagraph = !m_fHaveOpenedParagraph;
				if (openedParagraph)
					vwenv.OpenParagraph();
				if (cmorphs == 0)
				{
					DisplayMorphBundle(vwenv, 0);
				}
				else
				{
					vwenv.AddObjVecItems(WfiAnalysisTags.kflidMorphBundles, this, kfragMorphBundle);
				}
				if (openedParagraph)
					vwenv.CloseParagraph();
				break;
			case kfragMorphType: // for export only at present, display the
				vwenv.AddObjProp(MoFormTags.kflidMorphType, this, kfragPossibiltyAnalysisName);
				break;
			case kfragPossibiltyAnalysisName:
				vwenv.AddStringAltMember(CmPossibilityTags.kflidName, m_cache.DefaultAnalWs, this);
				break;

			case kfragMorphBundle: // the lines of morpheme information (hvo is a WfiMorphBundle)
				// Make an 'inner pile' to contain the bundle of morph information.
				// Give it 10 points of separation from whatever follows.
				DisplayMorphBundle(vwenv, hvo);
				break;
			case kfragSingleInterlinearAnalysisWithLabels:
				/*
				// This puts ten points between segments. There's always 5 points below each line of interlinear;
				// if there are no freeform annotations another 5 points makes 10 between segments.
				// If there are freeforms, we need the full 10 points after the last of them.
				int cfreeform = vwenv.get_DataAccess().get_VecSize(hvo, ktagSegFF);
				vwenv.set_IntProperty((int)FwTextPropType.ktptMarginBottom,
					(int)FwTextPropVar.ktpvMilliPoint, cfreeform == 0 ? 5000 : 10000);
				*/
				vwenv.OpenDiv();
				DisplaySingleInterlinearAnalysisWithLabels(vwenv, hvo);
				vwenv.CloseDiv();
				break;
			// This frag is used to display a single interlin analysis that is always left-aligned, even for RTL languages
			case kfragSingleInterlinearAnalysisWithLabelsLeftAlign:
				vwenv.OpenDiv();
				vwenv.set_IntProperty((int)FwTextPropType.ktptPadLeading, (int)FwTextPropVar.ktpvMilliPoint, m_leftPadding);
				vwenv.OpenParagraph();
				vwenv.OpenInnerPile();
				DisplaySingleInterlinearAnalysisWithLabels(vwenv, hvo);
				vwenv.CloseInnerPile();
				vwenv.CloseParagraph();
				vwenv.CloseDiv();
				break;
			case kfragWordformForm: // The form of a WfiWordform.
				vwenv.AddStringAltMember(WfiWordformTags.kflidForm, PreferredVernWs, this);
				break;
			case kfragPrefix:
				vwenv.AddUnicodeProp(MoMorphTypeTags.kflidPrefix, PreferredVernWs, this);
				break;
			case kfragPostfix:
				vwenv.AddUnicodeProp(MoMorphTypeTags.kflidPostfix, PreferredVernWs, this);
				break;
			case kfragSenseName: // The name (gloss) of a LexSense.
				foreach (int wsId in m_WsList.AnalysisWsIds)
					vwenv.AddStringAltMember(LexSenseTags.kflidGloss,
						wsId, this);
				break;
			case kfragCategory: // the category of a WfiAnalysis, a part of speech;
				// display the Abbreviation property inherited from CmPossibility.
				foreach(var wsId in m_WsList.AnalysisWsIds)
				{
					vwenv.AddStringAltMember(CmPossibilityTags.kflidAbbreviation, wsId, this);
				}
				break;
			default:
				if (frag >= kfragWordGlossWs && frag < kfragWordGlossWs + m_WsList.AnalysisWsIds.Length)
				{
					// Displaying one ws of the  form of a WfiGloss.
					int ws = m_WsList.AnalysisWsIds[frag - kfragWordGlossWs];
					vwenv.AddStringAltMember(WfiGlossTags.kflidForm, ws, this);
				}
				else if (frag >= kfragLineChoices && frag < kfragLineChoices + m_lineChoices.EnabledCount)
				{
					var spec = m_lineChoices.EnabledLineSpecs[frag - kfragLineChoices];
					var ws = GetRealWsOrBestWsForContext(hvo, spec); // can be vernacular or analysis
					if (ws > 0)
						vwenv.AddStringAltMember(spec.StringFlid, ws, this);
				}
				else if (frag >= kfragAnalysisCategoryChoices && frag < kfragAnalysisCategoryChoices + m_lineChoices.EnabledCount)
				{
					AddAnalysisPos(vwenv, hvo, hvo, frag - kfragAnalysisCategoryChoices);
				}
				else if (frag >= kfragMorphFormChoices && frag < kfragMorphFormChoices + m_lineChoices.EnabledCount)
				{
					var spec = m_lineChoices.EnabledLineSpecs[frag - kfragMorphFormChoices];
					var ws = GetRealWsOrBestWsForContext(hvo, spec);
					DisplayMorphForm(vwenv, hvo, ws);
				}
				else if (frag >= kfragSegFfChoices && frag < kfragSegFfChoices + m_lineChoices.EnabledCount)
				{
					AddFreeformComment(vwenv, hvo, frag - kfragSegFfChoices);
				}
				else
				{
					throw new Exception("Bad fragment ID in InterlinVc.Display");
				}
				break;
			}
#if DEBUG
			//TimeRecorder.End("Display");
#endif
		}

		private void JoinGlossAffixesOfInflVariantTypes(ILexEntryRef entryRef1, int wsPreferred, out ITsIncStrBldr sbPrepend1, out ITsIncStrBldr sbAppend1)
		{
			var glossWs1 = Cache.ServiceLocator.WritingSystemManager.Get(wsPreferred);
			MorphServices.JoinGlossAffixesOfInflVariantTypes(entryRef1.VariantEntryTypesRS, glossWs1,
															 out sbPrepend1, out sbAppend1);
		}

		/// <summary>
		///
		/// </summary>
		/// <param name="hvo">the IAnalysis object</param>
		/// <param name="vwenv"></param>
		protected virtual void AddWordBundleInternal(int hvo, IVwEnv vwenv)
		{
			// we assume we're in the context of a segment with analyses here.
			// we'll need this info down in DisplayAnalysisAndCloseInnerPile()
			int hvoSeg;
			int tagDummy;
			int index;
			vwenv.GetOuterObject(vwenv.EmbeddingLevel - 1, out hvoSeg, out tagDummy, out index);
			var analysisOccurrence = new AnalysisOccurrence(m_segRepository.GetObject(hvoSeg), index);
			SetBorderColor(vwenv, analysisOccurrence);
			SetupAndOpenInnerPile(vwenv);
			DisplayAnalysisAndCloseInnerPile(vwenv, analysisOccurrence, true);
		}
		private void SetBorderColor(IVwEnv vwenv, AnalysisOccurrence analysisOccurrence)
		{
			var coRepository = m_cache.ServiceLocator.GetInstance<ICmObjectRepository>();
			var wag = (IAnalysis)coRepository.GetObject(analysisOccurrence.Analysis.Hvo);
			int width = 0;
			int color = (int)ColorUtil.ConvertColorToBGR(Color.Black);
			if (IsParsingDevMode() && wag.ClassID != WfiWordformTags.kClassId && !(wag is IPunctuationForm))
			{
				// Show how the analysis was approved by setting the border color.
				width = 3000;
				color = GetGuessColor(wag.Analysis);
			}
			vwenv.set_IntProperty((int)FwTextPropType.ktptBorderTop, (int)FwTextPropVar.ktpvMilliPoint, width);
			vwenv.set_IntProperty((int)FwTextPropType.ktptBorderBottom, (int)FwTextPropVar.ktpvMilliPoint, width);
			vwenv.set_IntProperty((int)FwTextPropType.ktptBorderLeading, (int)FwTextPropVar.ktpvMilliPoint, width);
			vwenv.set_IntProperty((int)FwTextPropType.ktptBorderTrailing, (int)FwTextPropVar.ktpvMilliPoint, width);
			vwenv.set_IntProperty((int)FwTextPropType.ktptBorderColor, (int)FwTextPropVar.ktpvDefault, color);
		}

		/// <summary>
		/// Displays Analysis using DisplayWordBundleMethod and closes the views Inner Pile.
		/// </summary>
		/// <param name="vwenv"></param>
		/// <param name="analysisOccurrence"></param>
		/// <param name="showMultipleAnalyses">Tells DisplayWordBundleMethod whether or not to show
		/// the colored highlighting if a word has multiple analyses</param>
		protected void DisplayAnalysisAndCloseInnerPile(IVwEnv vwenv, AnalysisOccurrence analysisOccurrence,
			bool showMultipleAnalyses)
		{
			// if it is just a punctuation annotation, we just insert the form.
			var analysis = analysisOccurrence.Analysis;
			if (analysis is IPunctuationForm)
			{
				vwenv.AddStringProp(PunctuationFormTags.kflidForm, this);
			}
			else
			{
				// It's a full wordform-possessing annotation, display the full bundle.
				new DisplayWordBundleMethod(vwenv, analysisOccurrence, this).Run(showMultipleAnalyses);
			}
			AddExtraBundleRows(vwenv, analysisOccurrence);
			vwenv.CloseInnerPile();
		}

		/// <summary>
		/// Setup a box with 10 points behind and 5 under and open the inner pile
		/// </summary>
		/// <param name="vwenv"></param>
		protected virtual void SetupAndOpenInnerPile(IVwEnv vwenv)
		{
			// Make an 'inner pile' to contain the wordform and annotations.
			// Give whatever box we make 10 points of separation from whatever follows.
			vwenv.set_IntProperty((int)FwTextPropType.ktptMarginTrailing,
								  (int)FwTextPropVar.ktpvMilliPoint, 10000);
			// 5 points below also helps space out the paragraph.
			vwenv.set_IntProperty((int)FwTextPropType.ktptMarginBottom,
								  (int)FwTextPropVar.ktpvMilliPoint, 5000);
			vwenv.OpenInnerPile();
		}

		/// <summary>
		/// Use the default user WS to display a separator followed by a label, colon, and space, all enclosed in directionality marks.
		/// </summary>
		/// <param name="label">The label of the data (Begin, End, Speaker)</param>
		/// <param name="lineAndSegSameDir">True if the direction of the line content matches the
		/// direction the segment should display.</param>
		/// <param name="lineAndUserSameDir">True if the direction of the line content matches the
		/// direction of the default user writing system.</param>
		private void AddFormattedLabel(IVwEnv vwenv, ITsString label, bool lineAndSegSameDir, bool lineAndUserSameDir)
		{
			int defUserWs = m_cache.DefaultUserWs;
			AddTssDirForWs(vwenv, defUserWs);
			if (lineAndSegSameDir != lineAndUserSameDir)
			{
				// Use reverse logical order
				vwenv.AddString(m_tssDefaultSpace);
				vwenv.AddString(m_tssDefaultColon);
				vwenv.AddString(label);
				AddSeparator(vwenv);
			}
			else
			{
				// Use logical order
				AddSeparator(vwenv);
				vwenv.AddString(label);
				vwenv.AddString(m_tssDefaultColon);
				vwenv.AddString(m_tssDefaultSpace);
			}
			AddTssDirForWs(vwenv, defUserWs);
		}

		/// <summary>
		/// This method adds a double space and is used for separators between items in the media line
		/// </summary>
		private void AddSeparator(IVwEnv vwenv)
		{
			int defUserWs = m_cache.DefaultUserWs;
			AddTssDirForWs(vwenv, defUserWs);
			vwenv.AddString(m_tssDefaultSpace);
			vwenv.AddString(m_tssDefaultSpace);
			AddTssDirForWs(vwenv, defUserWs);
		}

		/// <summary>
		/// Add a single space for the first line and no space for subsequent lines.
		/// </summary>
		private void AddSpaceForFirstLine(IVwEnv vwenv, bool bFirstLine)
		{
			if (bFirstLine)
			{
				vwenv.AddString(m_tssDefaultSpace);
			}
		}

		/// <summary>
		/// Use the given WS to add a given string with directionality marks
		/// </summary>
		/// <param name="vwenv"></param>
		/// <param name="ws"></param>
		/// <param name="str"></param>
		private void AddITsStringProperty(IVwEnv vwenv, int ws, ITsString str)
		{
			AddTssDirForWs(vwenv, ws);
			vwenv.AddString(str);
			AddTssDirForWs(vwenv, ws);
		}

		private ITsString MakeLabel(string labelText)
		{
			var tssLabel = MakeUiElementString(
				labelText,
				m_cache.DefaultUserWs,
				propsBldr =>
				{
					propsBldr.SetIntPropValues(
						(int)FwTextPropType.ktptBold,
						(int)FwTextPropVar.ktpvEnum,
						(int)FwTextToggleVal.kttvForceOn);
				});
			return tssLabel;
		}

		private ITsString GetSpeakerName(ICmPerson speakerRA, int ws)
		{
			// If speaker name is available in the writing system we want, use that.
			// Otherwise, use the default stored in ChooserNameTS. Otherwise an empty string.
			ITsString speakerName = speakerRA?.Name?.get_String(ws);
			if (string.IsNullOrEmpty(speakerName?.ToString()))
				speakerName = speakerRA?.ChooserNameTS ?? m_tssEmptyString;
			return speakerName;
		}

		/// <summary>
		/// Makes a message for the Media line in the default user writing system, styled like a
		/// label but italic instead of bold.
		/// </summary>
		private ITsString MakeMediaMessage(string messageText)
		{
			return MakeUiElementString(
				messageText, m_cache.DefaultUserWs,
				propsBldr =>
				{
					propsBldr.SetIntPropValues(
						(int)FwTextPropType.ktptItalic,
						(int)FwTextPropVar.ktpvEnum,
						(int)FwTextToggleVal.kttvForceOn);
				});
		}

		private void AddNoMediaMessage(IVwEnv vwenv, ITsString tssMediaLabel, int wsForSeg)
		{
			var defUserWs = m_cache.DefaultUserWs;
			var tssNoMediaMessage = MakeMediaMessage(ITextStrings.ksNoMedia);

			// If the user WS and segment WS are not the same direction, then we need to insert pieces in reverse
			// logical order.
			AddTssDirForWs(vwenv, defUserWs);
			if (IsWsRtl(wsForSeg)!=IsWsRtl(defUserWs))
			{
				vwenv.AddString(tssNoMediaMessage);
				vwenv.AddString(m_tssDefaultSpace);
				vwenv.AddString(tssMediaLabel);
			}
			else
			{
				vwenv.AddString(tssMediaLabel);
				vwenv.AddString(m_tssDefaultSpace);
				vwenv.AddString(tssNoMediaMessage);
			}
			AddTssDirForWs(vwenv, defUserWs);
		}

		/// <summary>
		/// Adds the message saying the recording was not found or not specified, if there is one,
		/// or else the media playback button if the clip can be played.
		/// </summary>
		private void AddPlaybackButtonOrMissingRecordingMessage(IVwEnv vwenv, int wsLine,
			ITsString tssMissingRecordingMessage, bool canPlayClip)
		{
			if (tssMissingRecordingMessage != null)
			{
				AddITsStringProperty(vwenv, m_cache.DefaultUserWs, tssMissingRecordingMessage);
				return;
			}
			if (!canPlayClip)
				return;
			AddTssDirForWs(vwenv, wsLine);
			vwenv.AddPicture(m_PlayArrowPic.Picture, SegmentTags.kflidMediaURI, 0, 0);
			AddTssDirForWs(vwenv, wsLine);
		}

		/// <summary>
		/// Create a Media line for the segment that includes a media playback button,
		/// the time offsets for the media clip, the speaker, and the recording's file name.
		/// If the recording is specified but not found, a message saying so replaces the
		/// playback button; if it exists but the begin or end time cannot be read, the button is
		/// omitted. If no recording file is specified, a "No Media" message replaces
		/// the playback button and the file name is omitted; when the segment also has no
		/// speaker or times, the message is all that follows the line's label.
		/// </summary>
		/// <param name="vwenv"></param>
		/// <param name="hvoSeg"></param>
		/// <param name="lineChoiceIndex"></param>
		protected virtual void AddMedia(IVwEnv vwenv, int hvoSeg, int lineChoiceIndex)
		{
			InterlinearExporter exporter = vwenv as InterlinearExporter;
			if (exporter != null)
				exporter.FreeAnnotationType = "media";

			// Store the segment & the Ws used for the segment.
			var segment = m_cache.ServiceLocator.GetObject(hvoSeg) as ISegment;
			Debug.Assert(segment != null);
			var wsForSeg = GetWsForSeg(hvoSeg);
			var defUserWs = m_cache.DefaultUserWs;

			// Store the list of WSs that were selected for displaying the media line.
			int[] wssOptions = m_lineChoices.AdjacentEnabledWssAtIndex(lineChoiceIndex, hvoSeg);
			if (wssOptions.Length == 0)
				return;

			string mediaLabel = ITextStrings.ksMedia;
			var mediaLabelWidth = 0;
			int mediaLabelHeight; // unused

			// Build media line label, with line index attached
			var tssMediaLabel = MakeLabel(mediaLabel);
			var labelBldr = tssMediaLabel.GetBldr();
			AddLineIndexProperty(labelBldr, lineChoiceIndex);
			tssMediaLabel = labelBldr.GetString();

			// Calculate width of the media label, for use indenting subsequent lines.
			vwenv.get_StringWidth(tssMediaLabel, null, out mediaLabelWidth, out mediaLabelHeight);

			// Build labels for begin/end offsets, speaker, and file.
			var tssBeginTimeLabel = MakeLabel(ITextStrings.ksBeginTimeOffset);
			var tssEndTimeLabel = MakeLabel(ITextStrings.ksEndTimeOffset);
			var tssSpeakerLabel = MakeLabel(ITextStrings.ksSpeaker);
			var tssFileLabel = MakeLabel(ITextStrings.ksFile);

			var mediaFile = segment.MediaURIRA?.MediaURI;
			string mediaFileName;
			bool fileExists = CheckFileExistsFromUri(mediaFile, out mediaFileName);

			bool hasRecordingFile = !string.IsNullOrEmpty(mediaFileName);
			bool hasClipDetails = segment.SpeakerRA != null
				|| !string.IsNullOrEmpty(segment.BeginTimeOffset)
				|| !string.IsNullOrEmpty(segment.EndTimeOffset);

			// With no recording file and nothing else to show, the line holds only its label
			// and a "No Media" message.
			if (!hasRecordingFile && !hasClipDetails)
			{
				vwenv.OpenDiv();
				// No Media Message uses the default user ws
				SetParaDirectionAndAlignment(vwenv, defUserWs);
				vwenv.OpenParagraph();
				AddNoMediaMessage(vwenv, tssMediaLabel, wsForSeg);
				vwenv.CloseParagraph();
				vwenv.CloseDiv();
				return;
			}

			// The playback button needs both ends of the clip, so a recording whose begin or end
			// time cannot be read gets no button.
			bool canPlayClip = fileExists
				&& TryGetTimeOffset(segment.BeginTimeOffset, out _)
				&& TryGetTimeOffset(segment.EndTimeOffset, out _);

			// The width of the playback button, or of the message that replaces it, for use
			// indenting subsequent lines.
			ITsString tssMissingRecordingMessage = null;
			int playbackPieceWidth = 0;
			if (canPlayClip)
			{
				// Get picture width in himetric units & convert to millipoints
				// Note: 1 himetric = 0.01 mm and 1 mm = 72000/25.4 millipoints
				// => 1 himetric = 720/25.4 millipoints = 7200/254 millipoints
				playbackPieceWidth = m_PlayArrowPic.Picture.Width * 7200 / 254;
			}
			else if (!fileExists)
			{
				tssMissingRecordingMessage = MakeMediaMessage(
					hasRecordingFile ? ITextStrings.ksMediaNotFound : ITextStrings.ksNoMedia);
				int notFoundMessageHeight; // unused
				vwenv.get_StringWidth(tssMissingRecordingMessage, null, out playbackPieceWidth, out notFoundMessageHeight);
			}

			vwenv.OpenDiv();
			for (int i = 0; i < wssOptions.Length; i++)
			{
				bool bFirstLine = i == 0;
				bool bOnlyOneLine = wssOptions.Length == 1;

				// Check if the direction of the line content matches the direction the segment should display.
				bool lineAndSegSameDir = IsWsRtl(wssOptions[i]) == IsWsRtl(wsForSeg);

				// Check if the direction of the line content matches the direction of the default user writing system.
				bool lineAndUserSameDir = (IsWsRtl(wssOptions[i]) == IsWsRtl(defUserWs));

				// If there are multiple WS to display then we will need to add the writing system label.
				ITsString wsLabel = null;
				if (!bOnlyOneLine)
				{
					wsLabel = WsListManager.WsLabel(m_cache, wssOptions[i]);
					var wsLabelBldr = wsLabel.GetBldr();
					AddLineIndexProperty(wsLabelBldr, lineChoiceIndex);
					wsLabel = wsLabelBldr.GetString();
				}

				// For all paragraphs except for the first one, indented by the combined width of the
				// media label and playback button.
				if (!bFirstLine)
				{
					int spaceIndent = 7000; // amount to indent for the space added before the WS label.
					if (!lineAndSegSameDir)
					{
						vwenv.set_IntProperty((int)FwTextPropType.ktptTrailingIndent,
							(int)FwTextPropVar.ktpvMilliPoint, mediaLabelWidth + playbackPieceWidth + spaceIndent);
					}
					else
					{
						vwenv.set_IntProperty((int)FwTextPropType.ktptLeadingIndent,
							(int)FwTextPropVar.ktpvMilliPoint, mediaLabelWidth + playbackPieceWidth + spaceIndent);
					}
				}

				SetParaDirectionAndAlignment(vwenv, wssOptions[i]);
				vwenv.OpenParagraph();

				// If the direction of Line content WS and the direction of the Segment WS are different,
				// we need to insert each piece such that:
				// - a piece consists of a consecutive chunk that all uses a single writing system (so, when the writing system switches, we begin a new piece)
				// - pieces are placed in reverse logical order
				// - each piece should begin and end with directionality marks for its writing system
				//
				// If the Line content WS and the default user WS have different directions,
				// then content within each piece needs to be in logical order.
				//
				// If the Line content WS and the default user WS have the same direction--meaning both are opposite the direction of the Segment WS,
				// then content within each piece needs to be in reverse logical order.
				//
				// In the order in which they should appear, pieces for the media line are:
				// [Default user WS - media label], [Line content WS - playback button], [Default user WS - optional WS label & Begin time label],
				// [Line content WS - Begin time value], [Default user WS - End time label], [Line content WS - End time value],
				// [Default user WS - Speaker label], [Line content WS - Speaker value], [Default user WS - File label & filename].
				if (!lineAndSegSameDir)
				{
					// Add the file name section.
					// Piece 1: default user WS - Add file label and filename
					if (hasRecordingFile && lineAndUserSameDir)
					{
						// content within the piece is in reverse logical order, so add filename and then label
						AddITsStringProperty(vwenv, defUserWs, MakeUiElementString(mediaFileName, defUserWs, null));
						AddFormattedLabel(vwenv, tssFileLabel, lineAndSegSameDir, lineAndUserSameDir);
					}
					else if (hasRecordingFile)
					{
						// content within the piece is in logical order, so add label and then filename
						AddFormattedLabel(vwenv, tssFileLabel, lineAndSegSameDir, lineAndUserSameDir);
						AddITsStringProperty(vwenv, defUserWs, MakeUiElementString(mediaFileName, defUserWs, null));
					}

					// Add the speaker section.
					// Piece 1: Line content WS - Add speaker value.
					AddITsStringProperty(vwenv, wssOptions[i], GetSpeakerName(segment.SpeakerRA, wssOptions[i]));
					// Piece 2: default user WS - Add speaker label.
					AddFormattedLabel(vwenv, tssSpeakerLabel, lineAndSegSameDir, lineAndUserSameDir);

					// Add the end time section.
					// Piece 1: Line content WS - Add end time value.
					AddITsStringProperty(vwenv, wssOptions[i], GetDisplayTime(segment.EndTimeOffset, wssOptions[i]));
					// Piece 2: default user WS - Add end time label.
					AddFormattedLabel(vwenv, tssEndTimeLabel, lineAndSegSameDir, lineAndUserSameDir);

					// Add begin time section and optional writing system label.
					if (bOnlyOneLine)
					{
						// In this case, we don't need a writing system label. Add the begin time section.
						// Piece 1: Line content WS - Add begin time value.
						AddITsStringProperty(vwenv, wssOptions[i], GetDisplayTime(segment.BeginTimeOffset, wssOptions[i]));
						// Piece 2: default user WS - Add begin time label.
						AddFormattedLabel(vwenv, tssBeginTimeLabel, lineAndSegSameDir, lineAndUserSameDir);
					}
					else
					{
						if (!lineAndUserSameDir)
						{
							// Recall: Need to insert pieces in reverse logical order, but maintain logical order within each piece.
							// Piece 1: Line content WS - Add begin time value.
							AddITsStringProperty(vwenv, wssOptions[i], GetDisplayTime(segment.BeginTimeOffset, wssOptions[i]));

							// Piece 2: default user WS - In logical order add WS label, then begin time label.
							// Add WS label.
							SetNoteLabelProps(vwenv);
							AddTssDirForWs(vwenv, defUserWs);
							AddSpaceForFirstLine(vwenv, bFirstLine);
							vwenv.AddString(wsLabel);
							AddTssDirForWs(vwenv, defUserWs);
							// Begin time label.
							AddFormattedLabel(vwenv, tssBeginTimeLabel, lineAndSegSameDir, lineAndUserSameDir);
						}
						else
						{
							// Insert everything in reverse logical order.
							// Piece 1: Line content WS - Add begin time value.
							AddITsStringProperty(vwenv, wssOptions[i], GetDisplayTime(segment.BeginTimeOffset, wssOptions[i]));

							// Piece 2: default user WS - Add begin time label, then add WS label.
							AddFormattedLabel(vwenv, tssBeginTimeLabel, lineAndSegSameDir, lineAndUserSameDir);
							// Add WS label.
							SetNoteLabelProps(vwenv);
							AddTssDirForWs(vwenv, defUserWs);
							vwenv.AddString(wsLabel);
							AddSpaceForFirstLine(vwenv, bFirstLine);
							AddTssDirForWs(vwenv, defUserWs);
						}
					}

					if (bFirstLine)
					{
						// Piece 1: Line content WS - Add media playback button, or the
						// missing-recording message.
						AddPlaybackButtonOrMissingRecordingMessage(vwenv, wssOptions[i], tssMissingRecordingMessage, canPlayClip);

						// Add the media line label, using default user WS.
						if (!lineAndUserSameDir)
						{
							// Maintain logical order within the piece.
							// Piece: default user WS - insert Media line label and then space
							SetNoteLabelProps(vwenv);
							AddTssDirForWs(vwenv, defUserWs);
							vwenv.AddString(tssMediaLabel);
							vwenv.AddString(m_tssDefaultSpace);
							AddTssDirForWs(vwenv, defUserWs);
						}
						else
						{
							// Reverse logical order within the piece.
							// Piece: default user WS - insert space and then  Media line label
							SetNoteLabelProps(vwenv);
							AddTssDirForWs(vwenv, defUserWs);
							vwenv.AddString(m_tssDefaultSpace);
							vwenv.AddString(tssMediaLabel);
							AddTssDirForWs(vwenv, defUserWs);
						}
					}
				}

				// Else, the direction of Line content WS and the direction of the Segment WS are the same.
				// In this case, we need to insert each piece in logical order.
				//
				// If the Line content WS and the default user WS have different directions,
				// then content within each piece needs to be in reverse logical order.
				//
				// If the Line content WS and the default user WS have the same direction--meaning both have the same direction as the Segment WS,
				// then content within each piece needs to be in logical order.
				//
				// In the order in which they should appear, pieces for the media line are:
				// [Label WS - media label], [Line content WS - playback button], [Label WS - optional WS label & Begin time label],
				// [Line content WS - Begin time value], [Label WS - End time label], [Line content WS - End time value],
				// [Label WS - Speaker label], [Line content WS - Speaker value].
				else
				{
					if (bFirstLine)
					{
						if (!lineAndUserSameDir)
						{
							// Reverse logical order within the piece.
							// Media label Piece: default user WS - insert space and then  Media line label
							SetNoteLabelProps(vwenv);
							AddTssDirForWs(vwenv, defUserWs);
							vwenv.AddString(m_tssDefaultSpace);
							vwenv.AddString(tssMediaLabel);
							AddTssDirForWs(vwenv, defUserWs);
						}
						else
						{
							// Maintain logical order within the piece.
							// Media label Piece: default user WS - insert Media line label and then space
							SetNoteLabelProps(vwenv);
							AddTssDirForWs(vwenv, defUserWs);
							vwenv.AddString(tssMediaLabel);
							vwenv.AddString(m_tssDefaultSpace);
							AddTssDirForWs(vwenv, defUserWs);
						}

						// Playback button piece: Line content WS - Add media playback button, or
						// the missing-recording message.
						AddPlaybackButtonOrMissingRecordingMessage(vwenv, wssOptions[i], tssMissingRecordingMessage, canPlayClip);
					}

					// Add begin time section and optional writing system label.
					if (bOnlyOneLine)
					{
						// In this case, we don't need a writing system label. Add the begin time section.
						// Begin time Label Piece: default user WS
						AddFormattedLabel(vwenv, tssBeginTimeLabel, lineAndSegSameDir, lineAndUserSameDir);
						// Begin time value Piece: Line content WS.
						AddITsStringProperty(vwenv, wssOptions[i], GetDisplayTime(segment.BeginTimeOffset, wssOptions[i]));
					}
					else
					{
						if (!lineAndUserSameDir)
						{
							// Pieces in logical order, but reverse logical order within each piece.

							// WS label & Begin time label Piece: Using default user WS.
							// Insert in reverse order: begin time label, separator, WS label
							// Add begin time label
							AddFormattedLabel(vwenv, tssBeginTimeLabel, lineAndSegSameDir, lineAndUserSameDir);
							// Add WS label, to appear before begin time separator and label
							AddTssDirForWs(vwenv, defUserWs);
							SetNoteLabelProps(vwenv);
							vwenv.AddString(wsLabel);
							AddSpaceForFirstLine(vwenv, bFirstLine);
							AddTssDirForWs(vwenv, defUserWs);

							// Begin time value Piece: Line content WS.
							AddITsStringProperty(vwenv, wssOptions[i], GetDisplayTime(segment.BeginTimeOffset, wssOptions[i]));
						}
						else
						{
							// Pieces in logical order, and maintain logical order within each piece.
							// WS label & Begin time label Piece: Using default user WS.
							AddTssDirForWs(vwenv, defUserWs);
							AddSpaceForFirstLine(vwenv, bFirstLine);
							SetNoteLabelProps(vwenv);
							vwenv.AddString(wsLabel);
							AddTssDirForWs(vwenv, defUserWs);
							// Add begin time label
							AddFormattedLabel(vwenv, tssBeginTimeLabel, lineAndSegSameDir, lineAndUserSameDir);

							// Begin time value Piece: Line content WS.
							AddITsStringProperty(vwenv, wssOptions[i], GetDisplayTime(segment.BeginTimeOffset, wssOptions[i]));
						}
					}

					// Add the end time section.
					// End time label piece: default user WS.
					AddFormattedLabel(vwenv, tssEndTimeLabel, lineAndSegSameDir, lineAndUserSameDir);
					// End time value piece: Line content WS.
					AddITsStringProperty(vwenv, wssOptions[i], GetDisplayTime(segment.EndTimeOffset, wssOptions[i]));

					// Add the speaker section.
					// Speaker label Piece: default user WS.
					AddFormattedLabel(vwenv, tssSpeakerLabel, lineAndSegSameDir, lineAndUserSameDir);
					// Speaker value piece: Line content WS.
					AddITsStringProperty(vwenv, wssOptions[i], GetSpeakerName(segment.SpeakerRA, wssOptions[i]));

					// Add the file name piece.
					// Default user WS - Add file label and filename
					if (hasRecordingFile && lineAndUserSameDir)
					{
						// content within the piece should be in logical order, so add label and then filename
						AddFormattedLabel(vwenv, tssFileLabel, lineAndSegSameDir, lineAndUserSameDir);
						AddITsStringProperty(vwenv, defUserWs, MakeUiElementString(mediaFileName, defUserWs, null));
					}
					else if (hasRecordingFile)
					{
						// content within the piece should be in reverse logical order, so add filename and then label
						AddITsStringProperty(vwenv, defUserWs, MakeUiElementString(mediaFileName, defUserWs, null));
						AddFormattedLabel(vwenv, tssFileLabel, lineAndSegSameDir, lineAndUserSameDir);
					}
				}
				vwenv.CloseParagraph();
			}
			vwenv.CloseDiv();
		}

		/// <summary>
		/// Reads a segment's begin or end time offset, a number of milliseconds stored as text
		/// with a period for any decimal point, whatever the machine's regional settings.
		/// </summary>
		/// <param name="msString">The offset as stored on the segment; may be null.</param>
		/// <param name="offset">The offset as a duration, or zero when it cannot be read.</param>
		/// <returns>False when the text is missing, is not a number, or is not a finite number
		/// of milliseconds that a <see cref="TimeSpan"/> can hold.</returns>
		internal static bool TryGetTimeOffset(string msString, out TimeSpan offset)
		{
			offset = TimeSpan.Zero;
			double ms;
			// The offset is text from an interchange file, so read it the same way on every
			// machine.
			if (!double.TryParse(msString, NumberStyles.Float, CultureInfo.InvariantCulture, out ms)
				|| double.IsNaN(ms))
				return false;
			// TimeSpan.FromMilliseconds rounds by half a millisecond before its range check, so
			// leave the same margin here; infinity also fails this test.
			if (Math.Abs(ms) + 0.5 > long.MaxValue / TimeSpan.TicksPerMillisecond)
				return false;
			offset = TimeSpan.FromMilliseconds(ms);
			return true;
		}

		/// <summary>
		/// Converts a string representing milliseconds to a formatted time string and returns it as an <see cref="ITsString"/>
		/// in the specified writing system. The returned string is intended for display in the user interface.
		/// </summary>
		/// <param name="msString">A string containing the number of milliseconds to convert.</param>
		/// <returns>An <see cref="ITsString"/> containing the formatted time, using hours, minutes, seconds, and fractional seconds as
		/// appropriate for the input value. A value that is not a number of milliseconds is
		/// returned as given, and a missing value as an empty string.</returns>
		private ITsString GetDisplayTime(string msString, int writingSystem)
		{
			TimeSpan timeSpan;
			if (!TryGetTimeOffset(msString, out timeSpan))
				return MakeUiElementString(msString ?? string.Empty, writingSystem, null);
			string displayTime;
			if (timeSpan.Hours != 0)
			{
				displayTime = timeSpan.ToString(@"h\:mm\:ss\.ff");
			}
			else if (timeSpan.Minutes != 0)
			{
				displayTime = timeSpan.ToString(@"m\:ss\.ff");
			}
			else
			{
				displayTime = timeSpan.ToString(@"s\.ff");
			}
			return MakeUiElementString(displayTime, writingSystem, null);
		}

		protected virtual void AddFreeformComment(IVwEnv vwenv, int hvoSeg, int lineChoiceIndex)
		{
			int[] wssAnalysis = m_lineChoices.AdjacentEnabledWssAtIndex(lineChoiceIndex, hvoSeg);
			if (wssAnalysis.Length == 0)
				return;
			vwenv.OpenDiv();
			SetParaDirectionAndAlignment(vwenv, wssAnalysis[0]);
			vwenv.OpenMappedPara();
			string label;
			int flid;
			InterlinearExporter exporter = vwenv as InterlinearExporter;
			int dummyFlid = m_lineChoices.EnabledLineSpecs[lineChoiceIndex].Flid;
			switch (dummyFlid)
			{
				case InterlinLineChoices.kflidFreeTrans:
					label = ITextStrings.ksFree_;
					flid = SegmentTags.kflidFreeTranslation;
					if (exporter != null)
						exporter.FreeAnnotationType = "gls";
					break;
				case InterlinLineChoices.kflidLitTrans:
					label = ITextStrings.ksLit_;
					flid = SegmentTags.kflidLiteralTranslation;
					if (exporter != null)
						exporter.FreeAnnotationType = "lit";
					break;
				case InterlinLineChoices.kflidNote:
					label = ITextStrings.ksNote_;
					flid = NoteTags.kflidContent;
					if (exporter != null)
						exporter.FreeAnnotationType = "note";
					break;
				default:
					throw new Exception("Unexpected FF annotation type");
			}
			SetNoteLabelProps(vwenv);
			// REVIEW: Should we set the label to a special color as well?
			var tssLabel = MakeUiElementString(label, m_cache.DefaultUserWs,
				propsBldr => propsBldr.SetIntPropValues((int)FwTextPropType.ktptBold,
				(int)FwTextPropVar.ktpvEnum, (int)FwTextToggleVal.kttvForceOn));
			var labelBldr = tssLabel.GetBldr();
			AddLineIndexProperty(labelBldr, lineChoiceIndex);
			tssLabel = labelBldr.GetString();
			var labelWidth = 0;
			int labelHeight; // unused
			if (wssAnalysis.Length > 1)
				vwenv.get_StringWidth(tssLabel, null, out labelWidth, out labelHeight);
			var wsVernPara = GetWsForSeg(hvoSeg);
			if (IsWsRtl(wssAnalysis[0]) != IsWsRtl(wsVernPara))
			{
				ITsStrBldr bldr = tssLabel.GetBldr();
				bldr.Replace(bldr.Length - 1, bldr.Length, null, null);
				ITsString tssLabelNoSpace = bldr.GetString();
				// (First) analysis language is upstream; insert label at end.
				AddTssDirForWs(vwenv, wssAnalysis[0]);
				AddFreeformComment(vwenv, hvoSeg, wssAnalysis[0], flid);
				AddTssDirForWs(vwenv, wssAnalysis[0]);
				if (wssAnalysis.Length != 1)
				{
					// Insert WS label for first line
					AddTssDirForWs(vwenv, wsVernPara);
					vwenv.AddString(m_tssSpace);
					AddTssDirForWs(vwenv, wsVernPara);
					SetNoteLabelProps(vwenv);
					var abbrevLabel = WsListManager.WsLabel(m_cache, wssAnalysis[0]);
					var abbrevBldr = abbrevLabel.GetBldr();
					AddLineIndexProperty(abbrevBldr, lineChoiceIndex);
					vwenv.AddString(abbrevBldr.GetString());
				}
				AddTssDirForWs(vwenv, wsVernPara);
				vwenv.AddString(m_tssSpace);
				AddTssDirForWs(vwenv, wsVernPara);
				vwenv.AddString(tssLabelNoSpace);
				AddTssDirForWs(vwenv, wsVernPara);
			}
			else
			{
				AddTssDirForWs(vwenv, wsVernPara);
				vwenv.AddString(tssLabel);
				AddTssDirForWs(vwenv, wsVernPara);
				if (wssAnalysis.Length == 1)
				{
					AddTssDirForWs(vwenv, wssAnalysis[0]);
					AddFreeformComment(vwenv, hvoSeg, wssAnalysis[0], flid);
				}
				else
				{
					SetNoteLabelProps(vwenv);
					var abbrevLabel = WsListManager.WsLabel(m_cache, wssAnalysis[0]);
					var abbrevBldr = abbrevLabel.GetBldr();
					AddLineIndexProperty(abbrevBldr, lineChoiceIndex);
					vwenv.AddString(abbrevBldr.GetString());
					AddTssDirForWs(vwenv, wsVernPara);
					vwenv.AddString(m_tssSpace);
					// label width unfortunately does not include trailing space.
					AddTssDirForWs(vwenv, wsVernPara);
					AddTssDirForWs(vwenv, wssAnalysis[0]);
					AddFreeformComment(vwenv, hvoSeg, wssAnalysis[0], flid);
				}
			}
			// Add any other lines, each in its appropriate direction.
			for (int i = 1; i < wssAnalysis.Length; i++)
			{
				vwenv.CloseParagraph();
				// Indent subsequent paragraphs by the width of the main label.
				if (IsWsRtl(wssAnalysis[i]) != IsWsRtl(wsVernPara))
				{
					vwenv.set_IntProperty((int)FwTextPropType.ktptTrailingIndent,
										  (int)FwTextPropVar.ktpvMilliPoint, labelWidth);
				}
				else
				{
					vwenv.set_IntProperty((int) FwTextPropType.ktptLeadingIndent,
										  (int) FwTextPropVar.ktpvMilliPoint, labelWidth);
				}
				SetParaDirectionAndAlignment(vwenv, wssAnalysis[i]);
				vwenv.OpenParagraph();
				if (IsWsRtl(wssAnalysis[i]) != IsWsRtl(wsVernPara))
				{
					// upstream...reverse everything.
					AddTssDirForWs(vwenv, wssAnalysis[i]);
					AddFreeformComment(vwenv, hvoSeg, wssAnalysis[i], flid);
					AddTssDirForWs(vwenv, wssAnalysis[i]);
					AddTssDirForWs(vwenv, wsVernPara);
					vwenv.AddString(m_tssSpace);
					AddTssDirForWs(vwenv, wsVernPara); // REVIEW (Hasso) 2018.01: two in a row RTL flags seems redundant.
					AddTssDirForWs(vwenv, wsVernPara);
					SetNoteLabelProps(vwenv);
					var abbrevLabel = WsListManager.WsLabel(m_cache, wssAnalysis[i]);
					var abbrevBldr = abbrevLabel.GetBldr();
					AddLineIndexProperty(abbrevBldr, lineChoiceIndex + i);
					vwenv.AddString(abbrevBldr.GetString());
					AddTssDirForWs(vwenv, wsVernPara);
					vwenv.AddString(m_tssSpace);
					AddTssDirForWs(vwenv, wsVernPara);
				}
				else
				{
					AddTssDirForWs(vwenv, wsVernPara);
					vwenv.AddString(m_tssSpace);
					AddTssDirForWs(vwenv, wsVernPara);
					SetNoteLabelProps(vwenv);
					var abbrevLabel = WsListManager.WsLabel(m_cache, wssAnalysis[i]);
					var abbrevBldr = abbrevLabel.GetBldr();
					AddLineIndexProperty(abbrevBldr, lineChoiceIndex + i);
					vwenv.AddString(abbrevBldr.GetString());
					AddTssDirForWs(vwenv, wsVernPara);
					vwenv.AddString(m_tssSpace);
					AddTssDirForWs(vwenv, wsVernPara);
					AddTssDirForWs(vwenv, wssAnalysis[i]);
					AddFreeformComment(vwenv, hvoSeg, wssAnalysis[i], flid);
				}
			}


			vwenv.CloseParagraph();
			vwenv.CloseDiv();
		}

		/// <summary/>
		private int GetWsForSeg(int hvoSeg)
		{
			var wsSeg = PreferredVernWs;
			var seg = Cache.ServiceLocator.GetObject(hvoSeg);
			switch (seg.ClassID)
			{
				case CmBaseAnnotationTags.kClassId:
					var ann = (ICmBaseAnnotation)Cache.ServiceLocator.GetObject(hvoSeg);
					wsSeg = TsStringUtils.GetWsAtOffset(((IStTxtPara)ann.BeginObjectRA).Contents, ann.BeginOffset);
					break;
				case NoteTags.kClassId:
					seg = seg.Owner; // a note is owned by a segment
					goto case SegmentTags.kClassId;
				case SegmentTags.kClassId:
					wsSeg = TsStringUtils.GetWsAtOffset(((ISegment)seg).BaselineText, 0);
					break;
				default:
					Debug.Fail($"Unable to handle {seg.ClassName} ({seg.ClassID})");
					break;
			}
			return wsSeg;
		}

		/// <summary>
		/// Set the paragraph direction to match wsAnalysis and the paragraph alignment to match the overall
		/// direction of the text.
		/// </summary>
		private void SetParaDirectionAndAlignment(IVwEnv vwenv, int wsAnalysis)
		{
			if (RightToLeft)
			{
				vwenv.set_IntProperty((int)FwTextPropType.ktptAlign,
									  (int)FwTextPropVar.ktpvEnum, (int)FwTextAlign.ktalRight);
			}
			else
			{
				vwenv.set_IntProperty((int)FwTextPropType.ktptAlign,
									  (int)FwTextPropVar.ktpvEnum, (int)FwTextAlign.ktalLeft);
			}
			if (IsWsRtl(wsAnalysis))
			{
				vwenv.set_IntProperty((int)FwTextPropType.ktptRightToLeft,
									  (int)FwTextPropVar.ktpvEnum, (int)FwTextToggleVal.kttvForceOn);
			}
			else
			{
				vwenv.set_IntProperty((int)FwTextPropType.ktptRightToLeft,
									  (int)FwTextPropVar.ktpvEnum, (int)FwTextToggleVal.kttvOff);
			}
		}

		private bool IsWsRtl(int wsAnalysis)
		{
			return m_wsManager.Get(wsAnalysis).RightToLeftScript;
		}

		private void DisplaySingleInterlinearAnalysisWithLabels(IVwEnv vwenv, int hvo)
		{
			/*
			// Enhance JohnT: determine what the overall direction of the paragraph should
			// be and set it.
			if (m_mpBundleHeight == 0)
			{
				// First time...figure it out.
				int dmpx, dmpyAnal, dmpyVern;
				vwenv.get_StringWidth(m_tssEmptyAnalysis, null, out dmpx, out dmpyAnal);
				vwenv.get_StringWidth(m_tssEmptyVern, null, out dmpx, out dmpyVern);
				m_mpBundleHeight = dmpyAnal * 4 + dmpyVern * 3;
			}
			*/
			// The interlinear bundle is not editable.
			vwenv.set_IntProperty((int)FwTextPropType.ktptEditable,
				(int)FwTextPropVar.ktpvEnum, (int)TptEditable.ktptNotEditable);
			if (RightToLeft)
			{
				// This must not be on the outer paragraph or we get infinite width.
				vwenv.set_IntProperty((int)FwTextPropType.ktptRightToLeft,
					(int)FwTextPropVar.ktpvEnum, (int)FwTextToggleVal.kttvForceOn);
				vwenv.set_IntProperty((int)FwTextPropType.ktptAlign,
					(int)FwTextPropVar.ktpvEnum, (int)FwTextAlign.ktalRight);
			}
			vwenv.OpenParagraph();
			m_fHaveOpenedParagraph = true;
			AddLabelPile(vwenv, m_cache);
			try
			{
				// We use this rather than AddObj(hvo) so we can easily identify this object and select
				// it using MakeObjSel.
				vwenv.AddObjProp(m_selfFlid, this, kfragAnalysisMorphs);
				vwenv.CloseParagraph();
			}
			finally
			{
				m_fHaveOpenedParagraph = false;
			}
			/*
			// This puts 3 points of margin on the first FF annotation, if any.
			vwenv.set_IntProperty((int)FwTextPropType.ktptMarginTop,
				(int)FwTextPropVar.ktpvMilliPoint, 0); // 3000
			vwenv.AddObjVec(ktagSegFF, this, kfragSegFf);
			*/
		}

		/// <summary>
		/// If the analysis writing system has the opposite directionality to the vernacular
		/// writing system, we need to add a directionality code to the data stream for the
		/// bidirectional algorithm not to jerk the insertion point around at every space.
		/// See LT-7738.
		/// </summary>
		private void AddTssDirForWs(IVwEnv vwenv, int ws)
		{
			CoreWritingSystemDefinition wsObj = m_wsManager.Get(ws);
			// Graphite doesn't handle bidi markers
			if (wsObj.IsGraphiteEnabled)
				return;

			ITsString tssDirWs;
			if (!m_mapWsDirTss.TryGetValue(wsObj, out tssDirWs))
			{
				bool fRtlWs = wsObj.RightToLeftScript;
				if (fRtlWs)
					tssDirWs = TsStringUtils.MakeString("\x200F", ws);	// RTL Marker
				else
					tssDirWs = TsStringUtils.MakeString("\x200E", ws);	// LTR Marker
				m_mapWsDirTss.Add(wsObj, tssDirWs);
			}
			vwenv.AddString(tssDirWs);
		}

		/// <summary>
		/// Add any extra material after the main bundles. See override on InterlinTaggingVc.
		/// </summary>
		internal virtual void AddExtraBundleRows(IVwEnv vwenv, AnalysisOccurrence point)
		{
		}

		private int m_hvoActiveFreeform;
		internal int ActiveFreeformFlid { get; private set; }
		/// <summary>
		/// LT-12230: Needed in InterlinDocForAnalysis.GetLineInfo().
		/// </summary>
		internal int ActiveFreeformWs { get; private set; }
		internal int m_cpropActiveFreeform;

		internal void SetActiveFreeform(int hvo, int flid, int ws, int cpropPrevious)
		{
			if (hvo == m_hvoActiveFreeform && flid == ActiveFreeformFlid)
				return; // no changes; don't want to generate spurious selection changes which may trigger unwanted WS changes.
			var helper = SelectionHelper.Create(RootSite);
			int hvoOld = m_hvoActiveFreeform;
			int flidOld = ActiveFreeformFlid;
			m_hvoActiveFreeform = hvo;
			ActiveFreeformFlid = flid;
			ActiveFreeformWs = ws;
			// The cpropPrevious we get from the selection may be one off, if a previous line is displaying
			// the prompt for another WS of the same object.
			if (hvoOld == hvo && m_cpropActiveFreeform <= cpropPrevious)
				m_cpropActiveFreeform = cpropPrevious + 1;
			else
				m_cpropActiveFreeform = cpropPrevious;

			// The old one is easy to turn off because we have a NoteDependency on it.
			if (hvoOld != 0)
				RootSite.RootBox.PropChanged(hvoOld, flidOld, 0, 0, 0);
			if (m_hvoActiveFreeform != 0)
			{
				// Pretend the 'Self' property of the segment has been changed.
				// This will force it to be re-displayed, with different results now m_hvoActiveFreeform etc are set.
				var flidSelf = Cache.MetaDataCacheAccessor.GetFieldId2(CmObjectTags.kClassId, "Self", false);
				RootSite.RootBox.PropChanged(m_hvoActiveFreeform, flidSelf, 0, 1, 1);
			}
			if (helper != null)
			{
				helper.SetSelection(true, false);
			}
		}


		private void AddFreeformComment(IVwEnv vwenv, int hvo, int ws, int flidTarget)
		{
			if (flidTarget != ActiveFreeformFlid || hvo != m_hvoActiveFreeform || ws != ActiveFreeformWs)
			{
				vwenv.AddStringAltMember(flidTarget, ws, this); // display normally, not the current prop
				return;
			}
			ITsString tssVal = vwenv.DataAccess.get_MultiStringAlt(hvo, flidTarget, ws);
			if (tssVal.Length != 0)
			{
				// Display normally, length is not zero. This is probably redundant, we don't set m_hvoActiveFreeform etc
				// if the length is zero. For that reason, putting in the following note dependency doesn't help.
				// Even if we did set them for a non-empty string, we'd have to
				// do a lot of other work to get the selection restored appropriately when the length goes to zero.
				// vwenv.NoteStringValDependency(hvo, CmAnnotationTags.kflidComment, ws, tsf.MakeString("", ws));
				vwenv.AddStringAltMember(flidTarget, ws, this);
				return;
			}
			// If anything causes the comment to change, get rid of the prompt.
			vwenv.NoteDependency(new [] { hvo }, new [] { flidTarget }, 1);
			// Passing the ws where we normally pass a tag, but DisplayVariant doesn't need the tag and does need to
			// know which writing system.
			vwenv.AddProp(SimpleRootSite.kTagUserPrompt, this, ws);
		}

		internal bool IsAddingSegmentReference { get; private set; }

		/// <summary>
		/// Add a segment number appropriate to the current segment being displayed.
		/// (See LT-1236.)
		/// </summary>
		/// <param name="vwenv"></param>
		/// <param name="hvo"></param>
		protected void AddSegmentReference(IVwEnv vwenv, int hvo)
		{
			ITsString tssSegNum;
			StringBuilder sbSegNum = new StringBuilder();
			int flid = 0;
			var seg = m_segRepository.GetObject(hvo);
			var para = seg.Paragraph;
			if (para != null)
			{
				ISilDataAccess sda = vwenv.DataAccess;
				int cseg = para.SegmentsOS.Count;
				int idxSeg = para.SegmentsOS.IndexOf(seg); // sda.GetObjIndex(hvoStPara, ktagParaSegments, hvo);
				IStText stText = para.Owner as IStText;
				if (stText != null)
					flid = stText.OwningFlid;
				if (flid == ScrSectionTags.kflidContent)
				{
					var scrPara = para as IScrTxtPara;
					// With null book name and trimmed it should have just chapter:v{a,b}.
					// The {a,b} above would not be the segment identifiers we add for multiple segments in
					// a verse, but the letters indicating that the verse label is for only part of the verse.
					// There is therefore a pathological case where, say, verse 4a as labeled in the main text
					// gets another letter because 4a has multiple segments 4aa, 4ab, etc.
					string chapRef = ScriptureServices.FullScrRef(scrPara, seg.BeginOffset, "").Trim();
					sbSegNum.Append(chapRef + ScriptureServices.VerseSegLabel(scrPara, idxSeg));
				}
				else
				{
					int idxPara = para.OwnOrd;
					if (idxPara >= 0)
					{
						sbSegNum.AppendFormat("{0}", idxPara + 1);
						if (idxSeg >= 0 && cseg > 1)
							sbSegNum.AppendFormat(".{0}", idxSeg + 1);
					}
				}
			}
			ITsStrBldr tsbSegNum = TsStringUtils.MakeStrBldr();
			tsbSegNum.ReplaceTsString(0, tsbSegNum.Length, TsStringUtils.MakeString(sbSegNum.ToString(), m_cache.DefaultUserWs));
			tsbSegNum.SetIntPropValues(0, tsbSegNum.Length, (int)FwTextPropType.ktptBold,
				(int)FwTextPropVar.ktpvEnum, (int)FwTextToggleVal.kttvForceOn);
			tssSegNum = tsbSegNum.GetString();
			vwenv.set_IntProperty((int)FwTextPropType.ktptMarginTrailing,
				(int)FwTextPropVar.ktpvMilliPoint, 10000);
			vwenv.set_IntProperty((int)FwTextPropType.ktptForeColor,
				(int)FwTextPropVar.ktpvDefault, (int)CmObjectUi.RGB(SystemColors.ControlText));
			try
			{
				IsAddingSegmentReference = true;
				vwenv.OpenInnerPile();
				vwenv.AddString(tssSegNum);
				vwenv.CloseInnerPile();
			}
			finally
			{
				IsAddingSegmentReference = false;
			}
		}

		/// <summary>
		/// try to get the ws specified by spec.WritingSystem.
		/// If Baseline (VernInParagraph), return the cached PreferredVernWs.
		/// </summary>
		internal int GetRealWsOrBestWsForContext(int hvo, InterlinLineSpec spec)
		{
			return spec.WritingSystem == WritingSystemServices.kwsVernInParagraph
				? PreferredVernWs
				: spec.GetActualWs(Cache, hvo, spec.WritingSystem);
		}

		/// <summary>
		/// Displays a MorphBundle, setting the colors of its parts.
		/// </summary>
		/// <param name="vwenv"></param>
		/// <param name="hvo">WfiMorphBundle</param>
		private void DisplayMorphBundle(IVwEnv vwenv, int hvo)
		{
			IWfiMorphBundle wmb = null;
			if (hvo != 0)
				wmb = m_wmbRepository.GetObject(hvo);
			vwenv.set_IntProperty((int)FwTextPropType.ktptMarginTrailing,
				(int)FwTextPropVar.ktpvMilliPoint, 10000);
			vwenv.OpenInnerPile();
			var first = m_lineChoices.FirstEnabledMorphemeIndex;
			var last = m_lineChoices.LastEnabledMorphemeIndex;
			IMoForm mf = null;
			if (wmb != null)
			{
				mf = wmb.MorphRA;
			}

			if (vwenv is CollectorEnv && mf != null)
			{
				// Collectors are given an extra initial chance to 'collect' the morph type, if any.
				vwenv.AddObjProp(WfiMorphBundleTags.kflidMorph,
					this, kfragMorphType);
			}

			for (int i = first; i <= last; i++)
			{
				var spec = m_lineChoices.EnabledLineSpecs[i];
				SetColor(vwenv, LabelRGBFor(spec));
				switch (spec.Flid)
				{
					case InterlinLineChoices.kflidMorphemes:
						if (wmb == null)
						{
							vwenv.AddString(m_tssMissingVernacular);
						}
						else if (mf == null || SandboxBase.IsLexicalPattern(mf.Form))
						{
							// If no morph, use the form of the morph bundle (and the entry is of course missing)
							// If mf.Form is a lexical pattern then the form of the morph bundle is the guessed root.
							var ws = GetRealWsOrBestWsForContext(wmb.Hvo, spec);
							vwenv.AddStringAltMember(WfiMorphBundleTags.kflidForm, ws, this);
						}
						else
						{
							// Got a morph, show it.
							vwenv.AddObjProp(WfiMorphBundleTags.kflidMorph,
								this, kfragMorphFormChoices + i);
							// And the LexEntry line.
						}
						break;
					case InterlinLineChoices.kflidLexEntries:
						if (mf == null)
						{
							if (hvo != 0)
								vwenv.NoteDependency(new int[] { hvo }, new int[] { WfiMorphBundleTags.kflidMorph }, 1);
							vwenv.AddString(m_tssMissingVernacular);
						}
						else
						{
							var ws = GetRealWsOrBestWsForContext(mf.Hvo, spec);
							var vcEntry = new LexEntryVc(m_cache) { WritingSystemCode = ws };
							vwenv.AddObj(hvo, vcEntry, LexEntryVc.kfragEntryAndVariant);
						}
						break;
					case InterlinLineChoices.kflidLexGloss:
						int flid = 0;
						if (wmb != null)
						{
							vwenv.NoteDependency(new[] { wmb.Hvo }, new[] { WfiMorphBundleTags.kflidMorph }, 1);
							vwenv.NoteDependency(new[] { wmb.Hvo }, new[] { WfiMorphBundleTags.kflidInflType }, 1);
							vwenv.NoteDependency(new[] { hvo }, new[] { WfiMorphBundleTags.kflidSense }, 1);
							if (wmb.SenseRA == null)
							{
								if (ShowDefaultSense && wmb.DefaultSense != null && UsingGuess)
								{
									flid = wmb.Cache.MetaDataCacheAccessor.GetFieldId2(WfiMorphBundleTags.kClassId,
										"DefaultSense", false);
									if (wmb.MorphRA != null &&
										DisplayLexGlossWithInflType(vwenv, wmb.MorphRA.Owner as ILexEntry, wmb.DefaultSense, spec, wmb.InflTypeRA))
									{
										break;
									}
								}
							}
							else
							{
								flid = WfiMorphBundleTags.kflidSense;
								if (wmb.MorphRA != null &&
									DisplayLexGlossWithInflType(vwenv, wmb.MorphRA.Owner as ILexEntry, wmb.SenseRA, spec, wmb.InflTypeRA))
								{
									break;
								}

							}
						}

						if (flid == 0)
							vwenv.AddString(m_tssMissingAnalysis);
						else
							vwenv.AddObjProp(flid, this, kfragLineChoices + i);
						break;

					case InterlinLineChoices.kflidLexPos:
						// LexPOS line:
						int hvoMsa = 0;
						if (wmb != null && wmb.MsaRA != null)
							hvoMsa = wmb.MsaRA.Hvo;
						if (hvoMsa == 0)
						{
							if (hvo != 0)
								vwenv.NoteDependency(new int[] { hvo }, new int[] { WfiMorphBundleTags.kflidMsa }, 1);
							vwenv.AddString(m_tssMissingAnalysis);
						}
						else
						{
							// Use a special view constructor that knows how to display the
							// interlinear view of whatever kind of MSA it is.
							// Enhance JohnT: ideally we would have one of these VCs for each writing system,
							// perhaps stored in the InterlinLineSpec. Currently displaying multiple Wss of LexPos
							// is not useful, though it is possible.
							// Enhancement RickM: we set the m_msaVc.DefaultWs to the selected writing system
							//		of each LexPos line in interlinear. This is used extract the LexPos abbreviation
							//		for the specific writing system.
							m_msaVc.DefaultWs = spec.WritingSystem;
							vwenv.AddObjProp(WfiMorphBundleTags.kflidMsa,
								m_msaVc, (int)VcFrags.kfragInterlinearAbbr);
						}
						break;
				}
			}
			vwenv.CloseInnerPile();
		}

		/// <summary>
		/// Checks if a file associated with a file URI string exists.
		/// </summary>
		/// <param name="uriString">The string containing the file URI.</param>
		/// <param name="fileName">The name of the file extracted from the URI, if it exists.</param>
		/// <returns>True if the file exists, false otherwise.</returns>
		private static bool CheckFileExistsFromUri(string uriString, out string fileName)
		{
			fileName = null;
			if (string.IsNullOrEmpty(uriString))
			{
				return false;
			}

			try
			{
				// 1. Create a Uri object from the string.
				Uri uri = new Uri(uriString);

				// 2. Check if it's a local file path (scheme "file").
				if (uri.IsFile)
				{
					// 3. Get the file path using uri.LocalPath.
					string localPath = uri.LocalPath;
					fileName = Path.GetFileName(uri.LocalPath);

					// 4. Use File.Exists to verify if the file exists at that path.
					return File.Exists(localPath);
				}
				else
				{
					// Handle cases where the URI is not a local file (e.g., http, ftp).
					Console.WriteLine($"URI scheme is not 'file': {uri.Scheme}");
					return false;
				}
			}
			catch (UriFormatException ex)
			{
				// Handle invalid URI format
				Console.WriteLine($"Invalid URI format: {ex.Message}");
				return false;
			}
		}

		internal static bool TryGetLexGlossWithInflTypeTss(ILexEntry possibleVariant, ILexSense sense, InterlinLineSpec spec, InterlinLineChoices lineChoices, int vernWsContext, ILexEntryInflType inflType, out ITsString result)
		{
			LcmCache cache = possibleVariant.Cache;
			using (var vcLexGlossFrag = new InterlinVc(cache))
			{
				vcLexGlossFrag.LineChoices = lineChoices;

				result = null;
				var collector = new TsStringCollectorEnv(null, vcLexGlossFrag.Cache.MainCacheAccessor,
														 possibleVariant.Hvo)
									{
										RequestAppendSpaceForFirstWordInNewParagraph = false
									};
				if (vcLexGlossFrag.DisplayLexGlossWithInflType(collector, possibleVariant, sense, spec, inflType))
				{
					result = collector.Result;
					return true;
				}
				return false;
			}
		}

		/// <summary>
		/// NOTE: this routine is ignorant of calling context, so caller must provide NoteDependency to the possibleVariant and the sense
		/// (e.g. vwenv.NoteDependency(new[] { wfiMorphBundle.Hvo }, new[] { WfiMorphBundleTags.kflidSense }, 1);
		///  vwenv.NoteDependency(new[] { wfiMorphBundle.Hvo }, new[] { WfiMorphBundleTags.kflidInflType }, 1);
		/// </summary>
		/// <param name="vwenv"></param>
		/// <param name="possibleVariant"></param>
		/// <param name="sense"></param>
		/// <param name="spec"></param>
		/// <param name="inflType"></param>
		/// <returns>true if there was anything to display </returns>
		internal bool DisplayLexGlossWithInflType(IVwEnv vwenv, ILexEntry possibleVariant, ILexSense sense, InterlinLineSpec spec,
			ILexEntryInflType inflType)
		{
			int iLineChoice = m_lineChoices.IndexInEnabled(spec);
			ILexEntryRef ler;
			if (possibleVariant.IsVariantOfSenseOrOwnerEntry(sense, out ler))
			{
				var wsGloss = spec.GetActualWs(Cache, sense.Hvo, m_wsAnalysis);
				var wsDefinitionGloss = Cache.ServiceLocator.WritingSystemManager.Get(wsGloss);
				var wsUser = Cache.ServiceLocator.WritingSystemManager.UserWritingSystem;
				var testGloss = sense.Gloss.get_String(wsGloss);
				// don't bother adding anything for an empty gloss.
				if (testGloss.Text != null && testGloss.Text.Length >= 0)
				{
					vwenv.OpenParagraph();
					// see if we have an irregularly inflected form type reference
					var leitFirst =
						ler.VariantEntryTypesRS.Where(
							let => let.ClassID == LexEntryInflTypeTags.kClassId).FirstOrDefault();

					// add any GlossPrepend info
					if (leitFirst != null)
					{
						vwenv.OpenInnerPile();
						// TODO: add dependency to VariantType GlossPrepend/Append names
						vwenv.NoteDependency(new[] { ler.Hvo },
											 new[] { LexEntryRefTags.kflidVariantEntryTypes }, 1);
						vwenv.OpenParagraph();
						ITsString tssPrepend = null;
						if (inflType != null)
						{
							tssPrepend = MorphServices.AddTssGlossAffix(null, inflType.GlossPrepend, wsDefinitionGloss, wsUser);
						}
						else
						{
							ITsIncStrBldr sbPrepend;
							ITsIncStrBldr sbAppend;
							JoinGlossAffixesOfInflVariantTypes(ler, wsGloss, out sbPrepend, out sbAppend);
							if (sbPrepend.Text != null)
								tssPrepend = sbPrepend.GetString();
						}
						{
							// Use AddProp/DisplayVariant to store GlossAppend with m_tssPendingGlossAffix
							// this allows InterlinearExporter to know to export a glsAppend item
							try
							{
								if (tssPrepend != null)
								{
									m_tssPendingGlossAffix = tssPrepend;
									vwenv.AddProp(ktagGlossPrepend, this, 0);
								}
								else
									m_tssPendingGlossAffix = m_tssMissingGlossPrepend;
							}
							finally
							{
								m_tssPendingGlossAffix = null;
							}
						}
						vwenv.CloseParagraph();
						vwenv.CloseInnerPile();
					}
					// add gloss of main entry or sense
					{
						vwenv.OpenInnerPile();
						// NOTE: remember to NoteDependency from OuterObject
						vwenv.AddObj(sense.Hvo, this, kfragLineChoices + iLineChoice);
						vwenv.CloseInnerPile();
					}
					// now add variant type info
					if (leitFirst != null)
					{
						vwenv.OpenInnerPile();
						// TODO: add dependency to VariantType GlossPrepend/Append names
						vwenv.NoteDependency(new[] { ler.Hvo },
											 new[] { LexEntryRefTags.kflidVariantEntryTypes }, 1);
						vwenv.OpenParagraph();
						ITsString tssAppend = null;
						if (inflType != null)
						{
							tssAppend = MorphServices.AddTssGlossAffix(null, inflType.GlossAppend, wsDefinitionGloss, wsUser);
						}
						else
						{
							ITsIncStrBldr sbPrepend;
							ITsIncStrBldr sbAppend;
							JoinGlossAffixesOfInflVariantTypes(ler, wsGloss, out sbPrepend, out sbAppend);
							if (sbAppend.Text != null)
								tssAppend = sbAppend.GetString();
						}
						{
							// Use AddProp/DisplayVariant to store GlossAppend with m_tssPendingGlossAffix
							// this allows InterlinearExporter to know to export a glsAppend item
							try
							{
								if (tssAppend != null)
								{
									m_tssPendingGlossAffix = tssAppend;
									vwenv.AddProp(ktagGlossAppend, this, 0);
								}
								else
									m_tssPendingGlossAffix = m_tssMissingGlossAppend;
							}
							finally
							{
								m_tssPendingGlossAffix = null;
							}
						}
						vwenv.CloseParagraph();
						vwenv.CloseInnerPile();
					}
					vwenv.CloseParagraph();
					return true;
				}
			}
			return false;
		}

		/// <summary>
		/// Add the pile of labels used to identify the lines in interlinear text.
		/// </summary>
		public void AddLabelPile(IVwEnv vwenv, LcmCache cache)
		{
			CheckDisposed();

			int wsUI = cache.DefaultUserWs;
			var spaceStr = TsStringUtils.MakeString(" ", wsUI);
			vwenv.set_IntProperty((int)FwTextPropType.ktptMarginTrailing,
				(int)FwTextPropVar.ktpvMilliPoint, 10000);
			vwenv.set_IntProperty((int)FwTextPropType.ktptBold,
				(int)FwTextPropVar.ktpvEnum,
				(int)FwTextToggleVal.kttvForceOn);
			vwenv.set_IntProperty((int)FwTextPropType.ktptMarginBottom,
				(int)FwTextPropVar.ktpvMilliPoint,
				5000); // default spacing is fine for all embedded paragraphs.
			vwenv.OpenInnerPile();
			for (var i = 0; i < m_lineChoices.EnabledCount; i++)
			{
				InterlinLineSpec spec = m_lineChoices.EnabledLineSpecs[i];
				if (!spec.WordLevel)
					break;
				SetColor(vwenv, LabelRGBFor(spec));
				ITsString tss = MakeUiElementString(m_lineChoices.LabelFor(spec.Flid), wsUI, null);
				var bldr = tss.GetBldr();
				if (m_lineChoices.EnabledRepetitionsOfFlid(spec.Flid) > 1)
				{
					bldr.Append(spaceStr);
					bldr.Append(spec.WsLabel(cache));
					AddLineIndexProperty(bldr, i);
					// Enhance GJM: Might be able to do without paragraph now?
					vwenv.OpenParagraph();
					vwenv.AddString(bldr.GetString());
					vwenv.CloseParagraph();
				}
				else
				{
					AddLineIndexProperty(bldr, i);
					vwenv.AddString(bldr.GetString());
				}

			}
			vwenv.CloseInnerPile();
		}

		private static void AddLineIndexProperty(ITsStrBldr bldr, int i)
		{
			// BulletNumStartAt is a kludge because ktptObjData is ALSO ktptFontSize!
			bldr.SetIntPropValues(0, bldr.Length, (int) FwTextPropType.ktptBulNumStartAt,
								  (int) FwTextPropVar.ktpvDefault, i);
		}


		private void DisplayMorphForm(IVwEnv vwenv, int hvo, int ws)
		{
			var mf = (IMoForm)m_coRepository.GetObject(hvo);
			// The form of an MoForm. Hvo is some sort of MoMorph. Display includes its prefix
			// and suffix.
			// Todo: make prefix and suffix read-only.
			vwenv.OpenParagraph(); // group prefix, form, suffix on one line.
			// It may not have a morph type at all.
			// RBR says: "So why take the chance of a null ref exception (which I ran into, in my ZPI data, of course)? :-)
			// int typeID = mf.MorphTypeRA.Hvo;
			var morphType = mf.MorphTypeRA;
			if (morphType != null)
				vwenv.AddObjProp(MoFormTags.kflidMorphType, this, kfragPrefix);
			vwenv.AddStringAltMember(MoFormTags.kflidForm, ws, this);
			if (morphType != null)
				vwenv.AddObjProp(MoFormTags.kflidMorphType, this, kfragPostfix);
			vwenv.CloseParagraph();
		}

		internal static ILexSense GuessWordSense(IWfiAnalysis wa)
		{
			if (wa.MeaningsOC.Count != 0)
			{
				return null;
			}
			// This is modeled after SandboxBase.SyncMonomorphemicGlossAndPos.
			ILexSense rootSense = null;
			foreach (IWfiMorphBundle morphBundle in wa.MorphBundlesOS)
			{
				// Get the sense for morphBundle.
				ILexSense sense = morphBundle.SenseRA;
				if (sense == null && morphBundle.MorphRA != null)
				{
					ILexEntry lexEntry = morphBundle.MorphRA.Owner as ILexEntry;
					if (lexEntry != null && lexEntry.SensesOS.Count > 0)
					{
						sense = lexEntry.SensesOS[0];
					}
				}
				if (sense?.Gloss?.BestAnalysisAlternative == null)
					continue;
				// Consider the sense's gloss.
				IMoMorphSynAnalysis msa = sense.MorphoSyntaxAnalysisRA;
				bool fStem = msa is IMoStemMsa;
				// If we have only one morpheme, treat it as the stem from which we will copy the gloss.
				// otherwise, use the first stem we find, if any.
				if ((fStem && rootSense == null) || wa.MorphBundlesOS.Count == 1)
					rootSense = sense;
			}
			return rootSense;
		}

		internal static ITsString GuessWordPOSName(IAnalysis analysis)
		{
			IPartOfSpeech lexPOS = GuessWordPOS(analysis);
			if (lexPOS == null)
				return null;
			if (lexPOS.Abbreviation.BestAnalysisAlternative.Length > 0)
				return lexPOS.Abbreviation.BestAnalysisAlternative;
			return lexPOS.Name.BestAnalysisAlternative;
		}

		internal static IPartOfSpeech GuessWordPOS(IAnalysis analysis)
		{
			var wa = analysis.Analysis;
			if (wa.CategoryRA != null)
			{
				return null;
			}
			// Guess the word category from the morphemes' MSAs, matching
			// SyncMonomorphemicGlossAndPos so the display and the sandbox agree:
			//   - if there is more than one stem and they have different parts of
			//     speech, give up (return null);
			//   - if there is more than one derivational affix (DA), give up;
			//   - if there is no stem, give up — a derived-to category is only
			//     meaningful relative to the stem it attaches to, so a lone DA is
			//     not enough to guess from;
			//   - otherwise use the DA's 'to' POS if there is one, else the stem's POS.
			//     (we don't insist that the DA's 'from' POS matches the stem)
			IPartOfSpeech stemPOS = null;
			IPartOfSpeech derivedPOS = null;
			foreach (IWfiMorphBundle morphBundle in wa.MorphBundlesOS)
			{
				// Get the sense for morphBundle.
				ILexSense sense = morphBundle.SenseRA;
				if (sense == null && morphBundle.MorphRA != null)
				{
					if (morphBundle.MorphRA.Owner is ILexEntry lexEntry && lexEntry.SensesOS.Count > 0)
					{
						sense = lexEntry.SensesOS[0];
					}
				}
				if (sense == null)
					continue;
				// Consider the sense's part of speech.
				IMoMorphSynAnalysis msa = sense.MorphoSyntaxAnalysisRA;
				bool fStem = msa is IMoStemMsa;
				if (fStem)
				{
					IPartOfSpeech POS = (msa as IMoStemMsa).PartOfSpeechRA;
					if (POS != stemPOS && stemPOS != null)
					{
						// found conflicting stems
						return null;
					}
					else
						stemPOS = POS;
				}
				else if (msa is IMoDerivAffMsa)
				{
					if (derivedPOS != null)
						return null; // more than one DA
					else
						derivedPOS = (msa as IMoDerivAffMsa).ToPartOfSpeechRA;
				}
			}
			if (stemPOS == null)
				return null;

			IPartOfSpeech lexPOS = derivedPOS ?? stemPOS;
			return lexPOS;
		}

		/// <summary>
		/// Implementation of displaying a word bundle as Method Object
		/// </summary>
		class DisplayWordBundleMethod
		{
			int m_hvoWordform;
			int m_hvoWfiAnalysis;
			int m_hvoDefault;
			ICmObject m_defaultObj;
			readonly IVwEnv m_vwenv;
			readonly AnalysisOccurrence m_analysisOccurrence;
			readonly int m_hvoWordBundleAnalysis;
			readonly InterlinVc m_this;
			readonly LcmCache m_cache;
			readonly InterlinLineChoices m_choices;
			private bool m_fshowMultipleAnalyses;

			private DisplayWordBundleMethod(IVwEnv vwenv1, int hvoWordBundleAnalysis, InterlinVc owner)
			{
				m_vwenv = vwenv1;
				m_hvoWordBundleAnalysis = hvoWordBundleAnalysis;
				m_this = owner;
				m_cache = m_this.m_cache;
				m_choices = m_this.LineChoices;
			}

			public DisplayWordBundleMethod(IVwEnv vwenv1, AnalysisOccurrence analysisOccurrence, InterlinVc owner)
				: this(vwenv1, analysisOccurrence.Analysis.Hvo, owner)
			{
				m_analysisOccurrence = analysisOccurrence;
			}

			public void Run(bool showMultipleAnalyses)
			{
				m_fshowMultipleAnalyses = showMultipleAnalyses;
				var coRepository = m_cache.ServiceLocator.GetInstance<ICmObjectRepository>();
				var wag = (IAnalysis)coRepository.GetObject(m_hvoWordBundleAnalysis);
				switch (wag.ClassID)
				{
				case WfiWordformTags.kClassId:
					m_hvoWordform = wag.Wordform.Hvo;
					m_hvoDefault = m_this.GetGuess(wag.Wordform, m_analysisOccurrence);
					break;
				case WfiAnalysisTags.kClassId:
					m_hvoWordform = wag.Wordform.Hvo;
					m_hvoWfiAnalysis = wag.Analysis.Hvo;
					m_hvoDefault = m_this.GetGuess(wag.Analysis, m_analysisOccurrence);
					break;
				case WfiGlossTags.kClassId:
					m_hvoWfiAnalysis = wag.Analysis.Hvo;
					m_hvoWordform = wag.Wordform.Hvo;
					m_hvoDefault = wag.Hvo; // complete analysis. no point in searching for a default!
					break;
				default:
					throw new Exception("invalid type used for word analysis");
				}
				m_defaultObj = coRepository.GetObject(m_hvoDefault);
				for (var i = 0; i < m_choices.EnabledCount; )
				{
					m_this.m_icurLine = i;
					var spec = m_choices.EnabledLineSpecs[i];
					if (!spec.WordLevel)
						break;
					if (spec.MorphemeLevel)
					{
						DisplayMorphemes();
						while (i < m_choices.EnabledCount && m_choices.EnabledLineSpecs[i].MorphemeLevel)
							i++;
					}
					else
					{
						switch(spec.Flid)
						{
						case InterlinLineChoices.kflidWord:
								DisplayWord(i, wag);
								break;
						case InterlinLineChoices.kflidWordGloss:
								DisplayWordGloss(spec, i);
								break;
						case InterlinLineChoices.kflidWordPos:
								DisplayWordPOS(i);
								break;
						}
						i++;
					}
				}
				m_this.m_icurLine = 0;
			}

			private void DisplayWord(int choiceIndex, IAnalysis wag)
			{
				var baseLineForm = choiceIndex != 0 ? null : m_analysisOccurrence?.BaselineText;
				if (baseLineForm != null && baseLineForm.Length > 0)
				{
					m_this.IsDoingRealWordForm = true;
					m_this.PreferredVernWs = TsStringUtils.GetWsAtOffset(baseLineForm, 0); // Cache the baseline WS for display of other specs
					// LT-12203 Text chart doesn't want multiple analyses highlighting
					if (m_fshowMultipleAnalyses)
					{
						//identify those words the user has yet to approve which have multiple possible
						//guesses user or machine, and set the background to a special color
						var word = wag as IWfiWordform;
						if (word != null)
						{
							//test if there are multiple analyses that a user might choose from
							if (SandboxBase.GetHasMultipleRelevantAnalyses(word, m_this.IsParsingDevMode()))
							{
								m_this.SetGuessing(m_vwenv, MultipleApprovedGuessColor); //There are multiple options, set the color
							}
						}
					}
					var spec = m_choices.EnabledLineSpecs[choiceIndex];
					var ws = m_this.GetRealWsOrBestWsForContext(m_hvoWordform, spec);
					if (ws == m_analysisOccurrence.BaselineWs)
						m_vwenv.AddString(baseLineForm);
					else
						m_vwenv.AddObj(m_hvoWordform, m_this, kfragLineChoices + choiceIndex);

					m_this.IsDoingRealWordForm = false;
					return;
				}
				switch (m_defaultObj.ClassID)
				{
				case WfiWordformTags.kClassId:
				case WfiAnalysisTags.kClassId:
				case WfiGlossTags.kClassId:
					m_vwenv.AddObj(m_hvoWordform, m_this, kfragLineChoices + choiceIndex);
					break;
				default:
					throw new Exception("Invalid type found in Segment analysis");
				}
			}

			private void DisplayMorphemes()
			{
				switch(m_defaultObj.ClassID)
				{
				case WfiWordformTags.kClassId:
				case WfiAnalysisTags.kClassId:
					// Display the morpheme bundles.
					if (m_hvoDefault != m_hvoWordBundleAnalysis)
					{
						m_this.SetGuessing(m_vwenv, m_this.GetGuessColor(m_defaultObj));
						// Let the exporter know that this is a guessed analysis.
						m_vwenv.set_StringProperty(ktagAnalysisStatus, "guess");
					}
					m_vwenv.AddObj(m_hvoDefault, m_this, kfragAnalysisMorphs);
					break;
				case WfiGlossTags.kClassId:
					m_hvoWfiAnalysis = m_defaultObj.Owner.Hvo;
					// Display all the morpheme stuff.
					if (m_hvoWordBundleAnalysis == m_hvoWordform)
					{
						// Real analysis is just word, one we're displaying is a default
						m_this.SetGuessing(m_vwenv, m_this.GetGuessColor(m_defaultObj));
						// Let the exporter know that this is a guessed analysis.
						m_vwenv.set_StringProperty(ktagAnalysisStatus, "guess");
					}
					m_vwenv.AddObj(m_hvoWfiAnalysis, m_this, kfragAnalysisMorphs);
					break;
				default:
					throw new Exception("Invalid type found in Segment analysis");
				}
			}

			private void DisplayWordGloss(InterlinLineSpec spec, int choiceIndex)
			{

				switch(m_defaultObj.ClassID)
				{
				case WfiWordformTags.kClassId:
					m_this.SetColor(m_vwenv, m_this.LabelRGBFor(choiceIndex)); // looks like missing word gloss.
					m_vwenv.AddString(m_this.m_tssMissingAnalysis);
					break;
				case WfiAnalysisTags.kClassId:
					if (m_hvoDefault != m_hvoWordBundleAnalysis)
					{
						m_this.SetGuessing(m_vwenv, m_this.GetGuessColor(m_defaultObj));
						// Let the exporter know that this is a guessed analysis.
						m_vwenv.set_StringProperty(ktagAnalysisStatus, "guess");
					}
					var wa = (IWfiAnalysis) m_defaultObj;
					if (wa.MeaningsOC.Count == 0)
					{
						ITsString rootGlossName = GuessWordSense(wa)?.Gloss?.BestAnalysisAlternative;
						if (m_hvoDefault != m_hvoWordBundleAnalysis && rootGlossName != null)
						{
							// Display our best guess for the gloss.
							m_this.SetColor(m_vwenv, m_this.LabelRGBFor(choiceIndex));
							m_vwenv.AddString(rootGlossName);
							break;
						}
						// There's no gloss, display something indicating it is missing.
						m_this.SetColor(m_vwenv, m_this.LabelRGBFor(choiceIndex));
						m_vwenv.AddString(m_this.m_tssMissingAnalysis);
					}
					else
					{
						m_vwenv.AddObj(wa.MeaningsOC.First().Hvo, m_this, kfragLineChoices + choiceIndex);
					}
					break;
				case WfiGlossTags.kClassId:
					if (m_hvoWordBundleAnalysis == m_hvoDefault)
					{
						var wsActual = spec.WritingSystem;
						if (spec.IsMagicWritingSystem)
							wsActual = spec.GetActualWs(m_cache, m_hvoWordBundleAnalysis, m_this.m_wsAnalysis);
						// We're displaying properties of the current object, can do
						// straightforwardly
						m_this.FormatGloss(m_vwenv, wsActual);
						m_vwenv.set_IntProperty((int)FwTextPropType.ktptSpellCheck, (int)FwTextPropVar.ktpvEnum,
							(int)SpellingModes.ksmForceCheck);
						m_vwenv.AddObj(m_hvoWordBundleAnalysis, m_this, kfragLineChoices + choiceIndex);
					}
					else
					{
						m_this.SetGuessing(m_vwenv, m_this.GetGuessColor(m_defaultObj));
						// Let the exporter know that this is a guessed analysis.
						m_vwenv.set_StringProperty(ktagAnalysisStatus, "guess");
						m_vwenv.AddObj(m_hvoDefault, m_this, kfragLineChoices + choiceIndex);
					}
					break;
				default:
					throw new Exception("Invalid type found in Segment analysis");
				}
			}

			private void DisplayWordPOS(int choiceIndex)
			{
				ITsString guessedPOSName = null;
				switch(m_defaultObj.ClassID)
				{
				case WfiWordformTags.kClassId:
					m_this.SetColor(m_vwenv, m_this.LabelRGBFor(choiceIndex)); // looks like missing word POS.
					m_vwenv.AddString(m_this.m_tssMissingAnalysis);
					break;
				case WfiAnalysisTags.kClassId:
					if (m_hvoDefault != m_hvoWordBundleAnalysis)
					{
						m_this.SetGuessing(m_vwenv, m_this.GetGuessColor(m_defaultObj));
						// Let the exporter know that this is a guessed analysis.
						m_vwenv.set_StringProperty(ktagAnalysisStatus, "guess");
						guessedPOSName = GuessWordPOSName((IAnalysis)m_defaultObj);
					}
					if (guessedPOSName != null)
					{
						// Display our best guess for the gloss.
						m_this.SetColor(m_vwenv, m_this.LabelRGBFor(choiceIndex));
						m_vwenv.AddString(guessedPOSName);
						break;
					}
					m_this.AddAnalysisPos(m_vwenv, m_hvoDefault, m_hvoWordBundleAnalysis, choiceIndex);
					break;
				case WfiGlossTags.kClassId:
					m_hvoWfiAnalysis = m_defaultObj.Owner.Hvo;
					if (m_hvoWordBundleAnalysis == m_hvoWordform) // then our analysis is a guess
					{
						m_this.SetGuessing(m_vwenv, m_this.GetGuessColor(m_defaultObj));
						// Let the exporter know that this is a guessed analysis.
						m_vwenv.set_StringProperty(ktagAnalysisStatus, "guess");
						guessedPOSName = GuessWordPOSName((IAnalysis)m_defaultObj);
					}
					if (guessedPOSName != null)
					{
						// Display our best guess for the gloss.
						m_this.SetColor(m_vwenv, m_this.LabelRGBFor(choiceIndex));
						m_vwenv.AddString(guessedPOSName);
						break;
					}
					m_vwenv.AddObj(m_hvoWfiAnalysis, m_this, kfragAnalysisCategoryChoices + choiceIndex);
					break;
				default:
					throw new Exception("Invalid type found in Segment analysis");
				}
			}
		}

		public override void DisplayVec(IVwEnv vwenv, int hvo, int tag, int frag)
		{
			CheckDisposed();

			switch (frag)
			{
			case kfragSegFf: // freeform annotations. (Cf override in InterlinPrintVc)
					{
						// Note that changes here may need to be refleced in FreeformAdder's code
						// for selecting a newly created annotation.
						AddFreeformAnnotations(vwenv, hvo);
						break;
					}
				default:
				if (frag >= kfragWordGlossWs && frag < kfragWordGlossWs + m_WsList.AnalysisWsIds.Length)
				{
					// Displaying one ws of all the glosses of an analysis, separated by commas.
					vwenv.OpenParagraph();
					IWfiAnalysis wa = m_coRepository.GetObject(hvo) as IWfiAnalysis;
					int i = 0;
					foreach (IWfiGloss gloss in wa.MeaningsOC)
					{
						if (i != 0)
							vwenv.AddString(CommaSpaceString);
						vwenv.AddObj(gloss.Hvo, this, frag);
						i++;
					}
					vwenv.CloseParagraph();
				}
				else
				{
					base.DisplayVec (vwenv, hvo, tag, frag);
				}
				break;
			}
		}

		protected virtual void AddFreeformAnnotations(IVwEnv vwenv, int hvoSeg)
		{
			// Add them in the order specified. Each iteration adds a group with the same flid but (typically)
			// different writing systems.
			for (int ispec = m_lineChoices.FirstEnabledFreeformIndex;
				 ispec < m_lineChoices.EnabledCount;
				 ispec += m_lineChoices.AdjacentEnabledWssAtIndex(ispec, hvoSeg).Length)
			{
				int flid = m_lineChoices.EnabledLineSpecs[ispec].Flid;
				switch(flid)
				{
					case InterlinLineChoices.kflidFreeTrans:
					case InterlinLineChoices.kflidLitTrans:
						// These are properties of the current object.
						AddFreeformComment(vwenv, hvoSeg, ispec);
						break;
					case InterlinLineChoices.kflidNote:
						// There's a sequence of these, we use a trick with the frag to indicate which
						// index into line choices we want to use to display each of them.
						vwenv.AddObjVecItems(SegmentTags.kflidNotes, this, kfragSegFfChoices + ispec);
						break;
					case InterlinLineChoices.kflidMedia:
						AddMedia(vwenv, hvoSeg, ispec);
						break;
					default:
						if(((IFwMetaDataCacheManaged)m_cache.MetaDataCacheAccessor).FieldExists(flid) && ((IFwMetaDataCacheManaged)m_cache.MetaDataCacheAccessor).IsCustom(flid))
							AddCustomFreeFormComment(vwenv, hvoSeg, ispec);
						break; // unknown type, ignore it.

				}
			}
		}

		protected virtual void AddCustomFreeFormComment(IVwEnv vwenv, int hvoSeg, int lineChoiceIndex)
		{
			int[] wssAnalysis = m_lineChoices.AdjacentEnabledWssAtIndex(lineChoiceIndex, hvoSeg);
			if (wssAnalysis.Length == 0)
				return;

			InterlinearExporter exporter = vwenv as InterlinearExporter;
			if (exporter != null)
				exporter.FreeAnnotationType = "custom";
			vwenv.OpenDiv();
			SetParaDirectionAndAlignment(vwenv, wssAnalysis[0]);
			vwenv.OpenMappedPara();
			string label;
			int flid;
			int customCommentFlid = m_lineChoices.EnabledLineSpecs[lineChoiceIndex].Flid;
			label = m_cache.MetaDataCacheAccessor.GetFieldLabel(customCommentFlid) + " ";
			flid = customCommentFlid;
			SetNoteLabelProps(vwenv);
			// REVIEW: Should we set the label to a special color as well?
			ITsString tssLabel = MakeUiElementString(label, m_cache.DefaultUserWs,
				propsBldr => propsBldr.SetIntPropValues((int)FwTextPropType.ktptBold,
				(int)FwTextPropVar.ktpvEnum, (int)FwTextToggleVal.kttvForceOn));
			ITsStrBldr labelBldr = tssLabel.GetBldr();
			AddLineIndexProperty(labelBldr, lineChoiceIndex);
			tssLabel = labelBldr.GetString();
			var wsVernPara = TsStringUtils.GetWsAtOffset(((ISegment)Cache.ServiceLocator.GetObject(hvoSeg)).BaselineText, 0);
			if (IsWsRtl(wssAnalysis[0]) != IsWsRtl(wsVernPara))
			{
				ITsStrBldr bldr = tssLabel.GetBldr();
				bldr.Replace(bldr.Length - 1, bldr.Length, null, null);
				ITsString tssLabelNoSpace = bldr.GetString();
				// (First) analysis language is upstream; insert label at end.
				AddTssDirForWs(vwenv, wssAnalysis[0]);
				vwenv.AddStringProp(customCommentFlid, this);
				AddTssDirForWs(vwenv, wssAnalysis[0]);
				if (wssAnalysis.Length != 1)
				{
					// Insert WS label for first line
					AddTssDirForWs(vwenv, wsVernPara);
					vwenv.AddString(m_tssSpace);
					AddTssDirForWs(vwenv, wsVernPara);
					SetNoteLabelProps(vwenv);
					vwenv.AddString(WsListManager.WsLabel(m_cache, wssAnalysis[0]));
				}
				AddTssDirForWs(vwenv, wsVernPara);
				vwenv.AddString(m_tssSpace);
				AddTssDirForWs(vwenv, wsVernPara);
				vwenv.AddString(tssLabelNoSpace);
				AddTssDirForWs(vwenv, wsVernPara);
			}
			else
			{
				AddTssDirForWs(vwenv, wsVernPara);
				vwenv.AddString(tssLabel);
				AddTssDirForWs(vwenv, wsVernPara);
				if (wssAnalysis.Length == 1)
				{
					AddTssDirForWs(vwenv, wssAnalysis[0]);
					vwenv.AddStringProp(customCommentFlid, this);
				}
				else
				{
					SetNoteLabelProps(vwenv);
					vwenv.AddString(WsListManager.WsLabel(m_cache, wssAnalysis[0]));
					AddTssDirForWs(vwenv, wsVernPara);
					vwenv.AddString(m_tssSpace);
					// label width unfortunately does not include trailing space.
					AddTssDirForWs(vwenv, wsVernPara);
					AddTssDirForWs(vwenv, wssAnalysis[0]);
					vwenv.AddStringProp(customCommentFlid, this);
				}
			}

			vwenv.CloseParagraph();
			vwenv.CloseDiv();
		}

		internal ICmAnnotationDefn SegDefnFromFfFlid(int flid)
		{
			CheckDisposed();
			switch(flid)
			{
			case InterlinLineChoices.kflidFreeTrans:
					throw new InvalidOperationException("Uses obsolete FT annotation defn that is no longer in system.");
			case InterlinLineChoices.kflidLitTrans:
					throw new InvalidOperationException("Uses obsolete FT annotation defn that is no longer in system.");
			case InterlinLineChoices.kflidNote:
					return GetAnnDefnId(m_cache, CmAnnotationDefnTags.kguidAnnNote);
			default:
				break; // unknown type, ignore it.
			}
			return null;
		}

		public override ITsString DisplayVariant(IVwEnv vwenv, int tag, int frag)
		{
			CheckDisposed();

			if (tag == SimpleRootSite.kTagUserPrompt)
			{
				// In this case, frag is the writing system we really want the user to type.
				// We put a zero-width space in that WS at the start of the string since that is the
				// WS the user will end up typing in.
				ITsStrBldr bldr = TsStringUtils.MakeString(ITextStrings.ksEmptyFreeTransPrompt, m_cache.DefaultUserWs).GetBldr();
				bldr.SetIntPropValues(0, bldr.Length, (int)FwTextPropType.ktptSpellCheck,
										 (int)FwTextPropVar.ktpvEnum, (int)SpellingModes.ksmDoNotCheck);
				bldr.Replace(0, 0, "\u200B", null);
				// This dummy property should always be set on a user prompt. It allows certain formatting commands to be
				// handled specially.
				bldr.SetIntPropValues(0, bldr.Length, SimpleRootSite.ktptUserPrompt, (int)FwTextPropVar.ktpvDefault, 1);
				bldr.SetIntPropValues(0, 1, (int)FwTextPropType.ktptWs, (int)FwTextPropVar.ktpvDefault, frag);
				return bldr.GetString();
			}
			if (tag == ktagGlossAppend || tag == ktagGlossPrepend)
			{
				// not really a variant, per se. rather a kludge so InterlinearExport will export glsAppend item.
				return m_tssPendingGlossAffix;
			}
			switch(frag)
			{
			case kfragAnalysisMissingGloss:
			case kfragBundleMissingSense:
			case kfragAnalysisMissingPos:
				return m_tssMissingAnalysis;
			case kfragMissingWholeAnalysis:
				return m_tssMissingVernacular;
			default:
				return null;
			}
		}

		// A small sample indicates that each character of input results in about 20 pixels of width in an interlinear display.
		// May want to adjust down for views without morphology.
		private const int kPixelsPerChar = 20;
		private const int kPixelsForRowLabels = 30; // very rough; may want to omit for views without them.
		private const int kPixelsPerLine = 16;

		/// <summary>
		/// Estimate the height of things we display lazily.
		/// </summary>
		/// <param name="hvo"></param>
		/// <param name="frag"></param>
		/// <param name="dxAvailWidth"></param>
		/// <returns></returns>
		public override int EstimateHeight(int hvo, int frag, int dxAvailWidth)
		{
			CheckDisposed();

			// We can get in here on a UnitOfWorkHelper.Dispose() call where a VwLazyBox still
			// contains deleted HVO's, so return zero. Later, before we paint, the VwLazyBox's
			// are either getting deleted or their hvo lists are getting cleaned up. LT-20881
			ICmObject obj = null;
			if (!m_cache.ServiceLocator.ObjectRepository.TryGetObject(hvo, out obj))
				return 0;

			switch (frag)
			{
					// If you change this, remember that an estimate that is too HIGH just means it takes a few iterations
					// to fill the screen, and the thumb on the scroll bar is a bit small. But if it is too SMALL,
					// we will expand more objects than we need, which is much more expensive.
					// Also remember: this gets called for EVERY paragraph and segment in
					// the text, it needs to run pretty fast.
				case kfragInterlinPara:
					var para = obj as IStTxtPara;
					if (para == null)
					{
						Debug.Assert(obj is IStTxtPara);
						return 1200;
					}
					return EstimateParaHeight(para, dxAvailWidth);
				case kfragTxtSection: // Is this even used??
					var section = obj as IScrSection;
					if (section == null)
					{
						Debug.Assert(obj is IScrSection);
						return 2000;
					}
					return EstimateStTextHeight(section.HeadingOA, dxAvailWidth) +
						EstimateStTextHeight(section.ContentOA, dxAvailWidth);
				case kfragParaSegment:
					var seg = obj as ISegment;
					if (seg == null)
					{
						Debug.Assert(obj is ISegment);
						return 400;
					}
					return EstimateSegmentHeight(seg, dxAvailWidth);
				default:
					return 500;
					// Not possible AFAIK; in case we missed one, large makes for over-long scroll bars but avoids excess layout work.
			}
		}

		private int EstimateStTextHeight(IStText text, int dxAvailWidth)
		{
			return text.ParagraphsOS.Sum(p => EstimateParaHeight((IStTxtPara)p, dxAvailWidth));
		}

		private int EstimateParaHeight(IStTxtPara para, int dxAvailWidth)
		{
			return para.SegmentsOS.Sum(s => EstimateSegmentHeight(s, dxAvailWidth));
		}

		private int EstimateSegmentHeight(ISegment seg, int dxAvailWidth)
		{
			var length = seg.BaselineText.Length;
			int width = length*kPixelsPerChar + kPixelsForRowLabels;
			var rows = dxAvailWidth/width + 1;
			return rows*m_lineChoices.EnabledCount*kPixelsPerLine;
		}

		/// <summary>
		/// Load data for a group of segments
		/// </summary>
		/// <param name="rghvo"></param>
		/// <param name="hvoPara"></param>
		internal virtual void LoadDataForSegments(int[] rghvo, int hvoPara)
		{
			var segmentRepository = m_cache.ServiceLocator.GetInstance<ISegmentRepository>();
			EnsureLoader();
			foreach (int hvoSeg in rghvo)
			{
				var seg = segmentRepository.GetObject(hvoSeg);
				m_loader.LoadSegmentData(seg);
			}
		}

		// Load data needed for a particular lazy display.
		// In most cases we allow the cache autoload to do things for us, but when loading the paragraphs of an StText,
		// we must load the segment and word annotations (and create minimal forms if they don't exist), since these
		// are properties computed in non-trivial ways from backreferences, and the cache can't do it automatically.
		public override void LoadDataFor(IVwEnv vwenv, int[] rghvo, int chvo, int hvoParent, int tag, int frag, int ihvoMin)
		{
			CheckDisposed();

			try
			{
#if DEBUG
				//TimeRecorder.Begin("LoadParaData");
#endif
				if (tag == StTxtParaTags.kflidSegments)
				{
					LoadDataForSegments(rghvo, hvoParent);
				}
				if (tag != StTextTags.kflidParagraphs)
					return;
				for (int ihvo = 0; ihvo < chvo; ihvo++)
					LoadParaData(rghvo[ihvo]);
			}
			catch (Exception)
			{
			}
#if DEBUG
			finally
			{
				//TimeRecorder.End("LoadParaData");
			}
#endif
		}

		private void LoadParaData(int hvoPara)
		{
			if (hvoPara == 0)
				return;
			LoadParaData(StTxtParaRepository.GetObject(hvoPara));
		}

		public void LoadParaData(IStTxtPara para)
		{
			CheckDisposed();
			EnsureLoader();
			m_loader.LoadParaData(para);
		}

		private void EnsureLoader()
		{
			if (m_loader == null)
				m_loader = CreateParaLoader();
		}

		internal virtual IParaDataLoader CreateParaLoader()
		{
			return new InterlinViewCacheLoader(new AnalysisGuessServices(m_cache, IsParsingDevMode()), GuessCache, RootSite);
		}

		internal void RecordGuessIfNotKnown(AnalysisOccurrence selected)
		{
			EnsureLoader();
			m_loader.RecordGuessIfNotKnown(selected);
		}

		public IAnalysis GetGuessForWordform(IWfiWordform wf, int ws)
		{
			EnsureLoader();
			return m_loader.GetGuessForWordform(wf, ws);
		}

		/// <summary>
		/// Get an AnnotationDefn with the (English) name specified, and cache it in cachedVal...unless it is already cached,
		/// in which case, just return it.
		/// </summary>
		/// <returns></returns>
		internal static int GetAnnDefnId(LcmCache cache, string guid, ref int cachedVal)
		{
			//  and cn.Flid = 7001
			return GetAnnDefnId(cache, new Guid(guid), ref cachedVal);
		}

		internal static int GetAnnDefnId(LcmCache cache, Guid guid, ref int cachedVal)
		{
			if (cachedVal == 0)
			{
				cachedVal = GetAnnDefnId(cache, guid).Hvo;
			}
			return cachedVal;

		}

		internal static ICmAnnotationDefn GetAnnDefnId(LcmCache cache, Guid guid)
		{
			return cache.ServiceLocator.GetInstance<ICmAnnotationDefnRepository>().GetObject(guid);
		}

		/// <summary>
		/// Obtain the ID of the AnnotationDefn called (in English) 'Note'.
		/// </summary>
		internal int NoteSegmentDefn
		{
			get
			{
				CheckDisposed();
				return GetAnnDefnId(m_cache, CmAnnotationDefnTags.kguidAnnNote, ref m_hvoAnnDefNote);
			}
		}

		/// <summary>
		/// Add a display of the category of hvoAnalysis.
		/// If choiceOffset is -1, display the current analysis writing systems, otherwise,
		/// display the one indicated (choiceIndex is an index into line choices).
		/// When choice index is not -1, hvoAnalysis may not be the current object.
		/// In that case, we invoke AddObj with a special flid which results in a recursive
		/// call to this, but with the correct current object.
		/// </summary>
		/// <param name="vwenv"></param>
		/// <param name="hvoAnalysis"></param>
		protected void AddAnalysisPos(IVwEnv vwenv, int hvoAnalysis, int hvoCurrent, int choiceIndex)
		{
			IWfiAnalysis wa = m_coRepository.GetObject(hvoAnalysis) as IWfiAnalysis;
			int hvoPos = wa.CategoryRA != null ? wa.CategoryRA.Hvo : 0;
			SetColor(vwenv, LabelRGBFor(choiceIndex));
			if (hvoPos == 0)
			{
				vwenv.OpenParagraph();
				vwenv.NoteDependency(new int[] {hvoAnalysis},
					new int[] {WfiAnalysisTags.kflidCategory}, 1);
				vwenv.AddString(m_tssMissingAnalysis);
				vwenv.CloseParagraph();
			}
			else if (choiceIndex < 0)
			{
				vwenv.AddObjProp(WfiAnalysisTags.kflidCategory, this, kfragCategory);
			}
			else
			{
			if (hvoCurrent == hvoAnalysis)
				vwenv.AddObjProp(WfiAnalysisTags.kflidCategory, this, kfragLineChoices + choiceIndex);
			else
				vwenv.AddObj(hvoAnalysis, this, kfragAnalysisCategoryChoices + choiceIndex); // causes recursive call with right hvoCurrent
			}
		}

		/// <summary>
		/// Format the gloss line for the specified ws in an interlinear text
		/// </summary>
		/// <param name="vwenv"></param>
		/// <param name="ws"></param>
		protected virtual void FormatGloss(IVwEnv vwenv, int ws)
		{
			SetColor(vwenv,
				LabelRGBFor(LineChoices.IndexInEnabled(InterlinLineChoices.kflidWordGloss, ws)));
		}

		/// -----------------------------------------------------------------------------------
		/// <summary>
		/// Display the specified object (from an ORC embedded in a string).
		/// Don't display any embedded objects in interlinear text.
		/// </summary>
		/// <param name="vwenv"></param>
		/// <param name="hvo"></param>
		/// -----------------------------------------------------------------------------------
		public override void DisplayEmbeddedObject(IVwEnv vwenv, int hvo)
		{
			return;
		}
	}

	/// <summary>
	/// interface for loading the decorator.
	/// </summary>
	public interface IParaDataLoader
	{
		void LoadParaData(IStTxtPara para);
		void LoadSegmentData(ISegment seg);
		void ResetGuessCache(bool parsingDevMode);
		bool UpdatingOccurrence(IAnalysis oldAnalysis, IAnalysis newAnalysis);
		void RecordGuessIfNotKnown(AnalysisOccurrence occurrence);
		IAnalysis GetGuessForWordform(IWfiWordform wf, int ws);
		AnalysisGuessServices GuessServices { get; }
		InterlinViewDataCache GuessCache { get; }
	}

	public class InterlinViewCacheLoader : IParaDataLoader
	{
		private InterlinViewDataCache m_guessCache;
		public InterlinViewCacheLoader(AnalysisGuessServices guessServices,
			InterlinViewDataCache guessCache, InterlinDocRootSiteBase rootSite)
		{
			GuessServices = guessServices;
			m_guessCache = guessCache;
			RootSite = rootSite;
		}

		/// <summary>
		///
		/// </summary>
		public AnalysisGuessServices GuessServices { get; private set; }
		public InterlinViewDataCache GuessCache { get { return m_guessCache; }  }

		public InterlinDocRootSiteBase RootSite;

		#region IParaDataLoader Members

		public void LoadParaData(IStTxtPara para)
		{
			if (para.SegmentsOS.Count == 0)
				return;
			LoadAnalysisData(para, null);
		}

		#endregion

		protected virtual void NoteCurrentAnnotation(AnalysisOccurrence occurrence)
		{
			// override to track changes.
		}

		/// <summary>
		/// Load guesses for the paragraph.
		/// </summary>
		/// <param name="para"></param>
		/// <param name="wordforms"></param>
		internal void LoadAnalysisData(IStTxtPara para, HashSet<IWfiWordform> wordforms)
		{
			if (para.SegmentsOS.Count == 0 || para.SegmentsOS[0].AnalysesRS.Count == 0)
				return;
			// TODO: reload decorator at the appropriate time.
			foreach (var occurrence in SegmentServices.StTextAnnotationNavigator.GetWordformOccurrencesAdvancingInPara(para))
			{
				var wag = new AnalysisTree(occurrence.Analysis);
				if (wordforms == null || wordforms.Contains(wag.Wordform))
				{
					NoteCurrentAnnotation(occurrence);
					RecordGuessIfAvailable(occurrence);
				}
			}
		}

		public void RecordGuessIfNotKnown(AnalysisOccurrence occurrence)
		{
			if (m_guessCache.get_ObjectProp(occurrence, InterlinViewDataCache.AnalysisMostApprovedFlid) == 0)
				RecordGuessIfAvailable(occurrence);
		}

		public void LoadSegmentData(ISegment seg)
		{
			for (int i = 0; i < seg.AnalysesRS.Count; i++)
			{
				var occurrence = new AnalysisOccurrence(seg, i);
				if (occurrence.HasWordform)
					RecordGuessIfAvailable(occurrence);
			}
		}

		private void RecordGuessIfAvailable(AnalysisOccurrence occurrence)
		{
			// TODO: deal with lowercase forms of sentence initial occurrences.

			// we don't provide guesses for glosses
			if (occurrence.Analysis is IWfiGloss)
			{
				if (IsParsingDevMode())
					// Trigger redisplay.
					SetObjProp(occurrence, InterlinViewDataCache.AnalysisMostApprovedFlid, 0);
				return;
			}
			// next get the best guess for wordform or analysis

			IAnalysis wag = occurrence.Analysis;
			IAnalysis wagGuess = GuessServices.GetBestGuess(occurrence, false);
			// now record the guess in the decorator.
			if (!(wagGuess is NullWAG))
			{
				SetObjProp(occurrence, InterlinViewDataCache.AnalysisMostApprovedFlid, wagGuess.Hvo);
				SetInt(wagGuess.Analysis.Hvo, InterlinViewDataCache.OpinionAgentFlid, (int)GuessServices.GetOpinionAgent(wagGuess.Analysis));
			}
			else
			{
				SetObjProp(occurrence, InterlinViewDataCache.AnalysisMostApprovedFlid, 0);
			}
		}

		internal bool IsParsingDevMode()
		{
			if (RootSite?.GetMaster() == null)
				return false;
			return RootSite.GetMaster().IsParsingDevMode();
		}

		public IAnalysis GetGuessForWordform(IWfiWordform wf, int ws)
		{
			return GuessServices.GetBestGuess(wf, ws);
		}

		protected virtual void SetObjProp(AnalysisOccurrence occurrence, int flid, int objValue)
		{
			m_guessCache.SetObjProp(occurrence, flid, objValue);
		}

		/// <summary>
		///
		/// </summary>
		/// <param name="hvo"></param>
		/// <param name="flid"></param>
		/// <param name="n"></param>
		protected virtual void SetInt(int hvo, int flid, int n)
		{
			m_guessCache.SetInt(hvo, flid, n);
		}

		#region IParaDataLoader Members


		public void ResetGuessCache(bool parsingDevMode)
		{
			// recreate the guess services, so they will use the latest FDO data.
			GuessServices.ClearGuessData();
			GuessServices.PrioritizeParser = parsingDevMode;
			// clear the cache for the guesses, so it won't have any stale data.
			m_guessCache.ClearPropFromCache(InterlinViewDataCache.AnalysisMostApprovedFlid);
		}

		/// <summary>
		/// Replacing a single occurrence, we MIGHT need to reset the guess cache.
		/// </summary>
		public bool UpdatingOccurrence(IAnalysis oldAnalysis, IAnalysis newAnalysis)
		{
			var result = GuessServices.UpdatingOccurrence(oldAnalysis, newAnalysis);
			if (result)
				m_guessCache.ClearPropFromCache(InterlinViewDataCache.AnalysisMostApprovedFlid);
			return result;
		}

		#endregion
	}

	/// <summary>
	/// Updates the paragraphs interlinear data and collects which annotations
	/// have been affected so we can update the display appropriately.
	/// </summary>
	internal class ParaDataUpdateTracker : InterlinViewCacheLoader
	{
		private HashSet<AnalysisOccurrence> m_annotationsChanged = new HashSet<AnalysisOccurrence>();
		private HashSet<AnalysisOccurrence> m_annotationsUnchanged = new HashSet<AnalysisOccurrence>();
		private AnalysisOccurrence m_currentAnnotation;
		HashSet<int> m_wordformsWithNewGuesses = new HashSet<int>();

		public ParaDataUpdateTracker(AnalysisGuessServices guessServices, InterlinViewDataCache guessCache, InterlinDocRootSiteBase rootSite) :
			base(guessServices, guessCache, rootSite)
		{
		}

		protected override void NoteCurrentAnnotation(AnalysisOccurrence occurrence)
		{
			m_currentAnnotation = occurrence;
			base.NoteCurrentAnnotation(occurrence);
		}

		public void NoteChangedWordform(int hvo)
		{
			m_wordformsWithNewGuesses.Add(hvo);
		}

		private void MarkCurrentAnnotationAsChanged()
		{
			// something has changed in the cache for the annotation or its analysis,
			// so mark it as changed.
			m_annotationsChanged.Add(m_currentAnnotation);
		}

		/// <summary>
		/// the annotations that have changed, or their analysis, in the cache
		/// and for which we need to do propchanges to update the display
		/// </summary>
		internal IList<AnalysisOccurrence> ChangedAnnotations
		{
			get
			{
				// Include occurrences that are unchanged but might add a yellow background.
				foreach (var unchangedAnnotation in m_annotationsUnchanged)
				{
					if (m_wordformsWithNewGuesses.Contains(unchangedAnnotation.Analysis.Wordform.Hvo))
					{
						m_annotationsChanged.Add(unchangedAnnotation);
					}
				}
				return m_annotationsChanged.ToArray();
			}
		}

		protected override void SetObjProp(AnalysisOccurrence occurrence, int flid, int newObjValue)
		{
			int oldObjValue = GuessCache.get_ObjectProp(occurrence, flid);
			if (oldObjValue != newObjValue)
			{
				base.SetObjProp(occurrence, flid, newObjValue);
				m_annotationsChanged.Add(occurrence);
				m_wordformsWithNewGuesses.Add(occurrence.Analysis.Wordform.Hvo);
				MarkCurrentAnnotationAsChanged();
			}
			else
			{
				// We will want to redisplay these with a yellow background
				// if the number of possibilities change.
				m_annotationsUnchanged.Add(occurrence);
			}
		}

		protected override void SetInt(int hvo, int flid, int newValue)
		{
			int oldValue = GuessCache.get_IntProp(hvo, flid);
			if (oldValue != newValue)
			{
				base.SetInt(hvo, flid, newValue);
				MarkCurrentAnnotationAsChanged();
			}
		}

	}

}
