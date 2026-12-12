// Copyright (c) 2014-$year$ SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Icu.Collation;
using SIL.Code;
using SIL.FieldWorks.Common.FwUtils;
using SIL.FieldWorks.Common.Widgets;
using SIL.LCModel;
using SIL.LCModel.Core.Text;
using SIL.LCModel.Core.WritingSystems;
using SIL.LCModel.DomainServices;
using SIL.LCModel.Utils;
using Style = DocumentFormat.OpenXml.Wordprocessing.Style;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.UI.WebControls;
using System.Windows.Media.Imaging;
using XCore;
using XmlDrawing = DocumentFormat.OpenXml.Drawing;
using DrawingWP = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using DrawingShape = DocumentFormat.OpenXml.Office2010.Word.DrawingShape;
using Pictures = DocumentFormat.OpenXml.Drawing.Pictures;
using System.Text.RegularExpressions;
using SIL.LCModel.Core.KernelInterfaces;

namespace SIL.FieldWorks.XWorks
{
	// This alias is to be used when creating Wordprocessing Text objects,
	// since there are multiple different Text types across the packages we are using.
	using WP = DocumentFormat.OpenXml.Wordprocessing;

	public class LcmWordGenerator : ILcmContentGenerator, ILcmStylesGenerator
	{
		private LcmCache Cache { get; }
		private static WordStyleCollection s_styleCollection = null;
		private static readonly object _collectionLock = new object();
		private static readonly object _masterFragmentLock = new object();
		private const string MarkupCompatibilityNamespace = "http://schemas.openxmlformats.org/markup-compatibility/2006";
		private const string Word2010Namespace = "http://schemas.microsoft.com/office/word/2010/wordml";

		private ReadOnlyPropertyTable _propertyTable;
		public static bool IsBidi { get; internal set; }
		private static MasterDocFragment MasterFragment { get; set; }

		public LcmWordGenerator(LcmCache cache)
		{
			Cache = cache;
		}

		public void Init(ReadOnlyPropertyTable propertyTable)
		{
			_propertyTable = propertyTable;
			s_styleCollection = new WordStyleCollection(_propertyTable, _collectionLock);
		}

		public static void SavePublishedDocx(int[] entryHvos, RecordClerk clerk, DictionaryPublicationDecorator publicationDecorator, int batchSize,
			DictionaryConfigurationModel configuration, XCore.PropertyTable propertyTable, string filePath, IThreadedProgress progress = null)
		{
			using (MemoryStream mem = new MemoryStream())
			{
				MasterFragment = new MasterDocFragment(mem);

				var entryCount = entryHvos.Length;
				var cssPath = System.IO.Path.ChangeExtension(filePath, "css");
				var cache = propertyTable.GetValue<LcmCache>("cache", null);
				var generator = new LcmWordGenerator(cache);
				var readOnlyPropertyTable = new ReadOnlyPropertyTable(propertyTable);

				generator.Init(readOnlyPropertyTable);
				IsBidi = ConfiguredLcmGenerator.IsEntryStyleRtl(readOnlyPropertyTable, configuration);
				// Call GeneratorSettings with relativesPaths = false but useUri = false because that works better for Word.
				var settings = new ConfiguredLcmGenerator.GeneratorSettings(cache, readOnlyPropertyTable, false, false, true, System.IO.Path.GetDirectoryName(filePath),
							IsBidi, System.IO.Path.GetFileName(cssPath) == "configured.css")
							{ ContentGenerator = generator, StylesGenerator = generator};
				settings.StylesGenerator.AddGlobalStyles(configuration, readOnlyPropertyTable);
				string lastHeader = null;
				bool firstHeader = true;
				List<string> firstGuidewordStyles = null;
				var entryContents = new Tuple<ICmObject, IFragment>[entryCount];
				var entryActions = new List<Action>();

				// For every entry generate an action that will produce the doc fragment for that entry
				for (var i = 0; i < entryCount; ++i)
				{
					var hvo = entryHvos.ElementAt(i);
					var entry = cache.ServiceLocator.GetObject(hvo);
					var entryStringBuilder = new DocFragment();
					entryContents[i] = new Tuple<ICmObject, IFragment>(entry, entryStringBuilder);

					var generateEntryAction = new Action(() =>
					{
						var entryContent = ConfiguredLcmGenerator.GenerateContentForEntry(entry, configuration, publicationDecorator, settings);
						entryStringBuilder.Append(entryContent);
						if (progress != null)
							progress.Position++;
					});

					entryActions.Add(generateEntryAction);
				}

				// Generate all the document fragments (in parallel)
				if (progress != null)
					progress.Message = xWorksStrings.ksGeneratingDisplayFragments;
				ConfiguredLcmGenerator.SpawnEntryGenerationThreadsAndWait(entryActions, progress);

				// Generate the letter headers and insert the document fragments into the full file
				if (progress != null)
					progress.Message = xWorksStrings.ksArrangingDisplayFragments;
				var wsString = entryContents.Length > 0 ? ConfiguredLcmGenerator.GetWsForEntryType(entryContents[0].Item1, settings.Cache) : null;
				var col = FwUtils.GetCollatorForWs(wsString);

				var propStyleSheet = FontHeightAdjuster.StyleSheetFromPropertyTable(propertyTable);

				s_styleCollection.RedirectCharacterElements();
				s_styleCollection.RedirectParagraphElements();

				foreach (var entry in entryContents)
				{
					if (!entry.Item2.IsNullOrEmpty())
					{
						// Change run references to redirected styles.
						foreach (WP.Run run in ((DocFragment)entry.Item2).DocBody.Descendants<WP.Run>())
						{
							// Reset the run styles to any redirected styles and mark styles as being used.
							var charElem = GetElementFromRun(run);
							if (charElem != null) // Runs containing a 'Drawing' will not have RunProperties.
							{
								if (charElem.Redirect != null)
								{
									SetUniqueDisplayName(run, charElem.Redirect.UniqueDisplayName());
									charElem.Redirect.Used = true;
								}
								else
								{
									charElem.Used = true;
								}
							}

							// Remove temporary data
							run.ClearAllAttributes();
						}

						// Change paragraph references to redirected styles.
						foreach (WP.Paragraph para in ((DocFragment)entry.Item2).DocBody.Descendants<WP.Paragraph>())
						{
							// Reset the paragraph styles to any redirected styles and mark styles as being used.
							var paraElem = GetElementFromParagraph(para);
							if (paraElem != null)
							{
								if (paraElem.Redirect != null)
								{
									SetUniqueDisplayName(para, paraElem.Redirect.UniqueDisplayName());
									paraElem.Redirect.Used = true;
									if (paraElem.LinkedCharacterElement != null)
									{
										paraElem.LinkedCharacterElement.Redirect.Used = true;
									}
								}
								else
								{
									paraElem.Used = true;
									if (paraElem.LinkedCharacterElement != null)
									{
										paraElem.LinkedCharacterElement.Used = true;
									}
								}
							}
						}

						IFragment letterHeader = GenerateLetterHeaderIfNeeded(entry.Item1,
							ref lastHeader, col, settings, readOnlyPropertyTable, propStyleSheet, firstHeader, clerk );
						firstHeader = false;

						// If needed, append letter header to the word doc
						if (!letterHeader.IsNullOrEmpty())
							MasterFragment.Append(letterHeader);

						// Append the entry to the word doc
						MasterFragment.Append(entry.Item2);

						// Get styles if firstGuidewordStyles is null or empty
						if (firstGuidewordStyles == null || firstGuidewordStyles.Count == 0)
						{
							firstGuidewordStyles = GetFirstGuidewordStylesList((DocFragment)entry.Item2, configuration);
						}
					}
				}
				col?.Dispose();

				// The style collection is emptied before the page headers are written, so
				// the directions of the guideword styles are read here.
				var rightToLeftGuidewordStyles = GetRightToLeftGuidewordStyles(firstGuidewordStyles);

				// Set the last section of the document to be two columns and add the page headers. (The last section
				// is all the entries after the last letter header.) For the last section this information is stored
				// differently than for all the other sections:
				//
				// For the last section of the document, section properties objects must be added in two places,
				// otherwise the columns on the final page will not be balanced.
				//
				// First, a section properties object using two columns and containing the page headers must be
				// added to the paragraph properties for the last paragraph in the document.
				//
				// Second, a section properties object using two columns but omitting header information must be
				// added as the last child element of the body.

				//Adding the final section properties to the paragraph properties for the final paragraph.
				WP.Paragraph docLastParagraph = MasterFragment.GetLastParagraph();
				var lastParSectProps = new SectionProperties(
					new HeaderReference() { Id = WordStylesGenerator.PageHeaderIdEven, Type = HeaderFooterValues.Even },
					new HeaderReference() { Id = WordStylesGenerator.PageHeaderIdOdd, Type = HeaderFooterValues.Default },
					new SectionType() { Val = SectionMarkValues.Continuous },
					new Columns() { EqualWidth = true, ColumnCount = 2 }
				);
				if (IsBidi)
				{
					// Set the section to BiDi so the columns are displayed right to left.
					lastParSectProps.Append(new BiDi());
				}
				if (docLastParagraph.ParagraphProperties != null)
					docLastParagraph.ParagraphProperties.Append(lastParSectProps);
				else
				{
					docLastParagraph.ParagraphProperties = new ParagraphProperties();
					docLastParagraph.ParagraphProperties.Append(lastParSectProps);
				}

				// Adding 2 column section properties without headers as doc's last child.
				var lastChildSectProps = new SectionProperties(
					new SectionType() { Val = SectionMarkValues.Continuous },
					new Columns() { EqualWidth = true, ColumnCount = 2 }
				);
				if (IsBidi)
				{
					// Set the section to BiDi so the columns are displayed right to left.
					lastChildSectProps.Append(new BiDi());
				}
				MasterFragment.DocBody.Append(lastChildSectProps);

				if (progress != null)
					progress.Message = xWorksStrings.ksGeneratingStyleInfo;

				// Generate styles
				StyleDefinitionsPart stylePart = MasterFragment.mainDocPart.StyleDefinitionsPart;
				NumberingDefinitionsPart numberingPart = MasterFragment.mainDocPart.NumberingDefinitionsPart;
				if (stylePart == null)
				{
					// Initialize word doc's styles xml
					stylePart = AddStylesPartToPackage(MasterFragment.DocFrag);
					Styles styleSheet = new Styles();
					ConfigureStyleSheetCompatibility(styleSheet);

					// Add generated styles into the stylesheet from the collections.
					var paragraphElements = s_styleCollection.GetUsedParagraphElements();
					foreach (var element in paragraphElements)
					{
						// Generate bullet and numbering data.
						if (element.BulletInfo.HasValue)
						{
							// Initialize word doc's numbering part one time.
							if (numberingPart == null)
							{
								numberingPart = AddNumberingPartToPackage(MasterFragment.DocFrag);
							}

							GenerateBulletAndNumberingData(element, numberingPart);
						}
						styleSheet.AppendChild(element.Style);
					}
					var characterElements = s_styleCollection.GetUsedCharacterElements();
					characterElements.ForEach(element => styleSheet.AppendChild(element.Style));

					// Clear the collection.
					s_styleCollection.Clear();

					stylePart.Styles = styleSheet;
				}

				// Add the page headers.
				var headerParts = MasterFragment.mainDocPart.HeaderParts;
				if (!headerParts.Any())
				{
					AddPageHeaderPartsToPackage(MasterFragment.DocFrag, firstGuidewordStyles, rightToLeftGuidewordStyles);
				}

				// Add document settings
				DocumentSettingsPart settingsPart = MasterFragment.mainDocPart.DocumentSettingsPart;
				if (settingsPart == null)
				{
					// Initialize word doc's settings part
					settingsPart = AddDocSettingsPartToPackage(MasterFragment.DocFrag);

					settingsPart.Settings = new WP.Settings(
						new EvenAndOddHeaders(),    // Use different page headers for the even and odd pages.
						new Compatibility(
							new CompatibilitySetting()
							{
								Name = CompatSettingNameValues.CompatibilityMode,
								// val determines the version of word we are targeting.
								// 14 corresponds to Office 2010; 16 would correspond to Office 2019
								Val = new StringValue("16"),
								Uri = new StringValue("http://schemas.microsoft.com/office/word")
							},
							new CompatibilitySetting()
							{
								// specify that table style should not be overridden
								Name = CompatSettingNameValues.OverrideTableStyleFontSizeAndJustification,
								Val = new StringValue("0"),
								Uri = new StringValue("http://schemas.microsoft.com/office/word")
							}

							// If in the future, if we find that certain style items are different in different versions of word,
							// it may help to specify more compatibility settings.
							// A full list of all possible compatibility settings may be found here:
							// https://learn.microsoft.com/en-us/dotnet/api/documentformat.openxml.wordprocessing.compatsettingnamevalues?view=openxml-3.0.1
						)
					);
					settingsPart.Settings.Save();
				}

				MasterFragment.DocFrag.Dispose();

				// Create mode will overwrite any existing document at the given filePath;
				// this is expected behavior that the user is warned about
				// if they choose to export to an existing file.
				using (FileStream fileStream = new FileStream(filePath, System.IO.FileMode.Create))
				{
					mem.WriteTo(fileStream);
				}

			}
		}

		internal static IFragment GenerateLetterHeaderIfNeeded(ICmObject entry, ref string lastHeader, Collator headwordWsCollator,
			ConfiguredLcmGenerator.GeneratorSettings settings, ReadOnlyPropertyTable propertyTable, LcmStyleSheet mediatorStyleSheet,
			bool firstHeader, RecordClerk clerk = null)
		{
			StringBuilder headerTextBuilder = ConfiguredLcmGenerator.GenerateLetterHeaderIfNeeded(entry, ref lastHeader,
				headwordWsCollator, settings, clerk);

			// Create LetterHeader doc fragment and link it with the letter heading style.
			var cache = propertyTable.GetValue<LcmCache>("cache");
			var wsId = cache.ServiceLocator.WritingSystems.DefaultVernacularWritingSystem.Handle;
			var wsString = cache.WritingSystemFactory.GetStrFromWs(wsId);
			return DocFragment.GenerateLetterHeaderDocFragment(headerTextBuilder.ToString(), WordStylesGenerator.LetterHeadingDisplayName, firstHeader, wsString);
		}

		#region MasterDocFragment class
		/// <summary>
		/// The MasterDocFragment contains the data to write to a docx file. Regular
		/// DocFragments that are used to build the MasterDocFragment do not need
		/// this data.
		/// </summary>
		public class MasterDocFragment : DocFragment
		{
			internal MemoryStream MemStr { get; }
			internal WordprocessingDocument DocFrag { get; }
			internal MainDocumentPart mainDocPart { get; }

			/// <summary>
			/// Initializes the memory stream from the argument and creates
			/// an empty master doc fragment that writes to that stream.
			/// </summary>
			public MasterDocFragment(MemoryStream str)
			{
				MemStr = str;
				DocFrag = WordprocessingDocument.Open(str, true);

				// Initialize the document and body.
				mainDocPart = DocFrag.AddMainDocumentPart();
				mainDocPart.Document = new WP.Document();
				mainDocPart.Document.AppendChild(DocBody);
			}

		}
		#endregion MasterDocFragment class

		/*
		 * DocFragment Region
		 */
		#region DocFragment class
		public class DocFragment : IFragment
		{
			internal WP.Body DocBody { get; }

			/// <summary>
			/// Constructs an empty doc fragment that has a Body.
			/// </summary>
			public DocFragment()
			{
				DocBody = new WP.Body();
			}

			/// <summary>
			/// Constructs a non-empty doc fragment that has a Body which
			/// contains the given string.
			/// </summary>
			public DocFragment(string str) : this()
			{
				// Only create run, and text objects if the string is nonempty
				if (!string.IsNullOrEmpty(str))
				{
					WP.Run run = DocBody.AppendChild(new WP.Run());

					// For spaces to show correctly, set preserve spaces on the text element
					WP.Text txt = new WP.Text(str);
					txt.Space = SpaceProcessingModeValues.Preserve;
					run.AppendChild(txt);
				}
			}

			/// <summary>
			/// Generate the document fragment for a letter header.
			/// </summary>
			/// <param name="str">Letter header string.</param>
			/// <param name="styleDisplayName">Letter header style name to display in Word.</param>
			/// <param name="firstHeader">True if this is the first header being written.</param>
			internal static DocFragment GenerateLetterHeaderDocFragment(string str, string styleDisplayName, bool firstHeader, string wsString)
			{
				var docFrag = new DocFragment();
				// Only create paragraph, run, and text objects if string is nonempty
				if (!string.IsNullOrEmpty(str))
				{
					// All exported content should be NFC (LT-18177). The header letter derives from the NFD sort
					// word (see ConfiguredLcmGenerator.GetSortWordForLetterHead) and its upper-cased form can be
					// decomposed, so normalize before writing it into the run.
					str = CustomIcu.GetIcuNormalizer(FwNormalizationMode.knmNFC).Normalize(str);

					// Don't add this paragraph before the first letter header. It results in an extra blank line.
					if (!firstHeader)
					{
						// Everything other than the Letter Header should be 2 columns. Create a empty
						// paragraph with two columns for the last paragraph in the section that uses 2
						// columns. (The section is all the entries after the previous letter header.)
						var sectProps2 = new SectionProperties(
							new HeaderReference() { Id = WordStylesGenerator.PageHeaderIdEven, Type = HeaderFooterValues.Even },
							new HeaderReference() { Id = WordStylesGenerator.PageHeaderIdOdd, Type = HeaderFooterValues.Default },
							new SectionType() { Val = SectionMarkValues.Continuous },
							new Columns() { EqualWidth = true, ColumnCount = 2 }
						);
						// Set the section to BiDi so the columns are displayed right to left.
						if (IsBidi)
						{
							sectProps2.Append(new BiDi());
						}
						docFrag.DocBody.AppendChild(new WP.Paragraph(new WP.ParagraphProperties(sectProps2)));
					}

					// Create the letter header in a paragraph.
					WP.ParagraphProperties paragraphProps = new WP.ParagraphProperties(new ParagraphStyleId() { Val = styleDisplayName });
					WP.Paragraph para = docFrag.DocBody.AppendChild(new WP.Paragraph(paragraphProps));
					WP.Run run = para.AppendChild(new WP.Run());
					string uniqueDisplayName = WordStylesGenerator.LetterHeadingDisplayName + WordStylesGenerator.GetWsString(wsString);
					run.Append(GenerateRunProperties(uniqueDisplayName));
					// For spaces to show correctly, set preserve spaces on the text element
					WP.Text txt = new WP.Text(str);
					txt.Space = SpaceProcessingModeValues.Preserve;
					run.AppendChild(txt);

					// Only the Letter Header should be 1 column. Create a empty paragraph with one
					// column so the previous letter header paragraph uses 1 column.
					var sectProps1 = new SectionProperties(
						new HeaderReference() { Id = WordStylesGenerator.PageHeaderIdEven, Type = HeaderFooterValues.Even },
						new HeaderReference() { Id = WordStylesGenerator.PageHeaderIdOdd, Type = HeaderFooterValues.Default },
						new SectionType() { Val = SectionMarkValues.Continuous },
						new Columns() { EqualWidth = true, ColumnCount = 1 }
					);
					// Set the section to BiDi so the columns are displayed right to left.
					if (IsBidi)
					{
						sectProps1.Append(new BiDi());
					}
					docFrag.DocBody.AppendChild(new WP.Paragraph(new WP.ParagraphProperties(sectProps1)));
				}
				return docFrag;
			}

			/// <summary>
			/// Returns content of the doc fragment as a string.
			/// Be careful using this as document styles won't be preserved in a string.
			/// This function is primarily used inside the Length() function
			/// to check the length of text in a doc fragment.
			/// </summary>
			public override string ToString()
			{
				if (IsNullOrEmpty())
				{
					return string.Empty;
				}

				return ToString(DocBody);
			}

			private string ToString(OpenXmlElement textBody)
			{
				var FragStr = new StringBuilder();
				foreach (var docSection in textBody.Elements())
				{
					switch (docSection.LocalName)
					{
						// Text
						case "t":
							FragStr.Append(docSection.InnerText);
							break;

						// Carriage return/page break
						case "cr":
						case "br":
							FragStr.AppendLine();
							break;

						// Tab
						case "tab":
							FragStr.Append("\t");
							break;

						// Paragraph
						case "p":
							FragStr.Append(ToString(docSection));
							FragStr.AppendLine();
							break;

						case "r":
							string docStr = ToString(docSection);
							if (string.IsNullOrEmpty(docStr))
								if (docSection.Descendants<Drawing>().Any())
									docStr = "[image run]";
							FragStr.Append(docStr);
							break;

						default:
							FragStr.Append(ToString(docSection));
							break;
					}
				}
				return FragStr.ToString();
			}

			public int Length()
			{
				string str = ToString();
				return str.Length;
			}

			/// <summary>
			/// Normalizes the text in every run of the fragment to the given Unicode normalization form, in place.
			/// FieldWorks keeps strings as NFD in memory, but all exported content should be NFC (LT-18177), to
			/// match the XHTML/Webonary export. We normalize the text within the OpenXml text nodes rather than
			/// round-tripping the fragment through a string so the document structure and styles are preserved.
			/// </summary>
			public void NormalizeText(FwNormalizationMode mode)
			{
				if (IsNullOrEmpty())
					return;

				var normalizer = CustomIcu.GetIcuNormalizer(mode);
				foreach (WP.Text txt in DocBody.Descendants<WP.Text>())
				{
					// Setting Text only changes the run's text value; the xml:space attribute and all
					// run/paragraph properties (i.e. the styles) are left untouched.
					if (!string.IsNullOrEmpty(txt.Text))
						txt.Text = normalizer.Normalize(txt.Text);
				}
			}

			/// <summary>
			/// Appends one doc fragment to another.
			/// Use this if styles have already been applied.
			/// </summary>
			public void Append(IFragment frag)
			{
				foreach (OpenXmlElement elem in ((DocFragment)frag).DocBody.Elements().ToList())
				{
					// Append each element. It is necessary to deep clone the node to maintain its tree of document properties
					// and to ensure its styles will be maintained in the copy.
					this.DocBody.AppendChild(elem.CloneNode(true));
				}
			}

			/// <summary>
			/// Append a table to the doc fragment.
			/// </summary>
			/// <param name="table">The table to append.</param>
			public void AppendTable(WP.Table table)
			{
				// Deep clone the run b/c of its tree of properties and to maintain styles.
				this.DocBody.AppendChild(CloneElement(table));
			}

			/// <summary>
			/// Append a paragraph to the doc fragment.
			/// </summary>
			/// <param name="para">The paragraph to append.</param>
			public void AppendParagraph(WP.Paragraph para)
			{
				// Deep clone the run b/c of its tree of properties and to maintain styles.
				this.DocBody.AppendChild(CloneElement(para));
			}


			/// <summary>
			/// Appends a new run inside the last paragraph of the doc fragment--creates a new paragraph if none
			/// exists or if forceNewParagraph is true.
			/// The run will be added to the end of the paragraph.
			/// </summary>
			/// <param name="run">The run to append.</param>
			/// <param name="forceNewParagraph">Even if a paragraph exists, force the creation of a new paragraph.</param>
			public void AppendToParagraph(Run run, bool forceNewParagraph)
			{
				WP.Paragraph lastPar = null;

				if (forceNewParagraph)
				{
					// When forcing a new paragraph use a 'continuation' style for the new paragraph.
					// The continuation style is based on the style used in the first paragraph.
					string style = null;
					WP.Paragraph firstParagraph = DocBody.OfType<WP.Paragraph>().FirstOrDefault();
					if (firstParagraph != null)
					{
						WP.ParagraphProperties paraProps = firstParagraph.OfType<WP.ParagraphProperties>().FirstOrDefault();
						if (paraProps != null)
						{
							ParagraphStyleId styleId = paraProps.OfType<WP.ParagraphStyleId>().FirstOrDefault();
							if (styleId != null && styleId.Val != null && styleId.Val.Value != null)
							{
								var paraElem = s_styleCollection.GetParagraphElement(styleId.Val.Value);
								if (paraElem.DisplayNameBase.EndsWith(WordStylesGenerator.EntryStyleContinue))
								{
									style = paraElem.UniqueDisplayName();
								}
								else
								{
									style = paraElem.ContinuationElement.UniqueDisplayName();
								}
							}
						}
					}

					lastPar = GetNewParagraph();
					if (!string.IsNullOrEmpty(style))
					{
						WP.ParagraphProperties paragraphProps = new WP.ParagraphProperties(
							new ParagraphStyleId() { Val = style });
						lastPar.Append(paragraphProps);
					}
				}
				else
				{
					lastPar = GetLastParagraph();
				}

				// Deep clone the run b/c of its tree of properties and to maintain styles.
				lastPar.AppendChild(CloneElement(run));
			}

			public void AppendImageToTextbox(Run run, WP.ParagraphProperties paragraphProps)
			{
				WP.TextBoxContent lastTextBox = GetLastTextBox();

				if (lastTextBox == null)
					return;

				WP.Paragraph newImagePar = new WP.Paragraph();
				newImagePar.Append(paragraphProps);

				// Deep clone the run b/c of its tree of properties and to maintain styles.
				newImagePar.AppendChild(CloneElement(run));

				lastTextBox.AppendChild(newImagePar);
			}

			public void AppendCaptionParagraphToTextbox(WP.Paragraph para)
			{
				WP.TextBoxContent lastTextBox = GetLastTextBox();

				if (lastTextBox == null)
					return;
				lastTextBox.AppendChild(CloneElement(para));
			}

			/// <summary>
			/// Does a deep clone of the element.
			/// </summary>
			/// <param name="elem">Element to clone.</param>
			/// <returns>The cloned element.</returns>
			public OpenXmlElement CloneElement(OpenXmlElement elem)
			{
				return elem.CloneNode(true);
			}

			/// <summary>
			/// Appends text to the last run inside the doc fragment.
			/// If no run exists, a new one will be created.
			/// </summary>
			public void Append(string text)
			{
				WP.Run lastRun = GetLastRun();
				WP.Text newText = new WP.Text(text);
				newText.Space = SpaceProcessingModeValues.Preserve;
				lastRun.Append(newText);
			}

			public void AppendBreak()
			{
				WP.Run lastRun = GetLastRun();
				lastRun.AppendChild(new WP.Break());
			}

			public void AppendSpace()
			{
				WP.Run lastRun = GetLastRun();
				WP.Text txt = new WP.Text(" ");
				// For spaces to show correctly, set preserve spaces on the text element
				txt.Space = SpaceProcessingModeValues.Preserve;
				lastRun.AppendChild(txt);
			}

			public bool IsNullOrEmpty()
			{
				// A docbody with no children is an empty document.
				if (DocBody == null || !DocBody.HasChildren)
				{
					return true;
				}
				return false;
			}

			public void Clear()
			{
				// Clear() method is not used for the word generator.
				throw new NotImplementedException();
			}

			/// <summary>
			/// Returns last paragraph in the document if it contains any,
			/// else creates and returns a new paragraph.
			/// </summary>
			public WP.Paragraph GetLastParagraph()
			{
				List<WP.Paragraph> parList = DocBody.OfType<WP.Paragraph>().ToList();
				if (parList.Any())
					return parList.Last();
				return GetNewParagraph();
			}

			public WP.TextBoxContent GetLastTextBox()
			{
				// Returns the textbox content belonging to the last textbox added to the document
				List<WP.TextBoxContent> textBoxContList =
					DocBody.Descendants<WP.TextBoxContent>().ToList();
				if (textBoxContList.Any())
					return textBoxContList.Last();
				return null;
			}

			/// <summary>
			/// Creates and returns a new paragraph.
			/// </summary>
			public WP.Paragraph GetNewParagraph()
			{
				WP.Paragraph newPar = DocBody.AppendChild(new WP.Paragraph());
				return newPar;
			}

			public void AppendNewTextboxParagraph(Run run, WP.ParagraphProperties paragraphProps, ConfigurableDictionaryNode config)
			{
				int uniqueGraphicId;
				int uniqueInnerDrawingId;
				int uniqueOuterDrawingId;

				// Lock style collection while getting the IDs to use for the Image & Textbox
				lock (_collectionLock)
				{
					// The xml textbox image structure consists of a graphic object that is nested inside a drawing object
					// that is nested inside another drawing object.
					// The unique ID for the outer drawing object should be incremented once from the inner drawing object,
					// which should be incremented once from the unique ID of the innermost graphic object.
					uniqueGraphicId = s_styleCollection.GetAndIncrementPictureUniqueIdCount;
					uniqueInnerDrawingId = s_styleCollection.GetAndIncrementPictureUniqueIdCount;
					uniqueOuterDrawingId = s_styleCollection.GetAndIncrementPictureUniqueIdCount;

					// If the outer style for the picture textbox has not been generated yet, generate it
					if (!s_styleCollection.TryGetParagraphStyle(WordStylesGenerator.PictureTextboxOuterNodePath, out _))
						WordStylesGenerator.GeneratePictureFrameOuterStyle(config, s_styleCollection);
				}

				WP.Paragraph newImagePar = new WP.Paragraph();
				newImagePar.Append(paragraphProps);
				// Deep clone the run b/c of its tree of properties and to maintain styles.
				newImagePar.AppendChild(CloneElement(run));

				// Get the properties of the inner drawing object in order to set its unique ID.
				DrawingWP.DocProperties innerDrawingObjectProps =
					newImagePar.Descendants<DrawingWP.DocProperties>().FirstOrDefault();
				innerDrawingObjectProps.Id = Convert.ToUInt32(uniqueInnerDrawingId);

				// Get the properties of the innermost graphic object in order to set its unique ID.
				// We will also use this to get the name of the image to use in the textbox.
				Pictures.NonVisualDrawingProperties graphicObjectProps =
					newImagePar.Descendants<Pictures.NonVisualDrawingProperties>()
						.FirstOrDefault();
				graphicObjectProps.Id = Convert.ToUInt32(uniqueGraphicId);

				// Calculate the height and width in emus to use for the drawing containing the textbox.
				// Drawing extent is specified in English Metric Units or EMUs, 914400 EMUs corresponds to one inch, and there are 72 points per inch.
				const int emusPerInch = 914400;
				const double emusPerPoint = emusPerInch / 72.0;

				DrawingWP.Extent pictureExtent = newImagePar.Descendants<DrawingWP.Extent>().FirstOrDefault();

				// The textbox will resize its height as needed to fit the caption, we set its initial height as the height of the picture plus a 48 point vertical buffer.
				Int64Value textBoxExtentY = (Int64Value)Math.Ceiling((double)pictureExtent.Cy + (48.0 * emusPerPoint));

				// The textbox's width does not resize and is fixed at the value of extentX.
				// Note that not all pictures will have the same width since some pictures may have smaller width than the user-specified maximum width.
				// We use the user-specifed max width as textbox width, rather than the actual picture width, so that all textboxes
				// and therefore all captions will have equal width.

				// Calculate the maximum image width from the configuration.
				// If we cannot get the user-specified max width value, use the actual picture width:
				var picOpts = config.DictionaryNodeOptions as DictionaryNodePictureOptions;
				var maxWidth = config.Model.Pictures?.Width ?? (picOpts?.MaximumWidth ?? pictureExtent.Cx);
				Int64Value textBoxExtentX = (Int64Value)Math.Ceiling(maxWidth * emusPerInch + (24.0 * emusPerPoint));

				WP.Paragraph textBoxPar = new WP.Paragraph();

				WP.ParagraphProperties textBoxProps =
					new WP.ParagraphProperties(new ParagraphStyleId() { Val = WordStylesGenerator.PictureTextboxOuterDisplayName });
				textBoxPar.Append(textBoxProps);

				Run textBoxRun = new Run();
				Drawing textBoxDrawing = new Drawing();

				DrawingWP.Inline inline = new DrawingWP.Inline()
				{
					DistanceFromTop = (UInt32Value)0U,
					DistanceFromBottom = (UInt32Value)0U,
					DistanceFromLeft = (UInt32Value)0U,
					DistanceFromRight = (UInt32Value)0U
				};

				// This extent must also be declared later in the textbox drawing's shapeproperties element.
				inline.Append(
					new DrawingWP.Extent()
					{
						Cx = textBoxExtentX,
						Cy = textBoxExtentY
					}
				);

				// We don't apply an effect to the textbox, so effect extent is 0
				inline.Append(
					new DrawingWP.EffectExtent()
					{
						LeftEdge = 0L,
						TopEdge = 0L,
						RightEdge = 0L,
						BottomEdge = 0L
					}
				);

				// Need to add ID and name to the textbox drawing. Without them, the word document will be mis-formatted and unable to open.
				// Use the name from the picture for the textbox.
				inline.Append(new DrawingWP.DocProperties()
					{ Id = Convert.ToUInt32(uniqueOuterDrawingId), Name = graphicObjectProps.Name });

				// Graphic frame drawing properties must be specified or the word document will be mis-formatted and unable to open.
				inline.Append(
					new DrawingWP.NonVisualGraphicFrameDrawingProperties(
						new XmlDrawing.GraphicFrameLocks()//{ NoChangeAspect = true }
						)
				);

				inline.Append(
					new XmlDrawing.Graphic(

						new XmlDrawing.GraphicData(

							new DrawingShape.WordprocessingShape(

								new DrawingShape.NonVisualDrawingShapeProperties(){ TextBox = true },

								new DrawingShape.ShapeProperties(
									new XmlDrawing.TransformGroup(
										new XmlDrawing.Offset(){X=0, Y=0},
											// Specify the extent here and in the inline object itself (see above)
											new XmlDrawing.Extents(){Cx = textBoxExtentX, Cy = textBoxExtentY}
									),
									new XmlDrawing.PresetGeometry() { Preset = XmlDrawing.ShapeTypeValues.Rectangle }
								) { BlackWhiteMode = XmlDrawing.BlackWhiteModeValues.Auto },

								new DrawingShape.TextBoxInfo2(
									new WP.TextBoxContent(
										newImagePar
									)
								),

								new DrawingShape.TextBodyProperties(
									// ShapeAutoFit allows the textbox to resize vertically if its contents overflow.
									// This ensures the caption will fit in the textbox.
									new XmlDrawing.ShapeAutoFit()
								)
								{
									Rotation = 0,
									Vertical = XmlDrawing.TextVerticalValues.Horizontal,
									Wrap = XmlDrawing.TextWrappingValues.Square,
									Anchor = XmlDrawing.TextAnchoringTypeValues.Top,
									AnchorCenter = false
								}
							)
						) { Uri = "http://schemas.microsoft.com/office/word/2010/wordprocessingShape" }
					)
				);

				textBoxDrawing.Append(inline);
				textBoxRun.Append(textBoxDrawing);
				textBoxPar.Append(textBoxRun);
				DocBody.AppendChild(textBoxPar);

			}

			/// <summary>
			/// Returns last run in the document if it contains any,
			/// else creates and returns a new run.
			/// </summary>
			internal WP.Run GetLastRun()
			{
				List<WP.Run> runList = DocBody.OfType<WP.Run>().ToList();
				if (runList.Any())
					return runList.Last();

				return DocBody.AppendChild(new WP.Run());
			}
		}
		#endregion DocFragment class

		/*
		 * WordFragmentWriter Region
		 */
		#region WordFragmentWriter class
		public class WordFragmentWriter : IFragmentWriter
		{
			public DocFragment WordFragment { get; }
			private bool isDisposed;
			internal Dictionary<string, Collator> collatorCache = new Dictionary<string, Collator>();
			public bool ForceNewParagraph { get; set; } = false;

			public WordFragmentWriter(DocFragment frag)
			{
				WordFragment = frag;
			}

			public void Dispose()
			{
				// When writer is being disposed, dispose only the dictionary entries,
				// not the word doc fragment.
				// ConfiguredLcmGenerator consistently returns the fragment and disposes the writer,
				// which would otherwise result in a disposed fragment being accessed.

				if (!isDisposed)
				{
					foreach (var cachEntry in collatorCache.Values)
					{
						cachEntry?.Dispose();
					}

					GC.SuppressFinalize(this);
					isDisposed = true;
				}
			}

			public void Flush()
			{
			}

			public void Insert(IFragment frag)
			{
				WordFragment.Append(frag);
			}

			internal WP.Table CurrentTable { get; set; }
			internal WP.TableRow CurrentTableRow { get; set; }
			internal IFragment TableTitleContent { get; set; }
			internal int TableColumns { get; set; }
			internal int RowColumns { get; set; }

			/// <summary>
			/// The directions of the open direction wrappers, innermost on top. True is
			/// right to left.
			/// </summary>
			internal Stack<bool> BiDiWrappers { get; } = new Stack<bool>();

			/// <summary>
			/// True while the writer holds a string of several runs whose writing system is
			/// only a guess, because its node has no writing system options.
			/// </summary>
			internal bool StringWritingSystemIsGuess { get; set; }
		}
		#endregion WordFragmentWriter class

		/*
		 * Content Generator Region
		 */
		#region ILcmContentGenerator functions to implement
		public IFragment GenerateWsPrefixWithString(List<ConfigurableDictionaryNode> nodeList,
			ConfiguredLcmGenerator.GeneratorSettings settings, bool displayAbbreviation, int wsId, IFragment content)
		{
			if (displayAbbreviation)
			{
				// Get the unique display name to use in the run.
				string uniqueDisplayName = null;
				lock (_collectionLock)
				{
					string nodePath = CssGenerator.GetNodePath(nodeList);
					string wsAbbrevStyleName = WordStylesGenerator.WritingSystemStyleName;
					string wsAbbrevNodePath = nodePath + wsAbbrevStyleName;

					if (s_styleCollection.TryGetCharacterStyle(wsAbbrevNodePath, wsId, out CharacterElement existingWsAbbrevStyle))
					{
						uniqueDisplayName = existingWsAbbrevStyle.Style.StyleId;
					}
					// If the style is not in the collection, then add it.
					else
					{
						s_styleCollection.TryGetCharacterStyle(nodePath, wsId, out CharacterElement existingStyle);
						Debug.Assert(existingStyle != null);
						var lastNodeUniqueName = existingStyle.UniqueDisplayName();
						uniqueDisplayName = s_styleCollection.AddSpecialCharacterStyle(wsAbbrevStyleName,
							WordStylesGenerator.WritingSystemDisplayName, lastNodeUniqueName, wsAbbrevNodePath, wsId);
					}
				}

				//  Create the abbreviation run that uses the abbreviation style.
				// Note: Appending a space is similar to the code in CssGenerator.cs GenerateCssForWritingSystemPrefix() that adds
				//       a space after the abbreviation.
				string abbrev = ((CoreWritingSystemDefinition)settings.Cache.WritingSystemFactory.get_EngineOrNull(wsId)).Abbreviation + " ";
				var abbrevRun = CreateRun(abbrev, uniqueDisplayName);

				// We can't just prepend the abbreviation run because the content might already contain a before or between run.
				// The abbreviation run should go after the before or between run, but before the string run.
				bool abbrevAdded = false;
				var runs = ((DocFragment)content).DocBody.Elements<Run>().ToList<Run>();
				if (runs.Count > 1)
				{
					// To determine if the first run is before or between content, check if it's run properties
					// have the style associated with all before and between content.
					Run firstRun = runs.First();
					RunProperties runProps = firstRun.OfType<RunProperties>().FirstOrDefault();
					if (runProps != null)
					{
						RunStyle runStyle = runProps.OfType<RunStyle>().FirstOrDefault();
						if (runStyle != null && runStyle.Val.ToString().Contains(WordStylesGenerator.BeforeAfterBetween))
						{
							((DocFragment)content).DocBody.InsertAfter(abbrevRun, firstRun);
							abbrevAdded = true;
						}
					}
				}

				// There is no before or between run, so just prepend the abbreviation run.
				if (!abbrevAdded)
				{
					((DocFragment)content).DocBody.PrependChild(abbrevRun);
				}
			}

			return content;
		}

		public IFragment GenerateAudioLinkContent(ConfigurableDictionaryNode config, ConfiguredLcmGenerator.GeneratorSettings settings, string classname, string srcAttribute, string caption, string safeAudioId)
		{
			// We are not planning to support audio and video content for Word Export.
			return new DocFragment();
		}
		public IFragment WriteProcessedObject(List<ConfigurableDictionaryNode> nodeList,
			bool isBlock, IFragment elementContent, string className)
		{
			return WriteProcessedElementContent(nodeList, elementContent);
		}
		public IFragment WriteProcessedCollection(List<ConfigurableDictionaryNode> nodeList,
			bool isBlock, IFragment elementContent, string className)
		{
			return WriteProcessedElementContent(nodeList, elementContent);
		}

		private IFragment WriteProcessedElementContent(List<ConfigurableDictionaryNode> nodeList, IFragment elementContent,
			bool includeBefore = true)
		{
			var config = nodeList.Last();
			bool eachInAParagraph = config.DictionaryNodeOptions is IParaOption &&
								  ((IParaOption)(config.DictionaryNodeOptions)).DisplayEachInAParagraph;

			// If there is only one run we can use it to get a writing system (needed for Before/After text).
			var runs = ((DocFragment)elementContent)?.DocBody.OfType<WP.Run>();
			int? wsId = null;
			if (runs.Count() == 1)
			{
				var run = runs.First();
				var runElem = GetElementFromRun(run);
				wsId = runElem?.WritingSystemId;
			}

			// If we still don't have a writing system, then try getting it from the leaf node.
			if (wsId == null)
			{
				if (nodeList.Last().DictionaryNodeOptions != null &&
					nodeList.Last().DictionaryNodeOptions is DictionaryNodeWritingSystemOptions wsOptions)
				{
					// If only one ws options is enabled then use it.
					var enabledWsOptions = wsOptions.Options.Where(opt => opt.IsEnabled);
					if (enabledWsOptions.Count() == 1)
					{
						string enabledWsName = enabledWsOptions.First().Id;
						string wsIdString = null;
						var possiblyMagic = WritingSystemServices.GetMagicWsIdFromName(enabledWsName);
						// If the writing system name isn't a magic name just use it.
						if (possiblyMagic == 0)
						{
							wsIdString = enabledWsName;
						}
						// Else get the writing system name from the magic list.
						else
						{
							var wsList = WritingSystemServices.GetWritingSystemList(Cache, possiblyMagic, false);
							if (wsList.Count != 0)
							{
								wsIdString = wsList.First().Id;
							}
						}

						if (!string.IsNullOrEmpty(wsIdString))
						{
							wsId = Cache.LanguageWritingSystemFactoryAccessor.GetWsFromStr(wsIdString);
							wsId = wsId == 0 ? null : wsId;
						}
					}
				}
			}

			// Add Before text, if it is not going to be displayed in a paragraph.
			if (includeBefore &&!eachInAParagraph && !string.IsNullOrEmpty(config.Before))
			{
				var beforeRun = wsId.HasValue ? CreateBeforeAfterBetweenRun(nodeList, config.Before, wsId.Value) :
					CreateDefaultBeforeAfterBetweenRun(nodeList, config.Before);
				((DocFragment)elementContent).DocBody.PrependChild(beforeRun);
			}

			// Add After text, if it is not going to be displayed in a paragraph.
			if (!eachInAParagraph && !string.IsNullOrEmpty(config.After))
			{
				var afterRun = wsId.HasValue ? CreateBeforeAfterBetweenRun(nodeList, config.After, wsId.Value) :
					CreateDefaultBeforeAfterBetweenRun(nodeList, config.After);
				((DocFragment)elementContent).DocBody.Append(afterRun);
			}

			if (eachInAParagraph)
			{
				var paraContent = new DocFragment();
				WP.Paragraph newPara = new WP.Paragraph();
				SeparateIntoFirstLevelElements(paraContent, newPara, elementContent as DocFragment, nodeList);

				// Add Bullet and Numbering Data to lists.
				AddBulletAndNumberingData(paraContent, nodeList, eachInAParagraph);

				return paraContent;
			}

			return elementContent;
		}
		public IFragment GenerateGramInfoBeforeSensesContent(IFragment content, List<ConfigurableDictionaryNode> nodeList,
			ConfiguredLcmGenerator.GeneratorSettings settings)
		{
			return content;
		}
		public IFragment GenerateGroupingNode(List<ConfigurableDictionaryNode> nodeList, object field, string className,
			DictionaryPublicationDecorator publicationDecorator, ConfiguredLcmGenerator.GeneratorSettings settings,
			Func<object, List<ConfigurableDictionaryNode>, DictionaryPublicationDecorator, ConfiguredLcmGenerator.GeneratorSettings, IFragment> childContentGenerator)
		{
			var groupData = new DocFragment();
			WP.Paragraph groupPara = null;
			var config = nodeList.Last();
			bool eachInAParagraph = config.DictionaryNodeOptions is DictionaryNodeGroupingOptions &&
								  ((DictionaryNodeGroupingOptions)(config.DictionaryNodeOptions)).DisplayEachInAParagraph;
			IFragment childContent = null;

			// Display in its own paragraph, so the group style can be applied to all of the runs
			// contained in it.
			if (eachInAParagraph)
			{
				groupPara = new WP.Paragraph();
			}

			// Add the group data.
			foreach (var child in config.ReferencedOrDirectChildren)
			{
				var childNodeList = ConfiguredLcmGenerator.BuildNodeList(nodeList, child);
				childContent = childContentGenerator(field, childNodeList, publicationDecorator, settings);
				if (eachInAParagraph)
				{
					var elements = ((DocFragment)childContent).DocBody.Elements().ToList();
					foreach (OpenXmlElement elem in elements)
					{
						// Deep clone the run b/c of its tree of properties and to maintain styles.
						groupPara.AppendChild(groupData.CloneElement(elem));
					}
				}
				else
				{
					groupData.Append(childContent);
				}
			}

			if (!eachInAParagraph && !groupData.IsNullOrEmpty())
			{
				// Add Before text, if it is not going to be displayed in a paragraph.
				if (!string.IsNullOrEmpty(config.Before))
				{
					var beforeRun = CreateDefaultBeforeAfterBetweenRun(nodeList, config.Before);
					groupData.DocBody.PrependChild(beforeRun);
				}

				// Add After text, if it is not going to be displayed in a paragraph.
				if (!string.IsNullOrEmpty(config.After))
				{
					var afterRun = CreateDefaultBeforeAfterBetweenRun(nodeList, config.After);
					groupData.DocBody.Append(afterRun);
				}
			}

			// Don't add an empty paragraph to the groupData fragment.
			if (groupPara != null && groupPara.HasChildren)
			{
				// Add the group style.
				if (!string.IsNullOrEmpty(config.Style))
				{
					ParagraphElement paraElem = s_styleCollection.AddParagraphStyle(nodeList);
					string uniqueDisplayName = paraElem.UniqueDisplayName();

					WP.ParagraphProperties paragraphProps =
						new WP.ParagraphProperties(new ParagraphStyleId() { Val = uniqueDisplayName });
					groupPara.PrependChild(paragraphProps);
				}
				groupData.DocBody.AppendChild(groupPara);
			}

			return groupData;
		}

		public IFragment AddSenseData(List<ConfigurableDictionaryNode> nodeList,
			ConfiguredLcmGenerator.GeneratorSettings settings, IFragment senseNumberSpan, Guid ownerGuid, IFragment senseContent, bool first)
		{
			var senseData = new DocFragment();
			WP.Paragraph newPara = null;
			var config = nodeList.Last();
			var senseNode = (DictionaryNodeSenseOptions)config?.DictionaryNodeOptions;
			bool eachInAParagraph = false;
			bool firstSenseInline = false;
			if (senseNode != null)
			{
				eachInAParagraph = senseNode.DisplayEachSenseInAParagraph;
				firstSenseInline = senseNode.DisplayFirstSenseInline;
			}

			bool inAPara = eachInAParagraph && (!first || !firstSenseInline);
			if (inAPara)
			{
				newPara = new WP.Paragraph();
			}

			// Add Between text, if it is not going to be displayed in a paragraph
			// and it is not the first item.
			if (!first &&
				config != null &&
				!eachInAParagraph &&
				!string.IsNullOrEmpty(config.Between))
			{
				var betweenRun = CreateDefaultBeforeAfterBetweenRun(nodeList, config.Between);
				senseData.DocBody.Append(betweenRun);
			}

			// Add sense numbers if needed
			if (!senseNumberSpan.IsNullOrEmpty())
			{
				if (inAPara)
				{
					foreach (OpenXmlElement elem in ((DocFragment)senseNumberSpan).DocBody.Elements())
					{
						newPara.AppendChild(senseData.CloneElement(elem));
					}
				}
				else
				{
					senseData.Append(senseNumberSpan);
				}
			}

			if (inAPara)
			{
				SeparateIntoFirstLevelElements(senseData, newPara, senseContent as DocFragment, nodeList);
			}
			else
			{
				senseData.Append(senseContent);
			}

			return senseData;
		}

		public IFragment AddCollectionItem(List<ConfigurableDictionaryNode> nodeList,
			ConfiguredLcmGenerator.GeneratorSettings settings, bool isBlock, string collectionItemClass, IFragment content, bool first)
		{
			var collData = new DocFragment();
			WP.Paragraph newPara = null;
			bool eachInAParagraph = false;
			var config = nodeList.Last();
			if (config.DictionaryNodeOptions is IParaOption &&
				((IParaOption)(config.DictionaryNodeOptions)).DisplayEachInAParagraph)
			{
				eachInAParagraph = true;
				newPara = new WP.Paragraph();
			}

			// Add Between text, if it is not going to be displayed in a paragraph
			// and it is not the first item in the collection.
			if (!first &&
				!eachInAParagraph &&
				!string.IsNullOrEmpty(config.Between))
			{
				var betweenRun = CreateDefaultBeforeAfterBetweenRun(nodeList, config.Between);
				((DocFragment)collData).DocBody.Append(betweenRun);
			}

			if (newPara != null)
			{
				SeparateIntoFirstLevelElements(collData, newPara, content as DocFragment, nodeList);
			}
			else
			{
				collData.Append(content);
			}

			return collData;
		}
		public IFragment AddProperty(List<ConfigurableDictionaryNode> nodeList,
			ConfiguredLcmGenerator.GeneratorSettings settings, string className, bool isBlockProperty, string content, string writingSystem)
		{
			var propFrag = new DocFragment();
			if (string.IsNullOrEmpty(content))
			{
				// In this case, we should not generate the run or any before/after text for it.
				return propFrag;
			}

			// Create a run with the correct style.
			// The writing system named for the value is not always its text's own, so
			// the run is marked right to left only in a right to left dictionary.
			var writer = CreateWriter(propFrag);
			var wsId = Cache.LanguageWritingSystemFactoryAccessor.GetWsFromStr(writingSystem);
			StartRun(writer, nodeList, wsId, true, IsBidi && IsWritingSystemRightToLeft(Cache, wsId));

			// Add the content to the run.
			AddToRunContent(writer, content);

			var config = nodeList.Last();
			// Add Before text.
			if (!string.IsNullOrEmpty(config.Before))
			{
				var beforeRun = CreateBeforeAfterBetweenRun(nodeList, config.Before, wsId);
				propFrag.DocBody.PrependChild(beforeRun);
			}

			// Add After text.
			if (!string.IsNullOrEmpty(config.After))
			{
				var afterRun = CreateBeforeAfterBetweenRun(nodeList, config.After, wsId);
				propFrag.DocBody.Append(afterRun);
			}

			return propFrag;
		}

		public IFragment CreateFragment()
		{
			return new DocFragment();
		}

		public IFragment CreateFragment(string str)
		{
			return new DocFragment(str);
		}

		public IFragmentWriter CreateWriter(IFragment frag)
		{
			return new WordFragmentWriter((DocFragment)frag);
		}

		public void StartMultiRunString(IFragmentWriter writer, ConfigurableDictionaryNode config, ConfiguredLcmGenerator.GeneratorSettings settings, string writingSystem)
		{
			// A string of a node without writing system options is handed over as English
			// text, whatever its runs are in.
			((WordFragmentWriter)writer).StringWritingSystemIsGuess =
				!(config.DictionaryNodeOptions is DictionaryNodeWritingSystemOptions);
		}
		public void EndMultiRunString(IFragmentWriter writer)
		{
			((WordFragmentWriter)writer).StringWritingSystemIsGuess = false;
		}
		public void StartBiDiWrapper(IFragmentWriter writer, ConfigurableDictionaryNode config, ConfiguredLcmGenerator.GeneratorSettings settings, bool rightToLeft)
		{
			((WordFragmentWriter)writer).BiDiWrappers.Push(rightToLeft);
		}
		public void EndBiDiWrapper(IFragmentWriter writer)
		{
			var wrappers = ((WordFragmentWriter)writer).BiDiWrappers;
			if (wrappers.Count > 0)
			{
				wrappers.Pop();
			}
		}
		/// <summary>
		/// Adds a new run for text of a string to the writer's fragment. The run takes the
		/// direction of the wrapper open round its string, or else of its own writing system.
		/// In a string whose writing system is a guess, a run is marked right to left only
		/// when its own writing system and the dictionary both are.
		/// </summary>
		public void StartRun(IFragmentWriter writer, List<ConfigurableDictionaryNode> nodeList,
			ConfiguredLcmGenerator.GeneratorSettings settings, string writingSystem, bool first)
		{
			var wsId = Cache.LanguageWritingSystemFactoryAccessor.GetWsFromStr(writingSystem);
			var wordWriter = (WordFragmentWriter)writer;
			var rightToLeft = IsWritingSystemRightToLeft(Cache, wsId);
			if (wordWriter.StringWritingSystemIsGuess)
			{
				rightToLeft = rightToLeft && IsBidi;
			}
			else if (wordWriter.BiDiWrappers.Count > 0)
			{
				rightToLeft = wordWriter.BiDiWrappers.Peek();
			}
			StartRun(writer, nodeList, wsId, first, rightToLeft);
		}

		/// <summary>
		/// Adds a new run to the writer's fragment, after the node's between text unless the
		/// run is the first.
		/// </summary>
		private void StartRun(IFragmentWriter writer, List<ConfigurableDictionaryNode> nodeList, int wsId,
			bool first, bool rightToLeft)
		{
			var run = new WP.Run();
			string nodePath = CssGenerator.GetNodePath(nodeList);

			// The calls to 'TryGet' and 'Add' need to be in the same lock.
			lock (_collectionLock)
			{
				string uniqueDisplayName = null;
				if (s_styleCollection.TryGetCharacterStyle(nodePath, wsId, out CharacterElement existingStyle))
				{
					uniqueDisplayName = existingStyle.Style.StyleId;
				}
				// If the style is not in the collection, then add it.
				else
				{
					uniqueDisplayName = s_styleCollection.AddStyles(nodeList, wsId);
				}
				run.Append(GenerateRunProperties(uniqueDisplayName, rightToLeft));
			}

			// Add Between text, if it is not the first item.
			var config = nodeList.Last();
			if (!first &&
				!string.IsNullOrEmpty(config.Between))
			{
				var betweenRun = CreateBeforeAfterBetweenRun(nodeList, config.Between, wsId);
				((WordFragmentWriter)writer).WordFragment.DocBody.Append(betweenRun);
			}

			// Add the run.
			((WordFragmentWriter)writer).WordFragment.DocBody.Append(run);
		}

		public void EndRun(IFragmentWriter writer)
		{
			// Ending the run should be a null op for word writer
			// Beginning a new run is sufficient to end the old run
			// and to ensure new styles/content are applied to the new run.
		}

		/// <summary>
		/// Overrides the style for a specific run.
		/// This is needed to set the specific style for any field that allows the
		/// default style to be overridden (Table Cell, Custom Field, Note...).
		/// </summary>
		public void SetRunStyle(IFragmentWriter writer, List<ConfigurableDictionaryNode> nodeList,
			ReadOnlyPropertyTable propertyTable, string writingSystem, string runStyle, bool error)
		{
			if (!string.IsNullOrEmpty(runStyle))
			{
				OverrideStyle(((WordFragmentWriter)writer).WordFragment, nodeList, runStyle, writingSystem);
			}
		}
		public void StartLink(IFragmentWriter writer, ConfigurableDictionaryNode config, Guid destination)
		{
			return;
		}
		public void StartLink(IFragmentWriter writer, ConfigurableDictionaryNode config, string externalDestination)
		{
			return;
		}
		public void EndLink(IFragmentWriter writer)
		{
			return;
		}
		/// <summary>
		/// Adds text to the last run in the doc, if one exists.
		/// Creates a new run from the text otherwise.
		/// </summary>
		public void AddToRunContent(IFragmentWriter writer, string txtContent)
		{
			// For spaces to show correctly, set preserve spaces on the new text element
			WP.Text txt = new WP.Text(txtContent);
			txt.Space = SpaceProcessingModeValues.Preserve;
			((WordFragmentWriter)writer).WordFragment.GetLastRun()
				.AppendChild(txt);
		}
		public void AddLineBreakInRunContent(IFragmentWriter writer, ConfigurableDictionaryNode config)
		{
			((WordFragmentWriter)writer).WordFragment.GetLastRun()
				.AppendChild(new WP.Break());
		}
		public void StartTable(IFragmentWriter writer, ConfigurableDictionaryNode config)
		{
			WordFragmentWriter wordWriter = (WordFragmentWriter)writer;
			Debug.Assert(wordWriter.CurrentTable == null,
				"Not expecting nested tables.  Treating it as a new table.");

			wordWriter.CurrentTable = new WP.Table();
			wordWriter.TableTitleContent = null;
			wordWriter.TableColumns = 0;
			wordWriter.WordFragment.DocBody.Append(wordWriter.CurrentTable);
		}
		public void AddTableTitle(IFragmentWriter writer, IFragment content)
		{
			WordFragmentWriter wordWriter = (WordFragmentWriter)writer;

			// We can't add the Table Title until we know the total number of columns in the
			// table. Store off the content and add the Title when we are ending the Table.
			wordWriter.TableTitleContent = content;
			if (wordWriter.TableColumns == 0)
			{
				wordWriter.TableColumns = 1;
			}
		}
		public void StartTableBody(IFragmentWriter writer)
		{
			// Nothing to do for Word export.
		}
		public void StartTableRow(IFragmentWriter writer)
		{
			WordFragmentWriter wordWriter = (WordFragmentWriter)writer;
			Debug.Assert(wordWriter.CurrentTableRow == null,
				"Not expecting nested tables rows.  Treating it as a new table row.");

			wordWriter.CurrentTableRow = new WP.TableRow();
			wordWriter.RowColumns = 0;
			wordWriter.CurrentTable.Append(wordWriter.CurrentTableRow);
		}
		public void AddTableCell(IFragmentWriter writer, bool isHead, int colSpan, HorizontalAlign alignment, IFragment content)
		{
			WordFragmentWriter wordWriter = (WordFragmentWriter)writer;
			wordWriter.RowColumns += colSpan;
			WP.Paragraph paragraph = new WP.Paragraph();

			// Set the cell alignment if not Left (the default).
			if (alignment != HorizontalAlign.Left)
			{
				WP.JustificationValues justification = WP.JustificationValues.Left;
				if (alignment == HorizontalAlign.Center)
				{
					justification = WP.JustificationValues.Center;
				}
				else if (alignment == HorizontalAlign.Right)
				{
					justification = WP.JustificationValues.Right;
				}

				WP.ParagraphProperties paragraphProperties = new WP.ParagraphProperties();
				paragraphProperties.AppendChild<WP.Justification>(new WP.Justification() { Val = justification });
				paragraph.AppendChild<WP.ParagraphProperties>(paragraphProperties);
			}

			// The runs contain the text and any cell-specific styling (in the run properties).
			// Note: multiple runs will exist if the cell contains multiple styles.
			foreach (WP.Run run in ((DocFragment)content).DocBody.Elements<WP.Run>())
			{
				WP.Run tableRun = (WP.Run)run.CloneNode(true);

				// Add Bold for headers. A run marked right to left is drawn bold only when
				// the complex script bold is set as well.
				if (isHead)
				{
					if (tableRun.RunProperties != null)
					{
						tableRun.RunProperties.Bold = new WP.Bold();
						tableRun.RunProperties.BoldComplexScript = new WP.BoldComplexScript();
					}
					else
					{
						WP.RunProperties runProps = new WP.RunProperties(new WP.Bold(), new WP.BoldComplexScript());
						// Prepend runProps so it appears before any text elements contained in the run
						tableRun.PrependChild<WP.RunProperties>(runProps);
					}
				}
				paragraph.Append(tableRun);
			}

			if (paragraph.HasChildren)
			{
				WP.TableCell tableCell = new WP.TableCell();

				// If there are additional columns to span, then add the property to the
				// first cell to support column spanning.
				if (colSpan > 1)
				{
					WP.TableCellProperties firstCellProps = new WP.TableCellProperties();
					firstCellProps.Append(new WP.HorizontalMerge() { Val = WP.MergedCellValues.Restart });
					tableCell.Append(firstCellProps);
				}
				tableCell.Append(paragraph);
				wordWriter.CurrentTableRow.Append(tableCell);

				// If there are additional columns to span, then add the additional cells.
				if (colSpan > 1)
				{
					for (int ii = 1; ii < colSpan; ii++)
					{
						WP.TableCellProperties spanCellProps = new WP.TableCellProperties();
						spanCellProps.Append(new WP.HorizontalMerge() { Val = WP.MergedCellValues.Continue });
						var spanCell = new WP.TableCell(spanCellProps, new WP.Paragraph());
						wordWriter.CurrentTableRow.Append(spanCell);
					}
				}
			}
		}
		public void EndTableRow(IFragmentWriter writer)
		{
			WordFragmentWriter wordWriter = (WordFragmentWriter)writer;

			if (wordWriter.RowColumns > wordWriter.TableColumns)
			{
				wordWriter.TableColumns = wordWriter.RowColumns;
			}
			wordWriter.RowColumns = 0;
			wordWriter.CurrentTableRow = null;
		}
		public void EndTableBody(IFragmentWriter writer)
		{
			// Nothing to do for Word export.
		}
		public void EndTable(IFragmentWriter writer, ConfigurableDictionaryNode config)
		{
			WordFragmentWriter wordWriter = (WordFragmentWriter)writer;

			// If there is a Table Title, then prepend it now, when we know the number of columns.
			if (wordWriter.TableTitleContent != null)
			{
				wordWriter.CurrentTableRow = new WP.TableRow();
				AddTableCell(writer, false, wordWriter.TableColumns, HorizontalAlign.Center, wordWriter.TableTitleContent);
				wordWriter.CurrentTable.PrependChild(wordWriter.CurrentTableRow); // Prepend so that it is the first row.
				wordWriter.CurrentTableRow = null;
			}

			// Create a TableProperties object and specify the indent information.
			WP.TableProperties tblProp = new WP.TableProperties();

			WP.TableRowAlignmentValues tableAlignment = WP.TableRowAlignmentValues.Left;
			int indentVal = WordStylesGenerator.GetTableIndentInfo(_propertyTable, config, ref tableAlignment);

			var tableJustify = new WP.TableJustification();
			tableJustify.Val = tableAlignment;
			tblProp.Append(tableJustify);

			var tableIndent = new WP.TableIndentation();
			tableIndent.Type = WP.TableWidthUnitValues.Dxa;
			tableIndent.Width = indentVal;
			tblProp.Append(tableIndent);

			// TableProperties MUST be first, so prepend them.
			wordWriter.CurrentTable.PrependChild(tblProp);

			// A table needs a grid with an entry for each column. The entries give no width,
			// which leaves the column widths to be fitted to the content.
			var tableGrid = new WP.TableGrid();
			for (int column = 0; column < wordWriter.TableColumns; column++)
			{
				tableGrid.Append(new WP.GridColumn());
			}
			wordWriter.CurrentTable.InsertAfter(tableGrid, tblProp);

			wordWriter.TableColumns = 0;
			wordWriter.TableTitleContent = null;
			wordWriter.CurrentTable = null;
		}

		public void StartEntry(IFragmentWriter writer, List<ConfigurableDictionaryNode> nodeList, ConfiguredLcmGenerator.GeneratorSettings settings, string className, Guid entryGuid, int index, RecordClerk clerk)
		{
			// Each entry starts a new paragraph. The paragraph will end whenever a child needs its own paragraph or
			// when a data type exists that cannot be in a paragraph (Tables or nested paragraphs).
			// A new 'continuation' paragraph will be started for the entry if there is other data that still
			// needs to be added to the entry after the interruption.

			// Create the style for the entry.
			ParagraphElement paraElem = s_styleCollection.AddParagraphStyle(nodeList);
			string uniqueDisplayName = paraElem.UniqueDisplayName();

			// Create a new paragraph for the entry.
			DocFragment wordDoc = ((WordFragmentWriter)writer).WordFragment;
			WP.Paragraph entryPar = wordDoc.GetNewParagraph();
			WP.ParagraphProperties paragraphProps = new WP.ParagraphProperties(new ParagraphStyleId() {Val = uniqueDisplayName });
			entryPar.Append(paragraphProps);

			// Create the 'continuation' style for the entry. This style will be the same as the style for the entry with the only
			// differences being that it does not contain the first line indenting or bullet info (since it is a continuation of the same entry).
			s_styleCollection.AddParagraphContinuationStyle(paraElem);
		}

		public void AddEntryData(IFragmentWriter writer, List<ConfiguredLcmGenerator.ConfigFragment> pieces)
		{
			foreach (ConfiguredLcmGenerator.ConfigFragment piece in pieces)
			{
				WordFragmentWriter wordWriter = ((WordFragmentWriter)writer);
				// The final word doc that data is being added to
				DocFragment wordDocument = wordWriter.WordFragment;

				// The word fragment doc containing piece data
				DocFragment frag = ((DocFragment)piece.Frag);

				ConfigurableDictionaryNode config = piece.Config;

				var elements = frag.DocBody.Elements().ToList();

				foreach (OpenXmlElement elem in elements)
				{
					switch (elem)
					{
						case WP.Run run:
							Boolean containsDrawing = run.Descendants<Drawing>().Any();
							// Image captions have a Pictures node as their parent.
							// For a main entry, an image will have the "Pictures" ConfigurableDictionaryNode associated with it.
							// For subentries, however, the image is a descendant of a "Subentries" ConfigurableDictionaryNode.
							// Thus, to know if we're dealing with an image and/or caption,
							// we check if the node or its parent is a picture Node, or if the run contains a descendant that is a picture.
							if (config.Label == "Pictures" || config.Parent?.Label == "Pictures" || containsDrawing)
							{
								// Runs containing pictures or captions need to be in separate paragraphs
								// from whatever precedes and follows them because they will be added into text boxes,
								// while non-picture content should not be added to the text boxes.
								wordWriter.ForceNewParagraph = true;

								if (containsDrawing)
								{
									// Create and add a new textbox containing the image
									WP.ParagraphProperties paragraphProps =
										new WP.ParagraphProperties(new ParagraphStyleId() { Val = WordStylesGenerator.PictureAndCaptionTextboxDisplayName });

									wordWriter.WordFragment.AppendNewTextboxParagraph(run, paragraphProps, config);
								}
								else
								{
									WP.ParagraphProperties paragraphProps =
										new WP.ParagraphProperties(new ParagraphStyleId() { Val = WordStylesGenerator.PictureAndCaptionTextboxDisplayName });
									wordWriter.WordFragment.AppendImageToTextbox(run, paragraphProps);
								}
							}
							else
							{
								wordWriter.WordFragment.AppendToParagraph(run, wordWriter.ForceNewParagraph);
								wordWriter.ForceNewParagraph = false;
							}

							break;

						case WP.Table table:
							wordWriter.WordFragment.AppendTable(table);

							// Start a new paragraph with the next run to maintain the correct position of the table.
							wordWriter.ForceNewParagraph = true;
							break;

						case WP.Paragraph para:
							// If the paragraph has picture and caption style, we are dealing with an image caption.
							if (para.ParagraphProperties?.ParagraphStyleId?.Val == WordStylesGenerator.PictureAndCaptionTextboxDisplayName)
							{
								// The image caption paragraph belongs with the image in the last textbox.
								wordWriter.WordFragment.AppendCaptionParagraphToTextbox(para);
							}
							else
								wordWriter.WordFragment.AppendParagraph(para);

							// Start a new paragraph with the next run so that it uses the correct style.
							wordWriter.ForceNewParagraph = true;

							break;
						default:
							throw new Exception("Unexpected element type on DocBody: " + elem.GetType().ToString());

					}
				}
			}
		}
		public void EndEntry(IFragmentWriter writer)
		{
			return;
		}
		public void AddCollection(IFragmentWriter writer, List<ConfigurableDictionaryNode> nodeList,
			ConfiguredLcmGenerator.GeneratorSettings settings, bool isBlockProperty, string className, IFragment content)
		{
			var config = nodeList.Last();

			// Add Before text.
			if (!string.IsNullOrEmpty(config.Before))
			{
				var beforeRun = CreateDefaultBeforeAfterBetweenRun(nodeList, config.Before);
				((WordFragmentWriter)writer).WordFragment.DocBody.Append(beforeRun);
			}

			if (!content.IsNullOrEmpty())
			{
				((WordFragmentWriter)writer).WordFragment.Append(content);
			}

			// Add After text.
			if (!string.IsNullOrEmpty(config.After))
			{
				var afterRun = CreateDefaultBeforeAfterBetweenRun(nodeList, config.After);
				((WordFragmentWriter)writer).WordFragment.DocBody.Append(afterRun);
			}
		}

		public void BeginObjectProperty(IFragmentWriter writer, ConfigurableDictionaryNode config,
			ConfiguredLcmGenerator.GeneratorSettings settings, bool isBlockProperty, string getCollectionItemClassAttribute)
		{
			return;
		}
		public void EndObject(IFragmentWriter writer)
		{
			return;
		}
		public void WriteProcessedContents(IFragmentWriter writer, ConfigurableDictionaryNode config, IFragment contents)
		{
			if (!contents.IsNullOrEmpty())
			{
				((WordFragmentWriter)writer).Insert(contents);
			}
		}
		public IFragment AddImage(ConfigurableDictionaryNode config, ConfiguredLcmGenerator.GeneratorSettings settings, string classAttribute, string srcAttribute, string pictureGuid, string license)
		{
			DocFragment imageFrag = new DocFragment();
			string partId = AddImagePartToPackage(srcAttribute);
			var picOpts = config.DictionaryNodeOptions as DictionaryNodePictureOptions;
			// calculate the maximum image width from the configuration
			var maxWidth = config.Model.Pictures?.Width ?? (picOpts?.MaximumWidth ?? 1.0f);
			// calculate the maximum image height from the configuration
			var maxHeight = config.Model.Pictures?.Height ?? (picOpts?.MaximumHeight ?? 1.0f);
			Drawing image = CreateImage(srcAttribute, partId, maxWidth, maxHeight);
			Run imgRun = new Run();
			imgRun.AppendChild(image);

			// Append the image to body, the image should be in a Run.
			imageFrag.DocBody.AppendChild(imgRun);
			return imageFrag;
		}
		public IFragment AddImageCaption(ConfigurableDictionaryNode config, IFragment captionContent)
		{
			// ConfiguredLcmGenerator constructs the caption in such a way that every run in captionContent will be in a distinct paragraph.
			// We do need to maintain distinct runs b/c they may each have different character styles.
			// However, all runs in the caption ought to be in a single paragraph.

			var docFrag = new DocFragment();
			if (!captionContent.IsNullOrEmpty())
			{
				// Create a paragraph using the text box style for captions.
				WP.ParagraphProperties paragraphProps = new WP.ParagraphProperties(
					new ParagraphStyleId() { Val = WordStylesGenerator.PictureAndCaptionTextboxDisplayName });
				WP.Paragraph captionPara = docFrag.DocBody.AppendChild(new WP.Paragraph(paragraphProps));

				// Clone each caption run and append it to the caption paragraph.
				foreach (Run run in ((DocFragment)captionContent).DocBody.Descendants<Run>())
				{
					captionPara.AppendChild(run.CloneNode(true));
				}
			}
			return docFrag;
		}
		public IFragment GenerateSenseNumber(List<ConfigurableDictionaryNode> nodeList,
			ConfiguredLcmGenerator.GeneratorSettings settings, string formattedSenseNumber, string senseNumberWs)
		{
			var senseNode = nodeList.Last();
			var senseOptions = (DictionaryNodeSenseOptions)senseNode?.DictionaryNodeOptions;
			string afterNumber = null;
			string beforeNumber = null;
			string numberStyleName = WordStylesGenerator.SenseNumberStyleName;
			if (senseOptions != null)
			{
				afterNumber = senseOptions.AfterNumber;
				beforeNumber = senseOptions.BeforeNumber;
				if (!string.IsNullOrEmpty(senseOptions.NumberStyle))
				{
					numberStyleName = senseOptions.NumberStyle;
				}
			}
			var wsId = Cache.LanguageWritingSystemFactoryAccessor.GetWsFromStr(senseNumberWs);
			string nodePath = CssGenerator.GetNodePath(nodeList);

			// Add the style to the collection and get the unique name.
			string uniqueDisplayName = null;
			// The calls to 'TryGet' and 'Add' need to be in the same lock.
			lock (_collectionLock)
			{
				string numberStyleNodePath = nodePath + numberStyleName;
				if (s_styleCollection.TryGetCharacterStyle(numberStyleNodePath, wsId, out CharacterElement existingStyle))
				{
					uniqueDisplayName = existingStyle.Style.StyleId;
				}
				// If the style is not in the collection, then add it.
				else
				{
					var lastNodeUniqueName = s_styleCollection.AddStyles(nodeList, wsId);
					uniqueDisplayName = s_styleCollection.AddSpecialCharacterStyle(numberStyleName,
						WordStylesGenerator.SenseNumberDisplayName, lastNodeUniqueName, numberStyleNodePath, wsId);
				}
			}

			DocFragment senseNum = new DocFragment();

			// Add characters before the number.
			if (!string.IsNullOrEmpty(beforeNumber))
			{
				var beforeRun = CreateBeforeAfterBetweenRun(nodeList, beforeNumber, wsId, numberStyleName);
				senseNum.DocBody.AppendChild(beforeRun);
			}

			// Add the number.
			if (!string.IsNullOrEmpty(formattedSenseNumber))
			{
				var run = CreateRun(formattedSenseNumber, uniqueDisplayName);
				senseNum.DocBody.AppendChild(run);
			}

			// Add characters after the number.
			if (!string.IsNullOrEmpty(afterNumber))
			{
				var afterRun = CreateBeforeAfterBetweenRun(nodeList, afterNumber, wsId, numberStyleName);
				senseNum.DocBody.AppendChild(afterRun);
			}

			return senseNum;
		}

		public IFragment AddLexReferences(List<ConfigurableDictionaryNode> nodeList, bool generateLexType,
			IFragment lexTypeContent, string className, IFragment referencesContent, bool typeBefore, bool firstItem)
		{
			var fragment = new DocFragment();
			var node = nodeList.Last();
			bool includeBefore = true;

			// Add Between text if it is not the first item in the collection.
			if (!firstItem && !string.IsNullOrEmpty(node.Between))
			{
				var betweenRun = CreateDefaultBeforeAfterBetweenRun(nodeList, node.Between);
				fragment.DocBody.Append(betweenRun);

				// To keep the Word display the same as the display in Flex:
				// If there is Between text, then we should not also add the Before text. LT-22517
				includeBefore = false;
			}

			// Generate the factored ref types element (if before).
			if (generateLexType && typeBefore)
			{
				fragment.Append(WriteProcessedElementContent(nodeList, lexTypeContent, includeBefore));
			}

			// Then add all the contents for the LexReferences (e.g. headwords)
			fragment.Append(referencesContent);

			// Generate the factored ref types element (if after).
			if (generateLexType && !typeBefore)
			{
				fragment.Append(WriteProcessedElementContent(nodeList, lexTypeContent, includeBefore));
			}
			return fragment;
		}

		public void BeginCrossReference(IFragmentWriter writer, ConfigurableDictionaryNode senseConfigNode,
			ConfiguredLcmGenerator.GeneratorSettings settings, bool isBlockProperty, string className)
		{
			return;
		}
		public void EndCrossReference(IFragmentWriter writer)
		{
			return;
		}

		public void BetweenCrossReferenceType(IFragment content, List<ConfigurableDictionaryNode> nodeList, bool firstItem)
		{
			var node = nodeList.Last();
			// Add Between text if it is not the first item in the collection.
			if (!firstItem && !string.IsNullOrEmpty(node.Between))
			{
				var betweenRun = CreateDefaultBeforeAfterBetweenRun(nodeList, node.Between);
				((DocFragment)content).DocBody.PrependChild(betweenRun);
			}
		}

		public IFragment WriteProcessedSenses(List<ConfigurableDictionaryNode> nodeList,
			bool isBlock, IFragment senseContent, string className, IFragment sharedGramInfo)
		{
			var config = nodeList.Last();
			var senseOptions = config?.DictionaryNodeOptions as DictionaryNodeSenseOptions;
			bool eachInAParagraph = senseOptions?.DisplayEachSenseInAParagraph ?? false;

			// Add Before text for the senses if they were not displayed in separate paragraphs.
			if (!eachInAParagraph && !string.IsNullOrEmpty(config.Before))
			{
				var beforeRun = CreateDefaultBeforeAfterBetweenRun(nodeList, config.Before);
				((DocFragment)sharedGramInfo).DocBody.PrependChild(beforeRun);
			}

			AddBulletAndNumberingData(senseContent, nodeList, eachInAParagraph);
			sharedGramInfo.Append(senseContent);

			// Add After text for the senses if they were not displayed in separate paragraphs.
			if (!eachInAParagraph && !string.IsNullOrEmpty(config.After))
			{
				var afterRun = CreateDefaultBeforeAfterBetweenRun(nodeList, config.After);
				((DocFragment)sharedGramInfo).DocBody.Append(afterRun);
			}

			return sharedGramInfo;
		}
		public IFragment AddAudioWsContent(string wsId, Guid linkTarget, IFragment fileContent)
		{
			// We are not planning to support audio and video content for Word Export.
			return new DocFragment();
		}
		public IFragment GenerateErrorContent(StringBuilder badStrBuilder)
		{
			return new DocFragment($"Error generating content for string: '{badStrBuilder}'");
		}
		public IFragment GenerateVideoLinkContent(ConfigurableDictionaryNode config, string className, string mediaId, string srcAttribute,
			string caption)
		{
			// We are not planning to support audio and video content for Word Export.
			return new DocFragment();
		}
		#endregion ILcmContentGenerator functions to implement

		/*
		 * Styles Generator Region
		 */
		#region ILcmStylesGenerator functions to implement
		public void AddGlobalStyles(DictionaryConfigurationModel model, ReadOnlyPropertyTable propertyTable)
		{
			s_styleCollection.AddGlobalCharacterStyles();
			s_styleCollection.AddGlobalParagraphStyles();
		}

		/// <summary>
		/// Generates paragraph styles that are needed by this node and adds them to the collection.
		/// Character styles will be generated from the code that references the style. This simplifies
		/// the situations where a unique style name is generated, because the reference needs to use the
		/// unique name.
		/// </summary>
		public string AddStyles(List<ConfigurableDictionaryNode> nodeList, bool addSpanBeforeAfter = false)
		{
			var node = nodeList.Last();
			if (WordStylesGenerator.IsParagraphStyle(node.Style, _propertyTable))
			{
				s_styleCollection.AddParagraphStyle(nodeList);
			}
			return $".{CssGenerator.GetClassAttributeForConfig(node)}";
		}
		#endregion ILcmStylesGenerator functions to implement

		// Add a StylesDefinitionsPart to the document. Returns a reference to it.
		public static StyleDefinitionsPart AddStylesPartToPackage(WordprocessingDocument doc)
		{
			StyleDefinitionsPart part;
			part = doc.MainDocumentPart.AddNewPart<StyleDefinitionsPart>();
			Styles root = new Styles();
			ConfigureStyleSheetCompatibility(root);
			root.Save(part);
			return part;
		}

		private static void ConfigureStyleSheetCompatibility(Styles styleSheet)
		{
			ConfigureWord2010Compatibility(styleSheet);
		}

		private static void ConfigureWord2010Compatibility(OpenXmlElement element)
		{
			element.MCAttributes = new MarkupCompatibilityAttributes { Ignorable = "w14" };
			element.AddNamespaceDeclaration("mc", MarkupCompatibilityNamespace);
			element.AddNamespaceDeclaration("w14", Word2010Namespace);
		}

		// Add a DocumentSettingsPart to the document. Returns a reference to it.
		public static DocumentSettingsPart AddDocSettingsPartToPackage(WordprocessingDocument doc)
		{
			DocumentSettingsPart part;
			part = doc.MainDocumentPart.AddNewPart<DocumentSettingsPart>();
			return part;
		}

		// Add a NumberingDefinitionsPart to the document. Returns a reference to it.
		public static NumberingDefinitionsPart AddNumberingPartToPackage(WordprocessingDocument doc)
		{
			NumberingDefinitionsPart part;
			part = doc.MainDocumentPart.AddNewPart<NumberingDefinitionsPart>();
			Numbering numElement = new Numbering();
			ConfigureWord2010Compatibility(numElement);
			numElement.Save(part);
			return part;
		}

		// Add the page HeaderParts to the document.
		public static void AddPageHeaderPartsToPackage(WordprocessingDocument doc, List<string> guidewordStyles,
			ICollection<string> rightToLeftGuidewordStyles)
		{
			// Generate header for even pages.
			HeaderPart even = doc.MainDocumentPart.AddNewPart<HeaderPart>(WordStylesGenerator.PageHeaderIdEven);
			GenerateHeaderPartContent(even, true, guidewordStyles, rightToLeftGuidewordStyles);

			// Generate header for odd pages.
			HeaderPart odd = doc.MainDocumentPart.AddNewPart<HeaderPart>(WordStylesGenerator.PageHeaderIdOdd);
			GenerateHeaderPartContent(odd, false, guidewordStyles, rightToLeftGuidewordStyles);
		}

		/// <summary>
		/// Gets the guideword styles whose writing system is right to left. Styles of before,
		/// after and between text are never included: that text only separates the pieces of
		/// a guideword, and a page header shows it unmarked.
		/// </summary>
		private static HashSet<string> GetRightToLeftGuidewordStyles(List<string> guidewordStyles)
		{
			var rightToLeftStyles = new HashSet<string>();
			if (guidewordStyles == null)
			{
				return rightToLeftStyles;
			}

			foreach (string style in guidewordStyles)
			{
				if (!string.IsNullOrEmpty(style) && !style.Contains(WordStylesGenerator.BeforeAfterBetween) &&
					s_styleCollection.GetCharacterElement(style).WritingSystemIsRtl)
				{
					rightToLeftStyles.Add(style);
				}
			}
			return rightToLeftStyles;
		}

		/// <summary>
		/// Creates the elements of a field that shows a guideword. A right to left guideword
		/// is written as a field of several runs, because Word gives a field's result the
		/// direction of the run that holds the field's instruction.
		/// </summary>
		private static OpenXmlElement[] CreateGuidewordField(string instruction, bool rightToLeft)
		{
			if (!rightToLeft)
			{
				return new OpenXmlElement[] { new SimpleField() { Instruction = instruction } };
			}

			WP.Run CreateRightToLeftRun(OpenXmlElement content) =>
				new WP.Run(new WP.RunProperties(new RightToLeftText()), content);
			var fieldCode = new FieldCode(" " + instruction + " ") { Space = SpaceProcessingModeValues.Preserve };
			return new OpenXmlElement[]
			{
				CreateRightToLeftRun(new FieldChar() { FieldCharType = FieldCharValues.Begin }),
				CreateRightToLeftRun(fieldCode),
				CreateRightToLeftRun(new FieldChar() { FieldCharType = FieldCharValues.End })
			};
		}

		/// <summary>
		/// Adds the page number and the first or last guideword to the HeaderPart.
		/// </summary>
		/// <param name="part">HeaderPart to modify.</param>
		/// <param name="even">True = generate content for even pages.
		///                    False = generate content for odd pages.</param>
		/// <param name="guidewordStyles">
		/// The styles whose text is the first or last guideword on the page.</param>
		/// <param name="rightToLeftGuidewordStyles">
		/// The guideword styles whose fields are marked right to left.</param>
		private static void GenerateHeaderPartContent(HeaderPart part, bool even, List<string> guidewordStyles,
			ICollection<string> rightToLeftGuidewordStyles)
		{
			ParagraphStyleId paraStyleId = new ParagraphStyleId() { Val = WordStylesGenerator.PageHeaderStyleName };
			Paragraph para = new Paragraph(new ParagraphProperties(paraStyleId));

			if (even)
			{
				if (guidewordStyles != null)
				{
					// Add the first guideword on the page to the header.
					foreach (string style in guidewordStyles)
					{
						if (!string.IsNullOrEmpty(style))
						{
							para.Append(CreateGuidewordField("STYLEREF \"" + style + "\" \\* MERGEFORMAT",
								rightToLeftGuidewordStyles.Contains(style)));
						}
					}
				}

				para.Append(new WP.Run(new WP.TabChar()));
				// Add the page number to the header.
				para.Append(new SimpleField() { Instruction = "PAGE" });
			}
			else
			{
				// Add the page number to the header.
				para.Append(new SimpleField() { Instruction = "PAGE" });
				para.Append(new WP.Run(new WP.TabChar()));
				if (guidewordStyles != null)
				{
					// Add the last guideword on the page to the header.
					foreach (string style in guidewordStyles)
					{
						if (!string.IsNullOrEmpty(style))
						{
							para.Append(CreateGuidewordField("STYLEREF \"" + style + "\" \\l \\* MERGEFORMAT",
								rightToLeftGuidewordStyles.Contains(style)));
						}
					}
				}
			}

			Header header = new Header(para);
			part.Header = header;
			part.Header.Save();
		}

		/// <summary>
		/// Add an ImagePart to the MasterFragment. Adding the image directly to the master fragment has two
		/// benefits:
		/// 1. Avoids cloning the image every time the fragment is cloned.
		/// 2. Avoids the need to update the part ID in the Drawing.blip.Embed every time the image is
		/// cloned. Since the image is added directly to the MasterFragment the part ID doesn't change.
		/// </summary>
		/// <returns>The part ID.</returns>
		public static string AddImagePartToPackage(string imagePath, ImagePartType imageType = ImagePartType.Jpeg)
		{
			lock (_masterFragmentLock)
			{
				MainDocumentPart mainPart = MasterFragment.DocFrag.MainDocumentPart;
				ImagePart imagePart = mainPart.AddImagePart(imageType);
				using (FileStream stream = new FileStream(imagePath, FileMode.Open, FileAccess.Read))
				{
					imagePart.FeedData(stream);
				}
				return mainPart.GetIdOfPart(imagePart);
			}
		}

		public static Drawing CreateImage(string filepath, string partId, double maxWidthInches, double maxHeightInches)
		{
			// Create a bitmap to store the image so we can track/preserve aspect ratio.
			var img = new BitmapImage();

			// Minimize the time that the image file is locked by opening with a filestream to initialize the bitmap image
			using (var fs = new FileStream(filepath, FileMode.Open, FileAccess.Read, FileShare.Read))
			{
				img.BeginInit();
				img.StreamSource = fs;
				img.EndInit();
			}

			var actWidthPx = img.PixelWidth;
			var actHeightPx = img.PixelHeight;
			var horzRezDpi = img.DpiX;
			var vertRezDpi = img.DpiY;
			var actWidthInches = actWidthPx / horzRezDpi;
			var actHeightInches = actHeightPx / vertRezDpi;

			var ratioActualInches = actHeightInches / actWidthInches;
			var ratioMaxInches = maxHeightInches / maxWidthInches;

			// height/widthInches will store the final height and width
			// to use for the image in the Word doc.
			double heightInches = maxHeightInches;
			double widthInches = maxWidthInches;

			// If the ratio of the actual image is greater than the max ratio,
			// we leave height equal to the max height and scale width accordingly.
			if (ratioActualInches >= ratioMaxInches)
			{
				widthInches = actWidthInches * (maxHeightInches / actHeightInches);
			}
			// Otherwise, if the ratio of the actual image is less than the max ratio,
			// we leave width equal to the max width and scale height accordingly.
			else if (ratioActualInches < ratioMaxInches)
			{
				heightInches = actHeightInches * (maxWidthInches / actWidthInches);
			}

			// Calculate the actual height and width in emus to use for the image.
			const int emusPerInch = 914400;
			var widthEmus = (long)(widthInches * emusPerInch);
			var heightEmus = (long)(heightInches * emusPerInch);

			// Create and add a floating image with image wrap set to top/bottom
			// Name for the image -- the name of the file after all containing folders and the file extension are removed.
			string name = (filepath.Split('\\').Last()).Split('.').First();
			var element = new Drawing(
				new DrawingWP.Inline(
					new DrawingWP.Extent()
					{
						Cx = widthEmus,
						Cy = heightEmus
					},
					new DrawingWP.EffectExtent()
					{
						LeftEdge = 0L,
						TopEdge = 0L,
						RightEdge = 0L,
						BottomEdge = 0L
					},
					new DrawingWP.DocProperties()
					{
						// The drawing also needs an Id; we will add this when we add the image to the textbox.
						Name = name
					},
					new DrawingWP.NonVisualGraphicFrameDrawingProperties(
						new XmlDrawing.GraphicFrameLocks() { NoChangeAspect = true }),
					new XmlDrawing.Graphic(
						new XmlDrawing.GraphicData(
							new Pictures.Picture(
								new Pictures.NonVisualPictureProperties(
									new Pictures.NonVisualDrawingProperties()
									{
										// The graphic also needs an Id; we will add this when we add the image to the textbox.
										Name = name
									},
									new Pictures.NonVisualPictureDrawingProperties(
										new XmlDrawing.PictureLocks()
											{NoChangeAspect = true}
									)
								),
								new Pictures.BlipFill(
									new XmlDrawing.Blip(
										new XmlDrawing.BlipExtensionList(
											new XmlDrawing.BlipExtension(
												new DocumentFormat.OpenXml.Office2010.Drawing.UseLocalDpi() {Val = false}
											) { Uri = "{28A0092B-C50C-407E-A947-70E740481C1C}" }
										)
									)
									{
										Embed = partId,
										CompressionState = XmlDrawing.BlipCompressionValues.Print
									},
									new XmlDrawing.SourceRectangle(),
									new XmlDrawing.Stretch(new XmlDrawing.FillRectangle())
								),
								new Pictures.ShapeProperties(
									new XmlDrawing.Transform2D(
										new XmlDrawing.Offset() { X = 0L, Y = 0L },
										new XmlDrawing.Extents()
										{
											Cx = widthEmus,
											Cy = heightEmus
										}
									),
									new XmlDrawing.PresetGeometry(
										new XmlDrawing.AdjustValueList()
									) { Preset = XmlDrawing.ShapeTypeValues.Rectangle },
									new XmlDrawing.NoFill()
								) {BlackWhiteMode = XmlDrawing.BlackWhiteModeValues.Auto}
							)
						) { Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture" }
					)
				)
				{
					DistanceFromTop = (UInt32Value)0U,
					DistanceFromBottom = (UInt32Value)0U,
					DistanceFromLeft = (UInt32Value)0U,
					DistanceFromRight = (UInt32Value)0U
				}
			);

			return element;
		}

		/// <summary>
		/// Creates a run using the text provided and using the style provided.
		/// </summary>
		internal static WP.Run CreateRun(string runText, string styleDisplayName)
		{
			WP.Run run = new WP.Run();
			if (!string.IsNullOrEmpty(styleDisplayName))
			{
				WP.RunProperties runProps = GenerateRunProperties(styleDisplayName);
				run.Append(runProps);
			}

			if (!string.IsNullOrEmpty(runText))
			{
				WP.Text txt = new WP.Text(runText);
				txt.Space = SpaceProcessingModeValues.Preserve;
				run.Append(txt);
			}
			return run;
		}

		internal WP.Run CreateDefaultBeforeAfterBetweenRun(List<ConfigurableDictionaryNode> nodeList, string text)
		{
			int wsId = WordStylesGenerator.DefaultStyle;
			return CreateBeforeAfterBetweenRun(nodeList, text, wsId);
		}

		/// <summary>
		/// Creates a BeforeAfterBetween run using the text and style provided.
		/// </summary>
		/// <param name="text">Text for the run.</param>
		/// <returns>The BeforeAfterBetween run.</returns>
		internal WP.Run CreateBeforeAfterBetweenRun(List<ConfigurableDictionaryNode> nodeList,
			string text, int wsId, string nodePathAdditions = null)
		{
			string nodePath = CssGenerator.GetNodePath(nodeList);
			string befAftBetStyleName = WordStylesGenerator.BeforeAfterBetweenStyleName;
			string befAftBetNodePath = nodePath + nodePathAdditions + befAftBetStyleName;
			string uniqueDisplayName = null;

			// Get the unique display name to use in the run.
			lock (_collectionLock)
			{
				if (s_styleCollection.TryGetCharacterStyle(befAftBetNodePath, wsId, out CharacterElement existingBefAftBetStyle))
				{
					uniqueDisplayName = existingBefAftBetStyle.Style.StyleId;
				}
				// If the style is not in the collection, then add it.
				else
				{
					// Get the parent element and unique display name.
					string parentUniqueDisplayName = null;
					if (s_styleCollection.TryGetCharacterStyle(nodePath + nodePathAdditions, wsId, out CharacterElement parentElem))
					{
						parentUniqueDisplayName = parentElem.Style.StyleId;
					}
					// If the parent element is not in the collection, then add it.
					else
					{
						Debug.Assert(string.IsNullOrEmpty(nodePathAdditions)); // If there are additions then we are expecting an element with additions to already exist.
						parentUniqueDisplayName = s_styleCollection.AddStyles(nodeList, wsId);
						parentElem = s_styleCollection.GetCharacterElement(parentUniqueDisplayName);
					}

					string displayNameBaseCombined = parentElem.DisplayNameBase + WordStylesGenerator.BeforeAfterBetween;
					uniqueDisplayName = s_styleCollection.AddSpecialCharacterStyle(befAftBetStyleName,
						displayNameBaseCombined, parentUniqueDisplayName, befAftBetNodePath, wsId);

					// For before/after/between content we want to use the right to left setting for the
					// default vernacular writing system.
					if (IsBidi)
					{
						CharacterElement elem = s_styleCollection.GetCharacterElement(uniqueDisplayName);
						if (!elem.WritingSystemIsRtl)
						{
							var defVernWsId = Cache.ServiceLocator.WritingSystems.DefaultVernacularWritingSystem.Handle;
							elem.WritingSystemIsRtl = LcmWordGenerator.IsWritingSystemRightToLeft(Cache, defVernWsId);
						}
					}
				}
			}

			if (text.Contains("\\A") || text.Contains("\\0A") || text.Contains("\\a") || text.Contains("\\0a"))
			{
				var run = new WP.Run()
				{
					RunProperties = GenerateRunProperties(uniqueDisplayName)
				};
				// If the before after between text has line break characters return a composite run including the line breaks
				// Use Regex.Matches to capture both the content and the delimiters
				var matches = Regex.Matches(text, @"(\\A|\\0A|\\a|\\0a)|[^\\]*(?:(?=\\A|\\0A|\\a|\\0a)|$)");
				foreach (Match match in matches)
				{
					if (match.Groups[1].Success)
						run.Append(new WP.Break() { Type = BreakValues.TextWrapping });
					else
						run.Append(new WP.Text(match.Value));
				}
				return run;
			}

			return CreateRun(text, uniqueDisplayName);
		}

		/// <summary>
		/// Overrides the style used in the last run in the fragment.  The override style will be
		/// based on the current style that is being used by the run.
		/// </summary>
		/// <param name="frag">The fragment containing the run that should have its styles overidden.</param>
		/// <param name="nodeStyleName">The FLEX style to apply to the runs in the fragment.</param>
		private void OverrideStyle(IFragment frag, List<ConfigurableDictionaryNode> nodeList,
			string nodeStyleName, string wsString)
		{
			string sDefaultTextStyle = "Default Paragraph Characters";
			if (string.IsNullOrEmpty(nodeStyleName) || nodeStyleName.StartsWith(sDefaultTextStyle))
			{
				return;
			}

			List<WP.Run> runList = ((DocFragment)frag).DocBody.Elements<WP.Run>().ToList();
			if (runList.Any())
			{
				var run = runList.Last();
				int wsId = WordStylesGenerator.DefaultStyle;
				if (!string.IsNullOrEmpty(wsString))
				{
					wsId = Cache.LanguageWritingSystemFactoryAccessor.GetWsFromStr(wsString);
				}
				else
				{
					// Try to use the writing system that is already used in the run.
					var characterElem = GetElementFromRun(run);
					if (characterElem != null)
					{
						wsId = characterElem.WritingSystemId;
					}
				}

				// The calls to 'TryGet' and 'Add' need to be in the same lock.
				string nodePath = CssGenerator.GetNodePath(nodeList);
				lock (_collectionLock)
				{
					s_styleCollection.TryGetCharacterStyle(nodePath, wsId, out CharacterElement rootStyle);
					Debug.Assert(rootStyle != null);
					string rootNodeUniqueName = rootStyle.UniqueDisplayName();
					string rootDisplayName = rootStyle.DisplayNameBase;

					// If the currentRun has one of the default global character styles then return. We do not
					// want to create a new style based on these.
					if (rootDisplayName.StartsWith(WordStylesGenerator.SenseNumberDisplayName) ||
						rootDisplayName.StartsWith(WordStylesGenerator.WritingSystemDisplayName) ||
						rootDisplayName.EndsWith(WordStylesGenerator.BeforeAfterBetween))
					{
						return;
					}

					string overrideNodePath = nodePath + nodeStyleName;
					if (s_styleCollection.TryGetCharacterStyle(overrideNodePath, wsId, out CharacterElement overrideStyle))
					{
						ResetRunProperties(run, overrideStyle.Style.StyleId);
					}
					else
					{
						string overrideDisplayName = rootDisplayName + WordStylesGenerator.StyleSeparator + nodeStyleName;
						string uniqueDisplayName = s_styleCollection.AddSpecialCharacterStyle(nodeStyleName,
							overrideDisplayName, rootNodeUniqueName, overrideNodePath, wsId);
						ResetRunProperties(run, uniqueDisplayName);
					}
				}
			}
		}


		/// <summary>
		/// Word does not support certain element types being nested inside Paragraphs (Paragraphs & Tables).
		/// If we encounter one of these then end the paragraph and add the un-nestable type at the
		/// same level. If we later encounter nestable types then a continuation paragraph will be created.
		/// </summary>
		/// <param name="copyToFrag">The fragment where the new elements will be added.</param>
		/// <param name="firstParagraph">The first paragraph that will be added to 'copyToFrag'. Content from contentToAdd will be added
		/// to this paragraph until a un-nestable type is encountered.</param>
		/// <param name="contentToAdd">The content to add either to the paragraph or at the same level as the paragraph.</param>
		public void SeparateIntoFirstLevelElements(DocFragment copyToFrag, WP.Paragraph firstParagraph, DocFragment contentToAdd,
			List<ConfigurableDictionaryNode> nodeList)
		{
			bool continuationParagraph = false;
			var workingParagraph = firstParagraph;
			var elements = ((DocFragment)contentToAdd).DocBody.Elements();
			foreach (OpenXmlElement elem in elements)
			{
				Boolean containsDrawing = elem.Descendants<Drawing>().Any();
				// Un-nestable type (Paragraph or Table), or if a run contains a drawing, then leave it
				// as a first level element. Runs containing drawings will later, in AddEntryData(), get
				// put in their own paragraph.
				if (elem is WP.Paragraph || elem is WP.Table || (elem is WP.Run && containsDrawing))
				{
					// End the current working paragraph and add it to the list.
					if (EndParagraph(workingParagraph, nodeList, continuationParagraph))
					{
						copyToFrag.DocBody.AppendChild(workingParagraph);
					}

					// Add the un-nestable element.
					copyToFrag.DocBody.AppendChild(copyToFrag.CloneElement(elem));

					// Start a new working paragraph.
					continuationParagraph = true;
					workingParagraph = new WP.Paragraph();
				}
				else
				{
					workingParagraph.AppendChild(copyToFrag.CloneElement(elem));
				}
			}

			// If the working paragraph contains content then add it's style and add
			// it to the return list.
			if (EndParagraph(workingParagraph, nodeList, continuationParagraph))
			{
				copyToFrag.DocBody.AppendChild(workingParagraph);
			}
		}

		/// <summary>
		/// Adds the style needed for the paragraph and adds the reference to the style.
		/// </summary>
		/// <param name="continuationParagraph">True if this is a continuation paragraph.</param>
		/// <returns>true if the paragraph contains content, false if it does not.</returns>
		private bool EndParagraph(WP.Paragraph paragraph, List<ConfigurableDictionaryNode> nodeList,
			bool continuationParagraph)
		{
			if (paragraph != null && paragraph.HasChildren)
			{
				// Add the style.
				if (!string.IsNullOrEmpty(nodeList.Last().Style))
				{
					ParagraphElement paraElem = s_styleCollection.AddParagraphStyle(nodeList);
					string uniqueDisplayName = paraElem.UniqueDisplayName();

					// Add the continuation style.
					if (continuationParagraph)
					{
						ParagraphElement contElem = s_styleCollection.AddParagraphContinuationStyle(paraElem);
						uniqueDisplayName = contElem.UniqueDisplayName();
					}

					WP.ParagraphProperties paragraphProps =
						new WP.ParagraphProperties(new ParagraphStyleId() { Val = uniqueDisplayName });
					paragraph.PrependChild(paragraphProps);
				}
				return true;
			}
			return false;
		}

		/// <summary>
		/// Adds the bullet and numbering data to a list of items.
		/// </summary>
		/// <param name="elementContent">The fragment containing the list of items.</param>
		/// <param name="eachInAParagraph">true: The list items are in paragraphs, so add the bullet or numbering.
		///                                false: The list items are not in paragraphs, don't add bullet or numbering.</param>
		private void AddBulletAndNumberingData(IFragment elementContent, List<ConfigurableDictionaryNode> nodeList,
			bool eachInAParagraph)
		{
			var node = nodeList.Last();
			if (node.StyleType == ConfigurableDictionaryNode.StyleTypes.Paragraph &&
				!string.IsNullOrEmpty(node.Style) &&
				eachInAParagraph)
			{
				// Get the StyleElement.
				string nodePath = CssGenerator.GetNodePath(nodeList);
				if (s_styleCollection.TryGetParagraphStyle(nodePath, out ParagraphElement styleElem))
				{
					// This style uses bullet or numbering.
					if (styleElem.BulletInfo.HasValue)
					{
						var bulletInfo = styleElem.BulletInfo.Value;
						var numScheme = bulletInfo.m_numberScheme;
						int? numberingFirstNumUniqueId = null;

						// We are potentially adding data to the StyleElement so it needs to be in a lock.
						lock (_collectionLock)
						{
							// If the StyleElement does not already have the unique id then generate one.
							// Note: This number can be the same for all list items on all the lists associated with
							// this StyleElement with one exception; for numbered lists, the first list item on each
							// list needs it's own unique id.
							if (!styleElem.BulletAndNumberingUniqueId.HasValue)
							{
								styleElem.BulletAndNumberingUniqueId = s_styleCollection.GetNewBulletAndNumberingUniqueId;
							}

							// Only generate this number if it is a numbered list.
							// Note: Each list will need a uniqueId to cause the numbering to re-start at the beginning
							//       of each list.
							if (string.IsNullOrEmpty(bulletInfo.m_bulletCustom) &&
								string.IsNullOrEmpty(PreDefinedBullet(numScheme)) &&
								WordNumberingFormat(numScheme).HasValue)
							{
								numberingFirstNumUniqueId = s_styleCollection.GetNewBulletAndNumberingUniqueId;
								styleElem.NumberingFirstNumUniqueIds.Add(numberingFirstNumUniqueId.Value);
							}
						}

						// Iterate through the paragraphs and add the uniqueId to the ParagraphProperties.
						bool firstParagraph = true;
						foreach (OpenXmlElement elem in ((DocFragment)elementContent).DocBody.Elements())
						{
							if (elem is Paragraph)
							{
								var paraProps = elem.Elements<ParagraphProperties>().FirstOrDefault();
								if (paraProps != null)
								{
									// Only add the uniqueId to paragraphs with the correct style.  There could
									// be paragraphs with different styles (ie. pictures, continuation styles...).
									var paraStyle = paraProps.Elements<ParagraphStyleId>().FirstOrDefault();
									if (paraStyle != null && paraStyle.Val == styleElem.UniqueDisplayName())
									{
										int uniqueId = styleElem.BulletAndNumberingUniqueId.Value;

										// The first paragraph for a numbered list needs to use a different uniqueId.
										if (firstParagraph && numberingFirstNumUniqueId.HasValue)
										{
											uniqueId = numberingFirstNumUniqueId.Value;
										}

										paraProps.NumberingProperties = new NumberingProperties(
											new NumberingLevelReference() { Val = 0 },
											new NumberingId() { Val = uniqueId });
										firstParagraph = false;
									}
								}
							}
						}
					}
				}
			}
		}

		/// <summary>
		/// Generate the bullet or numbering data and add it to the Word doc.
		/// </summary>
		/// <param name="styleElement">Contains the bullet and numbering data.</param>
		/// <param name="numberingPart">Part of the Word doc where bullet and numbering data is stored.</param>
		internal static void GenerateBulletAndNumberingData(ParagraphElement styleElement, NumberingDefinitionsPart numberingPart)
		{
			// In most situations we are not expecting BulletAndNumberingUniqueId to be null if BulletInfo
			// is not null. If that happens, and a bulleted or numbered list is not being displayed correctly
			// in Word, then most likely either there is another place where we need to call AddBulletAndNumberingData()
			// or some check in AddBulletAndNumberingData() is preventing BulletAndNumberingUniqueId from being set.
			//
			// Note: If the 'Bullet and Numbering' for the 'Normal' paragraph style is set to 'Number',
			// then we will get in this method when BulletInfo has a value but BulletAndNumberingUniqueId
			// does not (LT-22344).
			if (!styleElement.BulletInfo.HasValue || !styleElement.BulletAndNumberingUniqueId.HasValue)
			{
				return;
			}

			var bulletInfo = styleElement.BulletInfo.Value;
			var bulletUniqueId = styleElement.BulletAndNumberingUniqueId.Value;
			var numScheme = bulletInfo.m_numberScheme;
			Level abstractLevel = null;

			// Generate custom bullet data.
			if (!string.IsNullOrEmpty(bulletInfo.m_bulletCustom))
			{
				abstractLevel = new Level(new NumberingFormat() { Val = NumberFormatValues.Bullet },
					new LevelText() { Val = bulletInfo.m_bulletCustom })
					{ LevelIndex = 0 };
			}
			// Generate selected bullet data.
			else if (!string.IsNullOrEmpty(PreDefinedBullet(numScheme)))
			{
				abstractLevel = new Level(new NumberingFormat() { Val = NumberFormatValues.Bullet },
					new LevelText() { Val = PreDefinedBullet(numScheme) })
					{ LevelIndex = 0 };
			}
			// Generate numbering data.
			else if (WordNumberingFormat(numScheme).HasValue)
			{
				string numberString = bulletInfo.m_textBefore + "%1" + bulletInfo.m_textAfter;
				abstractLevel = new Level(new StartNumberingValue() { Val = bulletInfo.m_start },
					new NumberingFormat() { Val = WordNumberingFormat(numScheme).Value },
					new LevelText() { Val = numberString })
					{ LevelIndex = 0 };
			}

			if (abstractLevel == null)
			{
				return;
			}

			// Add any font properties that were explicitly set.
			if (bulletInfo.FontInfo != null && bulletInfo.FontInfo.IsAnyExplicit)
			{
				WP.RunProperties runProps = WordStylesGenerator.GetExplicitFontProperties(bulletInfo.FontInfo);
				if (runProps.HasChildren)
				{
					abstractLevel.Append(runProps);
				}
			}

			// Add the new AbstractNum after the last AbstractNum.
			// Word cares about the order of AbstractNum elements and NumberingInstance elements.
			var abstractNum = new AbstractNum(abstractLevel) { AbstractNumberId = bulletUniqueId };
			var lastAbstractNum = numberingPart.Numbering.Elements<AbstractNum>().LastOrDefault();
			if (lastAbstractNum == null)
			{
				numberingPart.Numbering.Append(abstractNum);
			}
			else
			{
				numberingPart.Numbering.InsertAfter(abstractNum, lastAbstractNum);
			}

			// Add the new NumberingInstance after the last NumberingInstance.
			// Word cares about the order of AbstractNum elements and NumberingInstance elements.
			var numberingInstance = new NumberingInstance() { NumberID = bulletUniqueId };
			var abstractNumId = new AbstractNumId() { Val = bulletUniqueId };
			numberingInstance.Append(abstractNumId);
			var lastNumberingInstance = numberingPart.Numbering.Elements<NumberingInstance>().LastOrDefault();
			if (lastNumberingInstance == null)
			{
				numberingPart.Numbering.Append(numberingInstance);
			}
			else
			{
				numberingPart.Numbering.InsertAfter(numberingInstance, lastNumberingInstance);
			}

			// If this is a numbered list then create the NumberingInstances for the first item in each list.
			if (styleElement.NumberingFirstNumUniqueIds.Any())
			{
				NumberingInstance insertAfter = numberingInstance;
				foreach (int firstParagraphUniqueId in styleElement.NumberingFirstNumUniqueIds)
				{
					NumberingInstance firstParagraphNumberingInstance = new NumberingInstance() { NumberID = firstParagraphUniqueId };
					AbstractNumId abstractNumId2 = new AbstractNumId() { Val = bulletUniqueId };
					LevelOverride levelOverride = new LevelOverride()
					{
						LevelIndex = 0,
						StartOverrideNumberingValue = new StartOverrideNumberingValue() { Val = bulletInfo.m_start }
					};
					firstParagraphNumberingInstance.Append(abstractNumId2);
					firstParagraphNumberingInstance.Append(levelOverride);
					numberingPart.Numbering.InsertAfter(firstParagraphNumberingInstance, insertAfter);
					insertAfter = firstParagraphNumberingInstance;
				}
			}
		}

		/// <summary>
		/// Get the pre-defined bullet character associated with the bullet scheme (not for custom bullets).
		/// </summary>
		/// <param name="scheme">The bullet scheme.</param>
		/// <returns>The bullet as a string, or null if the scheme is not for a pre-defined bullet.</returns>
		public static string PreDefinedBullet(VwBulNum scheme)
		{
			string bullet = null;
			switch (scheme)
			{
				case VwBulNum.kvbnBulletBase + 0: bullet = "\x00B7"; break;     // MIDDLE DOT
				case VwBulNum.kvbnBulletBase + 1: bullet = "\x2022"; break;     // BULLET (note: in a list item, consider using 'disc' somehow?)
				case VwBulNum.kvbnBulletBase + 2: bullet = "\x25CF"; break;     // BLACK CIRCLE
				case VwBulNum.kvbnBulletBase + 3: bullet = "\x274D"; break;     // SHADOWED WHITE CIRCLE
				case VwBulNum.kvbnBulletBase + 4: bullet = "\x25AA"; break;     // BLACK SMALL SQUARE (note: in a list item, consider using 'square' somehow?)
				case VwBulNum.kvbnBulletBase + 5: bullet = "\x25A0"; break;     // BLACK SQUARE
				case VwBulNum.kvbnBulletBase + 6: bullet = "\x25AB"; break;     // WHITE SMALL SQUARE
				case VwBulNum.kvbnBulletBase + 7: bullet = "\x25A1"; break;     // WHITE SQUARE
				case VwBulNum.kvbnBulletBase + 8: bullet = "\x2751"; break;     // LOWER RIGHT SHADOWED WHITE SQUARE
				case VwBulNum.kvbnBulletBase + 9: bullet = "\x2752"; break;     // UPPER RIGHT SHADOWED WHITE SQUARE
				case VwBulNum.kvbnBulletBase + 10: bullet = "\x2B27"; break;    // BLACK MEDIUM LOZENGE
				case VwBulNum.kvbnBulletBase + 11: bullet = "\x29EB"; break;    // BLACK LOZENGE
				case VwBulNum.kvbnBulletBase + 12: bullet = "\x25C6"; break;    // BLACK DIAMOND
				case VwBulNum.kvbnBulletBase + 13: bullet = "\x2756"; break;    // BLACK DIAMOND MINUS WHITE X
				case VwBulNum.kvbnBulletBase + 14: bullet = "\x2318"; break;    // PLACE OF INTEREST SIGN
				case VwBulNum.kvbnBulletBase + 15: bullet = "\x261E"; break;    // WHITE RIGHT POINTING INDEX
				case VwBulNum.kvbnBulletBase + 16: bullet = "\x271D"; break;    // LATIN CROSS
				case VwBulNum.kvbnBulletBase + 17: bullet = "\x271E"; break;    // SHADOWED WHITE LATIN CROSS
				case VwBulNum.kvbnBulletBase + 18: bullet = "\x2730"; break;    // SHADOWED WHITE STAR
				case VwBulNum.kvbnBulletBase + 19: bullet = "\x27A2"; break;    // THREE-D TOP-LIGHTED RIGHTWARDS ARROWHEAD
				case VwBulNum.kvbnBulletBase + 20: bullet = "\x27B2"; break;    // CIRCLED HEAVY WHITE RIGHTWARDS ARROW
				case VwBulNum.kvbnBulletBase + 21: bullet = "\x2794"; break;    // HEAVY WIDE-HEADED RIGHTWARDS ARROW
				case VwBulNum.kvbnBulletBase + 22: bullet = "\x2794"; break;    // HEAVY WIDE-HEADED RIGHTWARDS ARROW
				case VwBulNum.kvbnBulletBase + 23: bullet = "\x21E8"; break;    // RIGHTWARDS WHITE ARROW
				case VwBulNum.kvbnBulletBase + 24: bullet = "\x2713"; break;   // CHECK MARK
			}
			return bullet;
		}

		/// <summary>
		/// Return the Word number format.
		/// </summary>
		/// <param name="numberScheme">FLEX number format.</param>
		/// <returns>Word number format, or null if the numberScheme is not a valid numbering format.</returns>
		public static NumberFormatValues? WordNumberingFormat(VwBulNum numberScheme)
		{
			switch (numberScheme)
			{
				case VwBulNum.kvbnArabic:
					return NumberFormatValues.Decimal;
				case VwBulNum.kvbnRomanLower:
					return NumberFormatValues.LowerRoman;
				case VwBulNum.kvbnRomanUpper:
					return NumberFormatValues.UpperRoman;
				case VwBulNum.kvbnLetterLower:
					return NumberFormatValues.LowerLetter;
				case VwBulNum.kvbnLetterUpper:
					return NumberFormatValues.UpperLetter;
				case VwBulNum.kvbnArabic01:
					return NumberFormatValues.DecimalZero;
				default:
					return null;
			}
		}

		/// <summary>
		/// Deletes the existing run properties and creates new run properties; setting the
		/// style name and keeping the run's right to left flag.
		/// </summary>
		/// <param name="run">The run to give the new properties.</param>
		/// <param name="uniqueDisplayName">The new style name.</param>
		public void ResetRunProperties(Run run, string uniqueDisplayName)
		{
			var rightToLeft = run.RunProperties?.RightToLeftText != null;
			if (run.RunProperties != null)
			{
				run.RemoveChild(run.RunProperties);
			}
			run.RunProperties = GenerateRunProperties(uniqueDisplayName, rightToLeft);
		}

		/// <summary>
		/// Generate the run properties.  Sets the style name and right to left flag. The flag
		/// is set when the dictionary and the style's writing system are both right to left.
		/// </summary>
		/// <param name="uniqueDisplayName">The style name.</param>
		public static RunProperties GenerateRunProperties(string uniqueDisplayName)
		{
			if (string.IsNullOrEmpty(uniqueDisplayName))
			{
				return new RunProperties();
			}

			var rightToLeft = IsBidi && s_styleCollection.GetCharacterElement(uniqueDisplayName).WritingSystemIsRtl;
			return GenerateRunProperties(uniqueDisplayName, rightToLeft);
		}

		/// <summary>
		/// Generate the run properties.  Sets the style name and, if asked, the right to left
		/// flag.
		/// </summary>
		private static RunProperties GenerateRunProperties(string uniqueDisplayName, bool rightToLeft)
		{
			if (string.IsNullOrEmpty(uniqueDisplayName))
			{
				return new RunProperties();
			}

			var runProp = new RunProperties(new RunStyle() { Val = uniqueDisplayName });
			if (rightToLeft)
			{
				runProp.RightToLeftText = new RightToLeftText();
			}
			return runProp;
		}

		/// <summary>
		/// Gets the unique display name out of a run.
		/// </summary>
		/// <returns>The name, or null if the run does not contain the information.</returns>
		public static string GetUniqueDisplayName(Run run)
		{
			return run?.RunProperties?.RunStyle?.Val;
		}

		/// <summary>
		/// Gets the unique display name out of a paragraph.
		/// </summary>
		/// <returns>The name, or null if the paragraph does not contain the information.</returns>
		public static string GetUniqueDisplayName(Paragraph para)
		{
			return para?.ParagraphProperties?.ParagraphStyleId?.Val;
		}

		/// <summary>
		/// Sets the unique display name in a run.
		/// </summary>
		public static void SetUniqueDisplayName(Run run, string newUniqueDisplayName)
		{
			run.RunProperties.RunStyle.Val = newUniqueDisplayName;
		}

		/// <summary>
		/// Sets the unique display name in a paragraph.
		/// </summary>
		public static void SetUniqueDisplayName(Paragraph para, string newUniqueDisplayName)
		{
			para.ParagraphProperties.ParagraphStyleId.Val = newUniqueDisplayName;
		}

		/// <summary>
		/// Get the StyleElement associated with a run.
		/// </summary>
		/// <returns>The StyleElement, or null if the run does not contain the information.</returns>
		internal static CharacterElement GetElementFromRun(Run run)
		{
			string uniqueDisplayName = GetUniqueDisplayName(run);
			if (uniqueDisplayName == null)  // Runs containing a 'Drawing' will not have RunProperties.
				return null;

			CharacterElement elem = s_styleCollection.GetCharacterElement(uniqueDisplayName);
			Debug.Assert(elem != null);  // I don't think we should ever not find a styleElement.

			return elem;
		}

		/// <summary>
		/// Get the element associated with a paragraph.
		/// </summary>
		/// <returns>The element, or null if the paragraph does not contain the information.</returns>
		internal static ParagraphElement GetElementFromParagraph(Paragraph para)
		{
			string uniqueDisplayName = GetUniqueDisplayName(para);
			if (uniqueDisplayName == null)
				return null;

			ParagraphElement elem = s_styleCollection.GetParagraphElement(uniqueDisplayName);
			Debug.Assert(elem != null);  // I don't think we should ever not find a element.

			return elem;
		}

		/// <summary>
		/// Check if a writing system is right to left.
		/// </summary>
		internal static bool IsWritingSystemRightToLeft(LcmCache cache, int wsId)
		{
			var lgWritingSystem = cache.ServiceLocator.WritingSystemManager.get_EngineOrNull(wsId);
			if (lgWritingSystem == null)
			{
				CoreWritingSystemDefinition defAnalWs = cache.ServiceLocator.WritingSystems.DefaultAnalysisWritingSystem;
				lgWritingSystem = cache.ServiceLocator.WritingSystemManager.get_EngineOrNull(defAnalWs.Handle);
			}
			return lgWritingSystem.RightToLeftScript;
		}

		/// <summary>
		/// Get the full style names for the runs that should be used for guidewords.
		/// For each of the guideword styles, the full style name is retrieved from the first RunStyle that begins with that guideword style name.
		/// </summary>
		/// <returns>A list of the full style names for the runs that should be used for guidewords.
		///          Null if none are found.</returns>
		public static List<string> GetFirstGuidewordStylesList(DocFragment frag, DictionaryConfigurationModel configuration)
		{
			// guidewordBaseStyles lists the base styles of the words in the document from which
			// guidewords are drawn; it does not describe the styles applied to the guidewords
			// themselves.
			List<string> guidewordBaseStyles = new List<string>();
			var runStyles = frag.DocBody.Descendants<RunStyle>().ToList();
			// Add any before, after, between, or language-specific tags to the style names in
			// guideWordBaseStyles to produce the final style names from which guidewords are
			// drawn.
			List<string> guidewordFinalStyleNames = new List<string>();

			if (configuration.IsReversal)
				// For Reversals, guidewords are pulled from Reversal Forms.
				guidewordBaseStyles.Add(WordStylesGenerator.ReversalFormDisplayName);

			else if (configuration.IsClassified)
			{
				// For Classified Dictionary, the Abbreviation and Name are
				// semantic domain numbers and names respectively;
				// we combine these into the guidewords in this case.
				guidewordBaseStyles.Add(WordStylesGenerator.Abbreviation);
				guidewordBaseStyles.Add(WordStylesGenerator.Name);
			}

			else
			{
				// Configured Dictionary entries are based on either Headword, Lexeme Form,
				// or Citation Form.
				// For guidewords, use whichever of these appears first in the list of dictionary
				// configuration fields selected for display, defaulting to Headword.
				var primaryFieldOptions = new List<string> {WordStylesGenerator.HeadwordDisplayName, WordStylesGenerator.LexemeForm, WordStylesGenerator.CitationForm};
				var firstSelectedPrimaryField = configuration.Parts[0].Children?
					.FirstOrDefault(c => c.IsEnabled && primaryFieldOptions.Contains(c.Label));
				var selectedPrimaryFieldName = firstSelectedPrimaryField?.Label ?? WordStylesGenerator.HeadwordDisplayName;
				guidewordBaseStyles.Add(selectedPrimaryFieldName);
			}

			// Include beforeafterbetween only if there is more than one guideword base style
			bool includeBeforeAfterBetween = guidewordBaseStyles.Count > 1;

			for (int i = 0; i < guidewordBaseStyles.Count; i++)
			{
				string baseStyle = guidewordBaseStyles[i];

				bool foundPrimaryStyle = false;
				bool foundBeforeAfterBetweenStyle = false;

				// Find the first run style with a value that begins with the guideword style, and if applicable the first beforeafterbetween style.
				for (int j = 0; j < runStyles.Count; j++)
				{
					string styleValue = runStyles[j]?.Val?.Value;

					if (string.IsNullOrEmpty(styleValue) || !styleValue.StartsWith(baseStyle))
						continue;

					bool isBeforeAfterBetween = styleValue.Contains(WordStylesGenerator.BeforeAfterBetween);

					if (!isBeforeAfterBetween && !foundPrimaryStyle)
					{
						guidewordFinalStyleNames.Add(styleValue);
						foundPrimaryStyle = true;
					}

					else if (includeBeforeAfterBetween && isBeforeAfterBetween && !foundBeforeAfterBetweenStyle)
					{
						guidewordFinalStyleNames.Add(styleValue);
						foundBeforeAfterBetweenStyle = true;
					}

					// if there is only one guideword base style, we don't include beforeafterbetween
					if (foundPrimaryStyle && (!includeBeforeAfterBetween || foundBeforeAfterBetweenStyle))
					{
						// Stop looking for style names for this guideword base style & move to the next.
						break;
					}
				}
			}
			if (guidewordFinalStyleNames.Count > 0)
				return guidewordFinalStyleNames;

			return null;
		}

		/// <summary>
		/// Added to support tests.
		/// </summary>
		public static void ClearStyleCollection()
		{
			s_styleCollection.Clear();
		}
	}
}
