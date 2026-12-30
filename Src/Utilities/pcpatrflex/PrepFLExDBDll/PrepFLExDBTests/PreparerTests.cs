// Copyright (c) 2018-2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using NUnit.Framework;
using SIL.DisambiguateInFLExDB;
using SIL.FieldWorks;
using SIL.FieldWorks.Common.FwUtils;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Utils;
using SIL.PrepFLExDB;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using XCore;

namespace SIL.PrepFLExDBTests
{
	/// <summary>
	/// Tests related to Preparer.
	/// </summary>
	///
	[TestFixture]
	class PreparerTests : MemoryOnlyBackendProviderTestBase
	{
		LcmCache MyCache { get; set; }
		public ProjectId ProjId { get; set; }
		private List<FieldDescription> customFields;
		Preparer Preparer { get; set; }
		Mediator Mediator { get; set; }
		PropertyTable PropertyTable { get; set; }

		[SetUp]
		public override void FixtureSetup()
		{
			base.FixtureSetup();
			string basedir = Path.Combine(FwDirectoryFinder.SourceDirectory, "Utilities", "pcpatrflex", "PrepFLExDBDll");
			string testfile = Path.Combine(basedir, "PrepFLExDBTests", "TestData", "PCPATRTestingEmpty.fwdata");

			ProjId = new ProjectId(testfile);

			FwRegistryHelper.Initialize();
			FwUtils.InitializeIcu();
			var synchronizeInvoke = new SingleThreadedSynchronizeInvoke();

			var logger = new GenerateHCConfig.ConsoleLogger(synchronizeInvoke);
			var dirs = new DisambiguateInFLExDBTests.NullFdoDirectories();
			var settings = new LcmSettings { DisableDataMigration = true };
			var progress = new DisambiguateInFLExDBTests.NullThreadedProgress(synchronizeInvoke);
			MyCache = LcmCache.CreateCacheFromExistingData(ProjId, "en", logger, dirs, settings, progress);
			Preparer = new Preparer(MyCache, false);
			Mediator = new Mediator();
			PropertyTable = new PropertyTable(Mediator);
			Preparer.PropTable = PropertyTable;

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
		/// Test we get the expected results for the preparer service.
		/// </summary>
		[Test]
		public void PCPATRPreparerTest()
		{
			Assert.IsNotNull(MyCache);
			Assert.AreEqual(5, MyCache.LangProject.AllPartsOfSpeech.Count);
			Assert.AreEqual(0, MyCache.LangProject.LexDbOA.Entries.Count());

			// If we try to create the custom field before the master possibility list, the field is not created.
			customFields = Preparer.GetListOfCustomFields();
			Assert.AreEqual(0, customFields.Count);
			Preparer.AddPCPATRSenseCustomField(PcPatrConstants.PcPatrFeatureDescriptorCustomField);
			customFields = Preparer.GetListOfCustomFields();
			Assert.AreEqual(0, customFields.Count);
			Preparer.AddPCPATRSenseCustomField(PcPatrConstants.PcPatrFeatureDescriptorImpliedCustomField);
			customFields = Preparer.GetListOfCustomFields();
			Assert.AreEqual(0, customFields.Count);

			var possListRepository = MyCache.ServiceLocator.GetInstance<ICmPossibilityListRepository>();
			Assert.AreEqual(34, possListRepository.AllInstances().Count());
			Preparer.AddPCPATRList();
			CheckPossibilityList(possListRepository);
			// Invoke it again.  Only one copy should exist.
			Preparer.AddPCPATRList();
			CheckPossibilityList(possListRepository);

			// Add custom field
			customFields = Preparer.GetListOfCustomFields();
			Assert.AreEqual(0, customFields.Count);
			CheckCustomFieldValues(PcPatrConstants.PcPatrFeatureDescriptorCustomField, 1);
			// Invoke it again.  Only one should exist.
			Preparer.AddPCPATRSenseCustomField(PcPatrConstants.PcPatrFeatureDescriptorCustomField);
			customFields = Preparer.GetListOfCustomFields();
			Assert.AreEqual(1, customFields.Count);

			CheckCustomFieldValues(PcPatrConstants.PcPatrFeatureDescriptorImpliedCustomField, 2);
			// Invoke it again.  Only two should exist.
			Preparer.AddPCPATRSenseCustomField(PcPatrConstants.PcPatrFeatureDescriptorImpliedCustomField);
			customFields = Preparer.GetListOfCustomFields();
			Assert.AreEqual(2, customFields.Count);

			FixtureTeardown();
		}

		private void CheckCustomFieldValues(string fieldName, int count)
		{
			Preparer.AddPCPATRSenseCustomField(fieldName);
			customFields = Preparer.GetListOfCustomFields();
			Assert.AreEqual(count, customFields.Count);
			var cf = customFields.Find(fd => fd.Name == fieldName);
			Assert.IsNotNull(cf);
			Assert.IsTrue(cf.IsCustomField);
			Assert.AreEqual(fieldName, cf.Name);
			Assert.AreEqual(fieldName, cf.Userlabel);
			Assert.AreEqual(CellarPropertyType.ReferenceCollection, cf.Type);
			Assert.AreEqual(LexSenseTags.kClassId, cf.Class);
			Assert.AreEqual(CmCustomItemTags.kClassId, cf.DstCls);
			Assert.AreEqual(WritingSystemServices.kwsAnal, cf.WsSelector);
		}

		private void CheckPossibilityList(ICmPossibilityListRepository possListRepository)
		{
			Assert.AreEqual(35, possListRepository.AllInstances().Count());
			var pcPatrList = possListRepository.AllInstances().Last();
			Assert.AreEqual(PcPatrConstants.PcPatrFeatureDescriptorList, pcPatrList.Name.BestAnalysisAlternative.Text);
			Assert.AreEqual(669, pcPatrList.PossibilitiesOS.Count);
			CheckMatch(pcPatrList, "+root"); // first
			CheckMatch(pcPatrList, "causative_syntax"); // early middle
			CheckMatch(pcPatrList, "indefinite"); // late middle
			CheckMatch(pcPatrList, "witness"); // last
		}

		private void CheckMatch(ICmPossibilityList last, string sToMatch)
		{
			Assert.AreEqual(sToMatch, last.FindPossibilityByName(last.PossibilitiesOS, sToMatch, base.Cache.DefaultAnalWs).Name.BestAnalysisAlternative.Text);
		}

		/// <summary>
		/// Test we get the expected results for the preparer service.
		/// </summary>
		[Test]
		public void ToneParsPreparerTest()
		{
			Assert.IsNotNull(MyCache);
			Assert.AreEqual(5, MyCache.LangProject.AllPartsOfSpeech.Count);
			Assert.AreEqual(0, MyCache.LangProject.LexDbOA.Entries.Count());

			// If we try to create the custom field before the master possibility list, the field is not created.
			customFields = Preparer.GetListOfCustomFields();
			Assert.AreEqual(0, customFields.Count);
			Preparer.AddToneParsSenseCustomField();
			customFields = Preparer.GetListOfCustomFields();
			Assert.AreEqual(0, customFields.Count);
			Preparer.AddToneParsFormCustomField();
			customFields = Preparer.GetListOfCustomFields();
			Assert.AreEqual(0, customFields.Count);

			var possListRepository = MyCache.ServiceLocator.GetInstance<ICmPossibilityListRepository>();
			Assert.AreEqual(34, possListRepository.AllInstances().Count());
			Preparer.AddToneParsList();
			ToneParsCheckPossibilityList(possListRepository);
			// Invoke it again.  Only one copy should exist.
			Preparer.AddToneParsList();
			ToneParsCheckPossibilityList(possListRepository);

			// Add sense custom field
			customFields = Preparer.GetListOfCustomFields();
			Assert.AreEqual(0, customFields.Count);
			Preparer.AddToneParsSenseCustomField();
			customFields = Preparer.GetListOfCustomFields();
			Assert.AreEqual(1, customFields.Count);
			var cf = customFields.Find(fd => fd.Name == ToneParsConstants.ToneParsPropertiesSenseCustomField);
			Assert.IsNotNull(cf);
			Assert.IsTrue(cf.IsCustomField);
			Assert.AreEqual(ToneParsConstants.ToneParsPropertiesSenseCustomField, cf.Name);
			Assert.AreEqual(ToneParsConstants.ToneParsPropertiesSenseCustomField, cf.Userlabel);
			Assert.AreEqual(CellarPropertyType.ReferenceCollection, cf.Type);
			Assert.AreEqual(LexSenseTags.kClassId, cf.Class);
			Assert.AreEqual(CmCustomItemTags.kClassId, cf.DstCls);
			Assert.AreEqual(WritingSystemServices.kwsAnal, cf.WsSelector);
			// Invoke it again.  Only one should exist.
			Preparer.AddToneParsSenseCustomField();
			customFields = Preparer.GetListOfCustomFields();
			Assert.AreEqual(1, customFields.Count);

			// Add form custom field
			customFields = Preparer.GetListOfCustomFields();
			Assert.AreEqual(1, customFields.Count);
			Preparer.AddToneParsFormCustomField();
			customFields = Preparer.GetListOfCustomFields();
			Assert.AreEqual(2, customFields.Count);
			cf = customFields.Find(fd => fd.Name == ToneParsConstants.ToneParsPropertiesFormCustomField);
			Assert.IsNotNull(cf);
			Assert.IsTrue(cf.IsCustomField);
			Assert.AreEqual(ToneParsConstants.ToneParsPropertiesFormCustomField, cf.Name);
			Assert.AreEqual(ToneParsConstants.ToneParsPropertiesFormCustomField, cf.Userlabel);
			Assert.AreEqual(CellarPropertyType.ReferenceCollection, cf.Type);
			Assert.AreEqual(MoFormTags.kClassId, cf.Class);
			Assert.AreEqual(CmCustomItemTags.kClassId, cf.DstCls);
			Assert.AreEqual(WritingSystemServices.kwsAnal, cf.WsSelector);
			// Invoke it again.  Only two should still exist.
			Preparer.AddToneParsFormCustomField();
			customFields = Preparer.GetListOfCustomFields();
			Assert.AreEqual(2, customFields.Count);

			FixtureTeardown();
		}

		private void ToneParsCheckPossibilityList(ICmPossibilityListRepository possListRepository)
		{
			Assert.AreEqual(35, possListRepository.AllInstances().Count());
			var pcPatrList = possListRepository.AllInstances().Last();
			Assert.AreEqual(ToneParsConstants.ToneParsPropertiesList, pcPatrList.Name.BestAnalysisAlternative.Text);
			Assert.AreEqual(2, pcPatrList.PossibilitiesOS.Count);
			CheckMatch(pcPatrList, "sampleToneParsAllomorphProperty"); // first
			CheckMatch(pcPatrList, "sampleToneParsMorphemeProperty"); // last
		}
	}
}
