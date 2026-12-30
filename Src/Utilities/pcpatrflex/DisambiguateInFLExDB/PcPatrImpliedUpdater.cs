// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using SIL.LCModel;
using SIL.LCModel.Infrastructure;
using SIL.LCModel.Utils;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SIL.DisambiguateInFLExDB
{
	public class PcPatrImpliedUpdater
	{
		public LcmCache Cache { get; set; }
		public ICmPossibilityList CustomSenseList { get; set; }
		public FieldDescription CustomFieldImplied { get; set; }
		List<ICmPossibility> possibilities = new List<ICmPossibility>();

		public PcPatrImpliedUpdater(LcmCache cache, FLExDBExtractor extractor, FieldDescription customFieldImplied)
		{
			Cache = cache;
			CustomFieldImplied = customFieldImplied;
			CustomSenseList = extractor.FindCustomList(PcPatrConstants.PcPatrFeatureDescriptorList);
		}
		public void UpdateSense(ILexSense sense)
		{
			possibilities.Clear();
			string cat = "";
			IFsFeatStruc fs = null;
			var msa = sense.MorphoSyntaxAnalysisRA;
			switch (msa.ClassID)
			{
				case MoStemMsaTags.kClassId:
					var mStem = msa as IMoStemMsa;
					cat = GetCategoryOfStemMsa(mStem);
					fs = mStem.MsFeaturesOA;
					GetCategoryOfStemMsa(mStem);
					break;
				case MoInflAffMsaTags.kClassId:
					var mInfl = msa as IMoInflAffMsa;
					cat = mInfl?.PartOfSpeechRA?.Guid.ToString();
					fs = mInfl?.InflFeatsOA;
					break;
				case MoDerivAffMsaTags.kClassId:
					var mDeriv = msa as IMoDerivAffMsa;
					cat = mDeriv.ToPartOfSpeechRA?.Guid.ToString();
					fs = mDeriv.ToMsFeaturesOA;
					break;
				case MoUnclassifiedAffixMsaTags.kClassId:
					var mUn = msa as IMoUnclassifiedAffixMsa;
					cat = mUn.PartOfSpeechRA?.Guid.ToString();
					break;
			}
			CollectFeatureDescriptors(cat, fs, possibilities);
			SetImpliedPcPatrFeatureTemplates(sense, possibilities);
		}
		private string GetCategoryOfStemMsa(IMoStemMsa mStem)
		{
			string cat = "";
			if (mStem != null)
			{
				cat = mStem.PartOfSpeechRA?.Guid.ToString();
				var entry = mStem.Owner as ILexEntry;
				if (entry != null)
				{
					if (entry.AllAllomorphs.Any(form => form.MorphTypeRA?.Guid == MoMorphTypeTags.kguidMorphEnclitic
						|| form.MorphTypeRA?.Guid == MoMorphTypeTags.kguidMorphProclitic))
					{
						// ignore category for proclitics and enclitics since they can conflict
						// with the category of the stem to which they attach.
						cat = "";
					}
				}
			}
			return cat;
		}
		private void CollectFeatureDescriptors(string cat, IFsFeatStruc fs, List<ICmPossibility> possibilities)
		{
			if (cat != null)
				MapValueToPcPatrTemplate(cat, FLExCatToPcpatrTemplate, possibilities);
			if (fs != null)
			{
				List<FeatureDefnValueType> results = new List<FeatureDefnValueType>();
				Guid type = Guid.Empty;
				FindFeatureDefnValueTypes(fs, results, type);
				foreach (var result in results)
				{
					var defn = result.DefnGuid.ToString();
					var value = result.ValueGuid.ToString();
					switch (defn.ToString())
					{
						case kCaseGuid:
							MapValueToPcPatrTemplate(value, FLExCaseToPcPatrTemplate, possibilities);
							break;
						case kGenderGuid:
							MapValueToPcPatrTemplate(value, FLExGenderToPcPatrTemplate, possibilities);
							break;
						case kNumberGuid:
							MapValueToPcPatrTemplate(value, FLExNumberToPcPatrTemplate, possibilities);
							break;
					}
				}
			}
		}

		private void MapValueToPcPatrTemplate(string value, Dictionary<string, string> dictionary, List<ICmPossibility> possibilities)
		{
			if (dictionary.TryGetValue(value, out var fd))
			{
				var fds = fd.Split(' ');
				foreach (string s in fds)
				{
					var item = CustomSenseList.PossibilitiesOS.FirstOrDefault(ps => ps.Name.AnalysisDefaultWritingSystem.Text == s);
					possibilities.Add((ICmPossibility)item);
				}
			}
		}
		private void FindFeatureDefnValueTypes(IFsFeatStruc fs, List<FeatureDefnValueType> results, Guid type)
		{
			if (fs != null)
			{
				var featSpecs = fs.FeatureSpecsOC;
				foreach (var feat in featSpecs)
				{
					switch (feat.ClassID)
					{
						case FsClosedFeatureTags.kClassId:
							break;
						case FsClosedValueTags.kClassId:
							var fclv = feat as IFsClosedValue;
							if (fclv != null)
							{
								var cvFeat = fclv.FeatureRA;
								var cvValue = fclv.ValueRA;
								string value = cvValue?.Abbreviation?.AnalysisDefaultWritingSystem.Text;
								FeatureDefnValueType fdvt = new FeatureDefnValueType(cvFeat.Guid, cvValue.Guid, type);
								results.Add(fdvt);
							}
							break;
						case FsComplexFeatureTags.kClassId:
							break;
						case FsComplexValueTags.kClassId:
							var fcov = feat as IFsComplexValue;
							if (fcov != null)
							{
								var featDefn = fcov.FeatureRA;
								var fsValue = fcov.ValueOA as IFsFeatStruc;
								type = featDefn.Guid;
								FindFeatureDefnValueTypes(fsValue, results, type);
							}
							break;
					}
				}
			}
		}
		public void SetImpliedPcPatrFeatureTemplates(ILexSense sense,
			IEnumerable<ICmPossibility> selectedPossibilities)
		{
			var mdc = Cache.MetaDataCacheAccessor;
			int flid = mdc.GetFieldId(sense.ClassName, CustomFieldImplied.Name, true);
			int[] newHvos = selectedPossibilities?.Where(p => p != null).Select(p => p.Hvo).ToArray() ?? Array.Empty<int>();
			var sda = Cache.DomainDataByFlid;
			// 1. Clear existing items in the collection
			int existingCount = sda.get_VecSize(sense.Hvo, flid);
			if (existingCount > 0)
			{
				using var existingPtr = MarshalEx.ArrayToNative<int>(existingCount);
				sda.VecProp(sense.Hvo, flid, existingCount, out int actualCount, existingPtr);
				sda.Replace(sense.Hvo, flid, 0, actualCount, Array.Empty<int>(), 0);
			}
			// 2. Add new items
			if (newHvos.Length > 0)
			{
				sda.Replace(sense.Hvo, flid, 0, 0, newHvos, newHvos.Length);
			}
		}
		public void SetImpliedPcPatrFeatureTemplatesInUOW(
			ILexSense sense,
			IEnumerable<ICmPossibility> selectedPossibilities)
		{
			UndoableUnitOfWorkHelper.Do(
				$"Update {CustomFieldImplied.Name}",
				$"Update {CustomFieldImplied.Name}",
				Cache.ActionHandlerAccessor,
				() =>
				{
					SetImpliedPcPatrFeatureTemplates(sense, possibilities);
				});
		}
		public void UpdateAllSenses()
		{
			UndoableUnitOfWorkHelper.Do(
				DisambiguateFLExDB_Strings.ksUndoPcPatrImpliedSetting,
				DisambiguateFLExDB_Strings.ksRedoPcPatrImpliedSetting,
				Cache.ActionHandlerAccessor,
				() =>
				{
					foreach (var entry in Cache.LangProject.LexDbOA.Entries)
					{
						foreach (var sense in entry.SensesOS)
						{
							UpdateSense(sense);
						}
					}
				});
		}
		const string kCaseGuid = "355e91ca-a06b-4a1d-8c6a-d3f3a20c1fd8";
		const string kAblativeCaseGuid = "9d974164-6546-4571-9c3e-0b702f8f2531";
		const string kAbsolutiveCaseGuid = "da829cbc-09ab-4df3-8d63-e6dfac166694";
		const string kAccusativeCaseGuid = "83b78f5d-b95e-440e-b92a-88ee525d4aad";
		const string kDativeCaseGuid = "7243604f-8808-4f83-b05b-da14cdc5a80e";
		const string kErgativeCaseGuid = "0659ff71-b681-4ed3-8c42-0be6921a1d76";
		const string kGenitiveCaseGuid = "9c4338e3-79a7-4a9e-bd7a-2b20a8b5a04f";
		const string kInstrumentalCaseGuid = "704b6c36-8bc9-49ea-874d-6c21d2b236a9";
		const string kLocativeCaseGuid = "0799fd1b-c3f7-4a1c-a579-c8fbec190443";
		const string kNominativeCaseGuid = "512d7a86-0dab-4575-922b-bfde64d419cb";
		const string kObliqueCaseGuid = "fd2397a7-143a-48f2-920b-a5758208bcb6";
		const string kVocativeCaseGuid = "67372b69-3646-4bd9-b9fe-59e7aebea493";

		public static readonly Dictionary<string, string> FLExCaseToPcPatrTemplate = new Dictionary<string, string>
		{
			{ kAblativeCaseGuid, "ablative" },
			{ kAbsolutiveCaseGuid, "absolutive" },
			{ kAccusativeCaseGuid, "accusative" },
			{ kDativeCaseGuid, "dative" },
			{ kErgativeCaseGuid, "ergative" },
			{ kGenitiveCaseGuid, "genitive" },
			{ kInstrumentalCaseGuid, "instrumental" },
			{ kLocativeCaseGuid, "locative" },
			{ kNominativeCaseGuid, "nominative" }, // nom
			{ kObliqueCaseGuid, "oblique" },
			{ kVocativeCaseGuid, "vocative" }
		};
		const string kAdjectiveCatGuid = "30d07580-5052-4d91-bc24-469b8b2d7df9";
		const string kAdpositionCatGuid = "ae115ea8-2cd7-4501-8ae7-dc638e4f17c5";
		const string kAdverbCatGuid = "46e4fe08-ffa0-4c8b-bf98-2c56f38904d9";
		const string kArticleCatGuid = "af3f65de-b0d5-4243-a196-53b67bd6a4df";
		const string kCardinalNumeralCatGuid = "a5311f3b-ff98-47d2-8ece-b1aca03a8bbd";
		const string kClassifierCatGuid = "31616603-aadd-47af-a710-cb565fbbbd57";
		const string kConnectiveCatGuid = "6e0682a7-efd4-43c9-b083-22c4ce245419";
		const string kCoordinatingConnectiveCatGuid = "75ac4332-a445-4ce8-918e-b27b04073745";
		const string kCopulativeCatGuid = "55f2a00e-5f07-4ace-8a44-8794ed1a38a8";
		const string kCorrelativeConnectiveCatGuid = "2d7a5bc6-bbc7-4be9-a036-3d046dbc65f7";
		const string kDefiniteArticleCatGuid = "92ab3e14-e1af-4e7f-8492-e37a1f386e3f";
		const string kDemonstrativeCatGuid = "093264d7-06c3-42e1-bc4d-5a965ce63887";
		const string kDeterminerCatGuid = "6df1c8ee-5530-4180-99e8-be2afab0f60d";
		const string kDistributiveNumeralCatGuid = "b330eb7d-f43d-4531-846e-5cd5820851ad";
		const string kDitransitiveVerbCatGuid = "efadf1d3-580a-4e4b-a94c-3f1d6e59c5fc";
		const string kEmphaticPronounCatGuid = "98f5507f-bf51-43e4-8e08-e066c36c6d6e";
		const string kExistentialMarkerCatGuid = "25b2ef8c-d87e-4868-898c-8f5375afeeb3";
		const string kExpletiveCatGuid = "cc60cb18-5067-442b-a740-d3b913b2610a";
		const string kIndefiniteArticleCatGuid = "d07c625d-ff8b-4c4e-99be-e32b2924626e";
		const string kIndefinitePronounCatGuid = "b5d9ab85-fa93-4d6a-892b-837efb299ef7";
		const string kInterjectionCatGuid = "d32dff62-4117-4762-a887-96478406769b";
		const string kInterrogativeProformCatGuid = "e5e7d0cb-36c5-497d-831c-cb614e283d7c";
		const string kIntransitiveVerbCatGuid = "4459ff09-9ee0-4b50-8787-ae40fd76d3b7";
		const string kMultiplicativeNumeralCatGuid = "1c030229-affa-4729-9773-878100c1fd28";
		const string kNominalCatGuid = "085360ef-166c-4324-a5c4-5f4d8eabf75a";
		const string kNounCatGuid = "a8e41fd3-e343-4c7c-aa05-01ea3dd5cfb5";
		const string kNounClassifierCatGuid = "131209ac-b8f1-44aa-b4f0-9a983e3d5bad";
		const string kNumeralCatGuid = "e680330e-2b41-4bec-b96b-514743c47cae";
		const string kOrdinalNumeralCatGuid = "3d9d43d6-527c-4e79-be00-82cf2d0fd9bd";
		const string kParticipleCatGuid = "83fdec31-e15b-40e7-bcd2-69134c5a0fcd";
		const string kPartitiveNumeralCatGuid = "0e652cc3-ef08-4cb1-8b73-a68ebd8e7c04";
		const string kPersonalPronounCatGuid = "2fad3a89-47d7-472a-a8cc-270e7e3e0239";
		const string kPossessivePronounCatGuid = "64e3b502-90f5-4df0-9212-65f6e5c96c30";
		const string kPostpositionCatGuid = "18f1b2b8-0ce3-4889-90e9-003fed6a969f";
		const string kPrepositionCatGuid = "923e5aed-d84a-48b0-9b7a-331c1336864a";
		const string kProAdjectiveCatGuid = "e28bb667-fcaa-4c6e-944b-9b90683a2570";
		const string kProAdverbCatGuid = "d599dd69-b445-4627-a7f3-b9647abdb905";
		const string kProFormCatGuid = "a4fc78d6-7591-4fb3-8edd-82f10ae3739d";
		const string kPronounCatGuid = "a3274cfd-225f-45fd-8851-a7b1a1e1037a";
		const string kProperNounCatGuid = "a8d31dff-1cdd-4bc7-ab3a-befef67711c2";
		const string kQuantifierCatGuid = "a4a759b4-5a10-4d7a-80a3-accf5bd840b1";
		const string kQuestionParticleCatGuid = "07455e91-118a-4d7d-848c-39bedd355a3d";
		const string kReciprocalPronounCatGuid = "d9a90c6c-3575-4937-bfaf-b3585a1954a9";
		const string kReflexivePronounCatGuid = "605c54f9-a81f-4bca-8d8c-a6fb08c29676";
		const string kRelativePronounCatGuid = "3f9bffe2-da9b-42fa-afbd-d7ca8bca7d4a";
		const string kRelativizerCatGuid = "c5f222a3-e1aa-4250-b196-d94f0eb0d47b";
		const string kSubordinatingConnectiveCatGuid = "09052f32-bf65-400a-8179-6a1c54ef30c9";
		const string kSubstantiveCatGuid = "584412e9-3a96-4251-99e2-438f1394432e";
		const string kTransitiveVerbCatGuid = "54712931-442f-42d5-8634-f12bd2e310ce";
		const string kVerbCatGuid = "86ff66f6-0774-407a-a0dc-3eeaf873daf7";
		public static readonly Dictionary<string, string> FLExCatToPcpatrTemplate = new Dictionary<string, string>
	{
			{ kAdjectiveCatGuid, "Adj" },
			{ kAdpositionCatGuid, "P" },
			{ kAdverbCatGuid, "Adv" },
			{ kArticleCatGuid, "Art" },
			{ kCardinalNumeralCatGuid, "Num" },
			{ kClassifierCatGuid, "Class" },
			// complementizer cannot be included because PAWS uses it for something else
			{ kConnectiveCatGuid, "Conj" },
			{ kCoordinatingConnectiveCatGuid, "Conj" },
			{ kCopulativeCatGuid, "V copular" },
			{ kCorrelativeConnectiveCatGuid, "Conj" },
			{ kDefiniteArticleCatGuid, "Art definite" },
			{ kDemonstrativeCatGuid, "Dem" },
			{ kDeterminerCatGuid, "Det" },
			{ kDistributiveNumeralCatGuid, "Num" },
			{ kDitransitiveVerbCatGuid, "V ditransitive" },
			{ kEmphaticPronounCatGuid, "Pron emphatic" },
			{ kExistentialMarkerCatGuid, "Adv exist" },
			{ kExpletiveCatGuid, "expletive" },
			// gerund cannot be included because PAWS uses it for something else
			{ kIndefiniteArticleCatGuid, "Art indefinite" },
			{ kIndefinitePronounCatGuid, "Pron indefinite" },
			{ kInterjectionCatGuid, "Intj" },
			{ kInterrogativeProformCatGuid, "Pron wh" },
			{ kIntransitiveVerbCatGuid, "V intransitive" },
			{ kMultiplicativeNumeralCatGuid, "Num" },
			{ kNominalCatGuid, "N" },
			{ kNounCatGuid, "N" },
			{ kNounClassifierCatGuid, "Class" },
			{ kNumeralCatGuid, "Num" },
			{ kOrdinalNumeralCatGuid, "Num ordinal" },
			{ kParticipleCatGuid, "V participle" },
			{ kPartitiveNumeralCatGuid, "Num" },
			{ kPersonalPronounCatGuid, "Pron" },
			{ kPossessivePronounCatGuid, "Pron possessive" },
			{ kPostpositionCatGuid, "P PP-final" },
			{ kPrepositionCatGuid, "P PP-initial" },
			{ kProAdjectiveCatGuid, "Adj wh" },
			{ kProAdverbCatGuid, "Adv wh" },
			{ kProFormCatGuid, "Pron" },
			{ kPronounCatGuid, "Pron" },
			{ kProperNounCatGuid, "N proper" },
			{ kQuantifierCatGuid, "Q" },
			{ kQuestionParticleCatGuid, "C question" },
			{ kReciprocalPronounCatGuid, "Pron reciprocal" },
			{ kReflexivePronounCatGuid, "Pron reflexive" },
			{ kRelativePronounCatGuid, "C relative" },
			{ kRelativizerCatGuid, "C relative" },
			{ kSubordinatingConnectiveCatGuid, "Conj" },
			{ kSubstantiveCatGuid, "N" },
			{ kTransitiveVerbCatGuid, "V transitive" },
			{ kVerbCatGuid, "V" }
		};
		const string kGenderGuid = "a5895ac5-7555-4a99-bd08-6b1136677ec5";
		const string kFeminineGenderGuid = "3f27d4cb-cae0-47a5-84d2-74a6bc685574";
		const string kMasculineGenderGuid = "625351e4-bcb7-45ea-886a-02fa6354ac90";
		const string kNeuterGenderGuid = "ea7f77d8-04fa-44e5-b034-8a170b3bc99e";

		public static readonly Dictionary<string, string> FLExGenderToPcPatrTemplate = new Dictionary<string, string>
		{
			{ kFeminineGenderGuid, "feminine" },
			{ kMasculineGenderGuid, "masculine" },
			{ kNeuterGenderGuid, "neuter" }
		};
		const string kNumberGuid = "bd1d7f21-7cf2-44c9-a952-69d218bc1028";
		const string kDualNumberGuid = "7187a38f-d5f3-43cb-b36d-3fe3de866fd9";
		const string kPluralNumberGuid = "d95676b2-3b38-401e-bdfa-e8f076b3394d";
		const string kSingularNumberGuid = "690b6e79-e6cf-4f86-87d1-8d4008c77efc";
		public static readonly Dictionary<string, string> FLExNumberToPcPatrTemplate = new Dictionary<string, string>
		{
			{ kDualNumberGuid, "dual" },
			{ kPluralNumberGuid, "plural" },
			{ kSingularNumberGuid, "singular" }
		};
	}
	class FeatureDefnValueType
	{
		public Guid DefnGuid { get; set; }
		public Guid TypeGuid { get; set; }
		public Guid ValueGuid { get; set; }
		public FeatureDefnValueType(Guid defn, Guid value, Guid type)
		{
			DefnGuid = defn;
			TypeGuid = type;
			ValueGuid = value;
		}
	}
}
