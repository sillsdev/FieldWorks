// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using NUnit.Framework;
using SIL.FieldWorks.Common.Widgets;
using SIL.LCModel;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Core.KernelInterfaces;
using SIL.LCModel.Core.Text;
using SIL.LCModel.DomainImpl;
using SIL.LCModel.DomainServices;
using SIL.TestUtilities;
// ReSharper disable StringLiteralTypo

namespace SIL.FieldWorks.XWorks
{
	/// <summary>
	/// Tests that call <see cref="LcmWordGenerator.SavePublishedDocx"/> and assert on the parts
	/// of the saved .docx file. They read only the saved file, so they do not depend on how the
	/// Word writer is built.
	/// </summary>
	partial class LcmWordGeneratorTests
	{
		private const string WordMlNamespace = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
		private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
		private const string PackageRelationshipsNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";
		private const string DrawingMlNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main";
		private const string WordDrawingNamespace = "http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing";
		private const string PictureNamespace = "http://schemas.openxmlformats.org/drawingml/2006/picture";

		private const string DocEntryStyleName = "DocTest-Entry";
		private const string DocEntryDisplayName = "Doc Entry";
		private const string DocRtlEntryStyleName = "DocTest-Entry-Rtl";
		private const string DocRtlEntryDisplayName = "Doc Rtl Entry";
		private const string DocSenseStyleName = "DocTest-Sense";
		private const string DocSenseDisplayName = "Doc Sense";
		private const string DocSubSenseStyleName = "DocTest-SubSense";
		private const string DocSubSenseDisplayName = "Doc Subsense";
		private const string DocHeadwordStyleName = "DocTest-Headword";
		private const string DocGlossStyleName = "DocTest-Gloss";
		private const string LetterHeadingDisplayName = "Letter Heading";
		private const string RtlVernacularWs = "he";
		private const string RtlAnalysisWs = "ar";
		private const string UnlistedWs = "pt";

		/// <summary>The XML parts of a saved .docx file.</summary>
		private sealed class SavedDocx
		{
			public XmlDocument Document;
			public XmlDocument DocumentRelationships;
			public XmlDocument Styles;
			public XmlDocument Numbering;
			public XmlDocument Settings;
			public readonly Dictionary<string, XmlDocument> Headers = new Dictionary<string, XmlDocument>();
			public readonly List<string> PartNames = new List<string>();
			public XmlNamespaceManager Ns;

			public int Count(XmlNode context, string xpath)
			{
				return context.SelectNodes(xpath, Ns).Count;
			}

			/// <summary>The attribute values or element texts the XPath selects, in document
			/// order.</summary>
			public string[] Values(XmlNode context, string xpath)
			{
				return context.SelectNodes(xpath, Ns).Cast<XmlNode>().Select(node => node.Value ?? node.InnerText).ToArray();
			}

			public string Value(XmlNode context, string xpath)
			{
				var values = Values(context, xpath);
				Assert.That(values.Length, Is.EqualTo(1), $"Expected one match for {xpath}");
				return values[0];
			}

			/// <summary>The field instructions in the header part a section refers to by
			/// relationship id, in order, however each field is written.</summary>
			public string[] HeaderFieldInstructions(string relationshipId)
			{
				var target = Value(DocumentRelationships, $"/rel:Relationships/rel:Relationship[@Id='{relationshipId}']/@Target");
				var header = Headers[target.Substring(target.LastIndexOf('/') + 1)];
				Assert.That(Value(header, "/w:hdr/w:p/w:pPr/w:pStyle/@w:val"), Is.EqualTo("Header"));
				Assert.That(Count(header, "/w:hdr/w:p/w:r/w:tab"), Is.EqualTo(1));
				return Values(header, "/w:hdr/w:p/w:fldSimple/@w:instr | /w:hdr/w:p/w:r/w:instrText")
					.Select(instruction => instruction.Trim()).ToArray();
			}
		}

		private SavedDocx SaveAndReadDocx(IEnumerable<ICmObject> entries, DictionaryConfigurationModel configuration)
		{
			using (var folder = new TemporaryFolder(Path.GetRandomFileName()))
			{
				var filePath = Path.Combine(folder.Path, "dictionary.docx");
				var decorator = new DictionaryPublicationDecorator(Cache, m_Clerk.VirtualListPublisher, m_Clerk.VirtualFlid);

				// SUT
				LcmWordGenerator.SavePublishedDocx(entries.Select(entry => entry.Hvo).ToArray(), m_Clerk, decorator,
					int.MaxValue, configuration, m_propertyTable, filePath);

				AssertIsValidDocx(filePath);
				return ReadDocx(filePath);
			}
		}

		/// <summary>
		/// Asserts that the saved file has no Open XML validation errors against the
		/// Office 2007 schema.
		/// </summary>
		private static void AssertIsValidDocx(string filePath)
		{
			using (var document = WordprocessingDocument.Open(filePath, false))
			{
				var errors = new OpenXmlValidator(FileFormatVersions.Office2007).Validate(document)
					.Select(error => $"{error.Part?.Uri}{error.Path?.XPath}: {error.Description}").ToArray();
				Assert.That(errors, Is.Empty, "Open XML validation errors in the saved document");
			}
		}

		private static SavedDocx ReadDocx(string filePath)
		{
			var nameTable = new NameTable();
			var result = new SavedDocx { Ns = new XmlNamespaceManager(nameTable) };
			result.Ns.AddNamespace("w", WordMlNamespace);
			result.Ns.AddNamespace("r", RelationshipsNamespace);
			result.Ns.AddNamespace("rel", PackageRelationshipsNamespace);
			result.Ns.AddNamespace("a", DrawingMlNamespace);
			result.Ns.AddNamespace("wp", WordDrawingNamespace);
			result.Ns.AddNamespace("pic", PictureNamespace);
			using (var archive = ZipFile.OpenRead(filePath))
			{
				foreach (var zipEntry in archive.Entries.OrderBy(e => e.FullName, StringComparer.Ordinal))
				{
					result.PartNames.Add(zipEntry.FullName);
					if (!zipEntry.FullName.EndsWith(".xml") && !zipEntry.FullName.EndsWith(".rels"))
						continue;
					var part = new XmlDocument(nameTable);
					using (var stream = zipEntry.Open())
					{
						part.Load(stream);
					}
					switch (zipEntry.FullName)
					{
						case "word/document.xml":
							result.Document = part;
							break;
						case "word/_rels/document.xml.rels":
							result.DocumentRelationships = part;
							break;
						case "word/styles.xml":
							result.Styles = part;
							break;
						case "word/numbering.xml":
							result.Numbering = part;
							break;
						case "word/settings.xml":
							result.Settings = part;
							break;
						default:
							if (zipEntry.FullName.StartsWith("word/header"))
								result.Headers[zipEntry.FullName.Substring("word/".Length)] = part;
							break;
					}
				}
			}
			return result;
		}

		private void EnsureDocumentTestStyles()
		{
			var styles = FontHeightAdjuster.StyleSheetFromPropertyTable(m_propertyTable).Styles;
			if (styles.Contains(DocEntryStyleName))
				return;

			if (!styles.Contains("Dictionary-Normal"))
				styles.Add(new BaseStyleInfo { Name = "Dictionary-Normal", IsParagraphStyle = true });
			styles.Add(CreateDocumentEntryStyle(DocEntryStyleName, false));
			styles.Add(CreateDocumentEntryStyle(DocRtlEntryStyleName, true));

			var numberInfo = new BulletInfo { m_numberScheme = VwBulNum.kvbnArabic, m_start = 1 };
			var senseStyle = new TestStyle(new InheritableStyleProp<BulletInfo>(numberInfo), Cache)
			{
				Name = DocSenseStyleName, IsParagraphStyle = true
			};
			senseStyle.SetExplicitParaIntProp((int)FwTextPropType.ktptLeadingIndent, 0, 24 * 1000);
			styles.Add(senseStyle);

			var bulletInfo = new BulletInfo { m_numberScheme = VwBulNum.kvbnBulletBase + 1 };
			var subSenseStyle = new TestStyle(new InheritableStyleProp<BulletInfo>(bulletInfo), Cache)
			{
				Name = DocSubSenseStyleName, IsParagraphStyle = true
			};
			subSenseStyle.SetExplicitParaIntProp((int)FwTextPropType.ktptLeadingIndent, 0, 36 * 1000);
			styles.Add(subSenseStyle);

			var headwordFont = new FontInfo();
			headwordFont.m_fontName.ExplicitValue = "Times New Roman";
			headwordFont.m_fontSize.ExplicitValue = 14 * 1000;
			headwordFont.m_bold.ExplicitValue = true;
			headwordFont.m_fontColor.ExplicitValue = Color.Blue;
			var headwordStyle = new TestStyle(headwordFont, Cache) { Name = DocHeadwordStyleName, IsParagraphStyle = false };
			var hebrewFont = new FontInfo();
			hebrewFont.m_fontName.ExplicitValue = "Ezra SIL";
			hebrewFont.m_fontSize.ExplicitValue = 16 * 1000;
			hebrewFont.m_italic.ExplicitValue = true;
			// Hebrew is created without joining the project's vernacular list, so a
			// left-to-right document is the same whichever test runs first.
			Cache.ServiceLocator.WritingSystemManager.GetOrSet(RtlVernacularWs, out var hebrew);
			headwordStyle.SetWsStyle(hebrewFont, hebrew.Handle);
			styles.Add(headwordStyle);

			var glossFont = new FontInfo();
			glossFont.m_italic.ExplicitValue = true;
			glossFont.m_fontSize.ExplicitValue = 9 * 1000;
			glossFont.m_backColor.ExplicitValue = Color.Yellow;
			glossFont.m_underline.ExplicitValue = FwUnderlineType.kuntSingle;
			glossFont.m_superSub.ExplicitValue = FwSuperscriptVal.kssvSuper;
			styles.Add(new TestStyle(glossFont, Cache) { Name = DocGlossStyleName, IsParagraphStyle = false });
		}

		private TestStyle CreateDocumentEntryStyle(string name, bool rightToLeft)
		{
			var fontInfo = new FontInfo();
			fontInfo.m_fontSize.ExplicitValue = 11 * 1000;
			var style = new TestStyle(fontInfo, Cache) { Name = name, IsParagraphStyle = true };
			style.SetExplicitParaIntProp((int)FwTextPropType.ktptAlign, 0, (int)FwTextAlign.ktalJustify);
			style.SetExplicitParaIntProp((int)FwTextPropType.ktptLeadingIndent, 0, 24 * 1000);
			style.SetExplicitParaIntProp((int)FwTextPropType.ktptTrailingIndent, 0, 6 * 1000);
			style.SetExplicitParaIntProp((int)FwTextPropType.ktptFirstIndent, 0, -12 * 1000);
			style.SetExplicitParaIntProp((int)FwTextPropType.ktptSpaceBefore, 0, 3 * 1000);
			style.SetExplicitParaIntProp((int)FwTextPropType.ktptSpaceAfter, 0, 6 * 1000);
			style.SetExplicitParaIntProp((int)FwTextPropType.ktptLineHeight, (int)FwTextPropVar.ktpvRelative, 2 * 10000);
			style.SetExplicitParaIntProp((int)FwTextPropType.ktptBorderColor, 0, (int)ColorUtil.ConvertColorToBGR(Color.Red));
			style.SetExplicitParaIntProp((int)FwTextPropType.ktptBorderBottom, 0, 1000);
			style.SetExplicitParaIntProp((int)FwTextPropType.ktptKeepWithNext, 0, 1);
			style.SetExplicitParaIntProp((int)FwTextPropType.ktptKeepTogether, 0, 1);
			if (rightToLeft)
			{
				style.SetExplicitParaIntProp((int)FwTextPropType.ktptRightToLeft, (int)FwTextPropVar.ktpvEnum,
					(int)TriStateBool.triTrue);
			}
			return style;
		}

		private ILexEntry CreateEntryForDocument(string headword, string headwordWs, string gloss, string glossWs)
		{
			var entry = Cache.ServiceLocator.GetInstance<ILexEntryFactory>().Create();
			var wsHeadword = ConfiguredXHTMLGeneratorTests.EnsureWritingSystemSetup(Cache, headwordWs, true);
			var wsGloss = ConfiguredXHTMLGeneratorTests.EnsureWritingSystemSetup(Cache, glossWs, false);
			ConfiguredXHTMLGeneratorTests.AddHeadwordToEntry(entry, headword, wsHeadword);
			ConfiguredXHTMLGeneratorTests.AddSenseToEntry(entry, gloss, wsGloss, Cache);
			return entry;
		}

		/// <summary>
		/// A dictionary configuration with a headword, numbered senses in paragraphs, bulleted
		/// subsenses in paragraphs, and optionally pictures and nodes between the headword and
		/// the senses.
		/// </summary>
		private static DictionaryConfigurationModel CreateDocumentConfiguration(string headwordWs, string glossWs,
			string entryStyle, string entryLabel, bool withPictures = false,
			params ConfigurableDictionaryNode[] afterHeadword)
		{
			var headwordNode = new ConfigurableDictionaryNode
			{
				FieldDescription = "MLHeadWord",
				CSSClassNameOverride = "headword",
				DictionaryNodeOptions = ConfiguredXHTMLGeneratorTests.GetWsOptionsForLanguages(new[] { headwordWs }),
				Style = DocHeadwordStyleName,
				Label = "Headword",
				After = " "
			};
			var glossNode = new ConfigurableDictionaryNode
			{
				FieldDescription = "Gloss",
				DictionaryNodeOptions = ConfiguredXHTMLGeneratorTests.GetWsOptionsForLanguages(new[] { glossWs }),
				Style = DocGlossStyleName,
				Label = "Gloss"
			};
			var subSensesNode = new ConfigurableDictionaryNode
			{
				FieldDescription = "SensesOS",
				CSSClassNameOverride = "subsenses",
				DictionaryNodeOptions = new DictionaryNodeSenseOptions { DisplayEachSenseInAParagraph = true },
				Children = new List<ConfigurableDictionaryNode> { glossNode },
				StyleType = ConfigurableDictionaryNode.StyleTypes.Paragraph,
				Style = DocSubSenseStyleName,
				Label = DocSubSenseDisplayName
			};
			var sensesNode = new ConfigurableDictionaryNode
			{
				FieldDescription = "SensesOS",
				CSSClassNameOverride = "senses",
				DictionaryNodeOptions = new DictionaryNodeSenseOptions { DisplayEachSenseInAParagraph = true },
				Children = new List<ConfigurableDictionaryNode> { glossNode, subSensesNode },
				StyleType = ConfigurableDictionaryNode.StyleTypes.Paragraph,
				Style = DocSenseStyleName,
				Label = DocSenseDisplayName
			};
			var children = new List<ConfigurableDictionaryNode> { headwordNode };
			children.AddRange(afterHeadword);
			children.Add(sensesNode);
			if (withPictures)
			{
				var thumbNailNode = new ConfigurableDictionaryNode
				{
					FieldDescription = "PictureFileRA",
					CSSClassNameOverride = "picture"
				};
				children.Add(new ConfigurableDictionaryNode
				{
					FieldDescription = "PicturesOfSenses",
					CSSClassNameOverride = "Pictures",
					DictionaryNodeOptions = new DictionaryNodePictureOptions { MaximumWidth = 1.5f, MaximumHeight = 1.0f },
					Children = new List<ConfigurableDictionaryNode> { thumbNailNode },
					Label = "Pictures"
				});
			}
			var mainEntryNode = new ConfigurableDictionaryNode
			{
				FieldDescription = "LexEntry",
				CSSClassNameOverride = "entry",
				Children = children,
				StyleType = ConfigurableDictionaryNode.StyleTypes.Paragraph,
				Style = entryStyle,
				Label = entryLabel
			};
			CssGeneratorTests.PopulateFieldsForTesting(mainEntryNode);
			var configuration = new DictionaryConfigurationModel(false)
			{
				Label = "Document Test",
				Parts = new List<ConfigurableDictionaryNode> { mainEntryNode },
				Pictures = new PictureConfiguration { Width = 1.5, Height = 1.0 }
			};
			DictionaryConfigurationModel.SpecifyParentsAndReferences(configuration.Parts, configuration, configuration.SharedItems);
			return configuration;
		}

		/// <summary>
		/// Saves a left-to-right dictionary: abri (one sense), arbre (two senses, the second with
		/// two subsenses), and bois (one sense with a picture).
		/// </summary>
		private SavedDocx SaveLeftToRightDictionary()
		{
			EnsureDocumentTestStyles();
			var wsEn = Cache.WritingSystemFactory.GetWsFromStr("en");
			var abri = CreateEntryForDocument("abri", "fr", "shelter", "en");
			var arbre = CreateEntryForDocument("arbre", "fr", "tree", "en");
			ConfiguredXHTMLGeneratorTests.AddSenseAndTwoSubsensesToEntry(arbre, "mast", Cache, wsEn);
			var bois = CreateEntryForDocument("bois", "fr", "wood", "en");
			bois.SensesOS[0].PicturesOS.Add(ConfiguredXHTMLGeneratorTests.CreatePicture(Cache));
			var configuration = CreateDocumentConfiguration("fr", "en", DocEntryStyleName, DocEntryDisplayName, true);
			return SaveAndReadDocx(new ICmObject[] { abri, arbre, bois }, configuration);
		}

		private static string[] BodyParagraphStyles(SavedDocx docx)
		{
			return docx.Values(docx.Document, "/w:document/w:body/w:p/w:pPr/w:pStyle/@w:val");
		}

		private static string[] LetterHeadings(SavedDocx docx)
		{
			return docx.Values(docx.Document,
				$"/w:document/w:body/w:p[w:pPr/w:pStyle/@w:val='{LetterHeadingDisplayName}']/w:r/w:t");
		}

		private static string[] RunTexts(SavedDocx docx, string runStyle)
		{
			return docx.Values(docx.Document, $"/w:document/w:body/w:p/w:r[w:rPr/w:rStyle/@w:val='{runStyle}']/w:t");
		}

		/// <summary>The XPath of a style's paragraph properties in the styles part.</summary>
		private static string ParagraphPropertiesOf(string styleId)
		{
			return $"/w:styles/w:style[@w:styleId='{styleId}']/w:pPr";
		}

		/// <summary>The XPath of a style's run properties in the styles part.</summary>
		private static string RunPropertiesOf(string styleId)
		{
			return $"/w:styles/w:style[@w:styleId='{styleId}']/w:rPr";
		}

		/// <summary>
		/// Asserts how many attributes the elements under a style's w:pPr or w:rPr have in
		/// total, and how many of those elements have no attribute. With an assertion on each
		/// value, this shows that the style has no other property.
		/// </summary>
		private static void AssertPropertyCount(SavedDocx docx, string properties, int attributeCount, int flagCount)
		{
			Assert.That(docx.Count(docx.Styles, properties + "/*/@*"), Is.EqualTo(attributeCount),
				$"Attributes under {properties}");
			Assert.That(docx.Count(docx.Styles, properties + "/*[not(@*)]"), Is.EqualTo(flagCount),
				$"Elements without attributes under {properties}");
		}

		private static void AssertEntryParagraphProperties(SavedDocx docx, string styleId, bool rightToLeft)
		{
			var properties = ParagraphPropertiesOf(styleId);
			Assert.That(docx.Value(docx.Styles, properties + "/w:jc/@w:val"), Is.EqualTo("both"));
			Assert.That(docx.Value(docx.Styles, properties + "/w:ind/@w:hanging"), Is.EqualTo("240"));
			Assert.That(docx.Value(docx.Styles, properties + "/w:ind/@w:left"), Is.EqualTo("720"));
			Assert.That(docx.Value(docx.Styles, properties + "/w:ind/@w:right"), Is.EqualTo("120"));
			Assert.That(docx.Value(docx.Styles, properties + "/w:spacing/@w:line"), Is.EqualTo("440"));
			Assert.That(docx.Value(docx.Styles, properties + "/w:spacing/@w:before"), Is.EqualTo("60"));
			Assert.That(docx.Value(docx.Styles, properties + "/w:spacing/@w:after"), Is.EqualTo("120"));
			Assert.That(docx.Count(docx.Styles, properties + "/w:keepNext"), Is.EqualTo(1));
			Assert.That(docx.Count(docx.Styles, properties + "/w:keepLines"), Is.EqualTo(1));
			Assert.That(docx.Count(docx.Styles, properties + "/w:bidi"), Is.EqualTo(rightToLeft ? 1 : 0));
			// The style's bottom border is absent: the Word export writes no paragraph borders.
			Assert.That(docx.Count(docx.Styles, properties + "/w:pBdr"), Is.EqualTo(0));
			AssertPropertyCount(docx, properties, 7, rightToLeft ? 3 : 2);
		}

		private static void AssertSenseParagraphProperties(SavedDocx docx, string styleId, string leftIndent)
		{
			var properties = ParagraphPropertiesOf(styleId);
			Assert.That(docx.Value(docx.Styles, properties + "/w:ind/@w:left"), Is.EqualTo(leftIndent));
			Assert.That(docx.Value(docx.Styles, properties + "/w:spacing/@w:before"), Is.EqualTo("0"));
			Assert.That(docx.Value(docx.Styles, properties + "/w:spacing/@w:after"), Is.EqualTo("0"));
			AssertPropertyCount(docx, properties, 3, 0);
		}

		private static void AssertPictureParagraphProperties(SavedDocx docx, string styleId, string justification)
		{
			var properties = ParagraphPropertiesOf(styleId);
			Assert.That(docx.Value(docx.Styles, properties + "/w:jc/@w:val"), Is.EqualTo(justification));
			Assert.That(docx.Value(docx.Styles, properties + "/w:spacing/@w:before"), Is.EqualTo("0"));
			Assert.That(docx.Value(docx.Styles, properties + "/w:spacing/@w:after"), Is.EqualTo("0"));
			AssertPropertyCount(docx, properties, 3, 0);
		}

		/// <summary>
		/// Asserts on the run properties of a style made from the headword character style:
		/// the font for all four script ranges, the size in half-points, bold, the colour, and
		/// italic when the writing system's override sets it.
		/// </summary>
		private static void AssertHeadwordRunProperties(SavedDocx docx, string styleId, string font, string halfPoints,
			bool italic)
		{
			var properties = RunPropertiesOf(styleId);
			foreach (var scriptRange in new[] { "ascii", "hAnsi", "cs", "eastAsia" })
				Assert.That(docx.Value(docx.Styles, $"{properties}/w:rFonts/@w:{scriptRange}"), Is.EqualTo(font));
			Assert.That(docx.Value(docx.Styles, properties + "/w:sz/@w:val"), Is.EqualTo(halfPoints));
			Assert.That(docx.Value(docx.Styles, properties + "/w:szCs/@w:val"), Is.EqualTo(halfPoints));
			Assert.That(docx.Value(docx.Styles, properties + "/w:b/@w:val"), Is.EqualTo("true"));
			Assert.That(docx.Value(docx.Styles, properties + "/w:bCs/@w:val"), Is.EqualTo("true"));
			Assert.That(docx.Value(docx.Styles, properties + "/w:color/@w:val"), Is.EqualTo("0000FF"));
			var expectedItalic = italic ? new[] { "true" } : new string[0];
			Assert.That(docx.Values(docx.Styles, properties + "/w:i/@w:val"), Is.EqualTo(expectedItalic));
			Assert.That(docx.Values(docx.Styles, properties + "/w:iCs/@w:val"), Is.EqualTo(expectedItalic));
			AssertPropertyCount(docx, properties, italic ? 11 : 9, 0);
		}

		private static void AssertGlossRunProperties(SavedDocx docx, string styleId)
		{
			var properties = RunPropertiesOf(styleId);
			Assert.That(docx.Value(docx.Styles, properties + "/w:sz/@w:val"), Is.EqualTo("18"));
			Assert.That(docx.Value(docx.Styles, properties + "/w:szCs/@w:val"), Is.EqualTo("18"));
			Assert.That(docx.Value(docx.Styles, properties + "/w:i/@w:val"), Is.EqualTo("true"));
			Assert.That(docx.Value(docx.Styles, properties + "/w:iCs/@w:val"), Is.EqualTo("true"));
			Assert.That(docx.Value(docx.Styles, properties + "/w:shd/@w:val"), Is.EqualTo("clear"));
			Assert.That(docx.Value(docx.Styles, properties + "/w:shd/@w:color"), Is.EqualTo("auto"));
			Assert.That(docx.Value(docx.Styles, properties + "/w:shd/@w:fill"), Is.EqualTo("FFFF00"));
			Assert.That(docx.Value(docx.Styles, properties + "/w:vertAlign/@w:val"), Is.EqualTo("superscript"));
			Assert.That(docx.Value(docx.Styles, properties + "/w:u/@w:val"), Is.EqualTo("single"));
			AssertPropertyCount(docx, properties, 9, 0);
		}

		/// <summary>
		/// Asserts on the section properties. The sections that end inside the body have
		/// the expected column counts, in order. Each is continuous, refers to both page
		/// headers, and is marked right-to-left only when expected. The section that ends
		/// the body has two columns and no header references.
		/// </summary>
		private static void AssertSections(SavedDocx docx, bool rightToLeft, params string[] expectedColumnCounts)
		{
			const string inBody = "/w:document/w:body/w:p/w:pPr/w:sectPr";
			Assert.That(docx.Values(docx.Document, inBody + "/w:cols/@w:num"), Is.EqualTo(expectedColumnCounts));
			var sectionCount = expectedColumnCounts.Length;
			Assert.That(docx.Count(docx.Document, inBody + "/w:cols[@w:equalWidth='true']"), Is.EqualTo(sectionCount));
			Assert.That(docx.Count(docx.Document, inBody + "/w:type[@w:val='continuous']"), Is.EqualTo(sectionCount));
			Assert.That(docx.Count(docx.Document, inBody + "/w:headerReference[@w:type='even'][@r:id='EvenPages']"),
				Is.EqualTo(sectionCount));
			Assert.That(docx.Count(docx.Document, inBody + "/w:headerReference[@w:type='default'][@r:id='OddPages']"),
				Is.EqualTo(sectionCount));
			Assert.That(docx.Count(docx.Document, inBody + "/w:bidi"), Is.EqualTo(rightToLeft ? sectionCount : 0));

			const string lastInBody = "/w:document/w:body/*[last()][self::w:sectPr]";
			Assert.That(docx.Count(docx.Document, "/w:document/w:body/w:sectPr"), Is.EqualTo(1));
			Assert.That(docx.Value(docx.Document, lastInBody + "/w:cols/@w:num"), Is.EqualTo("2"));
			Assert.That(docx.Value(docx.Document, lastInBody + "/w:type/@w:val"), Is.EqualTo("continuous"));
			Assert.That(docx.Count(docx.Document, lastInBody + "/w:headerReference"), Is.EqualTo(0));
			Assert.That(docx.Count(docx.Document, lastInBody + "/w:bidi"), Is.EqualTo(rightToLeft ? 1 : 0));
		}

		/// <summary>
		/// Asserts that the even page header has the first guideword then the page
		/// number, and the odd page header has the page number then the last guideword.
		/// A right-to-left guideword is a field of three runs, each marked right-to-left.
		/// Any other field is one element, and nothing else in a header is marked.
		/// </summary>
		private static void AssertPageHeaders(SavedDocx docx, string guidewordStyle, bool rightToLeftGuideword = false)
		{
			Assert.That(docx.Headers.Count, Is.EqualTo(2));
			Assert.That(docx.HeaderFieldInstructions("EvenPages"),
				Is.EqualTo(new[] { $"STYLEREF \"{guidewordStyle}\" \\* MERGEFORMAT", "PAGE" }));
			Assert.That(docx.HeaderFieldInstructions("OddPages"),
				Is.EqualTo(new[] { "PAGE", $"STYLEREF \"{guidewordStyle}\" \\l \\* MERGEFORMAT" }));
			// The run that begins the field, then the run with its instruction, then the run
			// that ends it.
			const string markedRun = "[self::w:r][w:rPr/w:rtl]";
			const string markedField = "/w:hdr/w:p/w:r[w:rPr/w:rtl][w:fldChar/@w:fldCharType='begin']" +
				"/following-sibling::*[1]" + markedRun + "[w:instrText]" +
				"/following-sibling::*[1]" + markedRun + "[w:fldChar/@w:fldCharType='end']";
			foreach (var header in docx.Headers.Values)
			{
				Assert.That(docx.Count(header, markedField), Is.EqualTo(rightToLeftGuideword ? 1 : 0));
				Assert.That(docx.Count(header, "//w:rtl"), Is.EqualTo(rightToLeftGuideword ? 3 : 0));
				Assert.That(docx.Count(header, "/w:hdr/w:p/w:fldSimple"), Is.EqualTo(rightToLeftGuideword ? 1 : 2));
			}
		}

		[Test]
		public void SavePublishedDocx_LeftToRightDictionary_BodyHasLetterHeadingsEntriesAndSections()
		{
			var docx = SaveLeftToRightDictionary();

			Assert.That(BodyParagraphStyles(docx), Is.EqualTo(new[]
			{
				LetterHeadingDisplayName, DocEntryDisplayName, DocSenseDisplayName,
				DocEntryDisplayName, DocSenseDisplayName, DocSenseDisplayName, DocSubSenseDisplayName, DocSubSenseDisplayName,
				LetterHeadingDisplayName, DocEntryDisplayName, DocSenseDisplayName, "Pictureframe Textbox"
			}));
			Assert.That(LetterHeadings(docx), Is.EqualTo(new[] { "A a", "B b" }));
			Assert.That(RunTexts(docx, "Letter Heading[lang=fr]"), Is.EqualTo(new[] { "A a", "B b" }));
			Assert.That(RunTexts(docx, "Headword[lang=fr]"), Is.EqualTo(new[] { "abri", "arbre", "bois" }));
			Assert.That(RunTexts(docx, "Headword-Context[lang=fr]"), Is.EqualTo(new[] { " ", " ", " " }));
			Assert.That(RunTexts(docx, "Gloss[lang=en]"),
				Is.EqualTo(new[] { "shelter", "tree", "mast", "mast2.1", "mast2.2", "wood" }));
			AssertSections(docx, false, "1", "2", "1", "2");
			Assert.That(docx.Count(docx.Document, "//w:rtl"), Is.EqualTo(0));
		}

		[Test]
		public void SavePublishedDocx_LeftToRightDictionary_StylesPartHasParagraphAndCharacterProperties()
		{
			var docx = SaveLeftToRightDictionary();

			Assert.That(docx.Value(docx.Styles, $"/w:styles/w:style[@w:styleId='{DocEntryDisplayName}']/@w:type"),
				Is.EqualTo("paragraph"));
			Assert.That(docx.Value(docx.Styles, $"/w:styles/w:style[@w:styleId='{DocEntryDisplayName}']/w:basedOn/@w:val"),
				Is.EqualTo("Normal"));
			Assert.That(docx.Value(docx.Styles, $"/w:styles/w:style[@w:styleId='{DocEntryDisplayName}']/w:link/@w:val"),
				Is.EqualTo(DocEntryDisplayName + "-char"));
			AssertEntryParagraphProperties(docx, DocEntryDisplayName, false);
			var entryCharacterProperties = RunPropertiesOf(DocEntryDisplayName + "-char");
			Assert.That(docx.Value(docx.Styles, entryCharacterProperties + "/w:sz/@w:val"), Is.EqualTo("22"));
			Assert.That(docx.Value(docx.Styles, entryCharacterProperties + "/w:szCs/@w:val"), Is.EqualTo("22"));
			AssertPropertyCount(docx, entryCharacterProperties, 2, 0);
			AssertSenseParagraphProperties(docx, DocSenseDisplayName, "480");
			AssertSenseParagraphProperties(docx, DocSubSenseDisplayName, "720");

			Assert.That(docx.Value(docx.Styles, "/w:styles/w:style[@w:styleId='Headword[lang=fr]']/@w:type"),
				Is.EqualTo("character"));
			Assert.That(docx.Value(docx.Styles, "/w:styles/w:style[@w:styleId='Headword[lang=fr]']/w:basedOn/@w:val"),
				Is.EqualTo("Normal Font[lang=fr]"));
			AssertHeadwordRunProperties(docx, "Headword[lang=fr]", "Times New Roman", "28", false);
			AssertHeadwordRunProperties(docx, "Headword-Context[lang=fr]", "Times New Roman", "28", false);
			AssertGlossRunProperties(docx, "Gloss[lang=en]");
			Assert.That(docx.Count(docx.Styles, "//w:bidi"), Is.EqualTo(0));

			// Every style the body refers to is defined in the styles part.
			var definedStyles = docx.Values(docx.Styles, "/w:styles/w:style/@w:styleId");
			Assert.That(definedStyles, Is.Unique);
			Assert.That(docx.Values(docx.Document, "//w:pStyle/@w:val").Distinct(), Is.SubsetOf(definedStyles));
			Assert.That(docx.Values(docx.Document, "//w:rStyle/@w:val").Distinct(), Is.SubsetOf(definedStyles));
		}

		[Test]
		public void SavePublishedDocx_LeftToRightDictionary_NumberingRestartsForEachEntry()
		{
			var docx = SaveLeftToRightDictionary();

			string NumIdOfParagraph(string text) => docx.Value(docx.Document,
				$"/w:document/w:body/w:p[w:r/w:t='{text}']/w:pPr/w:numPr[w:ilvl/@w:val='0']/w:numId/@w:val");
			string AbstractNumOf(string numId) => docx.Value(docx.Numbering,
				$"/w:numbering/w:num[@w:numId='{numId}']/w:abstractNumId/@w:val");
			string[] StartOverridesOf(string numId) => docx.Values(docx.Numbering,
				$"/w:numbering/w:num[@w:numId='{numId}']/w:lvlOverride[@w:ilvl='0']/w:startOverride/@w:val");
			string LevelOf(string abstractNumId) =>
				$"/w:numbering/w:abstractNum[@w:abstractNumId='{abstractNumId}']/w:lvl[@w:ilvl='0']";

			// The first sense of each entry restarts the numbering at 1. A later sense
			// continues it.
			var firstSenseNumIds = new[] { NumIdOfParagraph("shelter"), NumIdOfParagraph("tree"), NumIdOfParagraph("wood") };
			Assert.That(firstSenseNumIds, Is.Unique);
			foreach (var numId in firstSenseNumIds)
				Assert.That(StartOverridesOf(numId), Is.EqualTo(new[] { "1" }));
			var secondSenseNumId = NumIdOfParagraph("mast");
			Assert.That(firstSenseNumIds, Has.None.EqualTo(secondSenseNumId));
			Assert.That(StartOverridesOf(secondSenseNumId), Is.Empty);

			var numberedList = AbstractNumOf(secondSenseNumId);
			foreach (var numId in firstSenseNumIds)
				Assert.That(AbstractNumOf(numId), Is.EqualTo(numberedList));
			Assert.That(docx.Value(docx.Numbering, LevelOf(numberedList) + "/w:numFmt/@w:val"), Is.EqualTo("decimal"));
			Assert.That(docx.Value(docx.Numbering, LevelOf(numberedList) + "/w:lvlText/@w:val"), Is.EqualTo("%1"));
			Assert.That(docx.Value(docx.Numbering, LevelOf(numberedList) + "/w:start/@w:val"), Is.EqualTo("1"));

			// Both subsenses share one bulleted list.
			var bulletNumId = NumIdOfParagraph("mast2.1");
			Assert.That(NumIdOfParagraph("mast2.2"), Is.EqualTo(bulletNumId));
			var bulletedList = AbstractNumOf(bulletNumId);
			Assert.That(bulletedList, Is.Not.EqualTo(numberedList));
			Assert.That(docx.Value(docx.Numbering, LevelOf(bulletedList) + "/w:numFmt/@w:val"), Is.EqualTo("bullet"));
			Assert.That(docx.Value(docx.Numbering, LevelOf(bulletedList) + "/w:lvlText/@w:val"), Is.EqualTo("•"));
			Assert.That(docx.Count(docx.Numbering, "/w:numbering/w:abstractNum"), Is.EqualTo(2));
			Assert.That(docx.Count(docx.Numbering, "/w:numbering/w:num"), Is.EqualTo(5));
		}

		[Test]
		public void SavePublishedDocx_LeftToRightDictionary_PictureIsEmbeddedInAFrame()
		{
			var docx = SaveLeftToRightDictionary();

			const string imageRelationship = "/rel:Relationships/rel:Relationship[substring-after(@Type, 'relationships/')='image']";
			Assert.That(docx.Value(docx.DocumentRelationships, imageRelationship + "/@Target"), Is.EqualTo("/media/image.jpg"));
			Assert.That(docx.PartNames, Does.Contain("media/image.jpg"));
			Assert.That(docx.Value(docx.Document, "//pic:pic/pic:blipFill/a:blip/@r:embed"),
				Is.EqualTo(docx.Value(docx.DocumentRelationships, imageRelationship + "/@Id")));

			// The frame is the configured maximum width (1.5 inches) plus 24 points wide,
			// and the picture height plus 48 points high. Sizes are in English Metric
			// Units, 914400 to the inch.
			const string frame = "/w:document/w:body/w:p[w:pPr/w:pStyle/@w:val='Pictureframe Textbox']/w:r/w:drawing/wp:inline";
			Assert.That(docx.Value(docx.Document, frame + "/wp:extent/@cx"), Is.EqualTo("1676400"));
			Assert.That(docx.Value(docx.Document, frame + "/wp:extent/@cy"), Is.EqualTo("1524000"));

			// The picture is scaled to the configured maximum height (1 inch) and keeps
			// its proportions.
			const string picture = frame + "//w:txbxContent/w:p[w:pPr/w:pStyle/@w:val='Picture And Caption']/w:r/w:drawing/wp:inline";
			Assert.That(docx.Value(docx.Document, picture + "/wp:extent/@cx"), Is.EqualTo("724580"));
			Assert.That(docx.Value(docx.Document, picture + "/wp:extent/@cy"), Is.EqualTo("914400"));
			Assert.That(docx.Value(docx.Document, picture + "//pic:spPr/a:xfrm/a:ext/@cx"), Is.EqualTo("724580"));
			Assert.That(docx.Value(docx.Document, picture + "//pic:spPr/a:xfrm/a:ext/@cy"), Is.EqualTo("914400"));
			Assert.That(docx.Value(docx.Document, picture + "//pic:nvPicPr/pic:cNvPr/@name"), Is.EqualTo("test_auth_copy_license"));

			AssertPictureParagraphProperties(docx, "Pictureframe Textbox", "right");
			AssertPictureParagraphProperties(docx, "Picture And Caption", "center");
		}

		[Test]
		public void SavePublishedDocx_LeftToRightDictionary_HasPageHeadersAndSettings()
		{
			var docx = SaveLeftToRightDictionary();

			AssertPageHeaders(docx, "Headword[lang=fr]");
			Assert.That(docx.Values(docx.Settings, "/w:settings/w:compat/w:compatSetting/@w:name"),
				Is.EqualTo(new[] { "compatibilityMode", "overrideTableStyleFontSizeAndJustification" }));
			Assert.That(docx.Value(docx.Settings, "//w:compatSetting[@w:name='compatibilityMode']/@w:val"), Is.EqualTo("16"));
			Assert.That(docx.Count(docx.Settings, "/w:settings/w:evenAndOddHeaders"), Is.EqualTo(1));
			Assert.That(docx.PartNames, Is.EquivalentTo(new[]
			{
				"[Content_Types].xml", "_rels/.rels", "media/image.jpg", "word/_rels/document.xml.rels", "word/document.xml",
				"word/header1.xml", "word/header2.xml", "word/numbering.xml", "word/settings.xml", "word/styles.xml"
			}));
		}

		[Test]
		public void SavePublishedDocx_TableInCustomField_HasGridAndContinuationParagraph()
		{
			EnsureDocumentTestStyles();
			var wsEn = Cache.WritingSystemFactory.GetWsFromStr("en");
			const string tableFieldName = "Doc Table";
			SavedDocx docx;
			using (var tableField = new CustomFieldForTest(Cache, tableFieldName,
				Cache.MetaDataCacheAccessor.GetClassId("LexEntry"), wsEn, CellarPropertyType.String, Guid.Empty))
			{
				var abri = CreateEntryForDocument("abri", "fr", "shelter", "en");
				// A title, a heading row and a data row, two columns wide.
				Cache.MainCacheAccessor.SetString(abri.Hvo, tableField.Flid,
					TsStringUtils.MakeString(@"\d Forms \tr \th1 one \th2 many \tr \tc1 abri \tc2 abris", wsEn));
				var tableNode = new ConfigurableDictionaryNode
				{
					FieldDescription = tableFieldName,
					IsCustomField = true,
					DictionaryNodeOptions = ConfiguredXHTMLGeneratorTests.GetWsOptionsForLanguages(new[] { "en" }),
					Label = "Table",
					After = "."
				};
				var configuration = CreateDocumentConfiguration("fr", "en", DocEntryStyleName, DocEntryDisplayName,
					false, tableNode);
				docx = SaveAndReadDocx(new ICmObject[] { abri }, configuration);
			}

			// The grid follows the table properties. It has an entry for each column and
			// gives no widths.
			const string table = "/w:document/w:body/w:tbl";
			Assert.That(docx.Count(docx.Document, table), Is.EqualTo(1));
			Assert.That(docx.Count(docx.Document, table + "/*[1][self::w:tblPr]"), Is.EqualTo(1));
			Assert.That(docx.Count(docx.Document, table + "/*[2][self::w:tblGrid]"), Is.EqualTo(1));
			Assert.That(docx.Count(docx.Document, table + "/w:tblGrid/w:gridCol"), Is.EqualTo(2));
			Assert.That(docx.Count(docx.Document, table + "/w:tblGrid/w:gridCol/@*"), Is.EqualTo(0));
			Assert.That(docx.Count(docx.Document, table + "/w:tr"), Is.EqualTo(3));
			// A heading cell is bold for complex scripts as well, so it stays bold when its
			// run is marked right-to-left.
			Assert.That(docx.Values(docx.Document, table + "/w:tr/w:tc/w:p/w:r[w:rPr[w:b and w:bCs]]/w:t"),
				Is.EqualTo(new[] { "one", "many" }));
			Assert.That(docx.Count(docx.Document, table + "//w:b"), Is.EqualTo(2));

			// The paragraph after the table has the entry style without its hanging indent.
			const string continueStyle = DocEntryDisplayName + "-Continue";
			Assert.That(BodyParagraphStyles(docx), Does.Contain(continueStyle));
			var properties = ParagraphPropertiesOf(continueStyle);
			Assert.That(docx.Value(docx.Styles, properties + "/w:ind/@w:left"), Is.EqualTo("720"));
			Assert.That(docx.Value(docx.Styles, properties + "/w:ind/@w:right"), Is.EqualTo("120"));
			Assert.That(docx.Count(docx.Styles, properties + "/w:ind/@*"), Is.EqualTo(2));
		}

		/// <summary>
		/// The styled paragraphs and the tables of the body, in order: a paragraph as its
		/// style and the text of its own runs, a table as "table".
		/// </summary>
		private static string[] BodyOutline(SavedDocx docx)
		{
			return docx.Document.SelectNodes("/w:document/w:body/w:p[w:pPr/w:pStyle] | /w:document/w:body/w:tbl", docx.Ns)
				.Cast<XmlNode>().Select(block => block.LocalName == "tbl"
					? "table"
					: docx.Value(block, "w:pPr/w:pStyle/@w:val") + ": " + string.Concat(docx.Values(block, "w:r/w:t")))
				.ToArray();
		}

		/// <summary>
		/// Saves a dictionary of the one entry, with a group displayed in a paragraph between
		/// the headword and the senses. The group holds the entry's literal meaning, then the
		/// given nodes, then its bibliography.
		/// </summary>
		private SavedDocx SaveDictionaryWithParagraphGroup(ILexEntry entry, params ConfigurableDictionaryNode[] middleNodes)
		{
			EnsureDocumentTestStyles();
			var wsEn = Cache.WritingSystemFactory.GetWsFromStr("en");
			entry.LiteralMeaning.set_String(wsEn, TsStringUtils.MakeString("before", wsEn));
			entry.Bibliography.set_String(wsEn, TsStringUtils.MakeString("after", wsEn));
			var children = new List<ConfigurableDictionaryNode>
			{
				new ConfigurableDictionaryNode
				{
					FieldDescription = "LiteralMeaning",
					DictionaryNodeOptions = ConfiguredXHTMLGeneratorTests.GetWsOptionsForLanguages(new[] { "en" }),
					Label = "Literal Meaning"
				}
			};
			children.AddRange(middleNodes);
			children.Add(new ConfigurableDictionaryNode
			{
				FieldDescription = "Bibliography",
				DictionaryNodeOptions = ConfiguredXHTMLGeneratorTests.GetWsOptionsForLanguages(new[] { "en" }),
				Label = "Bibliography"
			});
			var groupNode = new ConfigurableDictionaryNode
			{
				FieldDescription = "DocGroup",
				DictionaryNodeOptions = new DictionaryNodeGroupingOptions { DisplayEachInAParagraph = true },
				Children = children,
				StyleType = ConfigurableDictionaryNode.StyleTypes.Paragraph,
				Style = DocEntryStyleName,
				Label = "Doc Group"
			};
			var configuration = CreateDocumentConfiguration("fr", "en", DocEntryStyleName, DocEntryDisplayName,
				false, groupNode);
			return SaveAndReadDocx(new ICmObject[] { entry }, configuration);
		}

		[Test]
		public void SavePublishedDocx_GroupInParagraph_HoldsItsInlineContent()
		{
			var docx = SaveDictionaryWithParagraphGroup(CreateEntryForDocument("abri", "fr", "shelter", "en"));

			Assert.That(BodyOutline(docx), Is.EqualTo(new[]
			{
				"Letter Heading: A a", "Doc Entry: abri ", "[Doc Group]: beforeafter", "Doc Sense: shelter"
			}));
		}

		[Test]
		public void SavePublishedDocx_GroupInParagraphWithParagraphContent_PutsTheParagraphsAfterItsOwn()
		{
			var glossNode = new ConfigurableDictionaryNode
			{
				FieldDescription = "Gloss",
				DictionaryNodeOptions = ConfiguredXHTMLGeneratorTests.GetWsOptionsForLanguages(new[] { "en" }),
				Label = "Group Gloss"
			};
			var sensesNode = new ConfigurableDictionaryNode
			{
				FieldDescription = "SensesOS",
				CSSClassNameOverride = "groupsenses",
				DictionaryNodeOptions = new DictionaryNodeSenseOptions { DisplayEachSenseInAParagraph = true },
				Children = new List<ConfigurableDictionaryNode> { glossNode },
				StyleType = ConfigurableDictionaryNode.StyleTypes.Paragraph,
				Style = DocSubSenseStyleName,
				Label = "Group Senses"
			};

			var docx = SaveDictionaryWithParagraphGroup(CreateEntryForDocument("abri", "fr", "shelter", "en"), sensesNode);

			// The group's paragraph ends before the sense paragraph, and the rest of the
			// group goes on in a paragraph of the continuation style.
			Assert.That(BodyOutline(docx), Is.EqualTo(new[]
			{
				"Letter Heading: A a", "Doc Entry: abri ", "[Doc Group]: before", "Group Senses: shelter",
				"[Doc Group]-Continue: after", "Doc Sense: shelter"
			}));
			Assert.That(docx.Values(docx.Document, "//w:pStyle/@w:val").Distinct(),
				Is.SubsetOf(docx.Values(docx.Styles, "/w:styles/w:style/@w:styleId")));
		}

		[Test]
		public void SavePublishedDocx_GroupInParagraphWithTable_PutsTheTableAfterItsOwnParagraph()
		{
			var wsEn = Cache.WritingSystemFactory.GetWsFromStr("en");
			const string tableFieldName = "Doc Group Table";
			SavedDocx docx;
			using (var tableField = new CustomFieldForTest(Cache, tableFieldName,
				Cache.MetaDataCacheAccessor.GetClassId("LexEntry"), wsEn, CellarPropertyType.String, Guid.Empty))
			{
				var abri = CreateEntryForDocument("abri", "fr", "shelter", "en");
				Cache.MainCacheAccessor.SetString(abri.Hvo, tableField.Flid,
					TsStringUtils.MakeString(@"\tr \tc1 abri \tc2 abris", wsEn));
				var tableNode = new ConfigurableDictionaryNode
				{
					FieldDescription = tableFieldName,
					IsCustomField = true,
					DictionaryNodeOptions = ConfiguredXHTMLGeneratorTests.GetWsOptionsForLanguages(new[] { "en" }),
					Label = "Table"
				};
				docx = SaveDictionaryWithParagraphGroup(abri, tableNode);
			}

			Assert.That(BodyOutline(docx), Is.EqualTo(new[]
			{
				"Letter Heading: A a", "Doc Entry: abri ", "[Doc Group]: before", "table",
				"[Doc Group]-Continue: after", "Doc Sense: shelter"
			}));
		}

		[Test]
		public void SavePublishedDocx_GroupInParagraphWithPicture_PutsThePictureFrameAfterItsOwnParagraph()
		{
			var bois = CreateEntryForDocument("bois", "fr", "wood", "en");
			bois.SensesOS[0].PicturesOS.Add(ConfiguredXHTMLGeneratorTests.CreatePicture(Cache));
			var picturesNode = new ConfigurableDictionaryNode
			{
				FieldDescription = "PicturesOfSenses",
				CSSClassNameOverride = "Pictures",
				DictionaryNodeOptions = new DictionaryNodePictureOptions { MaximumWidth = 1.5f, MaximumHeight = 1.0f },
				Children = new List<ConfigurableDictionaryNode>
				{
					new ConfigurableDictionaryNode { FieldDescription = "PictureFileRA", CSSClassNameOverride = "picture" }
				},
				Label = "Pictures"
			};

			var docx = SaveDictionaryWithParagraphGroup(bois, picturesNode);

			Assert.That(BodyOutline(docx), Is.EqualTo(new[]
			{
				"Letter Heading: B b", "Doc Entry: bois ", "[Doc Group]: before", "Pictureframe Textbox: ",
				"[Doc Group]-Continue: after", "Doc Sense: wood"
			}));
			Assert.That(docx.Count(docx.Document, "//w:txbxContent//pic:pic"), Is.EqualTo(1));
		}

		/// <summary>The styles of the body runs marked right-to-left, in order.</summary>
		private static string[] RightToLeftRunStyles(SavedDocx docx)
		{
			return docx.Values(docx.Document, "/w:document/w:body/w:p/w:r[w:rPr/w:rtl]/w:rPr/w:rStyle/@w:val");
		}

		/// <summary>
		/// Saves a dictionary of two Hebrew headwords with English glosses. While it is saved,
		/// Hebrew is right-to-left and is the default vernacular.
		/// </summary>
		private SavedDocx SaveRightToLeftVernacularDictionary(string entryStyle, string entryLabel)
		{
			EnsureDocumentTestStyles();
			var wsHe = ConfiguredXHTMLGeneratorTests.EnsureWritingSystemSetup(Cache, RtlVernacularWs, true);
			var hebrew = Cache.ServiceLocator.WritingSystemManager.Get(wsHe);
			var wasRightToLeft = hebrew.RightToLeftScript;
			var originalVernacular = Cache.ServiceLocator.WritingSystems.DefaultVernacularWritingSystem;
			try
			{
				hebrew.RightToLeftScript = true;
				Cache.ServiceLocator.WritingSystems.DefaultVernacularWritingSystem = hebrew;
				var av = CreateEntryForDocument("אב", RtlVernacularWs, "father", "en");
				var bayit = CreateEntryForDocument("בית", RtlVernacularWs, "house", "en");
				var configuration = CreateDocumentConfiguration(RtlVernacularWs, "en", entryStyle, entryLabel);
				return SaveAndReadDocx(new ICmObject[] { av, bayit }, configuration);
			}
			finally
			{
				Cache.ServiceLocator.WritingSystems.DefaultVernacularWritingSystem = originalVernacular;
				hebrew.RightToLeftScript = wasRightToLeft;
			}
		}

		[Test]
		public void SavePublishedDocx_RightToLeftVernacular_MarksSectionsStylesAndVernacularRuns()
		{
			var docx = SaveRightToLeftVernacularDictionary(DocRtlEntryStyleName, DocRtlEntryDisplayName);

			Assert.That(BodyParagraphStyles(docx), Is.EqualTo(new[]
			{
				LetterHeadingDisplayName, DocRtlEntryDisplayName, DocSenseDisplayName,
				LetterHeadingDisplayName, DocRtlEntryDisplayName, DocSenseDisplayName
			}));
			Assert.That(LetterHeadings(docx), Is.EqualTo(new[] { "א", "ב" }));
			Assert.That(RunTexts(docx, "Headword[lang=he]"), Is.EqualTo(new[] { "אב", "בית" }));
			Assert.That(RunTexts(docx, "Gloss[lang=en]"), Is.EqualTo(new[] { "father", "house" }));
			AssertSections(docx, true, "1", "2", "1", "2");

			// Every run in the right-to-left writing system is marked right-to-left, and
			// no other run is.
			Assert.That(RightToLeftRunStyles(docx), Is.EqualTo(new[]
			{
				"Letter Heading[lang=he]", "Headword[lang=he]", "Headword-Context[lang=he]",
				"Letter Heading[lang=he]", "Headword[lang=he]", "Headword-Context[lang=he]"
			}));
			Assert.That(docx.Count(docx.Document, "//w:r[w:rPr/w:rStyle/@w:val='Gloss[lang=en]']"), Is.EqualTo(2));
			Assert.That(docx.Count(docx.Document, "//w:rtl"), Is.EqualTo(6));

			// Only the right-to-left paragraph style is marked right-to-left.
			AssertEntryParagraphProperties(docx, DocRtlEntryDisplayName, true);
			Assert.That(docx.Count(docx.Styles, "//w:bidi"), Is.EqualTo(1));

			// Font, size, bold, and italic are each written for complex scripts as well.
			AssertHeadwordRunProperties(docx, "Headword[lang=he]", "Ezra SIL", "32", true);
			AssertPageHeaders(docx, "Headword[lang=he]", true);
		}

		[Test]
		public void SavePublishedDocx_RightToLeftVernacularInLeftToRightDictionary_MarksHeadwordsAndGuidewords()
		{
			var docx = SaveRightToLeftVernacularDictionary(DocEntryStyleName, DocEntryDisplayName);

			Assert.That(LetterHeadings(docx), Is.EqualTo(new[] { "א", "ב" }));
			Assert.That(RunTexts(docx, "Headword[lang=he]"), Is.EqualTo(new[] { "אב", "בית" }));
			Assert.That(RunTexts(docx, "Headword-Context[lang=he]"), Is.EqualTo(new[] { " ", " " }));
			AssertSections(docx, false, "1", "2", "1", "2");

			// A headword is text in a right-to-left writing system, so its run is marked. A
			// letter heading and the text after a headword are marked only when the entry
			// style is right-to-left as well.
			Assert.That(RightToLeftRunStyles(docx), Is.EqualTo(new[] { "Headword[lang=he]", "Headword[lang=he]" }));
			Assert.That(docx.Count(docx.Document, "//w:rtl"), Is.EqualTo(2));
			Assert.That(docx.Count(docx.Styles, "//w:bidi"), Is.EqualTo(0));
			AssertPageHeaders(docx, "Headword[lang=he]", true);
		}

		[Test]
		public void SavePublishedDocx_RightToLeftAnalysisInLeftToRightDictionary_MarksTheGlossRuns()
		{
			EnsureDocumentTestStyles();
			var wsAr = ConfiguredXHTMLGeneratorTests.EnsureWritingSystemSetup(Cache, RtlAnalysisWs, false);
			var arabic = Cache.ServiceLocator.WritingSystemManager.Get(wsAr);
			var wasRightToLeft = arabic.RightToLeftScript;
			SavedDocx docx;
			try
			{
				arabic.RightToLeftScript = true;
				var abri = CreateEntryForDocument("abri", "fr", "مأوى", RtlAnalysisWs);
				var bois = CreateEntryForDocument("bois", "fr", "خشب", RtlAnalysisWs);
				var configuration = CreateDocumentConfiguration("fr", RtlAnalysisWs, DocEntryStyleName, DocEntryDisplayName);
				docx = SaveAndReadDocx(new ICmObject[] { abri, bois }, configuration);
			}
			finally
			{
				arabic.RightToLeftScript = wasRightToLeft;
			}

			Assert.That(LetterHeadings(docx), Is.EqualTo(new[] { "A a", "B b" }));
			Assert.That(RunTexts(docx, "Headword[lang=fr]"), Is.EqualTo(new[] { "abri", "bois" }));
			Assert.That(RunTexts(docx, "Gloss[lang=ar]"), Is.EqualTo(new[] { "مأوى", "خشب" }));
			AssertSections(docx, false, "1", "2", "1", "2");

			// A gloss is text in a right-to-left writing system, so its run is marked though
			// the entry style is left-to-right. No other run, style or paragraph is marked.
			Assert.That(RightToLeftRunStyles(docx), Is.EqualTo(new[] { "Gloss[lang=ar]", "Gloss[lang=ar]" }));
			Assert.That(docx.Count(docx.Document, "//w:rtl"), Is.EqualTo(2));
			Assert.That(docx.Count(docx.Styles, "//w:bidi"), Is.EqualTo(0));
			Assert.That(docx.Count(docx.Styles, "//w:rtl"), Is.EqualTo(0));

			// The gloss style still has its complex-script size and italic properties.
			AssertGlossRunProperties(docx, "Gloss[lang=ar]");
			AssertPageHeaders(docx, "Headword[lang=fr]");
		}

		/// <summary>
		/// Makes a string of three runs. The first and last are in one writing system, and the
		/// middle one is in another and has a character style.
		/// </summary>
		private static ITsString MakeStringWithStyledMiddleRun(string first, string middle, string last, int outerWs,
			int middleWs)
		{
			var builder = TsStringUtils.MakeIncStrBldr();
			builder.SetIntPropValues((int)FwTextPropType.ktptWs, (int)FwTextPropVar.ktpvDefault, outerWs);
			builder.Append(first);
			builder.SetIntPropValues((int)FwTextPropType.ktptWs, (int)FwTextPropVar.ktpvDefault, middleWs);
			builder.SetStrPropValue((int)FwTextPropType.ktptNamedStyle, DocGlossStyleName);
			builder.Append(middle);
			builder.SetIntPropValues((int)FwTextPropType.ktptWs, (int)FwTextPropVar.ktpvDefault, outerWs);
			builder.SetStrPropValue((int)FwTextPropType.ktptNamedStyle, null);
			builder.Append(last);
			return builder.GetString();
		}

		/// <summary>
		/// Saves one entry that has a bibliography in Hebrew and in English, and its date in
		/// the Hebrew writing system. The Hebrew bibliography has an English run in the middle
		/// and the English one a Hebrew run. Hebrew is right-to-left while it is saved.
		/// </summary>
		private SavedDocx SaveDictionaryWithMixedDirectionStrings(string entryStyle, string entryLabel)
		{
			EnsureDocumentTestStyles();
			var wsEn = Cache.WritingSystemFactory.GetWsFromStr("en");
			var wsHe = ConfiguredXHTMLGeneratorTests.EnsureWritingSystemSetup(Cache, RtlVernacularWs, true);
			var hebrew = Cache.ServiceLocator.WritingSystemManager.Get(wsHe);
			var wasRightToLeft = hebrew.RightToLeftScript;
			try
			{
				hebrew.RightToLeftScript = true;
				var abri = CreateEntryForDocument("abri", "fr", "shelter", "en");
				abri.Bibliography.set_String(wsHe, MakeStringWithStyledMiddleRun("דוד", " et ", "דניאל", wsHe, wsEn));
				abri.Bibliography.set_String(wsEn, MakeStringWithStyledMiddleRun("see ", "שלום", " too", wsEn, wsHe));
				var bibliographyNode = new ConfigurableDictionaryNode
				{
					FieldDescription = "Bibliography",
					DictionaryNodeOptions = ConfiguredXHTMLGeneratorTests.GetWsOptionsForLanguages(new[] { RtlVernacularWs, "en" }),
					Label = "Bibliography"
				};
				var dateNode = new ConfigurableDictionaryNode
				{
					FieldDescription = "DateModified",
					DictionaryNodeOptions = ConfiguredXHTMLGeneratorTests.GetWsOptionsForLanguages(new[] { RtlVernacularWs }),
					Label = "Date Modified"
				};
				var configuration = CreateDocumentConfiguration("fr", "en", entryStyle, entryLabel, false,
					bibliographyNode, dateNode);
				return SaveAndReadDocx(new ICmObject[] { abri }, configuration);
			}
			finally
			{
				hebrew.RightToLeftScript = wasRightToLeft;
			}
		}

		/// <summary>The XPath of the body runs whose style name has a prefix.</summary>
		private static string RunsWithStylePrefix(string prefix)
		{
			return $"/w:document/w:body/w:p/w:r[starts-with(w:rPr/w:rStyle/@w:val, '{prefix}')]";
		}

		[Test]
		public void SavePublishedDocx_MixedDirectionStringsInLeftToRightDictionary_MarksEachStringByItsDirection()
		{
			var docx = SaveDictionaryWithMixedDirectionStrings(DocEntryStyleName, DocEntryDisplayName);

			var bibliographyRuns = RunsWithStylePrefix("Bibliography");
			Assert.That(docx.Values(docx.Document, bibliographyRuns + "/w:t"),
				Is.EqualTo(new[] { "דוד", " et ", "דניאל", "see ", "שלום", " too" }));
			// Every run of the Hebrew string is marked, its English run too, so Word lays
			// it out as one right-to-left text. In the English string only the Hebrew run
			// is marked.
			Assert.That(docx.Values(docx.Document, bibliographyRuns + "[w:rPr/w:rtl]/w:t"),
				Is.EqualTo(new[] { "דוד", " et ", "דניאל", "שלום" }));
			// The date is not string text, so only a right-to-left dictionary marks it.
			Assert.That(docx.Count(docx.Document, RunsWithStylePrefix("Date Modified")), Is.EqualTo(1));
			Assert.That(docx.Count(docx.Document, "//w:rtl"), Is.EqualTo(4));
		}

		[Test]
		public void SavePublishedDocx_MixedDirectionStringsInRightToLeftDictionary_MarksEachStringByItsDirection()
		{
			var docx = SaveDictionaryWithMixedDirectionStrings(DocRtlEntryStyleName, DocRtlEntryDisplayName);

			var bibliographyRuns = RunsWithStylePrefix("Bibliography");
			Assert.That(docx.Values(docx.Document, bibliographyRuns + "/w:t"),
				Is.EqualTo(new[] { "דוד", " et ", "דניאל", "see ", "שלום", " too" }));
			// In the Hebrew string each run has its own direction. No run of the English
			// string is marked, its Hebrew run included, so Word lays it out as one
			// left-to-right text.
			Assert.That(docx.Values(docx.Document, bibliographyRuns + "[w:rPr/w:rtl]/w:t"),
				Is.EqualTo(new[] { "דוד", "דניאל" }));
			// The date's writing system and the dictionary are both right-to-left.
			Assert.That(docx.Count(docx.Document, RunsWithStylePrefix("Date Modified") + "[w:rPr/w:rtl]"),
				Is.EqualTo(1));
			Assert.That(docx.Count(docx.Document, "//w:rtl"), Is.EqualTo(3));
		}

		/// <summary>
		/// Saves one entry with Hebrew text in a custom field whose node has no writing system
		/// options, and returns the texts of the body runs marked right-to-left. The text is
		/// one run, or three with a character style on the middle one. Hebrew is right-to-left
		/// while the document is saved.
		/// </summary>
		private string[] SaveHebrewNoteAndGetRightToLeftTexts(string entryStyle, string entryLabel, bool threeRuns)
		{
			EnsureDocumentTestStyles();
			var wsHe = ConfiguredXHTMLGeneratorTests.EnsureWritingSystemSetup(Cache, RtlVernacularWs, true);
			var hebrew = Cache.ServiceLocator.WritingSystemManager.Get(wsHe);
			var wasRightToLeft = hebrew.RightToLeftScript;
			const string noteFieldName = "Doc Note";
			try
			{
				hebrew.RightToLeftScript = true;
				using (var noteField = new CustomFieldForTest(Cache, noteFieldName,
					Cache.MetaDataCacheAccessor.GetClassId("LexEntry"), wsHe, CellarPropertyType.String, Guid.Empty))
				{
					var abri = CreateEntryForDocument("abri", "fr", "shelter", "en");
					var note = threeRuns
						? MakeStringWithStyledMiddleRun("דוד", " (2) ", "דניאל", wsHe, wsHe)
						: TsStringUtils.MakeString("דוד (2)", wsHe);
					Cache.MainCacheAccessor.SetString(abri.Hvo, noteField.Flid, note);
					var noteNode = new ConfigurableDictionaryNode
					{
						FieldDescription = noteFieldName,
						IsCustomField = true,
						Label = "Note"
					};
					var configuration = CreateDocumentConfiguration("fr", "en", entryStyle, entryLabel, false, noteNode);
					var docx = SaveAndReadDocx(new ICmObject[] { abri }, configuration);
					Assert.That(string.Concat(docx.Values(docx.Document, RunsWithStylePrefix("Note") + "/w:t")),
						Is.EqualTo(note.Text));
					return docx.Values(docx.Document, "/w:document/w:body/w:p/w:r[w:rPr/w:rtl]/w:t");
				}
			}
			finally
			{
				hebrew.RightToLeftScript = wasRightToLeft;
			}
		}

		// A string of several runs whose node has no writing system options reaches the
		// export as English text. Its runs are marked only in a right-to-left dictionary.
		[Test]
		public void SavePublishedDocx_StringWithoutWritingSystemOptionsInRightToLeftDictionary_MarksItsRuns()
		{
			Assert.That(SaveHebrewNoteAndGetRightToLeftTexts(DocRtlEntryStyleName, DocRtlEntryDisplayName, true),
				Is.EqualTo(new[] { "דוד", " (2) ", "דניאל" }));
		}

		[Test]
		public void SavePublishedDocx_StringWithoutWritingSystemOptionsInLeftToRightDictionary_MarksNoRun()
		{
			Assert.That(SaveHebrewNoteAndGetRightToLeftTexts(DocEntryStyleName, DocEntryDisplayName, true), Is.Empty);
		}

		[Test]
		public void SavePublishedDocx_OneRunStringWithoutWritingSystemOptionsInLeftToRightDictionary_MarksTheRun()
		{
			Assert.That(SaveHebrewNoteAndGetRightToLeftTexts(DocEntryStyleName, DocEntryDisplayName, false),
				Is.EqualTo(new[] { "דוד (2)" }));
		}

		/// <summary>
		/// Gets the handle of a writing system that the project has, but in neither of its
		/// writing system lists. That is how the writing system setup dialog leaves a
		/// hidden one.
		/// </summary>
		private int EnsureUnlistedWritingSystem()
		{
			Cache.ServiceLocator.WritingSystemManager.GetOrSet(UnlistedWs, out var unlisted);
			Assert.That(Cache.ServiceLocator.WritingSystems.AllWritingSystems, Does.Not.Contain(unlisted));
			return unlisted.Handle;
		}

		/// <summary>The XPath of the name of the style that a style is based on.</summary>
		private static string BasedOnOf(string styleId)
		{
			return $"/w:styles/w:style[@w:styleId='{styleId}']/w:basedOn/@w:val";
		}

		/// <summary>
		/// Asserts that the styles part defines every style that a paragraph, a run or
		/// another style refers to.
		/// </summary>
		private static void AssertEveryReferencedStyleIsDefined(SavedDocx docx)
		{
			var definedStyles = docx.Values(docx.Styles, "/w:styles/w:style/@w:styleId");
			Assert.That(docx.Values(docx.Document, "//w:pStyle/@w:val").Distinct(), Is.SubsetOf(definedStyles));
			Assert.That(docx.Values(docx.Document, "//w:rStyle/@w:val").Distinct(), Is.SubsetOf(definedStyles));
			Assert.That(docx.Values(docx.Styles, "/w:styles/w:style/w:basedOn/@w:val").Distinct(),
				Is.SubsetOf(definedStyles));
		}

		private static ConfigurableDictionaryNode CreateBibliographyNode(DictionaryNodeOptions wsOptions)
		{
			return new ConfigurableDictionaryNode
			{
				FieldDescription = "Bibliography",
				DictionaryNodeOptions = wsOptions,
				Label = "Bibliography"
			};
		}

		[Test]
		public void SavePublishedDocx_RunInWritingSystemOutsideTheLists_WritesTheRunInItsOwnStyle()
		{
			EnsureDocumentTestStyles();
			var wsEn = Cache.WritingSystemFactory.GetWsFromStr("en");
			var wsUnlisted = EnsureUnlistedWritingSystem();
			var abri = CreateEntryForDocument("abri", "fr", "shelter", "en");
			var bibliography = TsStringUtils.MakeString("see Lisboa too", wsEn).GetBldr();
			bibliography.SetIntPropValues(4, 10, (int)FwTextPropType.ktptWs, (int)FwTextPropVar.ktpvDefault, wsUnlisted);
			abri.Bibliography.set_String(wsEn, bibliography.GetString());
			var configuration = CreateDocumentConfiguration("fr", "en", DocEntryStyleName, DocEntryDisplayName, false,
				CreateBibliographyNode(ConfiguredXHTMLGeneratorTests.GetWsOptionsForLanguages(new[] { "en" })));

			var docx = SaveAndReadDocx(new ICmObject[] { abri }, configuration);

			Assert.That(docx.Values(docx.Document, RunsWithStylePrefix("Bibliography") + "/w:t"),
				Is.EqualTo(new[] { "see ", "Lisboa", " too" }));
			var unlistedStyle = $"Bibliography[lang={UnlistedWs}]";
			Assert.That(RunTexts(docx, unlistedStyle), Is.EqualTo(new[] { "Lisboa" }));
			Assert.That(docx.Value(docx.Styles, BasedOnOf(unlistedStyle)), Is.EqualTo($"Normal Font[lang={UnlistedWs}]"));
			AssertEveryReferencedStyleIsDefined(docx);
		}

		// Text typed in French into the English field has no run in English, the writing
		// system that the abbreviation is for.
		[Test]
		public void SavePublishedDocx_AbbreviationOfStringWithNoRunInItsWritingSystem_WritesBoth()
		{
			EnsureDocumentTestStyles();
			var wsEn = Cache.WritingSystemFactory.GetWsFromStr("en");
			var abri = CreateEntryForDocument("abri", "fr", "shelter", "en");
			var wsFr = Cache.WritingSystemFactory.GetWsFromStr("fr");
			abri.Bibliography.set_String(wsEn, TsStringUtils.MakeString("voir Dupont", wsFr));
			var configuration = CreateDocumentConfiguration("fr", "en", DocEntryStyleName, DocEntryDisplayName, false,
				CreateBibliographyNode(ConfiguredXHTMLGeneratorTests.GetWsOptionsForLanguageswithDisplayWsAbbrev(new[] { "en" })));

			var docx = SaveAndReadDocx(new ICmObject[] { abri }, configuration);

			var english = Cache.ServiceLocator.WritingSystemManager.Get(wsEn);
			Assert.That(RunTexts(docx, "Writing System Abbreviation[lang=en]"),
				Is.EqualTo(new[] { english.Abbreviation + " " }));
			Assert.That(RunTexts(docx, "Bibliography[lang=fr]"), Is.EqualTo(new[] { "voir Dupont" }));
			AssertEveryReferencedStyleIsDefined(docx);
		}

		/// <summary>
		/// Saves one entry with a numbered sense while <paramref name="numberWs"/> is the
		/// project's writing system for sense numbers.
		/// </summary>
		private SavedDocx SaveDictionaryWithSenseNumberIn(string numberWs)
		{
			EnsureDocumentTestStyles();
			var homographConfiguration = Cache.ServiceLocator.GetInstance<HomographConfiguration>();
			var originalWs = homographConfiguration.WritingSystem;
			try
			{
				homographConfiguration.WritingSystem = numberWs;
				var abri = CreateEntryForDocument("abri", "fr", "shelter", "en");
				var configuration = CreateDocumentConfiguration("fr", "en", DocEntryStyleName, DocEntryDisplayName);
				var senseOptions = (DictionaryNodeSenseOptions)configuration.Parts[0].Children.Last().DictionaryNodeOptions;
				senseOptions.NumberingStyle = "%d";
				senseOptions.NumberEvenASingleSense = true;
				return SaveAndReadDocx(new ICmObject[] { abri }, configuration);
			}
			finally
			{
				homographConfiguration.WritingSystem = originalWs;
			}
		}

		// A hidden writing system stays the project's writing system for sense numbers.
		[Test]
		public void SavePublishedDocx_SenseNumberInWritingSystemOutsideTheLists_WritesTheNumber()
		{
			EnsureUnlistedWritingSystem();

			var docx = SaveDictionaryWithSenseNumberIn(UnlistedWs);

			var numberStyle = $"Sense Number[lang={UnlistedWs}]";
			Assert.That(RunTexts(docx, numberStyle), Is.EqualTo(new[] { "1" }));
			Assert.That(docx.Value(docx.Styles, BasedOnOf(numberStyle)), Is.EqualTo($"Normal Font[lang={UnlistedWs}]"));
			AssertEveryReferencedStyleIsDefined(docx);
		}

		// The text that reports a mistake in a table is in the writing system of the FLEx
		// interface, which need not be in the project's lists.
		[Test]
		public void SavePublishedDocx_TableMistakeWithInterfaceWritingSystemOutsideTheLists_WritesTheError()
		{
			EnsureDocumentTestStyles();
			EnsureUnlistedWritingSystem();
			var wsEn = Cache.WritingSystemFactory.GetWsFromStr("en");
			var wsManager = Cache.ServiceLocator.WritingSystemManager;
			var originalUserWs = wsManager.UserWritingSystem;
			const string tableFieldName = "Doc Table";
			try
			{
				wsManager.UserWritingSystem = wsManager.Get(UnlistedWs);
				using (var tableField = new CustomFieldForTest(Cache, tableFieldName, LexEntryTags.kClassId,
					WritingSystemServices.kwsAnal, CellarPropertyType.String, Guid.Empty))
				{
					var abri = CreateEntryForDocument("abri", "fr", "shelter", "en");
					// Text between \tr and the first cell marker is a mistake.
					Cache.MainCacheAccessor.SetString(abri.Hvo, tableField.Flid,
						TsStringUtils.MakeString(@"\tr stray \tc1 cell", wsEn));
					var tableNode = new ConfigurableDictionaryNode
					{
						FieldDescription = tableFieldName,
						IsCustomField = true,
						Label = "Table"
					};
					var configuration = CreateDocumentConfiguration("fr", "en", DocEntryStyleName, DocEntryDisplayName,
						false, tableNode);

					var docx = SaveAndReadDocx(new ICmObject[] { abri }, configuration);

					var error = docx.Value(docx.Document,
						$"//w:r[w:rPr/w:rStyle/@w:val='Table[lang={UnlistedWs}]']/w:t");
					Assert.That(error, Does.Contain("\"stray\""));
					AssertEveryReferencedStyleIsDefined(docx);
				}
			}
			finally
			{
				wsManager.UserWritingSystem = originalUserWs;
			}
		}

		[Test]
		public void SavePublishedDocx_ReversalIndex_BodyHasLetterHeadingsAndReversalForms()
		{
			EnsureDocumentTestStyles();
			var wsEn = Cache.WritingSystemFactory.GetWsFromStr("en");
			var reversalIndex = Cache.ServiceLocator.GetInstance<IReversalIndexRepository>().FindOrCreateIndexForWs(wsEn);
			var reversalEntries = new List<ICmObject>();
			foreach (var pair in new[] { new[] { "shelter", "abri" }, new[] { "tree", "arbre" }, new[] { "wood", "bois" } })
			{
				var entry = CreateEntryForDocument(pair[1], "fr", pair[0], "en");
				var reversalEntry = reversalIndex.FindOrCreateReversalEntry(pair[0]);
				reversalEntry.SensesRS.Add(entry.SensesOS.First());
				reversalEntries.Add(reversalEntry);
			}
			var reversalFormNode = new ConfigurableDictionaryNode
			{
				FieldDescription = "ReversalForm",
				DictionaryNodeOptions = ConfiguredXHTMLGeneratorTests.GetWsOptionsForLanguages(new[] { "en" }),
				Style = DocHeadwordStyleName,
				Label = "Reversal Form"
			};
			var mainEntryNode = new ConfigurableDictionaryNode
			{
				FieldDescription = "ReversalIndexEntry",
				CSSClassNameOverride = "reversalindexentry",
				Children = new List<ConfigurableDictionaryNode> { reversalFormNode },
				StyleType = ConfigurableDictionaryNode.StyleTypes.Paragraph,
				Style = DocEntryStyleName,
				Label = DocEntryDisplayName
			};
			CssGeneratorTests.PopulateFieldsForTesting(mainEntryNode);
			var configuration = new DictionaryConfigurationModel(true)
			{
				Label = "Reversal Document Test",
				WritingSystem = "en",
				Parts = new List<ConfigurableDictionaryNode> { mainEntryNode }
			};
			DictionaryConfigurationModel.SpecifyParentsAndReferences(configuration.Parts, configuration, configuration.SharedItems);

			var docx = SaveAndReadDocx(reversalEntries, configuration);

			Assert.That(BodyParagraphStyles(docx), Is.EqualTo(new[]
			{
				LetterHeadingDisplayName, DocEntryDisplayName, LetterHeadingDisplayName, DocEntryDisplayName,
				LetterHeadingDisplayName, DocEntryDisplayName
			}));
			Assert.That(LetterHeadings(docx), Is.EqualTo(new[] { "S s", "T t", "W w" }));
			Assert.That(RunTexts(docx, "Reversal Form[lang=en]"), Is.EqualTo(new[] { "shelter", "tree", "wood" }));
			AssertSections(docx, false, "1", "2", "1", "2", "1", "2");
			AssertPageHeaders(docx, "Reversal Form[lang=en]");
			AssertHeadwordRunProperties(docx, "Reversal Form[lang=en]", "Times New Roman", "28", false);
			Assert.That(docx.Numbering, Is.Null);
		}
	}
}
