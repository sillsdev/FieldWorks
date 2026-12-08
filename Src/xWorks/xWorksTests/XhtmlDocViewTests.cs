// Copyright (c) 2014-2020 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using System.Xml;
using NUnit.Framework;
using SIL.FieldWorks.Common.RootSites;
using SIL.FieldWorks.FdoUi;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Core.WritingSystems;
using SIL.IO;
using SIL.FieldWorks.Common.FwUtils;
using static SIL.FieldWorks.Common.FwUtils.FwUtils;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;
using XCore;

namespace SIL.FieldWorks.XWorks
{
	[TestFixture]
	class XhtmlDocViewTests : XWorksAppTestBase, IDisposable
	{
		private PropertyTable m_propertyTable;
		private Mediator m_mediator;
		[OneTimeSetUp]
		public override void FixtureInit()
		{
			// Init() is called from XWorksAppTestBase's TestFixtureSetup, so we won't call it here.
			base.FixtureInit();
			var testProjPath = Path.Combine(Path.GetTempPath(), "XhtmlDocViewtestProj");
			if(Directory.Exists(testProjPath))
				Directory.Delete(testProjPath, true);
			Directory.CreateDirectory(testProjPath);
			Cache.ProjectId.Path = testProjPath;
		}

		private const string ConfigurationTemplate = "<?xml version='1.0' encoding='utf-8'?><DictionaryConfiguration name='AConfigPubtest'>" +
		"<Publications></Publications></DictionaryConfiguration>";
		private const string ConfigurationTemplateWithAllPublications = "<?xml version='1.0' encoding='utf-8'?><DictionaryConfiguration name='AConfigPubtest' allPublications='true'>" +
		"<Publications></Publications></DictionaryConfiguration>";

		[Test]
		public void XhtmlDocView_ImplementsRefreshableRoot()
		{
			using (var docView = new TestXhtmlDocView())
			{
				// FwXWindow refreshes a view subtree through the first IRefreshableRoot it finds;
				// this keeps XHTML dictionary views from being skipped during reconstruct/refresh.
				Assert.That(docView, Is.InstanceOf<IRefreshableRoot>());
			}
		}

		[Test]
		public void SplitPublicationsByConfiguration_AllPublicationIsIn()
		{
			using (var helper = new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
			{
				var testPubItem = Cache.ServiceLocator.GetInstance<ICmPossibilityFactory>().Create();
				int enId = Cache.WritingSystemFactory.GetWsFromStr("en");
				var testPubName = TsStringUtils.MakeString("TestPub", enId);
				Cache.LangProject.LexDbOA.PublicationTypesOA.PossibilitiesOS.Add(testPubItem);
				testPubItem.Name.set_String(enId, testPubName);
				var allPubsConfig = ConfigurationTemplateWithAllPublications;
				using(var docView = new TestXhtmlDocView())
				using(var tempConfigFile = TempFile.WithFilename(Path.Combine(Path.GetTempPath(),
																								  "AllPubsConf"+DictionaryConfigurationModel.FileExtension)))
				{
					docView.SetConfigObjectName("Dictionary");
					docView.SetMediator(m_mediator);
					docView.SetPropertyTable(m_propertyTable);
					File.WriteAllText(tempConfigFile.Path, allPubsConfig);
					List<string> pubsInConfig;
					List<string> pubsNotInConfig;
					// SUT
					docView.SplitPublicationsByConfiguration(
						Cache.LangProject.LexDbOA.PublicationTypesOA.PossibilitiesOS,
						tempConfigFile.Path, out pubsInConfig, out pubsNotInConfig);
						Assert.That(pubsInConfig, Does.Contain(testPubName.Text));
						Assert.That(pubsNotInConfig, Does.Not.Contain(testPubName.Text));
				}
			}
		}

		[Test]
		public void SplitPublicationsByConfiguration_UnmatchedPublicationIsOut()
		{
			using (var helper = new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
			{
				var testPubItem = Cache.ServiceLocator.GetInstance<ICmPossibilityFactory>().Create();
				int enId = Cache.WritingSystemFactory.GetWsFromStr("en");
				var testPubName = TsStringUtils.MakeString("TestPub", enId);
				Cache.LangProject.LexDbOA.PublicationTypesOA.PossibilitiesOS.Add(testPubItem);
				testPubItem.Name.set_String(enId, testPubName);
				var notTestPubItem = Cache.ServiceLocator.GetInstance<ICmPossibilityFactory>().Create();
				var notTestPubName = TsStringUtils.MakeString("NotTestPub", enId);
				Cache.LangProject.LexDbOA.PublicationTypesOA.PossibilitiesOS.Add(notTestPubItem);
				notTestPubItem.Name.set_String(enId, notTestPubName);
				var configWithoutTestPub = ConfigurationTemplate.Replace("</Publications>", "<Publication>NotTestPub</Publication></Publications>");
				using(var docView = new TestXhtmlDocView())
				using(var tempConfigFile = TempFile.WithFilename(Path.Combine(Path.GetTempPath(),
																								  "AllPubsConf"+DictionaryConfigurationModel.FileExtension)))
				{
					docView.SetConfigObjectName("Dictionary");
					docView.SetMediator(m_mediator);
					docView.SetPropertyTable(m_propertyTable);
					File.WriteAllText(tempConfigFile.Path, configWithoutTestPub);
					List<string> pubsInConfig;
					List<string> pubsNotInConfig;
					// SUT
					docView.SplitPublicationsByConfiguration(
						Cache.LangProject.LexDbOA.PublicationTypesOA.PossibilitiesOS,
						tempConfigFile.Path, out pubsInConfig, out pubsNotInConfig);
						Assert.That(pubsInConfig, Does.Not.Contain(testPubName.Text));
						Assert.That(pubsNotInConfig, Does.Contain(testPubName.Text));
				}
			}
		}

		[Test]
		public void SplitPublicationsByConfiguration_MatchedPublicationIsIn()
		{
			using (var helper = new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
			{
				var testPubItem = Cache.ServiceLocator.GetInstance<ICmPossibilityFactory>().Create();
				int enId = Cache.WritingSystemFactory.GetWsFromStr("en");
				var testPubName = TsStringUtils.MakeString("TestPub", enId);
				Cache.LangProject.LexDbOA.PublicationTypesOA.PossibilitiesOS.Add(testPubItem);
				testPubItem.Name.set_String(enId, testPubName);
				var configWithTestPub = ConfigurationTemplate.Replace("</Publications>", "<Publication>TestPub</Publication></Publications>");
				using(var docView = new TestXhtmlDocView())
				using(var tempConfigFile = TempFile.WithFilename(Path.Combine(Path.GetTempPath(),
																								  "Foo"+DictionaryConfigurationModel.FileExtension)))
				{
					docView.SetConfigObjectName("Dictionary");
					docView.SetMediator(m_mediator);
					docView.SetPropertyTable(m_propertyTable);
					File.WriteAllText(tempConfigFile.Path, configWithTestPub);
					List<string> inConfig;
					List<string> outConfig;
					// SUT
					docView.SplitPublicationsByConfiguration(
						Cache.LangProject.LexDbOA.PublicationTypesOA.PossibilitiesOS,
						tempConfigFile.Path, out inConfig, out outConfig);
						Assert.That(inConfig, Does.Contain(testPubName.Text));
						Assert.That(outConfig, Does.Not.Contain(testPubName.Text));
				}
			}
		}

		[Test]
		public void SplitConfigurationsByPublication_ConfigWithAllPublicationIsIn()
		{
			using(var helper = new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
			{
				var allPubsConfig = ConfigurationTemplateWithAllPublications;
				using(var docView = new TestXhtmlDocView())
				using(var tempConfigFile = TempFile.WithFilename(Path.Combine(Path.GetTempPath(),
																								  "AllPubsConf"+DictionaryConfigurationModel.FileExtension)))
				{
					docView.SetConfigObjectName("Dictionary");
					docView.SetMediator(m_mediator);
					docView.SetPropertyTable(m_propertyTable);
					File.WriteAllText(tempConfigFile.Path, allPubsConfig);
					IDictionary<string, string> configsWithPub;
					IDictionary<string, string> configsWithoutPub;
					var configurations = new Dictionary<string, string>();
					configurations["AConfigPubtest"] = tempConfigFile.Path;
					// SUT
					docView.SplitConfigurationsByPublication(configurations,
																		  "TestPub", out configsWithPub, out configsWithoutPub);
						Assert.That(configsWithPub.Values, Does.Contain(tempConfigFile.Path));
						Assert.That(configsWithoutPub.Values, Does.Not.Contain(tempConfigFile.Path));
				}
			}
		}

		[Test]
		public void SplitConfigurationsByPublication_AllPublicationIsMatchedByEveryConfiguration()
		{
			using(var helper = new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
			{
				var testPubItem = Cache.ServiceLocator.GetInstance<ICmPossibilityFactory>().Create();
				int enId = Cache.WritingSystemFactory.GetWsFromStr("en");
				var testPubName = TsStringUtils.MakeString("TestPub", enId);
				Cache.LangProject.LexDbOA.PublicationTypesOA.PossibilitiesOS.Add(testPubItem);
				testPubItem.Name.set_String(enId, testPubName);
				using(var docView = new TestXhtmlDocView())
				using(var tempConfigFile = TempFile.WithFilename(Path.Combine(Path.GetTempPath(),
																								  "NoPubsConf"+DictionaryConfigurationModel.FileExtension)))
				{
					docView.SetConfigObjectName("Dictionary");
					docView.SetMediator(m_mediator);
					docView.SetPropertyTable(m_propertyTable);
					File.WriteAllText(tempConfigFile.Path, ConfigurationTemplate);
					IDictionary<string, string> configsWithPub;
					IDictionary<string, string> configsWithoutPub;
					var configurations = new Dictionary<string, string>();
					configurations["AConfigPubtest"] = tempConfigFile.Path;
					// SUT
					docView.SplitConfigurationsByPublication(configurations,
																		  xWorksStrings.AllEntriesPublication, out configsWithPub, out configsWithoutPub);
					Assert.That(configsWithPub.Values, Does.Contain(tempConfigFile.Path));
					Assert.That(configsWithoutPub.Values, Is.Empty, tempConfigFile.Path);
				}
			}
		}

		[Test]
		public void SplitConfigurationsByPublication_UnmatchedPublicationIsOut()
		{
			using(var helper = new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
			{
				var testPubItem = Cache.ServiceLocator.GetInstance<ICmPossibilityFactory>().Create();
				int enId = Cache.WritingSystemFactory.GetWsFromStr("en");
				var testPubName = TsStringUtils.MakeString("TestPub", enId);
				Cache.LangProject.LexDbOA.PublicationTypesOA.PossibilitiesOS.Add(testPubItem);
				testPubItem.Name.set_String(enId, testPubName);
				var notTestPubItem = Cache.ServiceLocator.GetInstance<ICmPossibilityFactory>().Create();
				var notTestPubName = TsStringUtils.MakeString("NotTestPub", enId);
				Cache.LangProject.LexDbOA.PublicationTypesOA.PossibilitiesOS.Add(notTestPubItem);
				notTestPubItem.Name.set_String(enId, notTestPubName);
				var configWithoutTestPub = ConfigurationTemplate.Replace("</Publications>", "<Publication>NotTestPub</Publication></Publications>");
				using(var docView = new TestXhtmlDocView())
				using(var tempConfigFile = TempFile.WithFilename(Path.Combine(Path.GetTempPath(),
																								  "Unremarkable"+DictionaryConfigurationModel.FileExtension)))
				{
					docView.SetConfigObjectName("Dictionary");
					docView.SetMediator(m_mediator);
					docView.SetPropertyTable(m_propertyTable);
					File.WriteAllText(tempConfigFile.Path, configWithoutTestPub);
					IDictionary<string, string> configsWithPub;
					IDictionary<string, string> configsWithoutPub;
					var configurations = new Dictionary<string, string>();
					configurations["AConfigPubtest"] = tempConfigFile.Path;
					// SUT
					docView.SplitConfigurationsByPublication(configurations,
																		  "TestPub", out configsWithPub, out configsWithoutPub);
					Assert.That(configsWithPub.Values, Does.Not.Contain(tempConfigFile.Path));
					Assert.That(configsWithoutPub.Values, Does.Contain(tempConfigFile.Path));
				}
			}
		}

		[Test]
		public void SplitConfigurationsByPublication_MatchedPublicationIsIn()
		{
			using(var helper = new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
			{
				var testPubItem = Cache.ServiceLocator.GetInstance<ICmPossibilityFactory>().Create();
				int enId = Cache.WritingSystemFactory.GetWsFromStr("en");
				var testPubName = TsStringUtils.MakeString("TestPub", enId);
				Cache.LangProject.LexDbOA.PublicationTypesOA.PossibilitiesOS.Add(testPubItem);
				testPubItem.Name.set_String(enId, testPubName);
				var configWithTestPub = ConfigurationTemplate.Replace("</Publications>", "<Publication>TestPub</Publication></Publications>");
				using(var docView = new TestXhtmlDocView())
				using(var tempConfigFile = TempFile.WithFilename(Path.Combine(Path.GetTempPath(),
																								  "baz"+DictionaryConfigurationModel.FileExtension)))
				{
					docView.SetConfigObjectName("Dictionary");
					docView.SetMediator(m_mediator);
					docView.SetPropertyTable(m_propertyTable);
					File.WriteAllText(tempConfigFile.Path, configWithTestPub);
					IDictionary<string, string> configsWithPub;
					IDictionary<string, string> configsWithoutPub;
					var configurations = new Dictionary<string, string>();
					configurations["AConfigPubtest"] = tempConfigFile.Path;
					// SUT
					docView.SplitConfigurationsByPublication(configurations,
																		  "TestPub", out configsWithPub, out configsWithoutPub);
					Assert.That(configsWithPub.Values, Does.Contain(tempConfigFile.Path));
					Assert.That(configsWithoutPub.Values, Does.Not.Contain(tempConfigFile.Path));
				}
			}
		}

		[Test]
		public void GetValidConfigurationForPublication_ReturnsAlreadySelectedConfigIfValid()
		{
			using(var helper = new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
			{
				var testPubItem = Cache.ServiceLocator.GetInstance<ICmPossibilityFactory>().Create();
				int enId = Cache.WritingSystemFactory.GetWsFromStr("en");
				var testPubName = TsStringUtils.MakeString("TestPub", enId);
				Cache.LangProject.LexDbOA.PublicationTypesOA.PossibilitiesOS.Add(testPubItem);
				testPubItem.Name.set_String(enId, testPubName);
				// Change the project path to temp for this test
				Cache.ProjectId.Path = Path.GetTempPath();
				var configWithTestPub = ConfigurationTemplate.Replace("</Publications>", "<Publication>TestPub</Publication></Publications>");
				using(var docView = new TestXhtmlDocView())
				{
					var configPathForTest = Path.Combine(Path.GetTempPath(), "ConfigurationSettings", "Dictionary");
					Directory.CreateDirectory(configPathForTest);
					using(var tempConfigFile = TempFile.WithFilename(Path.Combine(configPathForTest,
																									  "Squirrel"+DictionaryConfigurationModel.FileExtension)))
					{
						docView.SetConfigObjectName("Dictionary");
						docView.SetMediator(m_mediator);
						docView.SetPropertyTable(m_propertyTable);
						m_propertyTable.SetProperty("currentContentControl", "lexiconDictionary", false);
						m_propertyTable.SetProperty("DictionaryPublicationLayout", tempConfigFile.Path, true);
						File.WriteAllText(tempConfigFile.Path, configWithTestPub);
						// SUT
						Assert.That(docView.GetValidConfigurationForPublication("TestPub"), Does.Contain(tempConfigFile.Path));
					}
				}
			}
		}

		[Test]
		public void GetValidConfigurationForPublication_AllEntriesReturnsAlreadySelectedConfig()
		{
			using(var helper = new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
			{
				var testPubItem = Cache.ServiceLocator.GetInstance<ICmPossibilityFactory>().Create();
				int enId = Cache.WritingSystemFactory.GetWsFromStr("en");
				var testPubName = TsStringUtils.MakeString("TestPub", enId);
				Cache.LangProject.LexDbOA.PublicationTypesOA.PossibilitiesOS.Add(testPubItem);
				testPubItem.Name.set_String(enId, testPubName);

				var configWithTestPub = ConfigurationTemplate.Replace("</Publications>", "<Publication>TestPub</Publication></Publications>");
				var subDir = Path.Combine(Path.GetTempPath(), "Dictionary");
				Directory.CreateDirectory(subDir); // required by DictionaryConfigurationListener.GetCurrentConfiguration()
				using(var docView = new TestXhtmlDocView())
				using(var tempConfigFile = TempFile.WithFilename(
					Path.Combine(subDir, "baz"+DictionaryConfigurationModel.FileExtension)))
				{
					docView.SetConfigObjectName("Dictionary");
					docView.SetMediator(m_mediator);
					docView.SetPropertyTable(m_propertyTable);
					m_propertyTable.SetProperty("DictionaryPublicationLayout", tempConfigFile.Path, true);
					// DictionaryConfigurationListener.GetCurrentConfiguration() needs to know the currentContentControl.
					m_propertyTable.SetProperty("currentContentControl", "lexiconDictionary", true);
					File.WriteAllText(tempConfigFile.Path, configWithTestPub);
					// SUT
					Assert.That(docView.GetValidConfigurationForPublication(xWorksStrings.AllEntriesPublication),
									Does.Contain(tempConfigFile.Path));
				}
			}
		}

		[Test]
		public void GetValidConfigurationForPublication_PublicationThatMatchesNoConfigReturnsNull()
		{
			using(var helper = new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
			{
				var testPubItem = Cache.ServiceLocator.GetInstance<ICmPossibilityFactory>().Create();
				int enId = Cache.WritingSystemFactory.GetWsFromStr("en");
				var testPubName = TsStringUtils.MakeString("NotTheTestPub", enId);
				Cache.LangProject.LexDbOA.PublicationTypesOA.PossibilitiesOS.Add(testPubItem);
				testPubItem.Name.set_String(enId, testPubName);
				var configSansTestPub = ConfigurationTemplate.Replace("</Publications>",
																						 "<Publication>NotTheTestPub</Publication></Publications>");
				var overrideFiles = new List<TempFile>();
				using(var docView = new TestXhtmlDocView())
				{
					docView.SetConfigObjectName("Dictionary");
					docView.SetMediator(m_mediator);
					docView.SetPropertyTable(m_propertyTable);
					var projConfigs = Path.Combine(LcmFileHelper.GetConfigSettingsDir(Cache.ProjectId.ProjectFolder),
															 "Dictionary");
					Directory.CreateDirectory(projConfigs);
					// override every shipped config with a config that does not have the TestPub publication
					var shippedFileList = Directory.EnumerateFiles(Path.Combine(FwDirectoryFinder.DefaultConfigurations, "Dictionary"),
						"*" + DictionaryConfigurationModel.FileExtension);
					var overrideCount = 0;
					foreach(var shippedFile in shippedFileList)
					{
						++overrideCount;
						var tempFileName = Path.Combine(projConfigs, overrideCount + DictionaryConfigurationModel.FileExtension);
						var tempConfigFile = TempFile.WithFilename(tempFileName);
						overrideFiles.Add(tempConfigFile);
						using(var stream = new FileStream(shippedFile, FileMode.Open))
						{
							var doc = new XmlDocument();
							doc.Load(stream);
							var node = doc.SelectSingleNode("DictionaryConfiguration");
							var shippedName = node.Attributes["name"].Value;
							File.WriteAllText(tempConfigFile.Path,
													configSansTestPub.Replace("name='AConfigPubtest'", "name='"+shippedName+"'"));
						}
					}
					// SUT
					var result = docView.GetValidConfigurationForPublication("TestPub");
					// Delete all our temp files before asserting so they are sure to go away
					foreach(var tempFile in overrideFiles)
					{
						tempFile.Dispose();
					}
					Assert.That(result, Is.Null, "When no configurations have the publication null should be returned.");
				}
			}
		}

		[Test]
		public void GetValidConfigurationForPublication_ConfigurationContainingPubIsPicked()
		{
			using(var helper = new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
			{
				var testPubItem = Cache.ServiceLocator.GetInstance<ICmPossibilityFactory>().Create();
				int enId = Cache.WritingSystemFactory.GetWsFromStr("en");
				var testPubName = TsStringUtils.MakeString("TestPub", enId);
				Cache.LangProject.LexDbOA.PublicationTypesOA.PossibilitiesOS.Add(testPubItem);
				testPubItem.Name.set_String(enId, testPubName);
				var notTestPubItem = Cache.ServiceLocator.GetInstance<ICmPossibilityFactory>().Create();
				var notTestPubName = TsStringUtils.MakeString("NotTestPub", enId);
				Cache.LangProject.LexDbOA.PublicationTypesOA.PossibilitiesOS.Add(notTestPubItem);
				notTestPubItem.Name.set_String(enId, notTestPubName);
				var nonMatchingConfig = ConfigurationTemplate.Replace("</Publications>", "<Publication>NotTestPub</Publication></Publications>");
				//Change the name for the matching config so that our two user configs don't conflict with each other
				var matchingConfig = ConfigurationTemplate.Replace("</Publications>",
																					"<Publication>TestPub</Publication></Publications>").Replace("AConfigPub", "AAConfigPub");
				var dictionaryConfigPath = Path.Combine(LcmFileHelper.GetConfigSettingsDir(Cache.ProjectId.ProjectFolder), "Dictionary");
				using(var docView = new TestXhtmlDocView())
				using(var nonMatchedConfigFile = TempFile.WithFilename(Path.Combine(dictionaryConfigPath,
																								  "NoMatch"+DictionaryConfigurationModel.FileExtension)))
				using(var matchedConfigFile = TempFile.WithFilename(Path.Combine(dictionaryConfigPath,
																								  "Match"+DictionaryConfigurationModel.FileExtension)))
				{
					File.WriteAllText(nonMatchedConfigFile.Path, nonMatchingConfig);
					File.WriteAllText(matchedConfigFile.Path, matchingConfig);
					docView.SetConfigObjectName("Dictionary");
					m_propertyTable.SetProperty("currentContentControl", "lexiconDictionary", false);
					m_propertyTable.SetProperty("DictionaryPublicationLayout", nonMatchedConfigFile.Path, true);
					docView.SetMediator(m_mediator);
					docView.SetPropertyTable(m_propertyTable);
					// SUT
					var validConfig = docView.GetValidConfigurationForPublication("TestPub");
					Assert.That(validConfig, Does.Not.Contain(nonMatchedConfigFile.Path));
					Assert.That(validConfig, Does.Contain(matchedConfigFile.Path));
				}
			}
		}

		#region Reversal configuration switching (LT-22642)

		private const string ReversalConfigDirName = "XhtmlDocViewReversalConfigs";

		/// <summary>
		/// Writes a minimal reversal configuration file for <paramref name="writingSystemId"/>.
		/// </summary>
		private static void WriteReversalConfiguration(string path, string label, string writingSystemId)
		{
			new DictionaryConfigurationModel
			{
				FilePath = path,
				Label = label,
				WritingSystem = writingSystemId,
				Parts = new List<ConfigurableDictionaryNode>(),
				SharedItems = new List<ConfigurableDictionaryNode>(),
				Publications = new List<string>()
			}.Save();
		}

		/// <summary>
		/// Makes <paramref name="writingSystemId"/> an analysis writing system and returns
		/// its reversal index, creating the index if the project does not have one yet.
		/// </summary>
		private IReversalIndex CreateReversalIndex(string writingSystemId)
		{
			CoreWritingSystemDefinition writingSystem;
			Cache.ServiceLocator.WritingSystemManager.GetOrSet(writingSystemId, out writingSystem);
			if (!Cache.ServiceLocator.WritingSystems.AnalysisWritingSystems.Contains(writingSystem))
				Cache.ServiceLocator.WritingSystems.AnalysisWritingSystems.Add(writingSystem);
			return Cache.ServiceLocator.GetInstance<IReversalIndexRepository>().FindOrCreateIndexForWs(writingSystem.Handle);
		}

		private static string CreateReversalConfigDirectory()
		{
			var directory = Path.Combine(Path.GetTempPath(), ReversalConfigDirName);
			if (Directory.Exists(directory))
				Directory.Delete(directory, true);
			Directory.CreateDirectory(directory);
			return directory;
		}

		[Test]
		public void SyncReversalIndexGuidToConfiguration_SecondConfigurationOfSameWritingSystem_ReportsNoIndexChange()
		{
			var configDirectory = CreateReversalConfigDirectory();
			try
			{
				using (new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
				using (var docView = new TestXhtmlDocView())
				{
					CreateReversalIndex("en");
					var printConfig = Path.Combine(configDirectory, "en-print" + DictionaryConfigurationModel.FileExtension);
					var webonaryConfig = Path.Combine(configDirectory, "en-webonary" + DictionaryConfigurationModel.FileExtension);
					WriteReversalConfiguration(printConfig, "English-print", "en");
					WriteReversalConfiguration(webonaryConfig, "English-Webonary", "en");
					docView.SetPropertyTable(m_propertyTable);
					m_propertyTable.SetProperty("ReversalIndexPublicationLayout", printConfig, false);
					Assert.That(docView.SyncReversalIndexGuidToConfiguration(), Is.True,
						"Choosing the first configuration should select its reversal index");
					var guidAfterFirstChoice = m_propertyTable.GetStringProperty(ReversalIndexEntryUi.ReversalIndexGuidProperty, string.Empty);
					m_propertyTable.SetProperty("ReversalIndexPublicationLayout", webonaryConfig, false);

					// SUT
					var indexChanged = docView.SyncReversalIndexGuidToConfiguration();

					Assert.That(indexChanged, Is.False,
						"Both configurations use 'en', so the index does not change, no clerk reload follows, and the view must refresh right away");
					Assert.That(m_propertyTable.GetStringProperty(ReversalIndexEntryUi.ReversalIndexGuidProperty, string.Empty), Is.EqualTo(guidAfterFirstChoice));
				}
			}
			finally
			{
				Directory.Delete(configDirectory, true);
			}
		}

		[Test]
		public void SyncReversalIndexGuidToConfiguration_ConfigurationOfOtherWritingSystem_ReportsIndexChange()
		{
			var configDirectory = CreateReversalConfigDirectory();
			try
			{
				using (new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
				using (var docView = new TestXhtmlDocView())
				{
					CreateReversalIndex("en");
					var spanishIndex = CreateReversalIndex("es");
					var englishConfig = Path.Combine(configDirectory, "en" + DictionaryConfigurationModel.FileExtension);
					var spanishConfig = Path.Combine(configDirectory, "es" + DictionaryConfigurationModel.FileExtension);
					WriteReversalConfiguration(englishConfig, "English-print", "en");
					WriteReversalConfiguration(spanishConfig, "Spanish", "es");
					docView.SetPropertyTable(m_propertyTable);
					m_propertyTable.SetProperty("ReversalIndexPublicationLayout", englishConfig, false);
					docView.SyncReversalIndexGuidToConfiguration();
					m_propertyTable.SetProperty("ReversalIndexPublicationLayout", spanishConfig, false);

					// SUT
					var indexChanged = docView.SyncReversalIndexGuidToConfiguration();

					Assert.That(indexChanged, Is.True, "Switching writing systems selects a different reversal index");
					Assert.That(m_propertyTable.GetStringProperty(ReversalIndexEntryUi.ReversalIndexGuidProperty, string.Empty),
						Is.EqualTo(spanishIndex.Guid.ToString()));
				}
			}
			finally
			{
				Directory.Delete(configDirectory, true);
			}
		}

		[Test]
		public void TryGetReplacementReversalConfiguration_ConfigurationMatchesSelectedIndex_KeepsUserChoice()
		{
			var configDirectory = CreateReversalConfigDirectory();
			try
			{
				using (new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
				using (var docView = new TestXhtmlDocView())
				{
					CreateReversalIndex("en");
					var spanishIndex = CreateReversalIndex("es");
					var englishConfig = Path.Combine(configDirectory, "en" + DictionaryConfigurationModel.FileExtension);
					var spanishConfig = Path.Combine(configDirectory, "es" + DictionaryConfigurationModel.FileExtension);
					WriteReversalConfiguration(englishConfig, "English-print", "en");
					WriteReversalConfiguration(spanishConfig, "Spanish", "es");
					docView.SetPropertyTable(m_propertyTable);
					m_propertyTable.SetProperty("ReversalIndexPublicationLayout", spanishConfig, false);
					m_propertyTable.SetProperty(ReversalIndexEntryUi.ReversalIndexGuidProperty, spanishIndex.Guid.ToString(), false);

					// SUT: the clerk still holds an English entry while the switch to Spanish
					// is in flight
					string replacement;
					var needsRewrite = docView.TryGetReplacementReversalConfiguration("en", configDirectory, out replacement);

					Assert.That(needsRewrite, Is.False,
						"The configuration matches the selected index, so the choice the user made must not be overwritten");
					Assert.That(replacement, Is.Null);
				}
			}
			finally
			{
				Directory.Delete(configDirectory, true);
			}
		}

		[Test]
		public void TryGetReplacementReversalConfiguration_ConfigurationOfOtherIndex_IsReplaced()
		{
			var configDirectory = CreateReversalConfigDirectory();
			try
			{
				using (new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
				using (var docView = new TestXhtmlDocView())
				{
					CreateReversalIndex("en");
					var spanishIndex = CreateReversalIndex("es");
					var englishConfig = Path.Combine(configDirectory, "en" + DictionaryConfigurationModel.FileExtension);
					var spanishConfig = Path.Combine(configDirectory, "es" + DictionaryConfigurationModel.FileExtension);
					WriteReversalConfiguration(englishConfig, "English-print", "en");
					WriteReversalConfiguration(spanishConfig, "Spanish", "es");
					docView.SetPropertyTable(m_propertyTable);
					m_propertyTable.SetProperty("ReversalIndexPublicationLayout", englishConfig, false);
					m_propertyTable.SetProperty(ReversalIndexEntryUi.ReversalIndexGuidProperty, spanishIndex.Guid.ToString(), false);

					// SUT: following a link into a Spanish entry must still pull
					// the configuration across (FWR-1105)
					string replacement;
					var needsRewrite = docView.TryGetReplacementReversalConfiguration("es", configDirectory, out replacement);

					Assert.That(needsRewrite, Is.True);
					Assert.That(replacement, Is.EqualTo(spanishConfig));
				}
			}
			finally
			{
				Directory.Delete(configDirectory, true);
			}
		}

		[Test]
		public void SilentLayoutChange_SyncingGuidThenValidating_KeepsTheChosenConfiguration()
		{
			var configDirectory = CreateReversalConfigDirectory();
			try
			{
				using (new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
				using (var docView = new TestXhtmlDocView())
				{
					CreateReversalIndex("en");
					var spanishIndex = CreateReversalIndex("es");
					var englishConfig = Path.Combine(configDirectory, "en" + DictionaryConfigurationModel.FileExtension);
					var spanishConfig = Path.Combine(configDirectory, "es" + DictionaryConfigurationModel.FileExtension);
					WriteReversalConfiguration(englishConfig, "English-print", "en");
					WriteReversalConfiguration(spanishConfig, "Spanish", "es");
					docView.SetPropertyTable(m_propertyTable);
					m_propertyTable.SetProperty("ReversalIndexPublicationLayout", englishConfig, false);
					docView.SyncReversalIndexGuidToConfiguration();
					// The Configure dialog saves the Spanish choice with the broadcast
					// suppressed,
					// so the guid still names the English index at this point
					m_propertyTable.SetProperty("ReversalIndexPublicationLayout", spanishConfig, false);

					// SUT: what RefreshAllContent does when the dialog closes
					var indexChanged = docView.SyncReversalIndexGuidToConfiguration();

					Assert.That(indexChanged, Is.True, "The dialog's choice must move the selection to the Spanish index");
					Assert.That(m_propertyTable.GetStringProperty(ReversalIndexEntryUi.ReversalIndexGuidProperty, string.Empty),
						Is.EqualTo(spanishIndex.Guid.ToString()));
					string replacement;
					Assert.That(docView.TryGetReplacementReversalConfiguration("en", configDirectory, out replacement), Is.False,
						"The English entry the clerk still holds must not pull the configuration back to English");
				}
			}
			finally
			{
				Directory.Delete(configDirectory, true);
			}
		}

		#endregion

		#region Direct publication selection

		[Test]
		public void OnShowAllEntries_SelectsAllEntriesAndLoadsTheCurrentConfigurationOnce()
		{
			using (new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
			{
				CreatePublication("TestPub");
				using (var scenario = new PublicationScenario(Cache, "TestPub", "TestPub"))
				{
					// SUT
					scenario.View.OnShowAllEntries(null);

					Assert.That(scenario.SelectedPublication, Is.EqualTo(xWorksStrings.AllEntriesPublication));
					Assert.That(scenario.View.LoadedConfigurations, Is.EqualTo(new[] { scenario.ConfigurationPath }));
					Assert.That(scenario.Mediator.JobItems, Is.Zero, "the publication must change without a broadcast");
				}
			}
		}

		[Test]
		public void OnShowAllEntries_WhenAllEntriesIsSelected_LoadsNothing()
		{
			using (new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
			{
				CreatePublication("TestPub");
				using (var scenario = new PublicationScenario(Cache, "TestPub", xWorksStrings.AllEntriesPublication))
				{
					// SUT
					scenario.View.OnShowAllEntries(null);

					Assert.That(scenario.View.LoadedConfigurations, Is.Empty);
					Assert.That(scenario.Mediator.JobItems, Is.Zero);
				}
			}
		}

		[Test]
		public void ShowConfiguration_ExcludedPublicationSelected_MovesToAnIncludedOneAndLoadsOnce()
		{
			using (new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
			{
				CreatePublication("TestPub");
				CreatePublication("OtherPub");
				using (var scenario = new PublicationScenario(Cache, "TestPub", "OtherPub"))
				{
					// SUT
					scenario.View.ShowConfiguration(scenario.ConfigurationPath);

					Assert.That(scenario.SelectedPublication, Is.EqualTo("TestPub"));
					Assert.That(scenario.View.LoadedConfigurations, Is.EqualTo(new[] { scenario.ConfigurationPath }),
						"one load, of the configuration valid for the publication moved to");
					Assert.That(scenario.Mediator.JobItems, Is.Zero, "the publication must change without a broadcast");
				}
			}
		}

		[Test]
		public void ShowConfiguration_ValidConfigurationIsAnotherFile_LoadsOnlyTheValidOne()
		{
			using (new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
			{
				CreatePublication("TestPub");
				CreatePublication("OtherPub");
				using (var scenario = new PublicationScenario(Cache, "TestPub", "OtherPub"))
				using (var outsideConfig = TempFile.WithFilename(Path.Combine(Path.GetTempPath(),
					"OutsideTheProject" + DictionaryConfigurationModel.FileExtension)))
				{
					// Outside the project folder, so the publication's valid configuration is the
					// project one, not this file
					File.WriteAllText(outsideConfig.Path, ConfigurationTemplate.Replace("</Publications>",
						"<Publication>TestPub</Publication></Publications>"));
					scenario.PropertyTable.SetProperty("DictionaryPublicationLayout", outsideConfig.Path, false);

					// SUT
					scenario.View.ShowConfiguration(outsideConfig.Path);

					Assert.That(scenario.SelectedPublication, Is.EqualTo("TestPub"));
					Assert.That(scenario.View.LoadedConfigurations, Is.EqualTo(new[] { scenario.ConfigurationPath }),
						"the configuration passed in must not be loaded when the publication moved");
					Assert.That(scenario.PropertyTable.GetStringProperty("DictionaryPublicationLayout", null),
						Is.EqualTo(scenario.ConfigurationPath));
				}
			}
		}

		[Test]
		public void ShowConfiguration_AllEntriesSelected_KeepsAllEntriesAndLoadsOnce()
		{
			using (new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
			{
				CreatePublication("TestPub");
				using (var scenario = new PublicationScenario(Cache, "TestPub", xWorksStrings.AllEntriesPublication))
				{
					// SUT
					scenario.View.ShowConfiguration(scenario.ConfigurationPath);

					Assert.That(scenario.SelectedPublication, Is.EqualTo(xWorksStrings.AllEntriesPublication));
					Assert.That(scenario.View.LoadedConfigurations, Is.EqualTo(new[] { scenario.ConfigurationPath }));
				}
			}
		}

		private void CreatePublication(string name)
		{
			var publication = Cache.ServiceLocator.GetInstance<ICmPossibilityFactory>().Create();
			var enId = Cache.WritingSystemFactory.GetWsFromStr("en");
			Cache.LangProject.LexDbOA.PublicationTypesOA.PossibilitiesOS.Add(publication);
			publication.Name.set_String(enId, TsStringUtils.MakeString(name, enId));
		}

		/// <summary>
		/// A colleague registered so the Mediator queues broadcasts: with no colleague it
		/// discards them before queueing, and the job count would prove nothing.
		/// </summary>
		private sealed class ListeningColleague : IxCoreColleague
		{
			public void Init(Mediator mediator, PropertyTable propertyTable, XmlNode configurationParameters) { }
			public IxCoreColleague[] GetMessageTargets() => new IxCoreColleague[] { this };
			public bool ShouldNotCall => false;
			public int Priority => (int)ColleaguePriority.High;
		}

		/// <summary>
		/// A Dictionary-tool view on its own Mediator and PropertyTable, whose current
		/// configuration is a user configuration listing only the publication named at
		/// creation. Disposing it removes that configuration file.
		/// </summary>
		private sealed class PublicationScenario : IDisposable
		{
			public Mediator Mediator { get; }
			public PropertyTable PropertyTable { get; }
			public TestXhtmlDocView View { get; }
			public string ConfigurationPath => m_configuration.Path;
			public string SelectedPublication => PropertyTable.GetStringProperty("SelectedPublication", null);
			/// <summary>The view's main window once it listens.</summary>
			public StubWindow Window { get; } = new StubWindow();
			private readonly TempFile m_configuration;
			private ListlessClerk m_clerk;

			public PublicationScenario(LcmCache cache, string publicationInConfiguration, string selectedPublication)
			{
				Mediator = new Mediator();
				Mediator.AddColleague(new ListeningColleague());
				PropertyTable = new PropertyTable(Mediator);
				PropertyTable.SetProperty("cache", cache, false);
				var configDirectory = Path.Combine(LcmFileHelper.GetConfigSettingsDir(cache.ProjectId.ProjectFolder), "Dictionary");
				Directory.CreateDirectory(configDirectory);
				m_configuration = TempFile.WithFilename(Path.Combine(configDirectory,
					"OnlyOnePublication" + DictionaryConfigurationModel.FileExtension));
				File.WriteAllText(m_configuration.Path, ConfigurationTemplate.Replace("</Publications>",
					"<Publication>" + publicationInConfiguration + "</Publication></Publications>"));
				PropertyTable.SetProperty("currentContentControl", "lexiconDictionary", false);
				PropertyTable.SetProperty("DictionaryPublicationLayout", m_configuration.Path, false);
				PropertyTable.SetProperty("SelectedPublication", selectedPublication, false);
				View = new TestXhtmlDocView();
				View.SetConfigObjectName("Dictionary");
				View.SetMediator(Mediator);
				View.SetPropertyTable(PropertyTable);
			}

			/// <summary>
			/// Gives the view <see cref="Window"/> as its main window and a clerk, and has it
			/// subscribe as its Init does.
			/// </summary>
			public void StartListening()
			{
				PropertyTable.SetProperty("window", Window, false);
				m_clerk = new ListlessClerk(Mediator, PropertyTable);
				View.Clerk = m_clerk;
				View.SubscribeToMessages();
			}

			public void Dispose()
			{
				View.Dispose();
				m_clerk?.Dispose();
				Window.Dispose();
				m_configuration.Dispose();
				PropertyTable.Dispose();
				Mediator.Dispose();
			}
		}

		#endregion

		#region Jumping to a record

		[Test]
		public void OnJumpToRecord_InDictionary_ConfigurationChangeAfterwardsLoads()
		{
			using (new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
			{
				CreatePublication("TestPub");
				var entry = CreateEntryPublishedEverywhere();
				using (var scenario = new PublicationScenario(Cache, "TestPub", "TestPub"))
				{
					scenario.View.OnJumpToRecord(entry.Hvo);

					// SUT
					scenario.View.OnPropertyChanged("DictionaryPublicationLayout");

					Assert.That(scenario.View.LoadedConfigurations, Is.EqualTo(new[] { scenario.ConfigurationPath }));
				}
			}
		}

		[Test]
		public void OnJumpToRecord_OutsideDictionary_DefersTheNextLoad()
		{
			using (new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
			{
				CreatePublication("TestPub");
				var entry = Cache.ServiceLocator.GetInstance<ILexEntryFactory>().Create();
				using (var scenario = new PublicationScenario(Cache, "TestPub", "TestPub"))
				{
					// Lexicon Edit stands in for the tools that defer: it reads
					// Dictionary's configuration property, so the change below resolves.
					scenario.PropertyTable.SetProperty("currentContentControl", "lexiconEdit", false);
					scenario.View.OnJumpToRecord(entry.Hvo);

					// SUT
					scenario.View.OnPropertyChanged("DictionaryPublicationLayout");

					Assert.That(scenario.View.LoadedConfigurations, Is.Empty,
						"the load must wait until the clerk has moved");
					Assert.That(scenario.View.Warnings, Is.Empty, "only Dictionary warns about a hidden entry");
				}
			}
		}

		[Test]
		public void OnJumpToRecord_EntryNotInSelectedPublication_Warns()
		{
			using (new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
			{
				CreatePublication("TestPub");
				var entry = Cache.ServiceLocator.GetInstance<ILexEntryFactory>().Create();
				using (var scenario = new PublicationScenario(Cache, "TestPub", "TestPub"))
				{
					// SUT
					scenario.View.OnJumpToRecord(entry.Hvo);

					Assert.That(scenario.View.Warnings, Is.EqualTo(new[]
						{ DictionaryConfigurationController.ExclusionReasonCode.NotInPublication }));
				}
			}
		}

		[Test]
		public void OnJumpToRecord_EntryInSelectedPublication_DoesNotWarn()
		{
			using (new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
			{
				CreatePublication("TestPub");
				var entry = CreateEntryPublishedEverywhere();
				using (var scenario = new PublicationScenario(Cache, "TestPub", "TestPub"))
				{
					// SUT
					scenario.View.OnJumpToRecord(entry.Hvo);

					Assert.That(scenario.View.Warnings, Is.Empty);
				}
			}
		}

		[Test]
		public void OnJumpToRecord_TargetIsNotALexicalEntry_DoesNotWarn()
		{
			using (new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
			{
				CreatePublication("TestPub");
				// The sense's entry is out of the publication, so a check that resolved
				// the sense to its entry would warn.
				var entry = Cache.ServiceLocator.GetInstance<ILexEntryFactory>().Create();
				var sense = Cache.ServiceLocator.GetInstance<ILexSenseFactory>().Create();
				entry.SensesOS.Add(sense);
				using (var scenario = new PublicationScenario(Cache, "TestPub", "TestPub"))
				{
					// SUT
					scenario.View.OnJumpToRecord(sense.Hvo);

					Assert.That(scenario.View.Warnings, Is.Empty);
				}
			}
		}

		/// <summary>
		/// A new entry is published only in the main publication, so this one is put back
		/// into the rest.
		/// </summary>
		private ILexEntry CreateEntryPublishedEverywhere()
		{
			var entry = Cache.ServiceLocator.GetInstance<ILexEntryFactory>().Create();
			entry.DoNotPublishInRC.Clear();
			return entry;
		}

		#endregion

		#region Loading content once

		[TestCase(false)]
		[TestCase(true)]
		public void ShowConfiguration_AlreadyShowingItForThePublication_LoadsNothing(bool allEntries)
		{
			using (new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
			{
				CreatePublication("TestPub");
				var publication = allEntries ? xWorksStrings.AllEntriesPublication : "TestPub";
				using (var scenario = new PublicationScenario(Cache, "TestPub", publication))
				{
					scenario.View.ShowConfiguration(scenario.ConfigurationPath);

					// SUT
					scenario.View.ShowConfiguration(scenario.ConfigurationPath);

					Assert.That(scenario.View.LoadedConfigurations, Is.EqualTo(new[] { scenario.ConfigurationPath }));
				}
			}
		}

		[Test]
		public void OnShowAllEntries_ConfigurationShowingForAnotherPublication_LoadsItAgain()
		{
			using (new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
			{
				CreatePublication("TestPub");
				using (var scenario = new PublicationScenario(Cache, "TestPub", "TestPub"))
				{
					scenario.View.ShowConfiguration(scenario.ConfigurationPath);

					// SUT
					scenario.View.OnShowAllEntries(null);

					Assert.That(scenario.View.LoadedConfigurations,
						Is.EqualTo(new[] { scenario.ConfigurationPath, scenario.ConfigurationPath }));
				}
			}
		}

		[Test]
		public void SelectedPublicationChanged_ConfigurationShowingForAllEntries_LoadsItAgain()
		{
			using (new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
			{
				CreatePublication("TestPub");
				using (var scenario = new PublicationScenario(Cache, "TestPub", xWorksStrings.AllEntriesPublication))
				{
					scenario.View.ShowConfiguration(scenario.ConfigurationPath);
					scenario.PropertyTable.SetProperty("SelectedPublication", "TestPub", false);

					// SUT
					scenario.View.OnPropertyChanged("SelectedPublication");

					Assert.That(scenario.View.LoadedConfigurations,
						Is.EqualTo(new[] { scenario.ConfigurationPath, scenario.ConfigurationPath }));
				}
			}
		}

		#endregion

		#region Show Unused Items

		private static readonly string s_showUnusedItemsChanged =
			PropertyConstants.PropertyChanged(PropertyConstants.ShowFailingItems_lexiconClassifiedDictionary);

		[Test]
		public void ShowUnusedItemsChange_InTheViewsWindow_LoadsTheConfigurationAgain()
		{
			using (new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
			{
				CreatePublication("TestPub");
				using (var scenario = new PublicationScenario(Cache, "TestPub", "TestPub"))
				{
					scenario.StartListening();
					scenario.View.ShowConfiguration(scenario.ConfigurationPath);

					// SUT
					Publisher.Publish(new PublisherParameterObject(s_showUnusedItemsChanged, true, scenario.Window));

					Assert.That(scenario.View.LoadedConfigurations,
						Is.EqualTo(new[] { scenario.ConfigurationPath, scenario.ConfigurationPath }));
				}
			}
		}

		[Test]
		public void ShowUnusedItemsChange_InAnotherWindow_LoadsNothing()
		{
			using (new UndoableUnitOfWorkHelper(Cache.ActionHandlerAccessor, "doit", "undoit"))
			{
				CreatePublication("TestPub");
				using (var scenario = new PublicationScenario(Cache, "TestPub", "TestPub"))
				using (var otherWindow = new StubWindow())
				{
					scenario.StartListening();
					scenario.View.ShowConfiguration(scenario.ConfigurationPath);

					// SUT
					Publisher.Publish(new PublisherParameterObject(s_showUnusedItemsChanged, true, otherWindow));

					Assert.That(scenario.View.LoadedConfigurations, Is.EqualTo(new[] { scenario.ConfigurationPath }));
				}
			}
		}

		[Test]
		public void DisposedView_ListensNoLongerForShowUnusedItems()
		{
			using (var scenario = new PublicationScenario(Cache, "TestPub", "TestPub"))
			{
				scenario.StartListening();
				Assert.That(Subscriber.Subscriptions[s_showUnusedItemsChanged], Has.Count.EqualTo(1), "precondition");

				// SUT
				scenario.View.Dispose();

				Assert.That(Subscriber.Subscriptions.ContainsKey(s_showUnusedItemsChanged), Is.False);
			}
		}

		/// <summary>A main window as far as the property table and Pub/Sub can tell.</summary>
		private sealed class StubWindow : Form, IxWindow
		{
			public Mediator Mediator => null;
			public PropertyTable PropTable => null;
			public void SuspendIdleProcessing() { }
			public void ResumeIdleProcessing() { }
			public void SuspendWindowSizePersistence() { }
			public void ResumeWindowSizePersistence() { }
		}

		/// <summary>The entries clerk as far as the view's reload can tell.</summary>
		private sealed class ListlessClerk : RecordClerk
		{
			internal ListlessClerk(Mediator mediator, PropertyTable propertyTable)
			{
				m_mediator = mediator;
				m_propertyTable = propertyTable;
				m_id = "entries";
			}

			/// <summary>The base releases a record list this clerk never had.</summary>
			protected override void Dispose(bool disposing)
			{
				if (m_list != null)
					base.Dispose(disposing);
			}
		}

		#endregion

		private class TestXhtmlDocView : XhtmlDocView
		{
			/// <summary>The configurations the view loaded, in call order.</summary>
			internal readonly List<string> LoadedConfigurations = new List<string>();

			/// <summary>The reasons the view warned of a hidden entry, in call order.</summary>
			internal readonly List<DictionaryConfigurationController.ExclusionReasonCode> Warnings =
				new List<DictionaryConfigurationController.ExclusionReasonCode>();

			protected override void ShowContent(string configurationFile, bool allOnOnePage)
			{
				LoadedConfigurations.Add(configurationFile);
			}

			protected override void GiveSimpleWarning(DictionaryConfigurationController.ExclusionReasonCode xrc)
			{
				Warnings.Add(xrc);
			}

			internal void SetConfigObjectName(string name)
			{
				m_configObjectName = name;
			}

			internal void SetMediator(Mediator mediator)
			{
				m_mediator = mediator;
			}

			public void SetPropertyTable(PropertyTable propertyTable)
			{
				m_propertyTable = propertyTable;
			}
		}

		protected override void Init()
		{
			m_application = new MockFwXApp(new MockFwManager { Cache = Cache }, null, null);
			m_configFilePath = Path.Combine(FwDirectoryFinder.CodeDirectory, m_application.DefaultConfigurationPathname);
			m_window = new MockFwXWindow(m_application, m_configFilePath);
			((MockFwXWindow)m_window).Init(Cache); // initializes Mediator values
			m_propertyTable = m_window.PropTable;
		}

		#region IDisposable Section (aka keep Gendarme happy)
		~XhtmlDocViewTests()
		{
			Dispose(false);
		}
		public void Dispose()
		{
			Dispose(true);
			GC.SuppressFinalize(this);
		}

		protected virtual void Dispose(bool disposing)
		{
			System.Diagnostics.Debug.WriteLineIf(!disposing, "****** Missing Dispose() call for " + GetType().Name + ". ****** ");
			if(m_propertyTable != null)
				m_propertyTable.Dispose();
			if (m_window != null)
				m_window.Dispose();

			if (m_application != null)
				m_application.Dispose();

			if (m_mediator != null)
				m_mediator.Dispose();

			m_application = null;
			m_window = null;
			m_mediator = null;
		}
		#endregion
	}
}
