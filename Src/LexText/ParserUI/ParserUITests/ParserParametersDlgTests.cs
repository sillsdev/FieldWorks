// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System.Data;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using NUnit.Framework;

namespace SIL.FieldWorks.LexText.Controls
{
	[TestFixture]
	public class ParserParametersDlgTests
	{
		private const string FullOldXml = @"<ParserParameters version=""2"">
  <ActiveParser>PanGloss</ActiveParser>
  <XAmple mode=""default"">
    <MaxNulls>1</MaxNulls>
    <MaxPrefixes>5</MaxPrefixes>
    <MaxInfixes>1</MaxInfixes>
    <MaxRoots>3</MaxRoots>
    <MaxSuffixes>5</MaxSuffixes>
    <MaxInterfixes>0</MaxInterfixes>
    <MaxAnalysesToReturn>10</MaxAnalysesToReturn>
    <ExtraXAmpleSetting flag=""true"">keep</ExtraXAmpleSetting>
  </XAmple>
  <HC profile=""strict"">
    <DelReapps>0</DelReapps>
    <NotOnClitics>true</NotOnClitics>
    <NoDefaultCompounding>false</NoDefaultCompounding>
    <MaxRoots>2</MaxRoots>
    <AcceptUnspecifiedGraphemes>false</AcceptUnspecifiedGraphemes>
    <GuessRoots>true</GuessRoots>
    <MergeAnalyses>true</MergeAnalyses>
    <MergeMSAs>true</MergeMSAs>
    <MakePartialsFinal>false</MakePartialsFinal>
    <MaxAlternatives>0</MaxAlternatives>
    <Strata>a, b</Strata>
    <AffixRules mode=""strict"">
      <Rule id=""1"" />
    </AffixRules>
  </HC>
  <CompoundRules>
    <CompoundRule guid=""12345678-1234-1234-1234-1234567890ab"" maxApps=""3"" />
  </CompoundRules>
  <PanGloss profile=""fast"">
    <MemoCapMiB>4</MemoCapMiB>
  </PanGloss>
</ParserParameters>";

		private const string UpdatedDataSetXml = @"<ParserParameters>
  <XAmple>
    <MaxNulls>2</MaxNulls>
    <MaxPrefixes>6</MaxPrefixes>
    <MaxInfixes>1</MaxInfixes>
    <MaxRoots>4</MaxRoots>
    <MaxSuffixes>5</MaxSuffixes>
    <MaxInterfixes>0</MaxInterfixes>
    <MaxAnalysesToReturn>20</MaxAnalysesToReturn>
  </XAmple>
  <HC>
    <DelReapps>3</DelReapps>
    <NotOnClitics>false</NotOnClitics>
    <NoDefaultCompounding>true</NoDefaultCompounding>
    <MaxRoots>5</MaxRoots>
    <AcceptUnspecifiedGraphemes>true</AcceptUnspecifiedGraphemes>
    <GuessRoots>false</GuessRoots>
    <MergeAnalyses>false</MergeAnalyses>
    <MergeMSAs>false</MergeMSAs>
    <MakePartialsFinal>true</MakePartialsFinal>
    <MaxAlternatives>7</MaxAlternatives>
    <Strata>(c, d)</Strata>
  </HC>
</ParserParameters>";

		[Test]
		public void MergeUpdatedParserParameters_PreservesSiblingsAndAttributes_WhileUpdatingEditedSections()
		{
			string mergedXml = ParserParametersDlg.MergeUpdatedParserParameters(
				FullOldXml, UpdatedDataSetXml);
			XElement merged = XElement.Parse(mergedXml);

			Assert.That((string)merged.Attribute("version"), Is.EqualTo("2"));
			Assert.That((string)merged.Element("ActiveParser"), Is.EqualTo("PanGloss"));
			Assert.That(
				(string)merged.Element("CompoundRules").Element("CompoundRule").Attribute("guid"),
				Is.EqualTo("12345678-1234-1234-1234-1234567890ab"));
			Assert.That(
				(string)merged.Element("CompoundRules").Element("CompoundRule").Attribute("maxApps"),
				Is.EqualTo("3"));
			Assert.That((string)merged.Element("PanGloss").Attribute("profile"), Is.EqualTo("fast"));
			Assert.That((int)merged.Element("PanGloss").Element("MemoCapMiB"), Is.EqualTo(4));

			XElement xample = merged.Element("XAmple");
			Assert.That((int)xample.Element("MaxNulls"), Is.EqualTo(2));
			Assert.That((int)xample.Element("MaxPrefixes"), Is.EqualTo(6));
			Assert.That((int)xample.Element("MaxRoots"), Is.EqualTo(4));
			Assert.That((int)xample.Element("MaxAnalysesToReturn"), Is.EqualTo(20));

			XElement hc = merged.Element("HC");
			Assert.That((int)hc.Element("DelReapps"), Is.EqualTo(3));
			Assert.That((bool)hc.Element("NotOnClitics"), Is.False);
			Assert.That((bool)hc.Element("NoDefaultCompounding"), Is.True);
			Assert.That((int)hc.Element("MaxRoots"), Is.EqualTo(5));
			Assert.That((bool)hc.Element("AcceptUnspecifiedGraphemes"), Is.True);
			Assert.That((bool)hc.Element("GuessRoots"), Is.False);
			Assert.That((bool)hc.Element("MergeAnalyses"), Is.False);
			Assert.That((bool)hc.Element("MergeMSAs"), Is.False);
			Assert.That((bool)hc.Element("MakePartialsFinal"), Is.True);
			Assert.That((int)hc.Element("MaxAlternatives"), Is.EqualTo(7));
			Assert.That((string)hc.Element("Strata"), Is.EqualTo("(c, d)"));
		}

		[Test]
		public void MergeUpdatedParserParameters_PreservesUnknownChildrenAndAttributesInsideSections()
		{
			string mergedXml = ParserParametersDlg.MergeUpdatedParserParameters(
				FullOldXml, UpdatedDataSetXml);
			XElement merged = XElement.Parse(mergedXml);

			XElement xample = merged.Element("XAmple");
			Assert.That((string)xample.Attribute("mode"), Is.EqualTo("default"));
			XElement extraXAmple = xample.Element("ExtraXAmpleSetting");
			Assert.That(extraXAmple, Is.Not.Null);
			Assert.That((string)extraXAmple.Attribute("flag"), Is.EqualTo("true"));
			Assert.That((string)extraXAmple, Is.EqualTo("keep"));

			XElement hc = merged.Element("HC");
			Assert.That((string)hc.Attribute("profile"), Is.EqualTo("strict"));
			XElement affixRules = hc.Element("AffixRules");
			Assert.That(affixRules, Is.Not.Null);
			Assert.That((string)affixRules.Attribute("mode"), Is.EqualTo("strict"));
			Assert.That((string)affixRules.Element("Rule").Attribute("id"), Is.EqualTo("1"));
		}

		[Test]
		public void MergeUpdatedParserParameters_DataSetRoundTrip_PreservesDroppedSiblingsAndChildren()
		{
			using (var dataSet = new DataSet { DataSetName = "ParserParameters" })
			{
				dataSet.Tables.Add(ParserParametersDlg.CreateXAmpleDataTable());
				dataSet.Tables.Add(ParserParametersDlg.CreateHCDataTable());

				XElement parsedOld = XElement.Parse(FullOldXml);
				using (XmlReader reader = parsedOld.CreateReader())
					dataSet.ReadXml(reader, XmlReadMode.IgnoreSchema);

				dataSet.Tables["XAmple"].Rows[0]["MaxRoots"] = 4;
				dataSet.Tables["HC"].Rows[0]["DelReapps"] = 3;

				string dataSetXml = dataSet.GetXml();
				XElement roundTripped = XElement.Parse(dataSetXml);
				Assert.That(roundTripped.Element("ActiveParser"), Is.Null);
				Assert.That(roundTripped.Element("CompoundRules"), Is.Null);
				Assert.That(roundTripped.Element("PanGloss"), Is.Null);
				Assert.That(roundTripped.Element("XAmple").Element("ExtraXAmpleSetting"), Is.Null);
				Assert.That(roundTripped.Element("HC").Element("AffixRules"), Is.Null);

				string mergedXml = ParserParametersDlg.MergeUpdatedParserParameters(
					FullOldXml, dataSetXml);
				XElement merged = XElement.Parse(mergedXml);

				Assert.That((int)merged.Element("XAmple").Element("MaxRoots"), Is.EqualTo(4));
				Assert.That((int)merged.Element("HC").Element("DelReapps"), Is.EqualTo(3));
				Assert.That((string)merged.Element("ActiveParser"), Is.EqualTo("PanGloss"));
				Assert.That(merged.Element("CompoundRules").Element("CompoundRule"), Is.Not.Null);
				Assert.That((int)merged.Element("PanGloss").Element("MemoCapMiB"), Is.EqualTo(4));
				Assert.That(
					(string)merged.Element("XAmple").Element("ExtraXAmpleSetting"),
					Is.EqualTo("keep"));
				Assert.That(
					(string)merged.Element("HC").Element("AffixRules").Element("Rule").Attribute("id"),
					Is.EqualTo("1"));
			}
		}

		[Test]
		public void MergeUpdatedParserParameters_AddsMissingSection_WithoutDisturbingSiblings()
		{
			const string oldXml = @"<ParserParameters>
  <ActiveParser>PanGloss</ActiveParser>
  <PanGloss><MemoCapMiB>4</MemoCapMiB></PanGloss>
</ParserParameters>";

			string mergedXml = ParserParametersDlg.MergeUpdatedParserParameters(
				oldXml, UpdatedDataSetXml);
			XElement merged = XElement.Parse(mergedXml);

			Assert.That((string)merged.Element("ActiveParser"), Is.EqualTo("PanGloss"));
			Assert.That((int)merged.Element("PanGloss").Element("MemoCapMiB"), Is.EqualTo(4));
			Assert.That((int)merged.Element("XAmple").Element("MaxRoots"), Is.EqualTo(4));
			Assert.That((int)merged.Element("HC").Element("DelReapps"), Is.EqualTo(3));
		}

		[Test]
		public void MergeUpdatedParserParameters_RemovesClearedKnownColumn_WhilePreservingUnknownChildren()
		{
			XElement updatedWithoutStrata = XElement.Parse(UpdatedDataSetXml);
			updatedWithoutStrata.Element("HC").Element("Strata").Remove();

			string mergedXml = ParserParametersDlg.MergeUpdatedParserParameters(
				FullOldXml, updatedWithoutStrata.ToString());
			XElement merged = XElement.Parse(mergedXml);
			XElement hc = merged.Element("HC");

			Assert.That(hc.Element("Strata"), Is.Null);
			Assert.That(hc.Element("AffixRules"), Is.Not.Null);
		}

		[Test]
		public void MergeUpdatedParserParameters_LeavesExistingSectionUntouched_WhenUpdatedSectionMissing()
		{
			XElement updatedWithoutXAmple = XElement.Parse(UpdatedDataSetXml);
			updatedWithoutXAmple.Element("XAmple").Remove();

			string mergedXml = ParserParametersDlg.MergeUpdatedParserParameters(
				FullOldXml, updatedWithoutXAmple.ToString());
			XElement merged = XElement.Parse(mergedXml);

			Assert.That((int)merged.Element("XAmple").Element("MaxRoots"), Is.EqualTo(3));
			Assert.That(merged.Element("XAmple").Element("ExtraXAmpleSetting"), Is.Not.Null);
			Assert.That((int)merged.Element("HC").Element("DelReapps"), Is.EqualTo(3));
		}

		[Test]
		public void MergeUpdatedParserParameters_DeduplicatesRepeatedKnownColumn()
		{
			XElement oldWithDuplicate = XElement.Parse(FullOldXml);
			oldWithDuplicate.Element("HC").Add(new XElement("MaxRoots", 9));

			string mergedXml = ParserParametersDlg.MergeUpdatedParserParameters(
				oldWithDuplicate.ToString(), UpdatedDataSetXml);
			XElement merged = XElement.Parse(mergedXml);
			XElement[] maxRootsElements = merged.Element("HC").Elements("MaxRoots").ToArray();

			Assert.That(maxRootsElements.Length, Is.EqualTo(1));
			Assert.That((int)maxRootsElements[0], Is.EqualTo(5));
			Assert.That(merged.Element("HC").Element("AffixRules"), Is.Not.Null);
		}
	}
}
