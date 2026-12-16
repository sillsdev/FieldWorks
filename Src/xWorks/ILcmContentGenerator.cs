// Copyright (c) 2020 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System;
using System.Collections.Generic;
using System.Text;
using System.Web.UI.WebControls;
using XCore;

namespace SIL.FieldWorks.XWorks
{
	/// <summary>
	/// Implement this interface to generate content based off of the data in an LCM cache and the users dictionary configuration.
	/// </summary>
	public interface ILcmContentGenerator
	{
		IFragment GenerateWsPrefixWithString(List<ConfigurableDictionaryNode> nodeList, ConfiguredLcmGenerator.GeneratorSettings settings, bool displayAbbreviation, int wsId, IFragment content);
		IFragment GenerateAudioLinkContent(ConfigurableDictionaryNode config, ConfiguredLcmGenerator.GeneratorSettings settings, string classname, string srcAttribute, string caption, string safeAudioId);
		IFragment WriteProcessedObject(List<ConfigurableDictionaryNode> nodeList, bool isBlock, IFragment elementContent, string className);
		IFragment WriteProcessedCollection(List<ConfigurableDictionaryNode> nodeList, bool isBlock, IFragment elementContent, string className);
		IFragment GenerateGramInfoBeforeSensesContent(IFragment content, List<ConfigurableDictionaryNode> nodeList, ConfiguredLcmGenerator.GeneratorSettings settings);
		IFragment GenerateGroupingNode(List<ConfigurableDictionaryNode> nodeList, object field, string className,
			DictionaryPublicationDecorator publicationDecorator, ConfiguredLcmGenerator.GeneratorSettings settings,
			Func<object, List<ConfigurableDictionaryNode>, DictionaryPublicationDecorator, ConfiguredLcmGenerator.GeneratorSettings, IFragment> childContentGenerator);
		IFragment AddSenseData(List<ConfigurableDictionaryNode> nodeList, ConfiguredLcmGenerator.GeneratorSettings settings, IFragment senseNumberSpan, Guid ownerGuid, IFragment senseContent, bool first);
		IFragment AddCollectionItem(List<ConfigurableDictionaryNode> nodeList, ConfiguredLcmGenerator.GeneratorSettings settings, bool isBlock, string collectionItemClass, IFragment content, bool first);
		IFragment AddProperty(List<ConfigurableDictionaryNode> nodeList, ConfiguredLcmGenerator.GeneratorSettings settings, string className, bool isBlockProperty, string content, string writingSystem);
		IFragment CreateFragment();
		IFragment CreateFragment(string str);
		IFragmentWriter CreateWriter(IFragment fragment);
		/// <summary>
		/// Starts a string of several runs. <paramref name="writingSystemIsGuess"/> is true
		/// when no writing system could be found for the string. In that case
		/// <paramref name="writingSystem"/> is only the placeholder "en" and does not
		/// tell the language of the text.
		/// </summary>
		void StartMultiRunString(IFragmentWriter writer, ConfigurableDictionaryNode config, ConfiguredLcmGenerator.GeneratorSettings settings, string writingSystem, bool writingSystemIsGuess);
		void EndMultiRunString(IFragmentWriter writer);
		void StartBiDiWrapper(IFragmentWriter writer, ConfigurableDictionaryNode config, ConfiguredLcmGenerator.GeneratorSettings settings, bool rightToLeft);
		void EndBiDiWrapper(IFragmentWriter writer);
		void StartRun(IFragmentWriter writer, List<ConfigurableDictionaryNode> nodeList, ConfiguredLcmGenerator.GeneratorSettings settings, string writingSystem, bool first);
		void EndRun(IFragmentWriter writer);
		void SetRunStyle(IFragmentWriter writer, List<ConfigurableDictionaryNode> nodeList, ReadOnlyPropertyTable propertyTable, string writingSystem, string runStyle, bool error);
		void StartLink(IFragmentWriter writer, ConfigurableDictionaryNode config, Guid destination);
		void StartLink(IFragmentWriter writer, ConfigurableDictionaryNode config, string externalDestination);
		void EndLink(IFragmentWriter writer);
		void AddToRunContent(IFragmentWriter writer, string txtContent);
		void AddLineBreakInRunContent(IFragmentWriter writer, ConfigurableDictionaryNode config);
		void StartTable(IFragmentWriter writer, ConfigurableDictionaryNode config);
		void AddTableTitle(IFragmentWriter writer, IFragment content);
		void StartTableBody(IFragmentWriter writer);
		void StartTableRow(IFragmentWriter writer);
		void AddTableCell(IFragmentWriter writer, bool isHead, int colSpan, HorizontalAlign alignment, IFragment content);
		void EndTableRow(IFragmentWriter writer);
		void EndTableBody(IFragmentWriter writer);
		void EndTable(IFragmentWriter writer, ConfigurableDictionaryNode config);
		void StartEntry(IFragmentWriter writer, List<ConfigurableDictionaryNode> nodeList, ConfiguredLcmGenerator.GeneratorSettings settings, string className, Guid entryGuid, int index, RecordClerk clerk);
		void AddEntryData(IFragmentWriter writer, List<ConfiguredLcmGenerator.ConfigFragment> pieces);
		void EndEntry(IFragmentWriter writer);
		void AddCollection(IFragmentWriter writer, List<ConfigurableDictionaryNode> nodeList, ConfiguredLcmGenerator.GeneratorSettings settings, bool isBlockProperty, string className, IFragment content);
		void BeginObjectProperty(IFragmentWriter writer, ConfigurableDictionaryNode config, ConfiguredLcmGenerator.GeneratorSettings settings, bool isBlockProperty, string getCollectionItemClassAttribute);
		void EndObject(IFragmentWriter writer);
		void WriteProcessedContents(IFragmentWriter writer, ConfigurableDictionaryNode config, IFragment contents);
		IFragment AddImage(ConfigurableDictionaryNode config, ConfiguredLcmGenerator.GeneratorSettings settings, string classAttribute, string srcAttribute, string pictureGuid, string license);
		IFragment AddImageCaption(ConfigurableDictionaryNode config, IFragment captionContent);
		IFragment GenerateSenseNumber(List<ConfigurableDictionaryNode> nodeList, ConfiguredLcmGenerator.GeneratorSettings settings, string formattedSenseNumber, string senseNumberWs);
		IFragment AddLexReferences(List<ConfigurableDictionaryNode> nodeList, bool generateLexType, IFragment lexTypeContent, string className, IFragment referencesContent, bool typeBefore, bool firstItem);
		void BeginCrossReference(IFragmentWriter writer, ConfigurableDictionaryNode config, ConfiguredLcmGenerator.GeneratorSettings settings, bool isBlockProperty, string className);
		void EndCrossReference(IFragmentWriter writer);
		void BetweenCrossReferenceType(IFragment content, List<ConfigurableDictionaryNode> nodeList, bool firstItem);
		IFragment WriteProcessedSenses(List<ConfigurableDictionaryNode> nodeList, bool isBlock, IFragment senseContent, string className, IFragment sharedCollectionInfo);
		IFragment AddAudioWsContent(string wsId, Guid linkTarget, IFragment fileContent);
		IFragment GenerateErrorContent(StringBuilder badStrBuilder);
		IFragment GenerateVideoLinkContent(ConfigurableDictionaryNode config, string className, string mediaId, string srcAttribute,
			string caption);
	}
}