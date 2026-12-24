// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using NUnit.Framework;
using SIL.LCModel;
using SIL.LCModel.Application;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Infrastructure;

namespace SIL.FieldWorks.XWorks.MorphologyEditor
{
	/// <summary>
	/// Pins that <see cref="NaturalClassUsageDecorator"/> exposes "UsageCount" on every kind
	/// of natural class, under both the class-ID and class-name lookups a browse column uses,
	/// and leaves every other property to the data access it decorates.
	/// </summary>
	[TestFixture]
	public class NaturalClassUsageDecoratorTests : RuleFormulaVcTestBase
	{
		private NaturalClassUsageDecorator m_decorator;

		public override void TestSetup()
		{
			base.TestSetup();
			m_decorator = new NaturalClassUsageDecorator(
				(ISilDataAccessManaged)Cache.MainCacheAccessor, null, Cache.ServiceLocator);
		}

		private IFwMetaDataCacheManaged Mdc => (IFwMetaDataCacheManaged)m_decorator.MetaDataCache;

		[TestCase(PhNaturalClassTags.kClassId)]
		[TestCase(PhNCSegmentsTags.kClassId)]
		[TestCase(PhNCFeaturesTags.kClassId)]
		public void UsageCount_IsFoundByClassId(int clid)
		{
			Assert.That(Mdc.GetFieldId2(clid, "UsageCount", true),
				Is.EqualTo(NaturalClassUsageDecorator.kflidUsageCount));
		}

		[TestCase("PhNaturalClass")]
		[TestCase("PhNCSegments")]
		[TestCase("PhNCFeatures")]
		public void UsageCount_IsFoundByClassName(string className)
		{
			Assert.That(Mdc.GetFieldId(className, "UsageCount", true),
				Is.EqualTo(NaturalClassUsageDecorator.kflidUsageCount));
		}

		[Test]
		public void UsageCount_IsAnIntegerField()
		{
			int flid = NaturalClassUsageDecorator.kflidUsageCount;

			Assert.That(Mdc.GetFieldType(flid), Is.EqualTo((int)CellarPropertyType.Integer));
			Assert.That(Mdc.GetFieldName(flid), Is.EqualTo("UsageCount"));
		}

		[Test]
		public void OtherFields_AreLookedUpAsUsual()
		{
			Assert.That(Mdc.GetFieldId2(PhNCSegmentsTags.kClassId, "Segments", true),
				Is.EqualTo(PhNCSegmentsTags.kflidSegments));
		}

		[Test]
		public void UsageCount_IsTheNumberOfUses()
		{
			IPhNCSegments vowels = AddSegmentNaturalClass("Vowels", "V");
			AddStrucDescNCContext(AddRegularRule("regular"), vowels);
			IPhEnvironment env =
				Cache.ServiceLocator.GetInstance<IPhEnvironmentFactory>().Create();
			Cache.LanguageProject.PhonologicalDataOA.EnvironmentsOS.Add(env);
			env.StringRepresentation = TsStringUtils.MakeString("/ _ [V]", Cache.DefaultVernWs);

			Assert.That(m_decorator.get_IntProp(vowels.Hvo,
				NaturalClassUsageDecorator.kflidUsageCount), Is.EqualTo(2));
		}

		/// <summary>
		/// The count is computed when read, so a use added after a first read shows up in the
		/// next one.
		/// </summary>
		[Test]
		public void UsageCount_ReflectsChangesSinceTheLastRead()
		{
			IPhNCSegments vowels = AddSegmentNaturalClass("Vowels", "V");
			int flid = NaturalClassUsageDecorator.kflidUsageCount;
			Assert.That(m_decorator.get_IntProp(vowels.Hvo, flid), Is.EqualTo(0), "before");

			AddStrucDescNCContext(AddRegularRule("regular"), vowels);

			Assert.That(m_decorator.get_IntProp(vowels.Hvo, flid), Is.EqualTo(1));
		}

		[Test]
		public void UsageCountOfAnObjectThatIsNotANaturalClass_IsZero()
		{
			IPhSegRuleRHS rhs = AddRegularRule("regular");

			Assert.That(m_decorator.get_IntProp(rhs.Hvo,
				NaturalClassUsageDecorator.kflidUsageCount), Is.EqualTo(0));
		}

		[Test]
		public void OtherIntegerProperties_ComeFromTheDecoratedDataAccess()
		{
			IPhNCSegments vowels = AddSegmentNaturalClass("Vowels", "V");

			Assert.That(m_decorator.get_IntProp(vowels.Hvo, CmObjectTags.kflidClass),
				Is.EqualTo(PhNCSegmentsTags.kClassId));
		}
	}
}
