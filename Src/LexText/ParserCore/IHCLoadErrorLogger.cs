using SIL.LCModel;

namespace SIL.FieldWorks.WordWorks.Parser
{
	public interface IHCLoadErrorLogger
	{
		void InvalidShape(string str, int errorPos, IMoMorphSynAnalysis msa);
		void InvalidAffixProcess(IMoAffixProcess affixProcess, bool isInvalidLhs, IMoMorphSynAnalysis msa);
		void InvalidPhoneme(IPhPhoneme phoneme);
		void DuplicateGrapheme(IPhPhoneme phoneme);
		void DuplicateBoundaryMarker(IPhBdryMarker bdry);
		void InvalidEnvironment(IMoForm form, IPhEnvironment env, string reason, IMoMorphSynAnalysis msa);
		void InvalidReduplicationForm(IMoForm form, string reason, IMoMorphSynAnalysis msa);
		void InvalidRewriteRule(IPhRegularRule prule, string reason);
		void InvalidStrata(string strata, string reason);
		void OutOfScopeSlot(IMoInflAffixSlot slot, IMoInflAffixTemplate template, string reason);
		void UnmatchedReduplicationIndexedClass(IMoForm form, string reason, string environment);

		/// <summary>
		/// The loader left out item, or part of it, without failing the load.
		/// skipped is the item it refers to that was skipped, or null when the item
		/// is skipped for its own sake. reason is a complete sentence for the user.
		/// </summary>
		void SkippedItem(ICmObject item, ICmObject skipped, string reason);
	}
}
