// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using NUnit.Framework;
using SIL.LCModel;
using SIL.LCModel.Core.Text;
using FeatVals = System.Collections.Generic.Dictionary<string, string>;

namespace SIL.FieldWorks.XWorks.MorphologyEditor
{
	/// <summary>
	/// Pins what <see cref="RuleFormulaControl.CountUsages"/> and
	/// <see cref="RuleFormulaControl.HasMoreThanOneUser"/> count as a use of a natural class:
	/// each distinct phonological rule or affix process whose contexts refer to it, and each
	/// environment whose text names its abbreviation. Allomorphs are not counted.
	/// </summary>
	[TestFixture]
	public class RuleFormulaControlUsageCountTests : RuleFormulaVcTestBase
	{
		private IPhEnvironment AddEnvironment(string representation)
		{
			IPhEnvironment env =
				Cache.ServiceLocator.GetInstance<IPhEnvironmentFactory>().Create();
			Cache.LanguageProject.PhonologicalDataOA.EnvironmentsOS.Add(env);
			env.StringRepresentation =
				TsStringUtils.MakeString(representation, Cache.DefaultVernWs);
			return env;
		}

		private void AddAllomorphUsing(IPhEnvironment env)
		{
			ILexEntry entry = Cache.ServiceLocator.GetInstance<ILexEntryFactory>().Create();
			IMoAffixAllomorph allomorph =
				Cache.ServiceLocator.GetInstance<IMoAffixAllomorphFactory>().Create();
			entry.AlternateFormsOS.Add(allomorph);
			allomorph.PhoneEnvRC.Add(env);
		}

		[Test]
		public void UnusedClass_CountsZero()
		{
			IPhNCSegments vowels = AddSegmentNaturalClass("Vowels", "V");

			Assert.That(RuleFormulaControl.CountUsages(vowels), Is.EqualTo(0));
		}

		[Test]
		public void EachKindOfRule_CountsOnce()
		{
			IPhNCSegments vowels = AddSegmentNaturalClass("Vowels", "V");
			AddStrucDescNCContext(AddRegularRule("regular"), vowels);
			AddMetathesisNCContext(AddMetathesisRule("metathesis"),
				PhMetathesisRuleTags.kidxLeftSwitch, vowels);
			AddInputNCContext(AddAffixProcessRule(), vowels);

			Assert.That(RuleFormulaControl.CountUsages(vowels), Is.EqualTo(3));
		}

		[Test]
		public void RuleUsingClassInSeveralContexts_CountsOnce()
		{
			IPhNCSegments vowels = AddSegmentNaturalClass("Vowels", "V");
			IPhSegRuleRHS rhs = AddRegularRule("regular");
			AddStrucDescNCContext(rhs, vowels);
			AddStrucChangeNCContext(rhs, vowels);

			Assert.That(RuleFormulaControl.CountUsages(vowels), Is.EqualTo(1));
		}

		[Test]
		public void EnvironmentNamingTheAbbreviation_CountsOnlyForThatClass()
		{
			IPhNCSegments vowels = AddSegmentNaturalClass("Vowels", "V");
			IPhNCSegments consonants = AddSegmentNaturalClass("Consonants", "C");
			AddEnvironment("/ _ [V]");

			Assert.That(RuleFormulaControl.CountUsages(vowels), Is.EqualTo(1));
			Assert.That(RuleFormulaControl.CountUsages(consonants), Is.EqualTo(0));
		}

		[Test]
		public void EnvironmentNamingTheClassTwice_CountsOnce()
		{
			IPhNCSegments vowels = AddSegmentNaturalClass("Vowels", "V");
			AddEnvironment("/ [V] _ [V]");

			Assert.That(RuleFormulaControl.CountUsages(vowels), Is.EqualTo(1));
		}

		[Test]
		public void AllomorphsUsingAnEnvironment_AreNotCounted()
		{
			IPhNCSegments vowels = AddSegmentNaturalClass("Vowels", "V");
			IPhEnvironment env = AddEnvironment("/ _ [V]");
			AddAllomorphUsing(env);
			AddAllomorphUsing(env);

			Assert.That(RuleFormulaControl.CountUsages(vowels), Is.EqualTo(1));
		}

		[Test]
		public void RulesAndEnvironments_AreAddedTogether()
		{
			IPhNCSegments vowels = AddSegmentNaturalClass("Vowels", "V");
			AddStrucDescNCContext(AddRegularRule("regular"), vowels);
			AddEnvironment("/ _ [V]");
			AddEnvironment("/ [V^1] _");

			Assert.That(RuleFormulaControl.CountUsages(vowels), Is.EqualTo(3));
		}

		/// <summary>
		/// An environment names a shared abbreviation's class by text alone, so it is credited
		/// only to the classes the parsers resolve the abbreviation to: the first segment-based
		/// class (XAmple) and the last class (HermitCrab).
		/// </summary>
		[Test]
		public void SharedAbbreviation_CreditsEnvironmentToTheFirstAndLastClassesOnly()
		{
			IPhNCSegments first = AddSegmentNaturalClass("Vowels", "V");
			IPhNCSegments middle = AddSegmentNaturalClass("Voiced", "V");
			IPhNCSegments last = AddSegmentNaturalClass("Velars", "V");
			AddEnvironment("/ _ [V]");

			Assert.That(RuleFormulaControl.CountUsages(first), Is.EqualTo(1));
			Assert.That(RuleFormulaControl.CountUsages(middle), Is.EqualTo(0));
			Assert.That(RuleFormulaControl.CountUsages(last), Is.EqualTo(1));
		}

		/// <summary>
		/// XAmple resolves an abbreviation among segment-based classes only, so a feature-based
		/// class first in the list is passed over for the first segment-based one.
		/// </summary>
		[Test]
		public void SharedAbbreviation_XAmpleClassIsTheFirstSegmentBasedClass()
		{
			IPhNCFeatures featureBased = AddFeatureNaturalClass("Voiced", "V",
				new FeatVals { { "vd", "+" } });
			IPhNCSegments firstSegments = AddSegmentNaturalClass("Vowels", "V");
			IPhNCSegments last = AddSegmentNaturalClass("Velars", "V");
			AddEnvironment("/ _ [V]");

			Assert.That(RuleFormulaControl.CountUsages(featureBased), Is.EqualTo(0));
			Assert.That(RuleFormulaControl.CountUsages(firstSegments), Is.EqualTo(1));
			Assert.That(RuleFormulaControl.CountUsages(last), Is.EqualTo(1));
		}

		/// <summary>
		/// Rules refer to the class itself rather than its abbreviation, so a rule using a class
		/// that shares its abbreviation is still that class's use, even when no parser resolves
		/// the abbreviation to it.
		/// </summary>
		[Test]
		public void SharedAbbreviation_StillCountsRulesForEachClass()
		{
			IPhNCSegments first = AddSegmentNaturalClass("Vowels", "V");
			IPhNCSegments middle = AddSegmentNaturalClass("Voiced", "V");
			IPhNCSegments last = AddSegmentNaturalClass("Velars", "V");
			AddStrucDescNCContext(AddRegularRule("rule A"), middle);
			AddEnvironment("/ _ [V]");

			Assert.That(RuleFormulaControl.CountUsages(first), Is.EqualTo(1));
			Assert.That(RuleFormulaControl.CountUsages(middle), Is.EqualTo(1));
			Assert.That(RuleFormulaControl.CountUsages(last), Is.EqualTo(1));
		}

		/// <summary>
		/// A class with no abbreviation reads back as the "***" placeholder, which must not
		/// match an environment that happens to contain that text.
		/// </summary>
		[Test]
		public void ClassWithoutAbbreviation_CountsRulesOnly()
		{
			IPhNCFeatures voiced = AddFeatureNaturalClass("Voiced", null,
				new FeatVals { { "vd", "+" } });
			AddStrucDescNCContext(AddRegularRule("regular"), voiced);
			AddEnvironment("/ _ [***]");

			Assert.That(RuleFormulaControl.CountUsages(voiced), Is.EqualTo(1));
		}

		[Test]
		public void ClassUsedByTwoRules_HasMoreThanOneUser()
		{
			IPhNCSegments vowels = AddSegmentNaturalClass("Vowels", "V");
			AddStrucDescNCContext(AddRegularRule("rule A"), vowels);
			AddStrucDescNCContext(AddRegularRule("rule B"), vowels);

			Assert.That(RuleFormulaControl.HasMoreThanOneUser(vowels), Is.True);
		}

		[Test]
		public void ClassUsedByOneRuleOnly_DoesNotHaveMoreThanOneUser()
		{
			IPhNCSegments vowels = AddSegmentNaturalClass("Vowels", "V");
			AddStrucDescNCContext(AddRegularRule("rule A"), vowels);
			AddEnvironment("/ _ [C]");

			Assert.That(RuleFormulaControl.HasMoreThanOneUser(vowels), Is.False);
		}

		/// <summary>
		/// A generated class becomes nameable in an environment once the user gives it an
		/// abbreviation, and that environment then counts as its second user.
		/// </summary>
		[Test]
		public void GeneratedClassGivenAnAbbreviationAndNamedInAnEnvironment_HasMoreThanOneUser()
		{
			IPhNCFeatures generated = AddAutoGeneratedFeatureNaturalClass("s to n",
				new FeatVals { { "vd", "+" } });
			AddStrucDescNCContext(AddRegularRule("s to n"), generated);
			Assert.That(RuleFormulaControl.HasMoreThanOneUser(generated), Is.False,
				"one rule, no abbreviation");

			generated.Abbreviation.SetAnalysisDefaultWritingSystem("Vd");
			AddEnvironment("/ _ [Vd]");

			Assert.That(RuleFormulaControl.HasMoreThanOneUser(generated), Is.True);
			Assert.That(RuleFormulaControl.CountUsages(generated), Is.EqualTo(2));
		}

		[TestCase("/ _ [V]", ExpectedResult = true)]
		[TestCase("/ _ [ V ]", ExpectedResult = true)]
		[TestCase("/ [V^1] _", ExpectedResult = true)]
		[TestCase("/ [V ^ 1] _", ExpectedResult = true)]
		[TestCase("/ _ ([V]) #", ExpectedResult = true)]
		[TestCase("/ _ [C][V]", ExpectedResult = true)]
		[TestCase("/ _ [VV]", ExpectedResult = false)]
		[TestCase("/ _ [v]", ExpectedResult = false)]
		[TestCase("/ _ V", ExpectedResult = false)]
		[TestCase("", ExpectedResult = false)]
		[TestCase(null, ExpectedResult = false)]
		public bool NamesNaturalClass_MatchesOnlyTheExactAbbreviation(string text)
		{
			return RuleFormulaControl.NamesNaturalClass(text, "V");
		}
	}
}
