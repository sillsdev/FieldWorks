// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System.Linq;
using NUnit.Framework;
using SIL.FieldWorks.Common.FwAvalonia.Detail;
using SIL.LCModel;
using SIL.LCModel.Infrastructure;

namespace SIL.FieldWorks.XWorks
{
	/// <summary>
	/// The indent of rows that come from the target of an atomic object field, such as an
	/// entry's Lexeme Form. As in the WinForms DataTree, they sit at the field's own level.
	/// </summary>
	[TestFixture]
	public class ObjectFieldIndentTests : MemoryOnlyBackendProviderTestBase
	{
		private T Make<T>() where T : class
			=> Cache.ServiceLocator.GetInstance<T>();

		private ILexEntry CreateStemEntry()
		{
			var entry = Make<ILexEntryFactory>().Create();
			entry.LexemeFormOA = Make<IMoStemAllomorphFactory>().Create();
			entry.LexemeFormOA.MorphTypeRA = Make<IMoMorphTypeRepository>()
				.GetObject(MoMorphTypeTags.kguidMorphStem);
			return entry;
		}

		// LT-22664
		[Test]
		public void Compose_EntryWithAnAllomorphAndAVariant_IndentsObjectFieldRowsAtTheirOwnLevel()
		{
			ILexEntry entry = null;
			NonUndoableUnitOfWorkHelper.Do(Cache.ActionHandlerAccessor, () =>
			{
				entry = CreateStemEntry();
				var allomorph = Make<IMoStemAllomorphFactory>().Create();
				entry.AlternateFormsOS.Add(allomorph);
				allomorph.MorphTypeRA = entry.LexemeFormOA.MorphTypeRA;
				var link = Make<ILexEntryRefFactory>().Create();
				CreateStemEntry().EntryRefsOS.Add(link);
				link.RefType = LexEntryRefTags.krtVariant;
				link.ComponentLexemesRS.Add(entry);
			});

			var fields = DetailComposer.Compose(entry, Cache, "Normal",
				plugins: SlicePluginRegistry.Default).Model.Fields;

			var composed = "Composed:\n"
				+ string.Join("\n", fields.Select(f => $"  {f.Indent} {f.Label}"));
			int IndentOf(string label) => fields.Single(f => f.Label == label).Indent;
			var morphTypes = fields.Where(f => f.Field == "MorphType").ToList();
			Assert.That(IndentOf("Citation Form"), Is.EqualTo(0), composed);
			Assert.That(IndentOf("Lexeme Form"), Is.EqualTo(0),
				"Lexeme Form lines up with Citation Form. " + composed);
			Assert.That(morphTypes.First().Indent, Is.EqualTo(1),
				"Morph Type nests under Lexeme Form. " + composed);
			// The variant's form is two object fields away from the variant reference.
			Assert.That(IndentOf("Variant Form"), Is.EqualTo(IndentOf("Variant Type")),
				"the variant's form lines up with its other fields. " + composed);
			Assert.That(IndentOf("Stem Allomorph"), Is.EqualTo(1), composed);
			Assert.That(morphTypes.Last().Indent, Is.EqualTo(2),
				"the allomorph's Morph Type nests under the allomorph. " + composed);
		}
	}
}
