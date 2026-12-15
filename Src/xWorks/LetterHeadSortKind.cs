// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

namespace SIL.FieldWorks.XWorks
{
	/// <summary>
	/// The field that a dictionary's entries are sorted by. It decides which word a lexical
	/// entry's letter heading is taken from. A reversal entry always uses its reversal form.
	/// </summary>
	public enum LetterHeadSortKind
	{
		/// <summary>The headword.</summary>
		Headword,
		/// <summary>The lexeme form in the default vernacular writing system.</summary>
		LexemeForm,
		/// <summary>The citation form.</summary>
		CitationForm,
		/// <summary>The reversal form, for a list of reversal entries.</summary>
		ReversalForm
	}
}
