// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using NUnit.Framework;
using SIL.DisambiguateInFLExDB;
using SIL.FieldWorks;
using SIL.FieldWorks.Common.FwUtils;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;
using SIL.LCModel.Utils;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using XCore;

namespace SIL.DisambiguateInFLExDBTest
{
	/// <summary>
	/// Tests related to the PcPatrImpliedUpdater
	/// </summary>
	///
	[TestFixture]
	class PcPatrImpliedUpdaterTests : MemoryOnlyBackendProviderTestBase
	{
		LcmCache MyCache { get; set; }
		public ProjectId ProjId { get; set; }
		private List<FieldDescription> customFields;
		Mediator Mediator { get; set; }
		PropertyTable PropertyTable { get; set; }
		FLExDBExtractor Extractor { get; set; }
		PcPatrImpliedUpdater Updater { get; set; }
		FieldDescription CustomFieldImplied {  get; set; }
		StringBuilder sb = new StringBuilder();

		[SetUp]
		public override void FixtureSetup()
		{
			base.FixtureSetup();
			string basedir = Path.Combine(FwDirectoryFinder.SourceDirectory, "Utilities", "pcpatrflex", "DisambiguateInFLExDB");
			string testfile = Path.Combine(basedir, "DisambiguateInFLExDBTests", "TestData", "PCPATRImpliedTesting.fwdata");
			if (File.Exists(testfile + ".lock"))
			{
				File.Delete(testfile + ".lock");
			}
			ProjId = new ProjectId(testfile);

			FwRegistryHelper.Initialize();
			FwUtils.InitializeIcu();
			var synchronizeInvoke = new SingleThreadedSynchronizeInvoke();

			var logger = new GenerateHCConfig.ConsoleLogger(synchronizeInvoke);
			var dirs = new DisambiguateInFLExDBTests.NullFdoDirectories();
			var settings = new LcmSettings { DisableDataMigration = true };
			var progress = new DisambiguateInFLExDBTests.NullThreadedProgress(synchronizeInvoke);
			MyCache = LcmCache.CreateCacheFromExistingData(ProjId, "en", logger, dirs, settings, progress);
			Mediator = new Mediator();
			PropertyTable = new PropertyTable(Mediator);
			Extractor = new FLExDBExtractor(MyCache);
			CustomFieldImplied = Extractor.CustomFieldImplied;
			Updater = new PcPatrImpliedUpdater(MyCache, Extractor, CustomFieldImplied);
		}

		/// <summary></summary>
		[TearDown]
		public override void FixtureTeardown()
		{
			//Directory.Delete(m_projectsDirectory, true);
			base.FixtureTeardown();
			MyCache.Dispose();
			Mediator.Dispose();
			PropertyTable.Dispose();
		}

		/// <summary>
		/// Test we get the expected results for the PcPatrImpliedUpdater
		/// </summary>
		[Test]
		public void PcPatrImpliedUpdaterTest()
		{
			List<ILexSense> senses = new List<ILexSense>();
			Assert.IsNotNull(MyCache);
			Assert.AreEqual(8, MyCache.LangProject.AllPartsOfSpeech.Count);
			Assert.AreEqual(16, MyCache.LangProject.LexDbOA.Entries.Count());
			Assert.AreEqual(16, MyCache.LangProject.LexDbOA.AllMSAs.Count());
			int i = 0;
			NonUndoableUnitOfWorkHelper.DoUsingNewOrCurrentUOW(
				MyCache.ActionHandlerAccessor,
				() =>
				{
					foreach (var entry in MyCache.LangProject.LexDbOA.Entries)
					{
						foreach (var sense in entry.SensesOS)
						{
							senses.Add(sense);
							Updater.UpdateSense(sense);
							switch (i++)
							{
								case 0: // MoInflAffixMsa with category and case feature
									CheckImpliedContent(sense, 2, "N nominative");
									break;
								case 1: // MoStemMsa with category and case number gender features
									CheckImpliedContent(sense, 4, "Pron nominative dual neuter");
									break;
								case 2: // MoInflAffixMsa with category and gender and number features
									CheckImpliedContent(sense, 3, "N masculine plural");
									break;
								case 3: // MoStemMsa with category and gender feature
									CheckImpliedContent(sense, 2, "N feminine");
									break;
								case 4: // MoStemMsa with category that also has a feature template name
									CheckImpliedContent(sense, 2, "V transitive");
									break;
								case 5: // MoStemMsa with category that has a feature template name
										// and also has number and gender features
									CheckImpliedContent(sense, 4, "Art definite singular masculine");
									break;
								case 6: // MoInflAffixMsa with category and gender and number features
									CheckImpliedContent(sense, 3, "V masculine singular");
									break;
								case 7: // MoDerivAffMsa with no category
									CheckImpliedContent(sense, 0, "");
									break;
								case 8: // MoStemMsa with category that also has a feature template name
									CheckImpliedContent(sense, 2, "P PP-initial");
									break;
								case 9: // MoStemMsa with category and gender feature
									CheckImpliedContent(sense, 2, "N masculine");
									break;
								case 10: // MoUnclassifiedAffixMsa with category that also has feature template name
									CheckImpliedContent(sense, 2, "V transitive");
									break;
								case 11: // MoUnclassifiedAffixMsa without category
									CheckImpliedContent(sense, 0, "");
									break;
								case 12: // MoStemMsa without category
									CheckImpliedContent(sense, 0, "");
									break;
								case 13: // MoDerivAffixMsa with to category with feature template name
									CheckImpliedContent(sense, 2, "V transitive");
									break;
								case 14: // MoInflAffixMsa without a category
									CheckImpliedContent(sense, 0, "");
									break;
								case 15: // MoInflAffixMsa ith category and case feature
									CheckImpliedContent(sense, 2, "N accusative");
									break;
							}
						}
					}
					Assert.AreEqual(16, senses.Count);
					// Now test for changing the sense's msa to make sure old values are cleared out
					var sensePron = MyCache.LangProject.LexDbOA.Entries.ElementAt(1).SensesOS.ElementAt(0);
					var senseVT = MyCache.LangProject.LexDbOA.Entries.ElementAt(4).SensesOS.ElementAt(0);
					var sensePrep = MyCache.LangProject.LexDbOA.Entries.ElementAt(8).SensesOS.ElementAt(0);
					var senseNoCat = MyCache.LangProject.LexDbOA.Entries.ElementAt(12).SensesOS.ElementAt(0);

					// "N nominative" should become "V transitive"
					sensePron.MorphoSyntaxAnalysisRA = senseVT.MorphoSyntaxAnalysisRA;
					// "V transitive" should become ""
					sensePrep.MorphoSyntaxAnalysisRA = senseNoCat.MorphoSyntaxAnalysisRA;
					Updater.UpdateSense(sensePron);
					CheckImpliedContent(sensePron, 2, "V transitive");
					Updater.UpdateSense(sensePrep);
					CheckImpliedContent(sensePrep, 0, "");
				}
			);
			FixtureTeardown();
		}

		private void CheckImpliedContent(ILexSense sense, int itemsSize, string expected)
		{
			var size = MyCache.MainCacheAccessor.get_VecSize(sense.Hvo, CustomFieldImplied.Id);
			Assert.AreEqual(itemsSize, size);
			sb.Clear();
			for (int i = 0; i < size; i++)
			{
				var hvo = MyCache.MainCacheAccessor.get_VecItem(sense.Hvo, CustomFieldImplied.Id, i);
				var item = Extractor.CustomSenseList.PossibilitiesOS.Where(ps => ps.Hvo == hvo);
				var fd = item.ElementAt(0).Name.BestAnalysisAlternative.Text;
				sb.Append(fd);
				if (i < size-1)
					sb.Append(' ');
			}
			Assert.AreEqual(expected, sb.ToString());
		}
	}
}
