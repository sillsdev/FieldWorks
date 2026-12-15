// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System;
using SIL.FieldWorks.Common.Widgets;
using SIL.LCModel;
using XCore;

namespace SIL.FieldWorks.XWorks
{
	/// <summary>
	/// Builds generator settings from a FieldWorks property table. The style sheet is the one
	/// the property table leads to, and the letter heading sort is that of the active clerk.
	/// </summary>
	internal static class FwGeneratorSettings
	{
		/// <summary>
		/// Creates settings that write XHTML and CSS.
		/// </summary>
		internal static ConfiguredLcmGenerator.GeneratorSettings Create(LcmCache cache, PropertyTable propertyTable,
			bool relativePaths, bool copyFiles, string exportPath, bool rightToLeft = false, bool isWebExport = false)
		{
			return Create(cache, propertyTable == null ? null : new ReadOnlyPropertyTable(propertyTable),
				relativePaths, copyFiles, exportPath, rightToLeft, isWebExport);
		}

		/// <summary>
		/// Creates settings that write XHTML and CSS.
		/// </summary>
		internal static ConfiguredLcmGenerator.GeneratorSettings Create(LcmCache cache, ReadOnlyPropertyTable propertyTable,
			bool relativePaths, bool copyFiles, string exportPath, bool rightToLeft = false, bool isWebExport = false,
			bool isTemplate = false)
		{
			return Create(cache, propertyTable, new LcmXhtmlGenerator(), new CssGenerator(), relativePaths, true,
				copyFiles, exportPath, rightToLeft, isWebExport, isTemplate);
		}

		/// <summary>
		/// Creates settings that write with the given generators.
		/// </summary>
		internal static ConfiguredLcmGenerator.GeneratorSettings Create(LcmCache cache, ReadOnlyPropertyTable propertyTable,
			ILcmContentGenerator contentGenerator, ILcmStylesGenerator stylesGenerator, bool relativePaths, bool useUri,
			bool copyFiles, string exportPath, bool rightToLeft = false, bool isWebExport = false, bool isTemplate = false)
		{
			if (propertyTable == null)
			{
				throw new ArgumentNullException(nameof(propertyTable));
			}
			return new ConfiguredLcmGenerator.GeneratorSettings(cache,
				FontHeightAdjuster.StyleSheetFromPropertyTable(propertyTable), contentGenerator, stylesGenerator,
				relativePaths, useUri, copyFiles, exportPath, rightToLeft, isWebExport, isTemplate,
				GetLetterHeadSortKind(propertyTable.GetValue<RecordClerk>("ActiveClerk", null)));
		}

		/// <summary>
		/// Finds the field that the clerk sorts entries by. A null clerk, and a clerk sorted by a
		/// column other than lexeme form, citation form or reversal form, give the headword.
		/// </summary>
		internal static LetterHeadSortKind GetLetterHeadSortKind(RecordClerk clerk)
		{
			var sortName = clerk?.SortName;
			if (sortName == null)
			{
				return LetterHeadSortKind.Headword;
			}
			if (sortName.StartsWith("Lexeme Form"))
			{
				return LetterHeadSortKind.LexemeForm;
			}
			if (sortName.StartsWith("Citation Form"))
			{
				return LetterHeadSortKind.CitationForm;
			}
			return sortName.StartsWith("Reversal Form") ? LetterHeadSortKind.ReversalForm : LetterHeadSortKind.Headword;
		}
	}
}
