// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System;
using System.Xml;
using SIL.LCModel;
using SIL.LCModel.Application;
using SIL.LCModel.Core.Cellar;
using SIL.LCModel.Infrastructure;

namespace SIL.FieldWorks.XWorks.MorphologyEditor
{
	/// <summary>
	/// Adds a computed integer property, "UsageCount", to natural classes: the number of
	/// distinct phonological rules, affix processes and environments that use the class, as
	/// <see cref="RuleFormulaControl.CountUsages"/> counts them. Browse columns can show it
	/// with &lt;int field="UsageCount"/&gt;. The value is computed each time it is read, so
	/// it is never stale.
	/// </summary>
	public class NaturalClassUsageDecorator : DomainDataByFlidDecoratorBase
	{
		/// <summary>The field ID of the computed "UsageCount" property.</summary>
		public const int kflidUsageCount = 899960;

		internal const string UsageCountFieldName = "UsageCount";

		private readonly ILcmServiceLocator m_services;

		/// <summary>
		/// Creates a decorator over <paramref name="domainDataByFlid"/>. The signature is the
		/// one a record list's decoratorClass configuration element constructs it with.
		/// </summary>
		/// <param name="domainDataByFlid">The data access to decorate.</param>
		/// <param name="configurationNode">The decoratorClass element; not used.</param>
		/// <param name="services">The service locator used to find natural classes.</param>
		public NaturalClassUsageDecorator(ISilDataAccessManaged domainDataByFlid,
			XmlNode configurationNode, ILcmServiceLocator services)
			: base(domainDataByFlid)
		{
			m_services = services;
			SetOverrideMdc(new NaturalClassUsageMdc((IFwMetaDataCacheManaged)MetaDataCache));
		}

		/// <summary>
		/// Returns the usage count for <see cref="kflidUsageCount"/>, or 0 when
		/// <paramref name="hvo"/> is not a natural class; other properties come from the
		/// decorated data access.
		/// </summary>
		public override int get_IntProp(int hvo, int tag)
		{
			if (tag != kflidUsageCount)
				return base.get_IntProp(hvo, tag);

			if (!m_services.IsValidObjectId(hvo))
				return 0;
			var natClass = m_services.GetObject(hvo) as IPhNaturalClass;
			return natClass == null ? 0 : RuleFormulaControl.CountUsages(natClass);
		}

		/// <summary>
		/// True when <paramref name="clid"/> is the natural class class or one of its
		/// subclasses.
		/// </summary>
		internal static bool IsNaturalClassClass(int clid)
		{
			return clid == PhNaturalClassTags.kClassId || clid == PhNCSegmentsTags.kClassId
				|| clid == PhNCFeaturesTags.kClassId;
		}

		/// <summary>
		/// Metadata that makes "UsageCount" a known integer field of natural classes.
		/// Questions about any other field or class are passed to the decorated
		/// base metadata cache.
		/// </summary>
		private sealed class NaturalClassUsageMdc : LcmMetaDataCacheDecoratorBase
		{
			public NaturalClassUsageMdc(IFwMetaDataCacheManaged metaDataCache)
				: base(metaDataCache)
			{
			}

			public override void AddVirtualProp(string bstrClass, string bstrField, int luFlid,
				int type)
			{
				throw new NotImplementedException();
			}

			public override int GetFieldId2(int luClid, string bstrFieldName,
				bool fIncludeBaseClasses)
			{
				if (bstrFieldName == UsageCountFieldName && IsNaturalClassClass(luClid))
					return kflidUsageCount;
				return base.GetFieldId2(luClid, bstrFieldName, fIncludeBaseClasses);
			}

			public override int GetFieldId(string bstrClassName, string bstrFieldName,
				bool fIncludeBaseClasses)
			{
				if (bstrFieldName == UsageCountFieldName
					&& (bstrClassName == "PhNaturalClass" || bstrClassName == "PhNCSegments"
						|| bstrClassName == "PhNCFeatures"))
				{
					return kflidUsageCount;
				}
				return base.GetFieldId(bstrClassName, bstrFieldName, fIncludeBaseClasses);
			}

			public override int GetFieldType(int luFlid)
			{
				return luFlid == kflidUsageCount
					? (int)CellarPropertyType.Integer
					: base.GetFieldType(luFlid);
			}

			public override string GetFieldName(int luFlid)
			{
				return luFlid == kflidUsageCount
					? UsageCountFieldName
					: base.GetFieldName(luFlid);
			}

			public override string GetOwnClsName(int luFlid)
			{
				return luFlid == kflidUsageCount ? "PhNaturalClass" : base.GetOwnClsName(luFlid);
			}

			public override int GetDstClsId(int luFlid)
			{
				return luFlid == kflidUsageCount ? 0 : base.GetDstClsId(luFlid);
			}
		}
	}
}
