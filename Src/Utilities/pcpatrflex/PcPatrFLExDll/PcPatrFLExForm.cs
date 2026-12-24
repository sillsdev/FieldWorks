// Copyright (c) 2018-2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using Microsoft.Win32;
using SIL.DisambiguateInFLExDB;
using SIL.FieldWorks.Common.FwUtils;
using SIL.LCModel;
using SIL.PcPatrBrowser;
using SIL.PrepFLExDB;
using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using XCore;

namespace SIL.PcPatrFLEx
{
	public partial class PcPatrFLExForm : Form
	{
		public LcmCache Cache { get; set; }

		private IList<IText> Texts { get; set; }
		private IList<SegmentToShow> SegmentsInListBox { get; set; }
		private FLExDBExtractor Extractor { get; set; }
		private PcPatrImpliedUpdater Updater { get; set; }
		private string GrammarFile { get; set; }
		private Font AnalysisFont { get; set; }
		private Font VernacularFont { get; set; }
		private Boolean BadGlossesFound = false;
		private Boolean ProcessingText = false;
		private IText TextParsed { get; set;  }
		private List<SegmentToShow> segmentsParsed = new List<SegmentToShow>();
		private string parsedAndResult = "";

		public static string m_strRegKey = "Software\\SIL\\PcPatrFLEx";
		const string m_strLastDatabase = "LastDatabase";
		const string m_strLastGrammarFile = "LastGrammarFile";
		const string m_strLastText = "LastText";
		const string m_strLastSegment = "LastSegment";
		const string m_strLastRootGlossSelection = "LastRootGlossSelection";
		const string m_strLocationX = "LocationX";
		const string m_strLocationY = "LocationY";
		const string m_strSizeHeight = "SizeHeight";
		const string m_strSizeWidth = "SizeWidth";
		const string m_strWindowState = "WindowState";
		const string m_strSplitterLocationX = "SplitterLocationX";
		const string m_strMaxAmbiguities = "MaxAmbiguities";
		const string m_strTimeLimit = "TimeLimit";
		const string m_strRunIndividually = "RunIndividually";
		const string m_strShowFailures = "ShowFailures";
		private int SplitterLocationRetrieved { get; set; }

		const string m_strAll = "All";
		const string m_strLeftmost = "Leftmost";
		const string m_strOff = "Off";
		const string m_strRightmost = "Rightmost";

		public Rectangle RectNormal { get; set; }

		public string LastDatabase { get; set; }
		public string LastGrammarFile { get; set; }
		public string LastText { get; set; }
		public string LastSegment { get; set; }
		public string LastRootGlossSelection { get; set; }
		public string RetrievedLastText { get; set; }
		public string RetrievedLastSegment { get; set; }
		public int MaxAmbiguities { get; set; }
		public int TimeLimit { get; set; }
		public bool RunIndividually { get; set; }
		public ShowFailures ShowFailures { get; set; }
		private Timer flashTimer;
		private bool isHighlightState = false;
		// Track the currently selected radio button that needs to flash
		private RadioButton activeFlashingButton = null;
		public PropertyTable PropTable { get; set; }

		private RegistryKey regkey;

		private ContextMenuStrip helpContextMenu;
		string UserDocumentation = PcPatrFLExDll_Strings.ksUserDocumentation;
		string FLExCategories = PcPatrFLExDll_Strings.ksFLExCategories;
		string PCPATRReferenceManual = PcPatrFLExDll_Strings.ksPcPatrReference;
		string helpsPath = "";
		PcPatrBrowserApp browser;
		string andResult;

		public PcPatrFLExForm()
		{
			InitializeComponent();
			btnParse.Enabled = false;

			splitContainer1.Dock = DockStyle.Bottom;
			splitContainer1.SplitterWidth = 3;

			lbSegments.DisplayMember = "Baseline";
			lbSegments.ValueMember = "Segment";

			BuildHelpContextMenu();
			helpsPath = Path.Combine(FwDirectoryFinder.CodeDirectory, "Helps");

			try
			{
				regkey = Registry.CurrentUser.OpenSubKey(m_strRegKey);
				if (regkey != null)
				{
					Cursor.Current = Cursors.WaitCursor;
					Application.DoEvents();
					RetrieveRegistryInfo();
					regkey.Close();
					DesktopBounds = RectNormal;
					WindowState = WindowState;
					StartPosition = FormStartPosition.Manual;
					if (!String.IsNullOrEmpty(LastGrammarFile))
						tbGrammarFile.Text = LastGrammarFile;
					if (!String.IsNullOrEmpty(LastRootGlossSelection))
					{
						switch (LastRootGlossSelection)
						{
							case m_strLeftmost:
								rbLeftmost.Checked = true;
								break;
							case m_strRightmost:
								rbRightmost.Checked = true;
								break;
							case m_strAll:
								rbAll.Checked = true;
								break;
							default:
								rbOff.Checked = true;
								break;
						}
					}
					if (Cache != null && Cache.LangProject.Texts.Count > 0)
						btnDisambiguate.Enabled = true;
					else
						btnDisambiguate.Enabled = false;
					Cursor.Current = Cursors.Default;
				}
				SetupFlashingTimer();
				UpdateShowFailuresChecked();
				AdjustSplitterLocation();
			}
			catch (Exception e)
			{
				throw (e);
			}
		}

		private void AdjustSplitterLocation()
		{
			int x = splitContainer1.Location.X;
			// Make the Y location be where the bottom of the disambiguate
			//  button is plus a gap of 15 pixels
			int y = this.ClientSize.Height - (btnDisambiguate.Bottom + 15);
			splitContainer1.Size = new Size(x, y);
		}

		private void Form_Shown(object sender, EventArgs e)
		{
			if (regkey == null)
			{
				// Center the vertical splitter as a default
				splitContainer1.SplitterDistance = splitContainer1.Width / 2;
			}
}
		private void BuildHelpContextMenu()
		{
			helpContextMenu = new ContextMenuStrip();
			ToolStripMenuItem userDoc = new ToolStripMenuItem(UserDocumentation);
			userDoc.Click += new EventHandler(UserDoc_Click);
			userDoc.Name = UserDocumentation;
			ToolStripMenuItem flexCats = new ToolStripMenuItem(FLExCategories);
			flexCats.Click += new EventHandler(FLExCats_Click);
			flexCats.Name = FLExCategories;
			ToolStripMenuItem pcpatrDoc = new ToolStripMenuItem(PCPATRReferenceManual);
			pcpatrDoc.Click += new EventHandler(PCPATRDoc_Click);
			pcpatrDoc.Name = PCPATRReferenceManual;
			helpContextMenu.Items.Add(userDoc);
			helpContextMenu.Items.Add(flexCats);
			helpContextMenu.Items.Add(pcpatrDoc);
		}

		void RetrieveRegistryInfo()
		{
			// Window location
			int iX = (int)regkey.GetValue(m_strLocationX, 100);
			int iY = (int)regkey.GetValue(m_strLocationY, 100);
			int iWidth = (int)regkey.GetValue(m_strSizeWidth, 809); // 1228);
			int iHeight = (int)regkey.GetValue(m_strSizeHeight, 670); // 947);
			RectNormal = new Rectangle(iX, iY, iWidth, iHeight);
			// Set form properties
			WindowState = (FormWindowState)regkey.GetValue(m_strWindowState, 0);

			LastDatabase = (string)regkey.GetValue(m_strLastDatabase);
			GrammarFile = LastGrammarFile = (string)regkey.GetValue(m_strLastGrammarFile);
			RetrievedLastText = LastText = (string)regkey.GetValue(m_strLastText);
			RetrievedLastSegment = LastSegment = (string)regkey.GetValue(m_strLastSegment);
			LastRootGlossSelection = (string)regkey.GetValue(m_strLastRootGlossSelection);
			splitContainer1.SplitterDistance = (int)regkey.GetValue(m_strSplitterLocationX, 150);
			SplitterLocationRetrieved = splitContainer1.SplitterDistance;
			MaxAmbiguities = (int)regkey.GetValue(m_strMaxAmbiguities, 100);
			TimeLimit = (int)regkey.GetValue(m_strTimeLimit, 0);
			string sTemp = (string)regkey.GetValue(m_strRunIndividually, "False");
			if (sTemp.Equals("True"))
				RunIndividually = true;
			else
				RunIndividually = false;
			sTemp = (string)regkey.GetValue(m_strShowFailures, "Off");
			if (sTemp.Equals("Off"))
				ShowFailures = ShowFailures.Off;
			else if (sTemp.Equals("On"))
				ShowFailures = ShowFailures.On;
			else
				ShowFailures = ShowFailures.PSROnly;
		}

		public void SaveRegistryInfo()
		{
			regkey = Registry.CurrentUser.OpenSubKey(m_strRegKey, true);
			if (regkey == null)
			{
				regkey = Registry.CurrentUser.CreateSubKey(m_strRegKey);
			}

			if (LastDatabase != null)
				regkey.SetValue(m_strLastDatabase, LastDatabase);
			if (LastGrammarFile != null)
				regkey.SetValue(m_strLastGrammarFile, LastGrammarFile);
			if (LastText != null)
				regkey.SetValue(m_strLastText, LastText);
			if (LastSegment != null)
				regkey.SetValue(m_strLastSegment, LastSegment);
			if (LastRootGlossSelection != null)
				regkey.SetValue(m_strLastRootGlossSelection, LastRootGlossSelection);
			// Window position and location
			regkey.SetValue(m_strWindowState, (int)WindowState);
			regkey.SetValue(m_strLocationX, RectNormal.X);
			regkey.SetValue(m_strLocationY, RectNormal.Y);
			regkey.SetValue(m_strSizeWidth, RectNormal.Width);
			regkey.SetValue(m_strSizeHeight, RectNormal.Height);
			regkey.SetValue(m_strSplitterLocationX, splitContainer1.SplitterDistance);
			regkey.SetValue(m_strMaxAmbiguities, MaxAmbiguities);
			regkey.SetValue(m_strTimeLimit, TimeLimit);
			regkey.SetValue(m_strRunIndividually, RunIndividually);
			regkey.SetValue(m_strShowFailures, ShowFailures);
			regkey.Close();
		}

		private void EnsureDatabaseHasBeenPrepped()
		{
			var preparer = new Preparer(Cache, false);
			preparer.PropTable = PropTable;
			preparer.AddPCPATRList();
			preparer.AddPCPATRSenseCustomField(PcPatrConstants.PcPatrFeatureDescriptorCustomField);
			bool justCreated = preparer.AddPCPATRSenseCustomField(PcPatrConstants.PcPatrFeatureDescriptorImpliedCustomField);
			if (justCreated)
			{
				var fd = preparer.GetListOfCustomFields().Find(fd => fd.Name == PcPatrConstants.PcPatrFeatureDescriptorImpliedCustomField);
				if (fd != null)
				{
					if (Updater == null)
					{	// can be null when just creating the first time
						Updater = new PcPatrImpliedUpdater(Cache, Extractor, Extractor.CustomFieldImplied);
					}
					Updater.CustomFieldImplied = fd;
					Updater.UpdateAllSenses();
				}
			}
			FwUtils.Publisher.Publish(new PublisherParameterObject(EventConstants.MasterRefresh, null, PropTable.GetWindow()));
		}

		public void PrepareForm()
		{
			splitContainer1.SplitterDistance = SplitterLocationRetrieved;
			if (Cache != null)
			{
				Extractor = new FLExDBExtractor(Cache)
				{
					KeepTrackOfSensesForImplied = true
				};
				EnsureDatabaseHasBeenPrepped();
				if (Updater == null)
				{	// can be null when the implied cusotm field already exists
					Updater = new PcPatrImpliedUpdater(Cache, Extractor, Extractor.CustomFieldImplied);
				}
				Extractor.Updater = Updater;
				AnalysisFont = FLExFormUtilities.CreateFont(Cache.LanguageProject.DefaultAnalysisWritingSystem);
				lbTexts.Font = AnalysisFont;
				VernacularFont = FLExFormUtilities.CreateFont(Cache.LanguageProject.DefaultVernacularWritingSystem);
				lbSegments.Font = VernacularFont;
				lbSegments.RightToLeft = Cache.LanguageProject.DefaultVernacularWritingSystem.RightToLeftScript ? RightToLeft.Yes : RightToLeft.No;
				FillTextsListBox();
			}
		}

		public void FillTextsListBox()
		{
			Texts = Cache.LanguageProject.Texts.Where(t => t.ContentsOA != null).Cast<IText>().
				OrderBy(t => t.ShortName).ToList();
			lbTexts.DataSource = Texts;
			if (Texts.Count > 0)
				btnDisambiguate.Enabled = true;
			// select last used text and segment, if any
			if (!String.IsNullOrEmpty(LastText))
			{
				var selectedText = Texts.Where(t => t.Guid.ToString() == RetrievedLastText).FirstOrDefault();
				if (selectedText != null)
				{
					lbTexts.SelectedIndex = Texts.IndexOf(selectedText);
					var selectedSegment = SegmentsInListBox.Where(s => s.Segment.Guid.ToString() == RetrievedLastSegment).FirstOrDefault();
					if (selectedSegment != null)
					{
						int index = SegmentsInListBox.IndexOf(selectedSegment);
						lbSegments.SelectedIndex = index;
						if (lbSegments.GetSelected(0) && index != 0)
						{
							// Only select the non-initial one
							lbSegments.SetSelected(0, false);
						}
					}
				}
			}
		}

		private void OnFormClosing(object sender, EventArgs e)
		{
			flashTimer?.Stop();
			flashTimer?.Dispose();
			SaveRegistryInfo();
		}

		private void Texts_SelectedIndexChanged(object sender, EventArgs e)
		{
			SegmentsInListBox = new List<SegmentToShow>();
			IText text = lbTexts.SelectedItem as IText;
			if (text == null)
				return;
			LastText = text.Guid.ToString();
			var contents = text.ContentsOA;
			IList<IStPara> paragraphs = contents.ParagraphsOS;
			if (paragraphs != null)
			{
				foreach (IStPara para in paragraphs)
				{
					var paraUse = para as IStTxtPara;
					if (paraUse != null)
					{
						foreach (var segment in paraUse.SegmentsOS)
						{
							SegmentsInListBox.Add(new SegmentToShow(segment, segment.BaselineText.Text));
						}
					}
				}
			}
			lbSegments.DataSource = SegmentsInListBox;
		}

		private void ParseSegments_Click(object sender, EventArgs e)
		{
			Cursor.Current = Cursors.WaitCursor;
			Application.DoEvents();
			var selectedSegmentsToShow = lbSegments.SelectedItems;
			BadGlossesFound = false;
			Extractor.ResetExtractor();
			string ana = GetAnaForm(selectedSegmentsToShow);
			if (!AllWordsAreParsed(ana))
				return;
			if (!BadGlossesFound)
			{
				segmentsParsed.Clear();
				segmentsParsed.AddRange(selectedSegmentsToShow.Cast<SegmentToShow>());
				ProcessANAFileAndShowResults(ana, out andResult);
				ProcessingText = false;
			}
			Cursor.Current = Cursors.Default;
		}

		private PcPatrBrowserApp ShowPcPatrBrowser(string andResult)
		{
			if (browser == null || browser.IsDisposed)
				browser = new PcPatrBrowserApp(GetAppBaseDir());
			browser.AdjustUIForPcPatrFLEx();
			browser.LanguageInfo.GlossFontFace = AnalysisFont.FontFamily.Name;
			browser.LanguageInfo.GlossFontSize = AnalysisFont.Size;
			browser.LanguageInfo.GlossFontStyle = AnalysisFont.Style;
			browser.LanguageInfo.LexFontFace = VernacularFont.FontFamily.Name;
			browser.LanguageInfo.LexFontSize = VernacularFont.Size;
			browser.LanguageInfo.LexFontStyle = VernacularFont.Style;
			browser.LanguageInfo.UseRTL = Cache.LanguageProject.DefaultVernacularWritingSystem.RightToLeftScript;
			browser.LoadAnaFile(andResult);
			browser.DisambiguateInFLExClicked += Browser_DisambiguateInFLExClicked;
			browser.FormClosed += OnBrowserClosed;
			browser.Show();
			return browser;
		}

		private void Browser_DisambiguateInFLExClicked(object sender, string[] propertiesChosen)
		{
			try
			{
				Cursor.Current = Cursors.WaitCursor;
				EnableTextsAndSegments(false);
				if (ProcessingText)
				{
					var textdisambiguator = new TextDisambiguation(TextParsed, propertiesChosen, parsedAndResult);
					textdisambiguator.Disambiguate(Cache);
				}
				else
				{
					if (propertiesChosen.Count() != 0 && segmentsParsed.Count > 0)
					{
						int i = 0;
						foreach (var segToDisambiguate in segmentsParsed)
						{
							var selectedSegmentToDisambiguate = segToDisambiguate as SegmentToShow;
							if (segToDisambiguate != null)
							{
								DisambiguateSegment(selectedSegmentToDisambiguate, propertiesChosen[i]);
								i++;
							}
						}
					}
				}
			}
			finally
			{
				EnableTextsAndSegments(true);
				Cursor.Current = Cursors.Default;
			}
		}

		private void EnableTextsAndSegments(bool value)
		{
			btnDisambiguate.Enabled = value;
			btnParse.Enabled = value;
			lbTexts.Enabled = value;
			lbSegments.Enabled = value;
		}
		private void OnBrowserClosed(object sender, FormClosedEventArgs e)
		{
			if (browser != null)
			{
				browser.DisambiguateInFLExClicked -= Browser_DisambiguateInFLExClicked;
				browser.FormClosed -= OnBrowserClosed;
				browser = null;
			}
		}

		private void DisambiguateSegment(SegmentToShow selectedSegmentToShow, string result)
		{
			if (!String.IsNullOrEmpty(result))
			{
				var guids = DisambiguateInFLExDB.GuidConverter.CreateListFromString(result);
				var disambiguator = new SegmentDisambiguation(selectedSegmentToShow.Segment, guids);
				disambiguator.Disambiguate(Cache);
			}
		}

		private string GetAnaForm(SegmentToShow selectedSegmentToShow)
		{
			var segment = selectedSegmentToShow.Segment;
			var ana = Extractor.ExtractTextSegmentAsANA(segment);
			ReportAnyBadGlossesFound();
			ReportAnyEmptySegments(ana, segment);
			return ana;
		}

		private string GetAnaForm(ListBox.SelectedObjectCollection selectedSegmentsToShow)
		{
			var sb = new StringBuilder();
			if (selectedSegmentsToShow.Count > 0)
			{
				foreach (var seg in selectedSegmentsToShow)
				{
					var segToShow = seg as SegmentToShow;
					if (segToShow != null)
					{
						var segment = segToShow.Segment;
						ProcessSegmentToAnaForm(sb, segment);
					}
				}

			}
			return sb.ToString();
		}

		private void ProcessSegmentToAnaForm(StringBuilder sb, ISegment segment)
		{
			var ana = Extractor.ExtractTextSegmentAsANA(segment);
			ReportAnyBadGlossesFound();
			ReportAnyEmptySegments(ana, segment);
			int iEnd = Math.Max(ana.Length - 1, 0);
			sb.Append(ana.Substring(0, iEnd)); // skip final extra nl, if any
											   // Now add period so PcPatr will treat it as an end of a sentence
			sb.Append("\\n .\n\n");
		}

		private string GetAnaForm(IText selectedTextToShow)
		{
			var sb = new StringBuilder();
			var contents = selectedTextToShow.ContentsOA;
			IList<IStPara> paragraphs = contents.ParagraphsOS;
			foreach (IStPara para in paragraphs)
			{
				var paraUse = para as IStTxtPara;
				if (paraUse != null)
				{
					foreach (var segment in paraUse.SegmentsOS)
					{
						ProcessSegmentToAnaForm(sb, segment);
					}
				}
			}
			return sb.ToString();
		}

		private void ReportAnyBadGlossesFound()
		{
			if (Extractor.BadGlosses.Count > 0)
			{
				StringBuilder sb = new StringBuilder();
				sb.Append(PcPatrFLExDll_Strings.ksGlossesWithSpace);
				foreach (var gloss in Extractor.BadGlosses)
				{
					sb.Append("\t");
					sb.Append(gloss);
					sb.Append("\n");
				}
				MessageBox.Show(sb.ToString());
				BadGlossesFound = true;
			}
		}

		private void ReportAnyEmptySegments(string ana, ISegment segment)
		{
			if (!ana.Contains("\\a"))
			{
				StringBuilder sb = new StringBuilder();
				sb.Append(PcPatrFLExDll_Strings.ksSegmentNumber);
				int segmentNumber = 0;
				foreach (var seg in lbSegments.Items)
				{
					segmentNumber++;
					var segToShow = seg as SegmentToShow;
					if (segToShow != null && segment.Equals(segToShow.Segment))
					{
						break;
					}
				}
				sb.Append(string.Format(PcPatrFLExDll_Strings.ksEmptySegment, segmentNumber));
				MessageBox.Show(sb.ToString());
				BadGlossesFound = true;
			}
		}
		private void Segments_SelectedIndexChanged(object sender, EventArgs e)
		{
			int lastOne = lbSegments.SelectedItems.Count - 1;
			var selectedSegmentToShow = (SegmentToShow)lbSegments.SelectedItems[lastOne];

			string sSelectedIndicies = FormatSelectedSegmentIndices();
			lbStatusSegments.Text = sSelectedIndicies + "/" + lbSegments.Items.Count;
			LastSegment = selectedSegmentToShow.Segment.Guid.ToString();
			var ana = GetAnaForm(selectedSegmentToShow);
			if (ana.Contains("\\a \n"))
			{
				btnParse.Enabled = false;
			}
			else
			{
				btnParse.Enabled = true;
			}
		}

		private string FormatSelectedSegmentIndices()
		{
			StringBuilder sb = new StringBuilder();
			int i = 0;
			foreach (var seg in lbSegments.SelectedItems)
			{
				var selectedSegment = seg as SegmentToShow;
				if (selectedSegment != null)
				{
					sb.Append(SegmentsInListBox.IndexOf(selectedSegment) + 1);
					if (++i < lbSegments.SelectedItems.Count)
					{
						sb.Append(",");
					}
				}
			}

			return sb.ToString();
		}

		private void lbSegments_DoubleClick(object sender, EventArgs e)
		{
			if (lbSegments.SelectedItem != null)
			{
				Segments_SelectedIndexChanged(sender, e);
				if (btnParse.Enabled)
					ParseSegments_Click(sender, e);
			}
		}
		private void Browse_Click(object sender, EventArgs e)
		{
			using (OpenFileDialog dlg = new OpenFileDialog())
			{
				dlg.Filter = string.Format(PcPatrFLExDll_Strings.ksFileFilterPrompt, "grm");
				if (dlg.ShowDialog() == DialogResult.OK)
				{
					GrammarFile = dlg.FileName;
					LastGrammarFile = GrammarFile;
					tbGrammarFile.Text = GrammarFile;
				}
			}
		}

		protected override void OnMove(EventArgs ea)
		{
			base.OnMove(ea);

			if (WindowState == FormWindowState.Normal)
				RectNormal = DesktopBounds;
		}
		protected override void OnResize(EventArgs ea)
		{
			base.OnResize(ea);

			if (WindowState == FormWindowState.Normal)
				RectNormal = DesktopBounds;
			AdjustSplitterLocation();
		}

		private void splitContainer1_SplitterMoved(object sender, SplitterEventArgs e)
		{
			lblSegments.Left = e.SplitX + 10;
			btnParse.Left = lblSegments.Right + 10;
		}

		private void ParseText_Click(object sender, EventArgs e)
		{
			Cursor.Current = Cursors.WaitCursor;
			Application.DoEvents();
			var selectedTextToShow = lbTexts.SelectedItem as IText;
			BadGlossesFound = false;
			Extractor.ResetExtractor();
			string ana = GetAnaForm(selectedTextToShow);
			if (!AllWordsAreParsed(ana))
				return;
			if (!BadGlossesFound)
			{
				TextParsed = selectedTextToShow;
				if (RunIndividually)
					ProcessIndividuallyAndShowResults(selectedTextToShow, out andResult);
				else
					ProcessANAFileAndShowResults(ana, out andResult);
				parsedAndResult = andResult;
				ProcessingText = true;
			}
			Cursor.Current = Cursors.Default;
		}

		private Boolean AllWordsAreParsed(string ana)
		{
			if (ana.Contains("\\a \n"))
			{
				int iA = ana.IndexOf("\\a \n");
				string sA = ana.Substring(iA);
				int iW = sA.IndexOf("\\w ");
				string sW = sA.Substring(iW);
				int iWEnd = sW.IndexOf("\n");
				string word = sW.Substring(3, iWEnd - 3);
				MessageBox.Show(string.Format(PcPatrFLExDll_Strings.ksSomeWordsNotParsed, word));
				return false;
			}
			if (ana.Contains(Extractor.MissingItemMessage))
			{
				int iA = ana.IndexOf(Extractor.MissingItemMessage);
				string sA = ana.Substring(iA);
				int iW = sA.IndexOf("\\w ");
				string sW = sA.Substring(iW);
				int iWEnd = sW.IndexOf("\n");
				string word = sW.Substring(3, iWEnd - 3);
				MessageBox.Show(string.Format(PcPatrFLExDll_Strings.ksInvalidParse, word));
				return false;
			}
			return true;
		}

		private bool ProcessANAFileAndShowResults(string ana, out string andResult)
		{
			string anaFile = Path.Combine(Path.GetTempPath(), "Invoker.ana");
			File.WriteAllText(anaFile, ana);
			var invoker = new PCPatrInvoker(GrammarFile, anaFile, LastRootGlossSelection, ShowFailures);
			invoker.MaxAmbiguities = MaxAmbiguities.ToString();
			invoker.TimeLimit = TimeLimit.ToString();
			invoker.Invoke();
			andResult = invoker.AndFile;
			if (File.Exists(andResult) && invoker.InvocationSucceeded)
			{
				browser = ShowPcPatrBrowser(andResult);
				return true;
			}
			else
			{
				ReportFailure(andResult);
				return false;
			}
		}

		private static void ReportFailure(string andResult)
		{
			string message;
			if (File.Exists(andResult))
			{
				message = PcPatrFLExDll_Strings.ksPcPatrProcessingFailed;
			}
			else
			{
				message = PcPatrFLExDll_Strings.ksPcPatrGrammarError;
			}
			MessageBox.Show(message + "",
			PcPatrFLExDll_Strings.ksGrammarError, MessageBoxButtons.OK, MessageBoxIcon.Error);
			string logFile = Path.ChangeExtension(andResult, ".log");
			if (!File.Exists(logFile))
				return;
			string errorsAndWarnings = ExtractErrorsAndWarningsFromLog(logFile);
			string errorsFile = Path.Combine(Path.GetDirectoryName(logFile), "InvokerErrors.log");
			File.WriteAllText(errorsFile, errorsAndWarnings, new UTF8Encoding(false));
			Process.Start(errorsFile);
			return;
		}

		private static string ExtractErrorsAndWarningsFromLog(string logFile)
		{
			StringBuilder sb = new StringBuilder();
			using (var reader = new StreamReader(logFile, Encoding.UTF8))
			{
				string line;
				bool copyGrammarFileUsed = true;
				bool copyNext = false;
				while ((line = reader.ReadLine()) != null)
				{
					if (copyGrammarFileUsed)
					{  // the first line contains location of grammar file
						sb.Append(line);
						sb.Append("\n\n");
						copyGrammarFileUsed = false;
					}
					if (line.Contains("WARNING") || line.Contains("ERROR"))
					{
						sb.Append(line);
						sb.Append('\n');
						copyNext = true;
					}
					else if (copyNext)
					{
						sb.Append(line);
						sb.Append("\n\n");
						copyNext = false;
					}
				}
			}
			return sb.ToString();
		}

		private bool ProcessIndividuallyAndShowResults(IText selectedTextToShow, out string andResult)
		{
			var sb = new StringBuilder();
			var sbAND = new StringBuilder();
			var contents = selectedTextToShow.ContentsOA;
			IList<IStPara> paragraphs = contents.ParagraphsOS;
			string andFile = "";
			string statusMessage = lbStatusSegments.Text;
			int i = 1;
			foreach (IStPara para in paragraphs)
			{
				var paraUse = para as IStTxtPara;
				if (paraUse != null)
				{
					foreach (var segment in paraUse.SegmentsOS)
					{
						// update status bar
						lbStatusSegments.Text = string.Format(PcPatrFLExDll_Strings.ksProcessingSegment, i++, lbSegments.Items.Count);
						sb.Clear();
						ProcessSegmentToAnaForm(sb, segment);
						if (BadGlossesFound)
						{
							continue;
						}
						string anaFile = Path.Combine(Path.GetTempPath(), "Invoker.ana");
						File.WriteAllText(anaFile, sb.ToString());
						var invoker = new PCPatrInvoker(GrammarFile, anaFile, LastRootGlossSelection, ShowFailures);
						invoker.MaxAmbiguities = MaxAmbiguities.ToString();
						invoker.TimeLimit = TimeLimit.ToString();
						invoker.Invoke();
						andFile = andResult = invoker.AndFile;
						if (File.Exists(andResult) && invoker.InvocationSucceeded)
						{
							try
							{
								string result = File.ReadAllText(andResult);
								if (i > 2)
								{
									// skip the "\id Grammar file used" line
									int iFirstLineToUse = result.IndexOf("\\a ");
									result = result.Substring(iFirstLineToUse);
									// replace id
									result = result.Replace("\"s1_", "\"s" + (i - 1) + "_");
								}
								sbAND.Append(result);
							}
							catch (IOException e)
							{
								MessageBox.Show(string.Format(PcPatrFLExDll_Strings.ksReadFailed, (i - 1), e.Message));
							}
						}
						else
						{
							ReportFailure(andResult);
							return false;
						}
					}
				}
			}
			andResult = andFile;
			File.WriteAllText(andResult, sbAND.ToString());
			lbStatusSegments.Text = statusMessage;
			if (File.Exists(andResult))
			{
				browser = ShowPcPatrBrowser(andResult);
				return true;
			}
			else
			{
				ReportFailure(andResult);
				return false;
			}
		}

		private void btnHelp_Click(object sender, EventArgs e)
		{
			Button btnSender = (Button)sender;
			Point ptLowerLeft = new Point(0, btnSender.Height);
			ptLowerLeft = btnSender.PointToScreen(ptLowerLeft);
			helpContextMenu.Show(ptLowerLeft);
		}

		void UserDoc_Click(object sender, EventArgs e)
		{
			ToolStripItem menuItem = (ToolStripItem)sender;
			if (menuItem.Name == UserDocumentation)
			{
				Process.Start(Path.Combine(helpsPath, "Language Explorer", "Utilities", "PcPatrFLExUserDocumentation.pdf"));
			}
		}

		void FLExCats_Click(object sender, EventArgs e)
		{
			ToolStripItem menuItem = (ToolStripItem)sender;
			if (menuItem.Name == FLExCategories)
			{
				Process.Start(Path.Combine(helpsPath, "Language Explorer", "Utilities", "FLExCategories.htm"));
			}
		}
		private static string GetAppBaseDir()
		{
			string basedir;
			string rootdir;
			int indexOfBinInPath;
			FLExFormUtilities.DetermineIndexOfBinInExecutablesPath(out rootdir, out indexOfBinInPath);
			if (indexOfBinInPath >= 0)
				basedir = rootdir.Substring(0, indexOfBinInPath);
			else
				basedir = rootdir;
			return basedir;
		}

		void PCPATRDoc_Click(object sender, EventArgs e)
		{
			ToolStripItem menuItem = (ToolStripItem)sender;
			if (menuItem.Name == PCPATRReferenceManual)
			{
				Process.Start(Path.Combine(helpsPath, "Language Explorer", "Utilities", "pcpatr.html"));

			}
		}

		private void rbOff_CheckedChanged(object sender, EventArgs e)
		{
			LastRootGlossSelection = m_strOff;
		}

		private void rbLeftmost_CheckedChanged(object sender, EventArgs e)
		{
			LastRootGlossSelection = m_strLeftmost;
		}

		private void rbRightmost_CheckedChanged(object sender, EventArgs e)
		{
			LastRootGlossSelection = m_strRightmost;
		}

		private void rbAll_CheckedChanged(object sender, EventArgs e)
		{
			LastRootGlossSelection = m_strAll;
		}

		private void lblTexts_Click(object sender, EventArgs e)
		{
			Cursor.Current = Cursors.WaitCursor;
			Application.DoEvents();
			var selectedTextToShow = lbTexts.SelectedItem as IText;
			BadGlossesFound = false;
			string ana = GetAnaForm(selectedTextToShow);
			if (!AllWordsAreParsed(ana))
				return;
			if (!BadGlossesFound)
			{
				string anaFile = Path.Combine(Path.GetTempPath(), "Invoker.ana");
				File.WriteAllText(anaFile, ana);
			}
			Cursor.Current = Cursors.Default;
		}

		private void btnRefresh_Click(object sender, EventArgs e)
		{
			Cursor.Current = Cursors.WaitCursor;
			Application.DoEvents();
			RetrievedLastText = LastText;
			FillTextsListBox();
			Cursor.Current = Cursors.Default;
		}

		private void btnAdvanced_Click(object sender, EventArgs e)
		{
			using (var dialog = new AdvancedForm())
			{
				dialog.initialize(MaxAmbiguities, TimeLimit, RunIndividually);
				dialog.ShowDialog();
				if (dialog.OkPressed)
				{
					MaxAmbiguities = dialog.MaxAmbigs;
					TimeLimit = dialog.TimeLimit;
					RunIndividually = dialog.RunIndividually;
					//ShowFailures = dialog.ShowFailures;
				}
			}
		}
		private void rbShowFailuresOff_CheckedChanged(object sender, EventArgs e)
		{
			UpdateShowFailuresValue(sender);
		}

		private void rbShowFailuresPhraseStructureRules_CheckedChanged(object sender, EventArgs e)
		{
			UpdateShowFailuresValue(sender);

		}

		private void rbShowFailuresOn_CheckedChanged(object sender, EventArgs e)
		{
			UpdateShowFailuresValue(sender);

		}
		private void UpdateShowFailuresValue(object sender)
		{
			RadioButton rb = sender as RadioButton;
			if (rb != null)
			{
				if (rbShowFailuresOff.Checked)
				{
					ShowFailures = ShowFailures.Off;
					TurnOffShowFailuresWarningColors(activeFlashingButton);
					flashTimer.Stop();
				}
				else if (rbShowFailuresPhraseStructureRules.Checked)
				{
					ShowFailures = ShowFailures.PSROnly;
					FlashShowFailuresButton(rbShowFailuresPhraseStructureRules);
					TurnOffShowFailuresWarningColors(rbShowFailuresOn);
				}
				else
				{
					ShowFailures = ShowFailures.On;
					FlashShowFailuresButton(rbShowFailuresOn);
					TurnOffShowFailuresWarningColors(rbShowFailuresPhraseStructureRules);
				}
			}
		}
		private void FlashShowFailuresButton(RadioButton rb)
		{
			activeFlashingButton = rb;
			isHighlightState = true;
			SetShowFailuresWarningColors();
			flashTimer.Start();
		}
		private void UpdateShowFailuresChecked()
		{
			if (ShowFailures == ShowFailures.Off)
				rbShowFailuresOff.Checked = true;
			else if (ShowFailures == ShowFailures.PSROnly)
				rbShowFailuresPhraseStructureRules.Checked = true;
			else
				rbShowFailuresOn.Checked = true;
		}
		// following for making the ShowFailures debug options flash or blink
		// to help a user from invoking parsing options that might take a long time
		private void SetupFlashingTimer()
		{
			flashTimer = new Timer();
			flashTimer.Interval = 500; // Toggle display every 500ms
			flashTimer.Tick += FlashTimer_Tick;
		}

		private void FlashTimer_Tick(object sender, EventArgs e)
		{
			if (activeFlashingButton != null && activeFlashingButton.Checked)
			{
				isHighlightState = !isHighlightState;
				SetShowFailuresWarningColors();
			}
		}
		private void SetShowFailuresWarningColors()
		{
			if (activeFlashingButton != null)
			{
				activeFlashingButton.ForeColor = isHighlightState ? Color.Yellow : rbOff.ForeColor;
				activeFlashingButton.BackColor = isHighlightState ? Color.Red : rbOff.BackColor;
			}
		}
		private void TurnOffShowFailuresWarningColors(RadioButton rb)
		{
			if (rb != null)
			{
				rb.ForeColor = rbOff.ForeColor;
				rb.BackColor = rbOff.BackColor;
			}
		}
	}

}
