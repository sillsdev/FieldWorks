// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Core.Text;
using SIL.LCModel.DomainServices;
using SIL.TestUtilities;

namespace SIL.FieldWorks.XWorks
{
	/// <summary>
	/// Tests for the language and direction given to a string of several runs whose node
	/// has no writing system options.
	/// </summary>
	public partial class ConfiguredXHTMLGeneratorTests
	{
		private const string CustomStringName = "CustomString";
		private const string CustomStringPath = "/div[@class='lexentry']/span[@class='customstring']";
		private const string StringOfHebrew = "/span[@lang='he']";
		private const string RtlStringOfHebrew = StringOfHebrew + "/span[@dir='rtl']";
		private const string LtrStringOfEnglish = "/span[@lang='en']/span[@dir='ltr']";
		private const string HebrewRun = "/span[@lang='he']";
		private const string EnglishRun = "/span[@lang='en']";

		[Test]
		public void GenerateContentForEntry_NoWsOptions_RightToLeftRunsInLeftToRightDictionary_ShareOneWrapper()
		{
			var wsHe = EnsureHebrewExists(Cache);

			var result = GenerateCustomString(0, MakeThreeRunString(wsHe, wsHe), false);

			AssertThatXmlIn.String(result).HasSpecifiedNumberOfMatchesForXpath(
				CustomStringPath + RtlStringOfHebrew + HebrewRun, 3);
			AssertThatXmlIn.String(result).HasSpecifiedNumberOfMatchesForXpath(CustomStringPath + "//span[@dir]", 1);
		}

		[Test]
		public void GenerateContentForEntry_NoWsOptions_RightToLeftRunsInRightToLeftDictionary_HaveNoWrapper()
		{
			var wsHe = EnsureHebrewExists(Cache);

			var result = GenerateCustomString(0, MakeThreeRunString(wsHe, wsHe), true);

			AssertThatXmlIn.String(result).HasSpecifiedNumberOfMatchesForXpath(
				CustomStringPath + StringOfHebrew + HebrewRun, 3);
			AssertThatXmlIn.String(result).HasNoMatchForXpath(CustomStringPath + "//span[@dir]");
		}

		[Test]
		public void GenerateContentForEntry_NoWsOptions_LeftToRightRuns_TakeTheirOwnLanguage()
		{
			var result = GenerateCustomString(0, MakeThreeRunString(m_wsFr, m_wsFr), false);

			AssertThatXmlIn.String(result).HasSpecifiedNumberOfMatchesForXpath(
				CustomStringPath + "/span[@lang='fr']/span[@lang='fr']", 3);
			AssertThatXmlIn.String(result).HasNoMatchForXpath(CustomStringPath + "//span[@dir]");
		}

		[Test]
		public void GenerateContentForEntry_NoWsOptions_MixedRunsOfFieldWithoutWritingSystem_StayAnEnglishString()
		{
			var wsHe = EnsureHebrewExists(Cache);

			var result = GenerateCustomString(0, MakeThreeRunString(wsHe, m_wsEn), true);

			const string hebrewRunInEnglish = CustomStringPath + LtrStringOfEnglish + HebrewRun + "/span[@dir='rtl']";
			AssertThatXmlIn.String(result).HasSpecifiedNumberOfMatchesForXpath(hebrewRunInEnglish, 2);
			AssertThatXmlIn.String(result).HasSpecifiedNumberOfMatchesForXpath(
				CustomStringPath + LtrStringOfEnglish + EnglishRun, 1);
		}

		[Test]
		public void GenerateContentForEntry_NoWsOptions_LetterlessRunOfTheOtherDirection_LeavesRunsAgreeing()
		{
			var wsHe = EnsureHebrewExists(Cache);

			var result = GenerateCustomString(0, MakeThreeRunString(wsHe, m_wsEn, middle: " (2) "), false);

			AssertThatXmlIn.String(result).HasSpecifiedNumberOfMatchesForXpath(
				CustomStringPath + RtlStringOfHebrew + HebrewRun, 2);
			AssertThatXmlIn.String(result).HasSpecifiedNumberOfMatchesForXpath(
				CustomStringPath + RtlStringOfHebrew + EnglishRun + "/span[@dir='ltr']", 1);
		}

		[Test]
		public void GenerateContentForEntry_NoWsOptions_MixedRunsOfStringWithoutLetters_StayAnEnglishString()
		{
			var wsHe = EnsureHebrewExists(Cache);

			var result = GenerateCustomString(0, MakeThreeRunString(wsHe, m_wsEn, "1 ", "2", " 3"), true);

			AssertThatXmlIn.String(result).HasSpecifiedNumberOfMatchesForXpath(
				CustomStringPath + LtrStringOfEnglish + HebrewRun + "/span[@dir='rtl']", 2);
		}

		[Test]
		public void GenerateContentForEntry_NoWsOptions_MixedRunsOfVernacularFieldInLeftToRightDictionary_FollowTheField()
		{
			var result = WithHebrewAsDefaultVernacular(wsHe => GenerateCustomString(
				WritingSystemServices.kwsVern, MakeThreeRunString(wsHe, m_wsEn), false));

			AssertThatXmlIn.String(result).HasSpecifiedNumberOfMatchesForXpath(
				CustomStringPath + RtlStringOfHebrew + HebrewRun, 2);
			AssertThatXmlIn.String(result).HasSpecifiedNumberOfMatchesForXpath(
				CustomStringPath + RtlStringOfHebrew + EnglishRun + "/span[@dir='ltr']", 1);
			AssertThatXmlIn.String(result).HasSpecifiedNumberOfMatchesForXpath(CustomStringPath + "//span[@dir]", 2);
		}

		[Test]
		public void GenerateContentForEntry_NoWsOptions_MixedRunsOfVernacularFieldInRightToLeftDictionary_FollowTheField()
		{
			var result = WithHebrewAsDefaultVernacular(wsHe => GenerateCustomString(
				WritingSystemServices.kwsVern, MakeThreeRunString(wsHe, m_wsEn), true));

			AssertThatXmlIn.String(result).HasSpecifiedNumberOfMatchesForXpath(
				CustomStringPath + StringOfHebrew + HebrewRun, 2);
			AssertThatXmlIn.String(result).HasSpecifiedNumberOfMatchesForXpath(
				CustomStringPath + StringOfHebrew + EnglishRun + "/span[@dir='ltr']", 1);
			AssertThatXmlIn.String(result).HasSpecifiedNumberOfMatchesForXpath(CustomStringPath + "//span[@dir]", 1);
		}

		[Test]
		public void GenerateContentForEntry_NoWsOptions_MixedRunsOfFieldNamingOneWritingSystem_FollowTheField()
		{
			var wsHe = EnsureHebrewExists(Cache);

			var result = GenerateCustomString(wsHe, MakeThreeRunString(wsHe, m_wsEn), false);

			AssertThatXmlIn.String(result).HasSpecifiedNumberOfMatchesForXpath(
				CustomStringPath + RtlStringOfHebrew + HebrewRun, 2);
			AssertThatXmlIn.String(result).HasSpecifiedNumberOfMatchesForXpath(
				CustomStringPath + RtlStringOfHebrew + EnglishRun + "/span[@dir='ltr']", 1);
		}

		[Test]
		public void GenerateContentForEntry_NoWsOptions_LeftToRightRunsOfRightToLeftField_StayLeftToRight()
		{
			var result = WithHebrewAsDefaultVernacular(wsHe => GenerateCustomString(
				WritingSystemServices.kwsVern, MakeThreeRunString(m_wsEn, m_wsEn), true));

			AssertThatXmlIn.String(result).HasSpecifiedNumberOfMatchesForXpath(
				CustomStringPath + LtrStringOfEnglish + EnglishRun, 3);
			AssertThatXmlIn.String(result).HasSpecifiedNumberOfMatchesForXpath(CustomStringPath + "//span[@dir]", 1);
		}

		[Test]
		public void GenerateContentForEntry_NoWsOptions_RunsThatAgreeWithAnalysisField_TakeTheFieldLanguage()
		{
			var result = GenerateCustomString(WritingSystemServices.kwsAnal, MakeThreeRunString(m_wsFr, m_wsFr), false);

			AssertThatXmlIn.String(result).HasSpecifiedNumberOfMatchesForXpath(
				CustomStringPath + "/span[@lang='en']/span[@lang='fr']", 3);
		}

		[Test]
		public void GenerateContentForEntry_NoWsOptions_RightToLeftParagraphOfAnalysisField_SharesOneWrapper()
		{
			const string fieldName = "CustomParagraphs";
			var wsHe = EnsureHebrewExists(Cache);
			using (var customField = new CustomFieldForTest(Cache, fieldName, LexEntryTags.kClassId,
				WritingSystemServices.kwsAnal, CellarPropertyType.OwningAtomic, Guid.Empty))
			{
				var mainEntryNode = MainEntryNodeWith(new ConfigurableDictionaryNode
				{
					FieldDescription = fieldName,
					IsCustomField = true
				});
				var entry = CreateInterestingLexEntry(Cache);
				var text = CreateMultiParaText("unused", Cache);
				((IStTxtPara)text.ParagraphsOS[0]).Contents = MakeThreeRunString(wsHe, wsHe);
				Cache.MainCacheAccessor.SetObjProp(entry.Hvo, customField.Flid, text.Hvo);

				var result = ConfiguredLcmGenerator.GenerateContentForEntry(entry, mainEntryNode, null, DefaultSettings).ToString();

				AssertThatXmlIn.String(result).HasSpecifiedNumberOfMatchesForXpath(
					"/div[@class='lexentry']/div" + RtlStringOfHebrew + HebrewRun, 3);
			}
		}

		[Test]
		public void GenerateContentForEntry_NoWsOptions_RightToLeftRunsOfModelField_ShareOneWrapper()
		{
			var wsHe = EnsureHebrewExists(Cache);
			var sensesNode = new ConfigurableDictionaryNode
			{
				FieldDescription = "Senses",
				Children = new List<ConfigurableDictionaryNode>
				{
					new ConfigurableDictionaryNode { FieldDescription = "ScientificName" }
				}
			};
			var mainEntryNode = MainEntryNodeWith(sensesNode);
			var entry = CreateInterestingLexEntry(Cache);
			entry.SensesOS[0].ScientificName = MakeThreeRunString(wsHe, wsHe);

			var result = ConfiguredLcmGenerator.GenerateContentForEntry(entry, mainEntryNode, null, DefaultSettings).ToString();

			AssertThatXmlIn.String(result).HasSpecifiedNumberOfMatchesForXpath(
				"//span[@class='sense']/span[@class='scientificname']" + RtlStringOfHebrew + HebrewRun, 3);
		}

		[Test]
		public void GenerateContentForEntry_NoWsOptions_MixedRunsOfFieldOnReferencedEntry_FollowTheField()
		{
			var variantsNode = new ConfigurableDictionaryNode
			{
				FieldDescription = "VariantFormEntryBackRefs",
				CSSClassNameOverride = "vars",
				Children = new List<ConfigurableDictionaryNode>
				{
					new ConfigurableDictionaryNode
					{
						FieldDescription = "OwningEntry",
						SubField = CustomStringName,
						IsCustomField = true
					}
				}
			};
			var mainEntryNode = MainEntryNodeWith(variantsNode);
			using (var customField = new CustomFieldForTest(Cache, CustomStringName, LexEntryTags.kClassId,
				WritingSystemServices.kwsVern, CellarPropertyType.String, Guid.Empty))
			{
				var entry = CreateInterestingLexEntry(Cache);
				var variant = CreateInterestingLexEntry(Cache);
				CreateVariantForm(Cache, entry, variant);

				var result = WithHebrewAsDefaultVernacular(wsHe =>
				{
					Cache.MainCacheAccessor.SetString(variant.Hvo, customField.Flid, MakeThreeRunString(wsHe, m_wsEn));
					return ConfiguredLcmGenerator.GenerateContentForEntry(entry, mainEntryNode, null, DefaultSettings).ToString();
				});

				const string fieldPath = "/div[@class='lexentry']/span[@class='vars']/span[@class='var']"
					+ "/span[@class='owningentry_customstring']";
				AssertThatXmlIn.String(result).HasSpecifiedNumberOfMatchesForXpath(
					fieldPath + RtlStringOfHebrew + HebrewRun, 2);
			}
		}

		[Test]
		public void GenerateContentForEntry_NoWsOptions_MixedRunsOfFieldOnSenseOrEntry_FollowTheField()
		{
			const string relationType = "SomeType";
			var targetsNode = new ConfigurableDictionaryNode
			{
				FieldDescription = "ConfigTargets",
				Children = new List<ConfigurableDictionaryNode>
				{
					new ConfigurableDictionaryNode { FieldDescription = CustomStringName, IsCustomField = true }
				}
			};
			var relationsNode = new ConfigurableDictionaryNode
			{
				FieldDescription = "MinimalLexReferences",
				CSSClassNameOverride = "mlrs",
				Children = new List<ConfigurableDictionaryNode> { targetsNode }
			};
			var mainEntryNode = MainEntryNodeWith(relationsNode);
			using (var customField = new CustomFieldForTest(Cache, CustomStringName, LexEntryTags.kClassId,
				WritingSystemServices.kwsVern, CellarPropertyType.String, Guid.Empty))
			{
				var entry = CreateInterestingLexEntry(Cache);
				var target = CreateInterestingLexEntry(Cache);
				CreateLexicalReference(Cache, entry, target, relationType);
				var relation = Cache.LangProject.LexDbOA.ReferencesOA.PossibilitiesOS.First(
					r => r.Name.BestAnalysisAlternative.Text == relationType);
				relationsNode.DictionaryNodeOptions = new DictionaryNodeListOptions
				{
					ListId = DictionaryNodeListOptions.ListIds.Entry,
					Options = DictionaryDetailsControllerTests.ListOfEnabledDNOsFromStrings(new[] { relation.Guid.ToString() })
				};

				var result = WithHebrewAsDefaultVernacular(wsHe =>
				{
					Cache.MainCacheAccessor.SetString(target.Hvo, customField.Flid, MakeThreeRunString(wsHe, m_wsEn));
					return ConfiguredLcmGenerator.GenerateContentForEntry(entry, mainEntryNode, null, DefaultSettings).ToString();
				});

				AssertThatXmlIn.String(result).HasSpecifiedNumberOfMatchesForXpath(
					"//span[@class='configtarget']/span[@class='customstring']" + RtlStringOfHebrew + HebrewRun, 2);
			}
		}

		[Test]
		public void GenerateContentForEntry_NoWsOptions_RightToLeftRunsInTableCell_ShareOneWrapper()
		{
			var wsHe = EnsureHebrewExists(Cache);
			var table = TsStringUtils.MakeString(@"\tr \tc1 ", m_wsEn).GetBldr();
			table.ReplaceTsString(table.Length, table.Length, MakeThreeRunString(wsHe, wsHe));

			var result = GenerateCustomString(0, table.GetString(), false);

			AssertThatXmlIn.String(result).HasSpecifiedNumberOfMatchesForXpath(
				CustomStringPath + "/table/tbody/tr/td" + RtlStringOfHebrew + HebrewRun, 3);
		}

		/// <summary>
		/// Makes a string of three runs. The middle run has a character style, which keeps it
		/// apart from neighbours in its own writing system.
		/// </summary>
		private static ITsString MakeThreeRunString(int outerWs, int middleWs, string first = "first ",
			string middle = "middle", string last = " last")
		{
			var bldr = TsStringUtils.MakeString(first, outerWs).GetBldr();
			bldr.ReplaceTsString(bldr.Length, bldr.Length, TsStringUtils.MakeString(middle, middleWs));
			bldr.ReplaceTsString(bldr.Length, bldr.Length, TsStringUtils.MakeString(last, outerWs));
			bldr.SetStrPropValue(first.Length, first.Length + middle.Length, (int)FwTextPropType.ktptNamedStyle, "Strong");
			var result = bldr.GetString();
			Assert.That(result.RunCount, Is.EqualTo(3), "The test needs a string of three runs");
			return result;
		}

		private static ConfigurableDictionaryNode MainEntryNodeWith(ConfigurableDictionaryNode child)
		{
			var mainEntryNode = new ConfigurableDictionaryNode
			{
				FieldDescription = "LexEntry",
				Children = new List<ConfigurableDictionaryNode> { child }
			};
			CssGeneratorTests.PopulateFieldsForTesting(mainEntryNode);
			return mainEntryNode;
		}

		/// <summary>
		/// Generates an entry whose only content is a custom single-string field.
		/// <paramref name="wsSelector"/> is the writing system that the field's definition
		/// names, or 0 for none.
		/// </summary>
		private string GenerateCustomString(int wsSelector, ITsString value, bool rightToLeft)
		{
			using (var customField = new CustomFieldForTest(Cache, CustomStringName, LexEntryTags.kClassId,
				wsSelector, CellarPropertyType.String, Guid.Empty))
			{
				var mainEntryNode = MainEntryNodeWith(new ConfigurableDictionaryNode
				{
					FieldDescription = CustomStringName,
					IsCustomField = true
				});
				var entry = CreateInterestingLexEntry(Cache);
				Cache.MainCacheAccessor.SetString(entry.Hvo, customField.Flid, value);
				var settings = new ConfiguredLcmGenerator.GeneratorSettings(Cache, m_propertyTable, false, false, null,
					rightToLeft);
				return ConfiguredLcmGenerator.GenerateContentForEntry(entry, mainEntryNode, null, settings).ToString();
			}
		}

		/// <summary>
		/// Generates while Hebrew, a right-to-left writing system, is the default vernacular.
		/// </summary>
		/// <param name="generate">Takes the handle of Hebrew and returns the content it
		/// generates.</param>
		private string WithHebrewAsDefaultVernacular(Func<int, string> generate)
		{
			var wsHe = EnsureHebrewExists(Cache);
			var writingSystems = Cache.ServiceLocator.WritingSystems;
			var originalVernacular = writingSystems.DefaultVernacularWritingSystem;
			try
			{
				writingSystems.DefaultVernacularWritingSystem = Cache.ServiceLocator.WritingSystemManager.Get(wsHe);
				return generate(wsHe);
			}
			finally
			{
				writingSystems.DefaultVernacularWritingSystem = originalVernacular;
			}
		}
	}
}
