// Copyright (c) 2026 SIL International
// This software is licensed under the LGPL, version 2.1 or later
// (http://www.gnu.org/licenses/lgpl-2.1.html)

using System.IO;
using FwBuildTasks;
using NUnit.Framework;

namespace SIL.FieldWorks.Build.Tasks.FwBuildTasksTests
{
	[TestFixture]
	public class DownloadFileTests
	{
		private const string Url = "https://ldml.api.sil.org/tl";
		private TestBuildEngine _tbi;
		private string _testDir;

		[SetUp]
		public void TestSetup()
		{
			_tbi = new TestBuildEngine();
			_testDir = Path.Combine(Path.GetTempPath(), GetType().Name);
			TaskTestUtils.RecreateDirectory(_testDir);
		}

		[TearDown]
		public void TestTeardown()
		{
			TestUtilities.TestUtilities.DeleteFolderThatMayBeInUse(_testDir);
		}

		[Test]
		public void NotFound_NoLocalFile_Fails()
		{
			var task = CreateTask(DownloadFile.Result.FinalFailure, warnIfNotFound: false);

			Assert.That(task.Execute(), Is.False);
			Assert.That(_tbi.Errors, Has.Count.EqualTo(1));
		}

		[Test]
		public void NotFound_NoLocalFile_WarnIfNotFound_SucceedsWithWarning()
		{
			var task = CreateTask(DownloadFile.Result.FinalFailure, warnIfNotFound: true);

			Assert.That(task.Execute(), Is.True);
			Assert.That(_tbi.Errors, Is.Empty);
			Assert.That(_tbi.Warnings, Has.Some.Contains(Url));
			Assert.That(File.Exists(Path.Combine(_testDir, "tl.ldml")), Is.False);
		}

		[Test]
		public void NotFound_LocalFileExists_UsesLocalFile()
		{
			File.WriteAllText(Path.Combine(_testDir, "tl.ldml"), "<ldml/>");
			var task = CreateTask(DownloadFile.Result.FinalFailure, warnIfNotFound: false);

			Assert.That(task.Execute(), Is.True);
			Assert.That(_tbi.Errors, Is.Empty);
		}

		private FakeDownloadFile CreateTask(DownloadFile.Result result, bool warnIfNotFound)
		{
			return new FakeDownloadFile(result)
			{
				BuildEngine = _tbi,
				Address = Url,
				DownloadsDir = _testDir,
				LocalFilename = "tl.ldml",
				WarnIfNotFound = warnIfNotFound
			};
		}

		/// <summary>Returns a fixed download result without touching the network.</summary>
		private class FakeDownloadFile : DownloadFile
		{
			private readonly Result _result;

			public FakeDownloadFile(Result result)
			{
				_result = result;
			}

			protected override bool IsNetworkAvailable()
			{
				return true;
			}

			public override Result DoDownloadFile(string remoteFilename, string localFilename, string httpUsername, string httpPassword)
			{
				return _result;
			}
		}
	}
}
