// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System.Collections.Generic;
using System.Linq;
using Moq;
using NUnit.Framework;
using SIL.FieldWorks.Common.RootSites;
using SIL.FieldWorks.Common.ViewsInterfaces;
using SIL.LCModel;
using SIL.LCModel.Core.Text;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Infrastructure;
using XCore;

namespace SIL.FieldWorks.IText
{
	/// <summary>
	/// Tests Approve All with and without a word selected. The cursor is on no word when the
	/// user has clicked a translation or note line (LT-22812).
	/// </summary>
	[TestFixture]
	public class InterlinDocForAnalysisApproveAllTests : MemoryOnlyBackendProviderTestBase
	{
		private IStText m_stText;
		private ApproveAllInterlinDoc m_doc;
		private List<AnalysisOccurrence> m_words;
		private MockUndoRedoText m_undoRedoText;

		[SetUp]
		public override void TestSetup()
		{
			base.TestSetup();
			NonUndoableUnitOfWorkHelper.Do(Cache.ActionHandlerAccessor, () =>
			{
				m_stText = Cache.ServiceLocator.GetInstance<IStTextFactory>().Create();
				Cache.ServiceLocator.GetInstance<ITextFactory>().Create().ContentsOA = m_stText;
				m_stText.AddNewTextPara(null).Contents =
					TsStringUtils.MakeString("xxxa xxxb.", Cache.DefaultVernWs);
				m_stText.AddNewTextPara(null).Contents =
					TsStringUtils.MakeString("xxxc xxxa.", Cache.DefaultVernWs);
				InterlinMaster.LoadParagraphAnnotationsAndGenerateEntryGuessesIfNeeded(m_stText, false);
			});
			m_words = new SegmentServices.StTextAnnotationNavigator(m_stText)
				.GetAnalysisOccurrencesAdvancingInStText().Where(o => o.HasWordform).ToList();
			m_undoRedoText = new MockUndoRedoText("Undo", "Redo");
			m_doc = new ApproveAllInterlinDoc(m_stText)
			{
				MockedRootBox = new Mock<IVwRootBox>().Object
			};
		}

		[TearDown]
		public override void TestTearDown()
		{
			SelectionHelper.s_mockedSelectionHelper = null;
			m_doc.Dispose();
			while (Cache.ActionHandlerAccessor.CanUndo())
				Cache.ActionHandlerAccessor.Undo();
			// The cache outlives the test, so the next one must not see these analyses.
			NonUndoableUnitOfWorkHelper.Do(Cache.ActionHandlerAccessor, () =>
			{
				m_stText.Owner.Delete();
				foreach (var wordform in Cache.ServiceLocator.GetInstance<IWfiWordformRepository>().AllInstances().ToList())
					wordform.Delete();
			});
			base.TestTearDown();
		}

		[Test]
		public void OnDisplayApproveAll_NoWordSelected_VisibleAndEnabled()
		{
			var display = new UIItemDisplayProperties(null, "Approve All", false, null, false);

			// SUT
			var handled = m_doc.OnDisplayApproveAll(null, ref display);

			Assert.That(m_doc.IsFocusBoxInstalled, Is.False, "the test needs no word selected");
			Assert.That(handled, Is.True);
			Assert.That(display.Visible, Is.True);
			Assert.That(display.Enabled, Is.True);
		}

		[Test]
		public void OnDisplayApproveAll_TextDeleted_VisibleButDisabled()
		{
			var text = m_stText;
			UndoableUnitOfWorkHelper.Do("Undo", "Redo", Cache.ActionHandlerAccessor,
				() => text.Owner.Delete());
			var display = new UIItemDisplayProperties(null, "Approve All", true, null, false);

			// SUT
			m_doc.OnDisplayApproveAll(null, ref display);

			Assert.That(display.Visible, Is.True);
			Assert.That(display.Enabled, Is.False);
		}

		[Test]
		public void ApproveAll_NoWordEverSelected_ApprovesEverySuggestionInOneUndoStep()
		{
			var glosses = SuggestGlosses("xxxa", "xxxb", "xxxc");
			var undoSteps = Cache.ActionHandlerAccessor.UndoableSequenceCount;

			// SUT
			m_doc.ApproveAllSuggestedAnalyses(m_undoRedoText);

			Assert.That(m_words.Select(w => w.Analysis),
				Is.EqualTo(new[] { glosses[0], glosses[1], glosses[2], glosses[0] }));
			Assert.That(Cache.ActionHandlerAccessor.UndoableSequenceCount, Is.EqualTo(undoSteps + 1));
			Assert.That(m_doc.IsFocusBoxInstalled, Is.False);
			Assert.That(m_doc.SelectedOccurrence, Is.Null);
			Assert.That(m_doc.FocusBox.SelectedOccurrence, Is.Null,
				"a word the user did not select must not become the bookmark");
		}

		[Test]
		public void ApproveAll_WordSelectedThenLeft_ApprovesWordsBeforeAndAfterIt()
		{
			var glosses = SuggestGlosses("xxxa", "xxxb", "xxxc");
			m_doc.SelectWord(m_words[2]);
			m_doc.TryHideFocusBoxAndUninstall();

			// SUT
			m_doc.ApproveAllSuggestedAnalyses(m_undoRedoText);

			Assert.That(m_words.Select(w => w.Analysis),
				Is.EqualTo(new[] { glosses[0], glosses[1], glosses[2], glosses[0] }));
			Assert.That(m_doc.IsFocusBoxInstalled, Is.False);
			Assert.That(m_doc.FocusBox.SelectedOccurrence, Is.EqualTo(m_words[2]),
				"the bookmark stays on the last word the user selected");
		}

		[Test]
		public void ApproveAll_WordSelected_ApprovesEverySuggestionAndStaysOnTheWord()
		{
			var glosses = SuggestGlosses("xxxa", "xxxb", "xxxc");
			var undoSteps = Cache.ActionHandlerAccessor.UndoableSequenceCount;
			m_doc.SelectWord(m_words[1]);

			// SUT
			m_doc.ApproveAllSuggestedAnalyses(m_undoRedoText);

			Assert.That(m_words.Select(w => w.Analysis),
				Is.EqualTo(new[] { glosses[0], glosses[1], glosses[2], glosses[0] }));
			Assert.That(Cache.ActionHandlerAccessor.UndoableSequenceCount, Is.EqualTo(undoSteps + 1));
			Assert.That(m_doc.IsFocusBoxInstalled, Is.True);
			Assert.That(m_doc.SelectedOccurrence, Is.EqualTo(m_words[1]));
			Assert.That(m_doc.FocusBox.SelectedOccurrence, Is.EqualTo(m_words[1]));
		}

		[Test]
		public void ApproveAll_NoWordSelected_RestoresTheSelection()
		{
			SuggestGlosses("xxxa");
			var selection = new Mock<SelectionHelper>();
			SelectionHelper.s_mockedSelectionHelper = selection.Object;

			// SUT
			m_doc.ApproveAllSuggestedAnalyses(m_undoRedoText);

			selection.Verify(s => s.SetSelection(true, true), Times.Once);
		}

		[Test]
		public void ApproveAll_NoWordSelectedAndNothingSuggested_ChangesNothing()
		{
			var before = m_words.Select(w => w.Analysis).ToList();
			var undoSteps = Cache.ActionHandlerAccessor.UndoableSequenceCount;

			// SUT
			m_doc.ApproveAllSuggestedAnalyses(m_undoRedoText);

			Assert.That(m_words.Select(w => w.Analysis), Is.EqualTo(before));
			Assert.That(Cache.ActionHandlerAccessor.UndoableSequenceCount, Is.EqualTo(undoSteps));
		}

		/// <summary>
		/// Gives each word form a glossed analysis the user has approved, which the text then
		/// suggests wherever the word occurs.
		/// </summary>
		private IList<IWfiGloss> SuggestGlosses(params string[] forms)
		{
			var glosses = new List<IWfiGloss>();
			NonUndoableUnitOfWorkHelper.Do(Cache.ActionHandlerAccessor, () =>
			{
				foreach (var form in forms)
				{
					var wordform = m_words.First(w => w.BaselineText.Text == form).Analysis.Wordform;
					var gloss = WordAnalysisOrGlossServices.CreateNewAnalysisTreeGloss(wordform).Gloss;
					gloss.Form.SetAnalysisDefaultWritingSystem("gloss of " + form);
					Cache.LangProject.DefaultUserAgent.SetEvaluation(gloss.Analysis, Opinions.approves);
					glosses.Add(gloss);
				}
			});
			m_doc.UpdateGuessData();
			return glosses;
		}

		/// <summary>
		/// An interlinear text with a real Sandbox and the view constructor that tracks the
		/// selected word.
		/// </summary>
		private sealed class ApproveAllInterlinDoc : SandboxHostingInterlinDoc
		{
			internal ApproveAllInterlinDoc(IStText text) : base(text)
			{
				InterlinVc = new InterlinDocForAnalysisVc(Cache) { LineChoices = LineChoices };
				RootStText = text;
			}

			internal void SelectWord(AnalysisOccurrence word)
			{
				SelectOccurrence(word);
				SelectedOccurrence = word;
			}
		}
	}
}
