// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System;
using System.Globalization;
using System.IO;
using NUnit.Framework;
using SIL.FieldWorks.Common.RootSites;
using SIL.FieldWorks.Common.ViewsInterfaces;
using SIL.LCModel;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Core.WritingSystems;

namespace SIL.FieldWorks.IText
{
	/// <summary>
	/// The text of the interlinear Media line, read through a string collector, for segments
	/// whose recording is present, missing, or never specified.
	/// </summary>
	[TestFixture]
	public class InterlinVcMediaLineTests : MemoryOnlyBackendProviderRestoredForEachTestTestBase
	{
		private const string SpeakerName = "Speaker Two";
		private const string RecordingFileName = "MediaSplitTest.wav";

		private LCModel.IText m_text;
		private ISegment m_segment;

		public override void TestSetup()
		{
			base.TestSetup();

			Cache.LanguageProject.PeopleOA = Cache.ServiceLocator.GetInstance<ICmPossibilityListFactory>().Create();
			var speaker = Cache.ServiceLocator.GetInstance<ICmPersonFactory>().Create();
			Cache.LanguageProject.PeopleOA.PossibilitiesOS.Add(speaker);
			speaker.Name.set_String(Cache.DefaultAnalWs, SpeakerName);

			m_text = Cache.ServiceLocator.GetInstance<ITextFactory>().Create();
			m_text.ContentsOA = Cache.ServiceLocator.GetInstance<IStTextFactory>().Create();
			m_text.MediaFilesOA = Cache.ServiceLocator.GetInstance<ICmMediaContainerFactory>().Create();
			var para = Cache.ServiceLocator.GetInstance<IStTxtParaFactory>().Create();
			m_text.ContentsOA.ParagraphsOS.Add(para);
			para.Contents = TsStringUtils.MakeString("Ee ff gg hh.", Cache.DefaultVernWs);

			m_segment = para.SegmentsOS[0];
			m_segment.SpeakerRA = speaker;
		}

		[Test]
		public void AddMedia_RecordingNotFound_ShowsSpeakerAndTimes()
		{
			LinkMissingRecording("1000", "2500");

			string mediaLine = DrawMediaLine();

			Assert.That(mediaLine, Does.Contain(ITextStrings.ksMediaNotFound));
			Assert.That(mediaLine, Does.Contain(RecordingFileName));
			Assert.That(mediaLine, Does.Contain(SpeakerName), "the speaker shows although the recording is missing");
			Assert.That(mediaLine, Does.Contain("1.00"), "the begin time shows although the recording is missing");
			Assert.That(mediaLine, Does.Contain("2.50"), "the end time shows although the recording is missing");
		}

		[Test]
		public void AddMedia_RecordingNotFound_OmitsPlaybackButton()
		{
			LinkMissingRecording("1000", "2500");

			int pictureCount;
			DrawMediaLine(out pictureCount);

			Assert.That(pictureCount, Is.EqualTo(0), "a missing recording has nothing to play");
		}

		[Test]
		public void AddMedia_RecordingExists_ShowsPlaybackButtonAndNoNotFoundMessage()
		{
			WithExistingRecording("1000", "2500", () =>
			{
				int pictureCount;
				string mediaLine = DrawMediaLine(out pictureCount);

				Assert.That(pictureCount, Is.EqualTo(1), "an existing recording has a playback button");
				Assert.That(mediaLine, Does.Not.Contain(ITextStrings.ksMediaNotFound));
				Assert.That(mediaLine, Does.Contain(SpeakerName));
				Assert.That(mediaLine, Does.Contain("1.00"));
			});
		}

		[TestCase("1000", null)]
		[TestCase(null, "2500")]
		[TestCase("1000", "end of phrase")]
		public void AddMedia_RecordingExistsWithTimeThatCannotBeRead_OmitsPlaybackButton(
			string beginTimeOffset, string endTimeOffset)
		{
			WithExistingRecording(beginTimeOffset, endTimeOffset, () =>
			{
				int pictureCount;
				string mediaLine = DrawMediaLine(out pictureCount);

				Assert.That(pictureCount, Is.EqualTo(0), "a clip without both ends cannot be played");
				Assert.That(mediaLine, Does.Not.Contain(ITextStrings.ksMediaNotFound));
				Assert.That(mediaLine, Does.Contain(SpeakerName));
				Assert.That(mediaLine, Does.Contain(RecordingFileName));
			});
		}

		[Test]
		public void AddMedia_NoRecordingSpeakerOrTimes_ShowsOnlyNoMediaMessage()
		{
			m_segment.SpeakerRA = null;

			string mediaLine = DrawMediaLine();

			Assert.That(mediaLine, Does.Contain(ITextStrings.ksNoMedia));
			Assert.That(mediaLine, Does.Not.Contain(ITextStrings.ksBeginTimeOffset),
				"with nothing else to show, the line holds only the No Media message");
		}

		[Test]
		public void AddMedia_NoRecordingSpecified_ShowsNoMediaWithSpeakerAndTimes()
		{
			m_segment.BeginTimeOffset = "1000";
			m_segment.EndTimeOffset = "2500";

			int pictureCount;
			string mediaLine = DrawMediaLine(out pictureCount);

			Assert.That(mediaLine, Does.Contain(ITextStrings.ksNoMedia));
			Assert.That(mediaLine, Does.Contain(SpeakerName), "the speaker shows although no recording is specified");
			Assert.That(mediaLine, Does.Contain("1.00"));
			Assert.That(mediaLine, Does.Contain("2.50"));
			Assert.That(mediaLine, Does.Not.Contain(ITextStrings.ksFile), "there is no file name to show");
			Assert.That(pictureCount, Is.EqualTo(0));
		}

		[Test]
		public void AddMedia_RecordingAtWebAddress_ShowsNoMediaWithSpeaker()
		{
			var recording = Cache.ServiceLocator.GetInstance<ICmMediaURIFactory>().Create();
			m_text.MediaFilesOA.MediaURIsOC.Add(recording);
			recording.MediaURI = "https://example.org/recordings/" + RecordingFileName;
			m_segment.MediaURIRA = recording;

			string mediaLine = DrawMediaLine();

			Assert.That(mediaLine, Does.Contain(ITextStrings.ksNoMedia));
			Assert.That(mediaLine, Does.Contain(SpeakerName));
		}

		[Test]
		public void AddMedia_RecordingNotFoundWithTimesThatAreNotNumbers_ShowsTimesAsGiven()
		{
			LinkMissingRecording("Timeslot 1", null);

			string mediaLine = null;
			Assert.That(() => mediaLine = DrawMediaLine(), Throws.Nothing);

			Assert.That(mediaLine, Does.Contain("Timeslot 1"));
			Assert.That(mediaLine, Does.Contain(SpeakerName));
		}

		[Test]
		public void AddMedia_RecordingNotFoundWithTimesNoDurationCanHold_ShowsTimesAsGiven()
		{
			string notANumber = CultureInfo.InvariantCulture.NumberFormat.NaNSymbol;
			LinkMissingRecording(notANumber, "1E+300");

			string mediaLine = null;
			Assert.That(() => mediaLine = DrawMediaLine(), Throws.Nothing);

			Assert.That(mediaLine, Does.Contain(notANumber));
			Assert.That(mediaLine, Does.Contain("1E+300"));
			Assert.That(mediaLine, Does.Contain(SpeakerName));
		}

		[TestCase("2500", true)]
		[TestCase("922337203685476", true)]
		[TestCase("922337203685477", false)]
		[TestCase("1E+300", false)]
		[TestCase("Timeslot 1", false)]
		[TestCase("", false)]
		[TestCase(null, false)]
		public void TryGetTimeOffset_ReadsOnlyTimesADurationCanHold(string msString, bool expected)
		{
			TimeSpan offset;
			Assert.That(InterlinVc.TryGetTimeOffset(msString, out offset), Is.EqualTo(expected));
		}

		[Test]
		public void TryGetTimeOffset_NotANumberOrInfinity_ReturnsFalse()
		{
			var numberFormat = CultureInfo.InvariantCulture.NumberFormat;
			TimeSpan offset;
			Assert.That(InterlinVc.TryGetTimeOffset(numberFormat.NaNSymbol, out offset), Is.False);
			Assert.That(InterlinVc.TryGetTimeOffset(numberFormat.PositiveInfinitySymbol, out offset), Is.False);
			Assert.That(InterlinVc.TryGetTimeOffset(numberFormat.NegativeInfinitySymbol, out offset), Is.False);
		}

		[Test]
		public void TryGetTimeOffset_Milliseconds_ReturnsTheDuration()
		{
			TimeSpan offset;
			Assert.That(InterlinVc.TryGetTimeOffset("2500", out offset), Is.True);
			Assert.That(offset, Is.EqualTo(TimeSpan.FromMilliseconds(2500)));
		}

		[Test]
		[SetCulture("de-DE")]
		public void TryGetTimeOffset_DecimalPointUnderGermanSettings_ReadsMilliseconds()
		{
			TimeSpan offset;
			Assert.That(InterlinVc.TryGetTimeOffset("1000.5", out offset), Is.True);
			Assert.That(offset, Is.EqualTo(TimeSpan.FromMilliseconds(1000.5)),
				"a period is the decimal point, not a thousands separator");
		}

		[TestCase(true, false)]
		[TestCase(false, true)]
		public void AddMedia_RecordingNotFoundLineAndSegmentInOppositeDirections_ShowsEveryPieceInReverseOrder(
			bool segmentRightToLeft, bool lineRightToLeft)
		{
			int wsRightToLeft = AddRightToLeftWs();
			if (segmentRightToLeft)
				SetSegmentWs(wsRightToLeft);
			LinkMissingRecording("1000", "2500");

			int pictureCount = -1;
			string mediaLine = null;
			int lineWs = lineRightToLeft ? wsRightToLeft : Cache.DefaultAnalWs;
			Assert.That(() => mediaLine = DrawMediaLine(lineWs, out pictureCount), Throws.Nothing);

			Assert.That(mediaLine, Does.Contain(ITextStrings.ksMediaNotFound));
			Assert.That(mediaLine, Does.Contain("1.00"));
			Assert.That(mediaLine, Does.Contain("2.50"));
			Assert.That(mediaLine, Does.Contain(SpeakerName));
			Assert.That(mediaLine, Does.Contain(RecordingFileName));
			Assert.That(pictureCount, Is.EqualTo(0));
			// In reverse order the speaker is added first, then the end and begin times, then the
			// message that leads the line.
			int speakerIndex = mediaLine.IndexOf(SpeakerName, StringComparison.Ordinal);
			int endTimeIndex = mediaLine.IndexOf("2.50", StringComparison.Ordinal);
			int beginTimeIndex = mediaLine.IndexOf("1.00", StringComparison.Ordinal);
			int messageIndex = mediaLine.IndexOf(ITextStrings.ksMediaNotFound, StringComparison.Ordinal);
			Assert.That(endTimeIndex, Is.GreaterThan(speakerIndex));
			Assert.That(beginTimeIndex, Is.GreaterThan(endTimeIndex));
			Assert.That(messageIndex, Is.GreaterThan(beginTimeIndex));
		}

		private string DrawMediaLine()
		{
			int pictureCount;
			return DrawMediaLine(out pictureCount);
		}

		private string DrawMediaLine(out int pictureCount)
		{
			return DrawMediaLine(Cache.DefaultAnalWs, out pictureCount);
		}

		/// <summary>
		/// Builds the Media line for the test segment, with the Media line shown in
		/// <paramref name="lineWs"/>, and returns its text and how many pictures it holds.
		/// </summary>
		private string DrawMediaLine(int lineWs, out int pictureCount)
		{
			var choices = new InterlinLineChoices(Cache.LanguageProject, Cache.DefaultVernWs, Cache.DefaultAnalWs);
			choices.Add(InterlinLineChoices.kflidMedia, lineWs);
			int mediaLineIndex = -1;
			for (int i = 0; i < choices.EnabledCount; i++)
			{
				if (choices.EnabledLineSpecs[i].Flid == InterlinLineChoices.kflidMedia)
				{
					mediaLineIndex = i;
					break;
				}
			}
			Assert.That(mediaLineIndex, Is.GreaterThanOrEqualTo(0), "the Media line is enabled");

			using (var vc = new MediaLineVc(Cache))
			{
				vc.LineChoices = choices;
				var collector = new PictureCountingCollectorEnv(Cache.MainCacheAccessor, m_segment.Hvo);
				vc.DrawMediaLine(collector, m_segment.Hvo, mediaLineIndex);
				pictureCount = collector.PictureCount;
				return collector.Result.Text ?? string.Empty;
			}
		}

		private int AddRightToLeftWs()
		{
			CoreWritingSystemDefinition arabic;
			Cache.ServiceLocator.WritingSystemManager.GetOrSet("ar", out arabic);
			arabic.RightToLeftScript = true;
			return arabic.Handle;
		}

		/// <summary>
		/// Rewrites the test segment's paragraph in <paramref name="ws"/>, keeping its speaker.
		/// </summary>
		private void SetSegmentWs(int ws)
		{
			var speaker = m_segment.SpeakerRA;
			var para = (IStTxtPara)m_segment.Owner;
			para.Contents = TsStringUtils.MakeString("Ee ff gg hh.", ws);
			m_segment = para.SegmentsOS[0];
			m_segment.SpeakerRA = speaker;
		}

		/// <summary>
		/// Points the test segment at a recording in a folder that does not exist.
		/// </summary>
		private void LinkMissingRecording(string beginTimeOffset, string endTimeOffset)
		{
			string missingPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), RecordingFileName);
			LinkRecording(missingPath, beginTimeOffset, endTimeOffset);
		}

		/// <summary>
		/// Points the test segment at an empty recording file that exists for the length of
		/// <paramref name="test"/>.
		/// </summary>
		private void WithExistingRecording(string beginTimeOffset, string endTimeOffset, Action test)
		{
			string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(folder);
			try
			{
				string recordingPath = Path.Combine(folder, RecordingFileName);
				File.WriteAllBytes(recordingPath, new byte[0]);
				LinkRecording(recordingPath, beginTimeOffset, endTimeOffset);
				test();
			}
			finally
			{
				Directory.Delete(folder, true);
			}
		}

		private void LinkRecording(string recordingPath, string beginTimeOffset, string endTimeOffset)
		{
			var recording = Cache.ServiceLocator.GetInstance<ICmMediaURIFactory>().Create();
			m_text.MediaFilesOA.MediaURIsOC.Add(recording);
			recording.MediaURI = new Uri(recordingPath).AbsoluteUri;
			m_segment.MediaURIRA = recording;
			m_segment.BeginTimeOffset = beginTimeOffset;
			m_segment.EndTimeOffset = endTimeOffset;
		}

		/// <summary>
		/// Collects the text of a view and counts the pictures added to it.
		/// </summary>
		private sealed class PictureCountingCollectorEnv : TsStringCollectorEnv
		{
			public PictureCountingCollectorEnv(ISilDataAccess sda, int hvoRoot) : base(null, sda, hvoRoot)
			{
			}

			public int PictureCount { get; private set; }

			public override void AddPicture(IPicture pict, int tag, int dxmpWidth, int dympHeight)
			{
				PictureCount++;
				base.AddPicture(pict, tag, dxmpWidth, dympHeight);
			}
		}

		/// <summary>
		/// Exposes the Media line of <see cref="InterlinVc"/> to the tests.
		/// </summary>
		private sealed class MediaLineVc : InterlinVc
		{
			public MediaLineVc(LcmCache cache) : base(cache)
			{
			}

			public void DrawMediaLine(IVwEnv vwenv, int hvoSeg, int lineChoiceIndex)
			{
				AddMedia(vwenv, hvoSeg, lineChoiceIndex);
			}
		}
	}
}
