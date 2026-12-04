using System;
using System.ComponentModel;
using SIL.LCModel;
using SIL.FieldWorks.WordWorks.Parser;

namespace GenerateHCConfig
{
	public class ConsoleLogger : ILcmUI, IHCLoadErrorLogger
	{
		private readonly ISynchronizeInvoke m_synchronizeInvoke;

		public ConsoleLogger(ISynchronizeInvoke synchronizeInvoke)
		{
			m_synchronizeInvoke = synchronizeInvoke;
		}

		public ISynchronizeInvoke SynchronizeInvoke
		{
			get { return m_synchronizeInvoke; }
		}

		public bool ConflictingSave()
		{
			throw new NotImplementedException();
		}

		public DateTime LastActivityTime
		{
			get { return DateTime.Now; }
		}

		public FileSelection ChooseFilesToUse()
		{
			throw new NotImplementedException();
		}

		public bool RestoreLinkedFilesInProjectFolder()
		{
			throw new NotImplementedException();
		}

		public YesNoCancel CannotRestoreLinkedFilesToOriginalLocation()
		{
			throw new NotImplementedException();
		}

		public void DisplayMessage(MessageType type, string message, string caption, string helpTopic)
		{
			Console.WriteLine(message);
		}

		public void ReportException(Exception error, bool isLethal)
		{
			Console.WriteLine(error.Message);
		}

		public void ReportDuplicateGuids(string errorText)
		{
			Console.WriteLine(errorText);
		}

		public void DisplayCircularRefBreakerReport(string msg, string caption)
		{
			Console.WriteLine("{0}: {1}", caption, msg);
		}

		public bool Retry(string msg, string caption)
		{
			throw new NotImplementedException();
		}

		public bool OfferToRestore(string projectPath, string backupPath)
		{
			throw new NotImplementedException();
		}

		public void InvalidShape(string str, int errorPos, IMoMorphSynAnalysis msa)
		{
			Console.WriteLine("The form \"{0}\" contains an undefined phoneme at {1}.", str, errorPos);
		}

		public void InvalidAffixProcess(IMoAffixProcess affixProcess, bool isInvalidLhs, IMoMorphSynAnalysis msa)
		{
			Console.WriteLine("The affix process \"{0}\" is invalid.", affixProcess.Form.BestVernacularAlternative.Text);
		}

		public void InvalidPhoneme(IPhPhoneme phoneme)
		{
			Console.WriteLine("The phoneme \"{0}\" does not contain any valid graphemes.", phoneme.Name.BestAnalysisVernacularAlternative.Text);
		}

		public void DuplicateGrapheme(IPhPhoneme phoneme)
		{
			Console.WriteLine("The phoneme \"{0}\" has the same grapheme as another phoneme.", phoneme.Name.BestAnalysisVernacularAlternative.Text);
		}

		public void DuplicateBoundaryMarker(IPhBdryMarker bdry)
		{
			Console.WriteLine("The boundary marker \"{0}\" has the same representation as another boundary marker or phoneme and was skipped.", bdry.Name.BestAnalysisVernacularAlternative.Text);
		}

		public void InvalidEnvironment(IMoForm form, IPhEnvironment env, string reason, IMoMorphSynAnalysis msa)
		{
			Console.WriteLine("The environment \"{0}\" is invalid. Reason: {1}", env.StringRepresentation.Text, reason);
		}

		public void InvalidReduplicationForm(IMoForm form, string reason, IMoMorphSynAnalysis msa)
		{
			Console.WriteLine("The reduplication form \"{0}\" is invalid. Reason: {1}", form.Form.VernacularDefaultWritingSystem.Text, reason);
		}

		public void InvalidRewriteRule(IPhRegularRule rule, string reason)
		{
			Console.WriteLine("The rewrite rule \"{0}\" is invalid. Reason: {1}", rule.Name.BestAnalysisVernacularAlternative.Text, reason);
		}

		public void InvalidStrata(string strata, string reason)
		{
			Console.WriteLine(reason);
		}

		public void OutOfScopeSlot(IMoInflAffixSlot slot, IMoInflAffixTemplate template, string reason)
		{
			Console.WriteLine(reason);
		}

		void IHCLoadErrorLogger.UnmatchedReduplicationIndexedClass(IMoForm form, string reason, string environment)
		{
			throw new NotImplementedException();
		}

		public void SkippedItem(ICmObject item, ICmObject skipped, string reason)
		{
			Console.WriteLine(reason);
		}
	}
}
