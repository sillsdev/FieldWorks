// Copyright (c) 2019 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using NUnit.Framework;
using PtxUtils;
using SIL.DisambiguateInFLExDB;
using SIL.FieldWorks.Common.FwUtils;
using SIL.FieldWorks.WordWorks.Parser;
using SIL.LCModel;
using SIL.ToneParsFLEx;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web;

namespace SIL.DisambiguateInFLExDBTests
{
	[TestFixture]
	class ToneParsInvokerTests : DisambiguateTests
	{
		string AnaExpectedString { get; set; }
		string AntExpectedString { get; set; }
		string LexExpectedString { get; set; }
		string ParserFilerXMLString { get; set; }
		string ToneParsBatchExpectedString { get; set; }
		string ToneParsCmdExpectedString { get; set; }
		string Word1ExpectedString { get; set; }
		string Word2ExpectedString { get; set; }
		string Word3ExpectedString { get; set; }
		string Word24ExpectedString { get; set; }
		ToneParsInvoker invoker { get; set; }
		const string kADCtlFile = "KuniToneParsTestadctl.txt";
		const string kGrammarFile = "KuniToneParsTestgram.txt";
		const string kLexiconFile = "KuniToneParsTestlex.txt";
		const string kLexiconTPFile = "KuniToneParsTestTPlex.txt";
		const string kTPSegFile = "KVGTP.seg";
		const string kTPIntxFile = "KVGintx.ctl";
		const string kTestFile = "KuniToneParsTest.fwdata";
		const string kTestFileB4 = "KuniToneParsTestB4.fwdata";

		[SetUp]
		public override void FixtureSetup()
		{
			//IcuInit();
			TestDirInit();
			//base.FixtureSetup();
			TestFile = "KuniToneParsTest.fwdata";
			SavedTestFile = "KuniToneParsTestB4.fwdata";
			ToneParsInvokerOptions.Instance.ResetAllOptions();

			base.FixtureSetup();
		}

		/// <summary></summary>
		[TearDown]
		public override void FixtureTeardown()
		{
			base.FixtureTeardown();
		}

		/// <summary>
		/// Test conversion of log file using hvos to using glosses.
		/// </summary>
		[Test]
		public void ToneParsHvoToGlossInLogTest()
		{
			var logFileWithHvos = Path.Combine(TestDataDir, "ToneParsInvokerWithHvos.log");
			var logFileWithMorphnames = Path.Combine(
				TestDataDir,
				"ToneParsInvokerWithMorphnames.log"
			);
			var converter = new ToneParsLogConverter(MyCache, logFileWithHvos);
			var expected = File.ReadAllText(logFileWithMorphnames);
			var result = converter.ConvertHvosToMorphnames();
			Assert.AreEqual(expected, result);
		}

		/// <summary>
		/// Test invoking of XAmple followed by TonePars.
		/// </summary>
		[Test]
		[Category("DesktopRequired")]
		public void ToneParsInvokerTest()
		{
			// Check for the existence of the TonePars executable
			Assert.IsTrue(File.Exists(Path.Combine(FwDirectoryFinder.ExeOrDllDirectory, "TonePars64.exe")));
			File.Copy(
				Path.Combine(TestDataDir, kADCtlFile),
				Path.Combine(Path.GetTempPath(), kADCtlFile),
				true
			);
			File.Copy(
				Path.Combine(TestDataDir, kGrammarFile),
				Path.Combine(Path.GetTempPath(), kGrammarFile),
				true
			);
			File.Copy(
				Path.Combine(TestDataDir, kLexiconFile),
				Path.Combine(Path.GetTempPath(), kLexiconFile),
				true
			);
			File.Copy(
				Path.Combine(TestDataDir, kTPSegFile),
				Path.Combine(Path.GetTempPath(), kTPSegFile),
				true
			);
			File.Copy(
				Path.Combine(TestDataDir, kTPIntxFile),
				Path.Combine(Path.GetTempPath(), kTPIntxFile),
				true
			);
			string toneParsRuleFile = Path.Combine(TestDataDir, "KvgTP.ctl");
			string intxCtlFile = Path.Combine(TestDataDir, "KVGintx.ctl");
			string inputFile = Path.Combine(TestDataDir, "KVGinput.txt");
			invoker = new ToneParsInvoker(toneParsRuleFile, intxCtlFile, inputFile, '+', MyCache);
			CreateExpectedFileStrings();
			File.Copy(Path.Combine(TestDataDir, "ToneParsInvoker.ana"), Path.Combine(Path.GetTempPath(), "ToneParsInvoker.ana"), true);
			ToneParsInvokerOptions.Instance.VerifyInformation = true;
			invoker.Invoke();
			CompareResultToExpectedFile(ToneParsBatchExpectedString, invoker.ToneParsBatchFile, true);
			CompareResultToExpectedFile(ToneParsCmdExpectedString, invoker.ToneParsCmdFile, true);
			CompareResultToExpectedFile(AnaExpectedString, invoker.AnaFile);
			CompareResultToExpectedFile(AntExpectedString, invoker.AntFile);
			CompareResultToExpectedFile(
				LexExpectedString,
				Path.Combine(Path.GetTempPath(), kLexiconTPFile)
			);

			Boolean found = invoker.ConvertAntToParserFilerXML(0);
			Assert.AreEqual(false, found);
			found = invoker.ConvertAntToParserFilerXML(1);
			Assert.AreEqual(true, found);
			Assert.AreEqual(Word1ExpectedString, invoker.ParserFilerXMLString);
			found = invoker.ConvertAntToParserFilerXML(2);
			Assert.AreEqual(true, found);
			Assert.AreEqual(Word2ExpectedString, invoker.ParserFilerXMLString);
			found = invoker.ConvertAntToParserFilerXML(3);
			Assert.AreEqual(true, found);
			Assert.AreEqual(Word3ExpectedString, invoker.ParserFilerXMLString);
			// find last one and then look for one beyond it
			found = invoker.ConvertAntToParserFilerXML(24);
			Assert.AreEqual(true, found);
			Assert.AreEqual(Word24ExpectedString, invoker.ParserFilerXMLString);
			found = invoker.ConvertAntToParserFilerXML(25);
			Assert.AreEqual(false, found);

			var wf﻿Mbumbukiam = invoker.GetWordformFromString("Mbumbukiam");
			Assert.NotNull(wfMbumbukiam);
			Assert.AreEqual(0, wfMbumbukiam.ParserCount);
			var wffia = invoker.GetWordformFromString("fia");
			Assert.NotNull(wffia);
			Assert.AreEqual(0, wffia.ParserCount);
			var wfndot = invoker.GetWordformFromString("ndø-tá");
			Assert.NotNull(wfndot);
			Assert.AreEqual(0, wfndot.ParserCount);
			var wfndot2 = invoker.GetWordformFromString("ndǿ-ta");
			Assert.NotNull(wfndot2);
			Assert.AreEqual(0, wfndot2.ParserCount);

			invoker.SaveResultsInDatabase();
			Assert.AreEqual(1, wfMbumbukiam.ParserCount);
			Assert.AreEqual(1, wffia.ParserCount);
			Assert.AreEqual(3, wfndot.ParserCount);
			Assert.AreEqual(9, wfndot2.ParserCount);
		}

		private void CompareResultToExpectedFile(string expectedFileString, string actualFile, bool normalizeContent = false)
		{
			string result = CreateFileString(actualFile);
			string expected = expectedFileString;
			if (normalizeContent)
			{
				result = NormalizeContent(result);
				expected = NormalizeContent(expectedFileString);
			}
			Assert.AreEqual(expected, result);
		}

		private string NormalizeContent(string input)
		{
			string tp = "tonepars64";
			string normalized = NormalizeViaIndex(input, "AppData", "AppData");
			normalized = NormalizeViaIndex(normalized, "TestData", "TestData");
			normalized = NormalizeViaIndex(normalized, tp, tp);
			// Strip machine-specific absolute Windows path prefixes so the comparison stays stable across temp and repo roots.
			return Regex.Replace(normalized, @"[A-Za-z]:\\(?:[^\\\r\n""]+\\)*", "");
		}

		private static string NormalizeViaIndex(string input, string match, string change)
		{
			int searchStart = 0;
			while (searchStart < input.Length)
			{
				int matchIndex = input.IndexOf(match, searchStart, StringComparison.OrdinalIgnoreCase);
				if (matchIndex == -1)
					return input;

				int colonIndex = input.LastIndexOf(':', matchIndex);
				if (colonIndex > 0)
				{
					int pathStart = colonIndex - 1;
					int pathLength = matchIndex - pathStart + match.Length;
					input = input.Remove(pathStart, pathLength).Insert(pathStart, change);
					searchStart = pathStart + change.Length;
					continue;
				}

				searchStart = matchIndex + match.Length;
			}

			return input;
		}

		private void CreateExpectedFileStrings()
		{
			AnaExpectedString = CreateFileString(
				Path.Combine(TestDataDir, Path.GetFileName(invoker.AnaFile))
			);
			AntExpectedString = CreateFileString(
				Path.Combine(TestDataDir, Path.GetFileName(invoker.AntFile))
			);
			LexExpectedString = CreateFileString(
				Path.Combine(TestDataDir, Path.GetFileName(kLexiconTPFile))
			);
			Word1ExpectedString = CreateFileString(Path.Combine(TestDataDir, "Word1Expected.xml"));
			Word2ExpectedString = CreateFileString(Path.Combine(TestDataDir, "Word2Expected.xml"));
			Word3ExpectedString = CreateFileString(Path.Combine(TestDataDir, "Word3Expected.xml"));
			Word24ExpectedString = CreateFileString(
				Path.Combine(TestDataDir, "Word24Expected.xml")
			);
			ToneParsBatchExpectedString = CreateFileString(
				Path.Combine(TestDataDir, Path.GetFileName(invoker.ToneParsBatchFile))
			);
			ToneParsCmdExpectedString = CreateFileString(
				Path.Combine(TestDataDir, Path.GetFileName(invoker.ToneParsCmdFile))
			);
		}

		private string CreateFileString(string fileName)
		{
			string expectedFile = Path.Combine(TestDataDir, fileName);
			string result = "";
			using (var streamReader = new StreamReader(expectedFile, Encoding.UTF8))
			{
				result = streamReader.ReadToEnd().Replace("\r", "");
			}
			return result;
		}

		/// <summary>
		/// A TonePars record with fewer form ids than morphemes must not delete the word's
		/// existing parser analysis, and later records must still be filed.
		/// </summary>
		[Test]
		public void MalformedRecordKeepsExistingParserAnalysis()
		{
			var (stemForm, stemMsa) = FindAllomorph("mbumbuki");
			var (suffixForm, suffixMsa) = FindAllomorph("am");
			var (fiaForm, fiaMsa) = FindAllomorph("fia");

			string goodRecord = "< W " + stemMsa + " > " + suffixMsa + "\n\\d mbumbuki+am\n\\p RootPOS=\n\\u "
				+ stemForm + "+" + suffixForm + "\n\\w Mbumbukiam\n\n";
			var firstRun = new AntRecordInvoker(MyCache, goodRecord);
			firstRun.SaveResultsInDatabase();
			var wordform = firstRun.GetWordformFromString("Mbumbukiam");
			Assert.AreEqual(1, wordform.ParserCount, "the clean run should file one parser analysis");
			var savedAnalysis = wordform.AnalysesOC.Single();

			string malformedRecord = "< W " + stemMsa + " > " + suffixMsa + "\n\\d mbumbuki+am\n\\p RootPOS=\n\\u "
				+ stemForm + "\n\\w Mbumbukiam\n\n";
			string laterRecord = "< W " + fiaMsa + " >\n\\d fia\n\\p RootPOS\n\\u " + fiaForm + "\n\\w fia\n\n";
			var secondRun = new AntRecordInvoker(MyCache, malformedRecord, laterRecord);
			secondRun.SaveResultsInDatabase();

			Assert.AreEqual(1, secondRun.GetWordformFromString("fia").ParserCount,
				"the valid record after the malformed one should still be filed");
			Assert.IsTrue(savedAnalysis.IsValidObject,
				"the malformed record deleted the parser analysis saved by the clean run");
		}

		private (string formHvo, string msaHvo) FindAllomorph(string form)
		{
			var allomorph = MyCache.ServiceLocator.GetInstance<IMoFormRepository>().AllInstances()
				.FirstOrDefault(f => f.Form.VernacularDefaultWritingSystem.Text == form
					&& f.Owner is ILexEntry entry && entry.MorphoSyntaxAnalysesOC.Count > 0);
			Assert.NotNull(allomorph, "test project has no allomorph " + form);
			var msa = ((ILexEntry)allomorph.Owner).MorphoSyntaxAnalysesOC.First();
			return (allomorph.Hvo.ToString(), msa.Hvo.ToString());
		}

		/// <summary>
		/// Supplies TonePars output records directly, so a test can file results without running
		/// TonePars.
		/// </summary>
		private class AntRecordInvoker : ToneParsInvoker
		{
			public AntRecordInvoker(LcmCache cache, params string[] records)
				: base("", "", "", '+', cache)
			{
				AntRecords = new[] { "" }.Concat(records).ToArray();
			}
		}
	}
}
