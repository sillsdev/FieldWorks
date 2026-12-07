// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System.Collections.Generic;
using System.Xml;

namespace XCore
{
	/// <summary>A main window as far as the property table and Pub/Sub can tell.</summary>
	internal sealed class StubMainWindow : IxWindow
	{
		public Mediator Mediator => null;
		public PropertyTable PropTable => null;
		public void SuspendIdleProcessing() { }
		public void ResumeIdleProcessing() { }
		public void SuspendWindowSizePersistence() { }
		public void ResumeWindowSizePersistence() { }
	}

	/// <summary>Records every OnPropertyChanged name the Mediator delivers.</summary>
	internal sealed class PropertyChangeSpy : IxCoreColleague
	{
		public List<string> Names { get; } = new List<string>();
		public void Init(Mediator mediator, PropertyTable propertyTable, XmlNode configurationParameters) { }
		public IxCoreColleague[] GetMessageTargets() => new IxCoreColleague[] { this };
		public bool ShouldNotCall => false;
		public int Priority => (int)ColleaguePriority.Medium;
		public void OnPropertyChanged(string name) => Names.Add(name);
	}
}
