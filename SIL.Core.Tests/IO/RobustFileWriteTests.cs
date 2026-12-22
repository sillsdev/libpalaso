// Copyright (c) 2026 SIL Global
// This software is licensed under the MIT License (http://opensource.org/licenses/MIT)

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Mono.Unix.Native;
using NUnit.Framework;
using SIL.Code;
using SIL.IO;
using SIL.PlatformUtilities;
using SIL.TestUtilities;

namespace SIL.Tests.IO
{
	/// <summary>
	/// Tests what the RobustFile.WriteAll methods, RobustFile.Replace and RobustFile.Move do to a file
	/// that already exists or does not exist yet, and to the folder that it is in.
	/// </summary>
	[TestFixture]
	public class RobustFileWriteTests
	{
		private const string Unix = "Linux,MacOsX";

		private TemporaryFolder _folder;
		private string _path;

		[SetUp]
		public void SetUp()
		{
			_folder = TemporaryFolder.Create(TestContext.CurrentContext);
			_path = Path.Combine(_folder.Path, "target.txt");
			File.WriteAllText(_path, "old contents");
		}

		[TearDown]
		public void TearDown()
		{
			if (File.Exists(_path))
				File.SetAttributes(_path, FileAttributes.Normal);
			_folder.Dispose();
		}

		/// <summary>
		/// Counts the IOExceptions that an action meets with, even those that it handles. This shows how
		/// often it tried again, which the time it takes does not on a slow computer.
		/// </summary>
		private static int CountIOExceptions(Action action)
		{
			int threadId = Thread.CurrentThread.ManagedThreadId;
			var exceptions = new HashSet<Exception>();
			void Count(object sender, FirstChanceExceptionEventArgs e)
			{
				// Tests on other threads raise this event too.
				if (e.Exception is IOException && Thread.CurrentThread.ManagedThreadId == threadId)
					exceptions.Add(e.Exception);
			}

			AppDomain.CurrentDomain.FirstChanceException += Count;
			try
			{
				action();
			}
			finally
			{
				AppDomain.CurrentDomain.FirstChanceException -= Count;
			}
			return exceptions.Count;
		}

		private static string ToNetworkPath(string path)
		{
			string networkPath = $@"\\localhost\{path[0]}${path.Substring(2)}";
			Assume.That(File.Exists(networkPath) || Directory.Exists(networkPath),
				"this user may not use the administrative shares");
			return networkPath;
		}

		private static IEnumerable<TestCaseData> WriteMethods()
		{
			yield return new TestCaseData((Action<string>) (p => RobustFile.WriteAllText(p, "new")), "new")
				.SetArgDisplayNames("WriteAllText");
			yield return new TestCaseData(
					(Action<string>) (p => RobustFile.WriteAllText(p, "new", Encoding.Unicode)), "new")
				.SetArgDisplayNames("WriteAllText with encoding");
			yield return new TestCaseData(
					(Action<string>) (p => RobustFile.WriteAllBytes(p, Encoding.UTF8.GetBytes("new"))), "new")
				.SetArgDisplayNames("WriteAllBytes");
			yield return new TestCaseData(
					(Action<string>) (p => RobustFile.WriteAllLines(p, new[] { "new", "er" })),
					$"new{Environment.NewLine}er{Environment.NewLine}")
				.SetArgDisplayNames("WriteAllLines");
		}

		private void MakeSymbolicLink(string link)
		{
			if (Platform.IsWindows)
			{
				RunCommand($"mklink \"{link}\" \"{_path}\"");
				// File.Exists may say no if the target is missing.
				Assume.That(Directory.GetFiles(_folder.Path), Does.Contain(link),
					"this user may not create symbolic links");
			}
			else
				Assert.That(Syscall.symlink(_path, link), Is.EqualTo(0));
		}

		private void MakeHardLink(string link)
		{
			if (Platform.IsWindows)
				RunCommand($"mklink /H \"{link}\" \"{_path}\"");
			else
				Assert.That(Syscall.link(_path, link), Is.EqualTo(0));
			Assert.That(File.Exists(link), Is.True);
		}

		private static string RunCommand(string command)
		{
			using (var process = Process.Start(new ProcessStartInfo("cmd.exe", "/c " + command)
				{ UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true }))
			{
				string output = process.StandardOutput.ReadToEnd();
				process.WaitForExit();
				return output.Trim();
			}
		}

		private static void AddGuestReadRule(string path)
		{
			var info = new FileInfo(path);
			var security = info.GetAccessControl();
			security.AddAccessRule(new FileSystemAccessRule(
				new SecurityIdentifier(WellKnownSidType.BuiltinGuestsSid, null),
				FileSystemRights.Read, AccessControlType.Allow));
			info.SetAccessControl(security);
		}

		private static string GetAccessRules(string path)
		{
			return new FileInfo(path).GetAccessControl()
				.GetSecurityDescriptorSddlForm(AccessControlSections.Access);
		}

		private void AssertOnlyTargetRemains(string expectedContents)
		{
			Assert.That(File.ReadAllText(_path), Is.EqualTo(expectedContents));
			Assert.That(Directory.GetFiles(_folder.Path), Is.EqualTo(new[] { _path }));
		}

		private void AssertBothFilesUnchanged(string replacement)
		{
			Assert.That(File.ReadAllText(_path), Is.EqualTo("old contents"));
			Assert.That(File.ReadAllText(replacement), Is.EqualTo("new"));
		}

		[TestCaseSource(nameof(WriteMethods))]
		public void Write_FileExists_ReplacesContentsAndLeavesNothingElse(Action<string> write, string expected)
		{
			write(_path);
			AssertOnlyTargetRemains(expected);
		}

		[TestCaseSource(nameof(WriteMethods))]
		public void Write_FileMissing_CreatesItAndLeavesNothingElse(Action<string> write, string expected)
		{
			File.Delete(_path);
			write(_path);
			AssertOnlyTargetRemains(expected);
		}

		[Test]
		public void Write_PartWayThrough_OldContentsAreStillInPlace()
		{
			string duringWrite = null;

			AtomicFileReplacement.Write(_path, stream =>
			{
				stream.WriteByte((byte) 'n');
				stream.Flush();
				duringWrite = File.ReadAllText(_path);
			});

			Assert.That(duringWrite, Is.EqualTo("old contents"));
			AssertOnlyTargetRemains("n");
		}

		[Test]
		public void Write_FailsPartWay_KeepsOldContentsAndLeavesNoTemporaryFile()
		{
			Assert.That(() => AtomicFileReplacement.Write(_path, stream =>
			{
				stream.WriteByte((byte) 'n');
				throw new InvalidOperationException("interrupted");
			}), Throws.InvalidOperationException);

			AssertOnlyTargetRemains("old contents");
		}

		[Test]
		public void Write_FileMissing_AppearsOnlyWhenComplete()
		{
			File.Delete(_path);
			bool existedDuringWrite = true;

			AtomicFileReplacement.Write(_path, stream =>
			{
				stream.WriteByte((byte) 'n');
				stream.Flush();
				existedDuringWrite = File.Exists(_path);
			});

			Assert.That(existedDuringWrite, Is.False);
			AssertOnlyTargetRemains("n");
		}

		[Test]
		public void Write_FileMissingAndFailsPartWay_LeavesNothing()
		{
			File.Delete(_path);

			Assert.That(() => AtomicFileReplacement.Write(_path, stream =>
			{
				stream.WriteByte((byte) 'n');
				throw new InvalidOperationException("interrupted");
			}), Throws.InvalidOperationException);

			Assert.That(Directory.GetFiles(_folder.Path), Is.Empty);
		}

		[Test]
		public void Write_FileCreatedMeanwhileByAnotherProgram_ReplacesIt()
		{
			File.Delete(_path);

			int failures = CountIOExceptions(() => AtomicFileReplacement.Write(_path, stream =>
			{
				stream.WriteByte((byte) 'n');
				File.WriteAllText(_path, "other");
			}));

			Assert.That(failures, Is.LessThan(RetryUtility.kDefaultMaxRetryAttempts), "a round of retries");
			AssertOnlyTargetRemains("n");
		}

		/// <summary>
		/// A virus scanner can open the temporary file as soon as it is closed.
		/// </summary>
		[Test]
		[Platform(Exclude = Unix, Reason = "an open file can be renamed on Unix")]
		public void Write_FileMissingAndTemporaryFileBrieflyInUse_WaitsForIt()
		{
			File.Delete(_path);
			Task scan = null;
			bool scanned = false;

			AtomicFileReplacement.Write(_path, stream =>
			{
				stream.WriteByte((byte) 'n');
				string tempPath = Directory.GetFiles(_folder.Path).Single();
				scan = Task.Run(() =>
				{
					var timer = Stopwatch.StartNew();
					while (timer.Elapsed < TimeSpan.FromSeconds(5))
					{
						try
						{
							using (new FileStream(tempPath, FileMode.Open, FileAccess.Read, FileShare.Read))
							{
								scanned = true;
								Thread.Sleep(500);
								return;
							}
						}
						catch (FileNotFoundException)
						{
							return;
						}
						catch (IOException)
						{
							Thread.Yield();
						}
					}
				});
			});
			scan.Wait();

			Assume.That(scanned, "the file was renamed before the test could open it");
			AssertOnlyTargetRemains("n");
		}

		[TestCase(" .txt")]
		[TestCase(".txt")]
		[TestCase("console.txt")]
		public void Write_UnusualName_Writes(string name)
		{
			File.Delete(_path);
			_path = Path.Combine(_folder.Path, name);

			RobustFile.WriteAllText(_path, "old contents");
			RobustFile.WriteAllText(_path, "new");

			AssertOnlyTargetRemains("new");
		}

		[TestCase(false)]
		[TestCase(true)]
		[Platform(Exclude = Unix, Reason = "only Windows has device names")]
		public void Write_DeviceName_DoesWhatItDidBefore(bool inNetworkFolder)
		{
			string path = "NUL";
			if (inNetworkFolder)
			{
				string folder = ToNetworkPath(Path.GetDirectoryName(_path));
				path = Path.Combine(folder, path);
			}
			Exception expected = null;
			try
			{
				using (var stream = RobustFile.Create(path))
					stream.WriteByte(1);
			}
			catch (Exception e)
			{
				expected = e;
			}

			Assert.That(() => RobustFile.WriteAllText(path, "new"),
				expected == null ? (NUnit.Framework.Constraints.IResolveConstraint) Throws.Nothing
					: Throws.TypeOf(expected.GetType()));
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "only Windows has alternate streams")]
		public void Write_AlternateStream_WritesToItAlone()
		{
			string streamPath = _path + ":extra";
			try
			{
				File.WriteAllText(streamPath, "old");
			}
			catch (Exception e) when (e is NotSupportedException || e is ArgumentException)
			{
				Assert.Ignore("this version of .NET does not support alternate streams");
			}

			RobustFile.WriteAllText(streamPath, "new");
			RobustFile.WriteAllText(_path + ":another", "new");

			Assert.That(File.ReadAllText(streamPath), Is.EqualTo("new"));
			Assert.That(File.ReadAllText(_path + ":another"), Is.EqualTo("new"));
			AssertOnlyTargetRemains("old contents");
		}

		[Test]
		public void WriteAllLines_LinesFailPartWay_KeepsOldContents()
		{
			IEnumerable<string> Lines()
			{
				yield return "new";
				throw new InvalidOperationException("interrupted");
			}

			Assert.That(() => RobustFile.WriteAllLines(_path, Lines()), Throws.InvalidOperationException);

			AssertOnlyTargetRemains("old contents");
		}

		[Test]
		public void WriteAllText_ContentsCannotBeEncoded_KeepsOldContents()
		{
			var strictAscii = Encoding.GetEncoding("us-ascii", EncoderFallback.ExceptionFallback,
				DecoderFallback.ExceptionFallback);

			Assert.That(() => RobustFile.WriteAllText(_path, "wyjście", strictAscii),
				Throws.InstanceOf<EncoderFallbackException>());

			AssertOnlyTargetRemains("old contents");
		}

		[Test]
		public void Write_NullContents_ThrowsAndKeepsOldContents()
		{
			Assert.Throws<ArgumentNullException>(() => RobustFile.WriteAllBytes(_path, null));
			Assert.Throws<ArgumentNullException>(() => RobustFile.WriteAllLines(_path, null));
			AssertOnlyTargetRemains("old contents");
		}

		[TestCaseSource(nameof(WriteMethods))]
		public void Write_BadPath_ThrowsAsFileDoes(Action<string> write, string _)
		{
			Assert.Throws<ArgumentNullException>(() => write(null));
			Assert.Throws<ArgumentException>(() => write(""));
			Assert.Throws<UnauthorizedAccessException>(() => write(_folder.Path));
			Assert.Throws<DirectoryNotFoundException>(
				() => write(Path.Combine(_folder.Path, "missing", "file.txt")));
		}

		[Test]
		public void WriteAllLines_WritesSameBytesAsFileDoes()
		{
			var lines = new[] { "wyjście𐐷", "", "x" };
			File.WriteAllLines(_path, lines);
			var expected = File.ReadAllBytes(_path);

			RobustFile.WriteAllLines(_path, lines);

			Assert.That(File.ReadAllBytes(_path), Is.EqualTo(expected));
		}

		[TestCase(FileAttributes.ReadOnly)]
		[TestCase(FileAttributes.Hidden)]
		[TestCase(FileAttributes.System)]
		[Platform(Exclude = Unix, Reason = "Unix has no such attributes, and root may write anything")]
		public void Write_ReadOnlyOrHiddenFile_ThrowsAndKeepsOldContents(FileAttributes attribute)
		{
			File.SetAttributes(_path, attribute);

			Assert.Throws<UnauthorizedAccessException>(() => RobustFile.WriteAllText(_path, "new"));

			Assert.That(File.GetAttributes(_path) & attribute, Is.EqualTo(attribute));
			AssertOnlyTargetRemains("old contents");
		}

		[Test]
		public void Write_LockedFile_FailsAfterOneRoundOfRetries()
		{
			int failures;
			using (new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read))
				failures = CountIOExceptions(() =>
					Assert.That(() => RobustFile.WriteAllText(_path, "new"), Throws.InstanceOf<IOException>()));

			Assert.That(failures, Is.LessThan(2 * RetryUtility.kDefaultMaxRetryAttempts), "two rounds of retries");
			AssertOnlyTargetRemains("old contents");
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "creation time is not kept on Unix")]
		public void Write_FileExists_KeepsCreationTimeAndAttributes()
		{
			var created = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
			File.SetCreationTimeUtc(_path, created);
			File.SetAttributes(_path, FileAttributes.NotContentIndexed);

			RobustFile.WriteAllText(_path, "new");

			Assert.That(File.GetCreationTimeUtc(_path), Is.EqualTo(created));
			Assert.That(File.GetAttributes(_path) & FileAttributes.NotContentIndexed,
				Is.EqualTo(FileAttributes.NotContentIndexed));
		}

		[Test]
		public void Write_PathOver260Characters_ReplacesContents()
		{
			string folder = _folder.Path;
			try
			{
				while (folder.Length < 270)
					folder = Directory.CreateDirectory(Path.Combine(folder, new string('d', 50))).FullName;
				File.WriteAllText(Path.Combine(folder, "long.txt"), "old contents");
			}
			catch (Exception e) when (e is PathTooLongException || e is DirectoryNotFoundException)
			{
				Assert.Ignore("this version of .NET does not support long paths");
			}

			string path = Path.Combine(folder, "long.txt");
			string duringWrite = null;
			AtomicFileReplacement.Write(path, stream =>
			{
				stream.WriteByte((byte) 'n');
				duringWrite = File.ReadAllText(path);
			});

			Assert.That(duringWrite, Is.EqualTo("old contents"));
			Assert.That(File.ReadAllText(path), Is.EqualTo("n"));
			Assert.That(Directory.GetFiles(folder), Has.Length.EqualTo(1));
		}

		[Test]
		public void Write_NameTooLongForATemporaryFile_StillWrites()
		{
			File.Delete(_path);
			_path = Path.Combine(_folder.Path, new string('n', 225 - _folder.Path.Length));
			File.WriteAllText(_path, "old contents");

			RobustFile.WriteAllText(_path, "new");

			AssertOnlyTargetRemains("new");
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "access rules exist only on Windows")]
		public void Write_FileHasOwnAccessRules_KeepsThem()
		{
			AddGuestReadRule(_path);
			string before = GetAccessRules(_path);

			RobustFile.WriteAllText(_path, "new");

			Assert.That(GetAccessRules(_path), Is.EqualTo(before));
			AssertOnlyTargetRemains("new");
		}

		/// <summary>
		/// Writing in place needs permission neither to create files in the folder nor to delete the
		/// file, and replacing it needs both.
		/// </summary>
		[TestCase(FileSystemRights.CreateFiles, InheritanceFlags.None)]
		[TestCase(FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles,
			InheritanceFlags.ObjectInherit)]
		[Platform(Exclude = Unix, Reason = "access rules exist only on Windows")]
		public void Write_FolderRefusesWhatReplacingNeeds_StillWritesAndLeavesNothingElse(
			FileSystemRights refused, InheritanceFlags inheritance)
		{
			using (new DeniedAccess(_folder.Path, refused, inheritance))
			{
				// This looks at the rules and does not try the operation, which an administrator may be
				// allowed anyway.
				bool IsRefusedBy(FileSystemSecurity rules) =>
					rules.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
						.Any(r => r.AccessControlType == AccessControlType.Deny && (r.FileSystemRights & refused) != 0);
				Assert.That(IsRefusedBy(refused == FileSystemRights.CreateFiles
						? (FileSystemSecurity) new DirectoryInfo(_folder.Path).GetAccessControl()
						: new FileInfo(_path).GetAccessControl()),
					"the test needs a rule that refuses this");

				RobustFile.WriteAllText(_path, "new");

				AssertOnlyTargetRemains("new");
			}
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "access rules exist only on Windows")]
		public void Write_FileMissingInFolderThatRefusesDeletion_StillWrites()
		{
			File.Delete(_path);
			using (new DeniedAccess(_folder.Path,
				FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles,
				InheritanceFlags.ObjectInherit))
			{
				RobustFile.WriteAllText(_path, "new");

				AssertOnlyTargetRemains("new");
			}
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "only Windows treats these as one name")]
		public void Write_PathInOtherCase_KeepsNameOfFile()
		{
			RobustFile.WriteAllText(Path.Combine(_folder.Path, "TARGET.TXT"), "new");

			AssertOnlyTargetRemains("new");
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "only Windows has short names")]
		public void WriteOrReplace_ShortName_KeepsLongNameOfFile()
		{
			File.Delete(_path);
			_path = Path.Combine(_folder.Path, "a long name.txt");
			File.WriteAllText(_path, "old contents");
			string shortPath = Path.Combine(_folder.Path, "ALONGN~1.TXT");
			Assume.That(File.Exists(shortPath), "this drive does not make short names");

			RobustFile.WriteAllText(shortPath, "new");
			AssertOnlyTargetRemains("new");

			RobustFile.Replace(MakeReplacement(), shortPath, null);
			AssertOnlyTargetRemains("new");
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "only Windows compresses single files")]
		public void WriteAndReplace_CompressedFile_StaysCompressed()
		{
			RunCommand($"compact /c \"{_path}\"");
			bool IsCompressed(string path) => (File.GetAttributes(path) & FileAttributes.Compressed) != 0;
			Assume.That(IsCompressed(_path), "this drive cannot compress files");

			RobustFile.WriteAllText(_path, "new");
			Assert.That(IsCompressed(_path), "after WriteAllText");

			RobustFile.Replace(MakeReplacement(), _path, _path + ".bak");
			Assert.That(IsCompressed(_path), "after Replace");
			Assert.That(IsCompressed(_path + ".bak"), "the backup");
		}

		/// <summary>
		/// File.WriteAllLines can do this, so a log viewer that has the file open is no obstacle.
		/// </summary>
		[Test]
		public void WriteAllLines_AnotherReaderAllowsWriting_WritesSoon()
		{
			using (new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
			{
				int failures = CountIOExceptions(() => RobustFile.WriteAllLines(_path, new[] { "new" }));
				Assert.That(failures, Is.LessThan(RetryUtility.kDefaultMaxRetryAttempts), "a round of retries");
			}

			AssertOnlyTargetRemains("new" + Environment.NewLine);
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "Unix has no rules that a new file gets from its folder")]
		public void Write_PartWayThrough_OnlyReadersOfTheFileCanReadTheNewContents()
		{
			AddGuestReadRule(_path);
			string before = GetAccessRules(_path);
			string during = null;

			AtomicFileReplacement.Write(_path, stream =>
				during = GetAccessRules(Directory.GetFiles(_folder.Path).Single(path => path != _path)));

			Assert.That(during, Is.EqualTo(before));
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "this is about how Windows stores owners")]
		public void TryCopyAccessRules_FileOfAnotherOwner_RefusesSoThatItKeepsItsOwner()
		{
			string systemFile = Path.Combine(
				Environment.GetFolderPath(Environment.SpecialFolder.System), "kernel32.dll");

			Assert.That(WindowsFileReplacement.TryCopyAccessRules(systemFile, _path), Is.False);
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "this is about how Windows stores owners")]
		public void Write_FileOfAnotherOwner_KeepsItsOwner()
		{
			RunCommand($"icacls \"{_path}\" /setowner *S-1-5-32-546");
			string GetOwner() => new FileInfo(_path).GetAccessControl()
				.GetOwner(typeof(SecurityIdentifier)).Value;
			Assume.That(GetOwner(), Is.EqualTo("S-1-5-32-546"), "this user may not give files away");

			RobustFile.WriteAllText(_path, "new");

			Assert.That(GetOwner(), Is.EqualTo("S-1-5-32-546"));
			AssertOnlyTargetRemains("new");
		}

		/// <summary>
		/// The swap must not give up on renaming and copy, which is not safe from an interruption.
		/// </summary>
		[Test]
		[Platform(Exclude = Unix, Reason = "an open file can be replaced on Unix")]
		public void Write_AnotherProgramKeepsOpeningTheFile_NeverCopies()
		{
			var backups = new List<string>();
			bool done = false;
			var reader = new Thread(() =>
			{
				while (!Volatile.Read(ref done))
				{
					try
					{
						using (new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) { }
					}
					catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
					{
					}
					// A real virus scanner or indexer pauses between scans; a bare Thread.Yield() does
					// not give up the processor on an oversubscribed CI runner, so this loop could spin
					// fast enough to hold the file "in use" for longer than RobustFile's retry budget
					// (10 attempts, 200ms apart) and fail the write outright instead of exercising the
					// retry path this test means to cover.
					Thread.Sleep(1);
				}
			});
			using (var watcher = new FileSystemWatcher(_folder.Path, "*.bak"))
			{
				watcher.Created += (sender, args) => { lock (backups) backups.Add(args.Name); };
				watcher.EnableRaisingEvents = true;
				reader.Start();
				try
				{
					for (int i = 0; i < 100; i++)
						RobustFile.WriteAllText(_path, "new");
				}
				finally
				{
					Volatile.Write(ref done, true);
					reader.Join();
				}
			}

			lock (backups)
				Assert.That(backups, Is.Empty);
			AssertOnlyTargetRemains("new");
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "access rules exist only on Windows")]
		public void WriteAllLines_FileMayNotBeRead_Writes()
		{
			using (new DeniedAccess(_path, FileSystemRights.ReadData))
				RobustFile.WriteAllLines(_path, new[] { "new" });

			AssertOnlyTargetRemains("new" + Environment.NewLine);
		}

#if NETFRAMEWORK
		/// <summary>
		/// A Windows program has no use for Mono.Unix, so it may be installed without it.
		/// </summary>
		[Test]
		[Platform(Exclude = Unix, Reason = "Mono.Unix is needed on Unix")]
		public void WriteAndReplace_MonoUnixIsNotInstalled_Work()
		{
			string assembly = Path.Combine(_folder.Path, "SIL.Core.dll");
			File.Copy(typeof(RobustFile).Assembly.Location, assembly);
			string source = MakeReplacement();
			string created = Path.Combine(_folder.Path, "created.txt");

			RunCommand("powershell -NoProfile -Command \"" +
				$"Add-Type -Path '{assembly}'; " +
				$"[SIL.IO.RobustFile]::WriteAllText('{created}', 'new'); " +
				$"[SIL.IO.RobustFile]::WriteAllText('{_path}', 'written'); " +
				$"[SIL.IO.RobustFile]::Replace('{source}', '{_path}', '{_path}.bak')\"");

			Assert.That(File.Exists(created), "the first write failed");
			Assert.That(File.ReadAllText(_path + ".bak"), Is.EqualTo("written"));
			Assert.That(File.ReadAllText(_path), Is.EqualTo("new"));
		}

		/// <summary>
		/// .NET Framework gives a program built for an old version the old limit of 260 characters.
		/// </summary>
		[Test]
		[Platform(Exclude = Unix, Reason = "only Windows has this limit")]
		public void Write_OldPathRulesAndLongCurrentDirectory_Writes()
		{
			string previousDirectory = Directory.GetCurrentDirectory();
			string longDirectory = Path.Combine(_folder.Path, new string('d', 200 - _folder.Path.Length));
			Directory.CreateDirectory(longDirectory);
			AppDomain domain = AppDomain.CreateDomain("old path rules", null, new AppDomainSetup
			{
				ApplicationBase = AppDomain.CurrentDomain.BaseDirectory,
				TargetFrameworkName = ".NETFramework,Version=v4.5"
			});
			try
			{
				Directory.SetCurrentDirectory(longDirectory);
				domain.SetData("path", Path.Combine(_folder.Path, new string('n', 80)));
				domain.DoCallBack(WriteWithOldPathRules);
			}
			finally
			{
				Directory.SetCurrentDirectory(previousDirectory);
				AppDomain.Unload(domain);
			}
		}

		private static void WriteWithOldPathRules()
		{
			Assert.That(() => Path.GetFullPath(new string('n', 80)), Throws.TypeOf<PathTooLongException>(),
				"the old rules are not in force");
			var path = (string) AppDomain.CurrentDomain.GetData("path");

			RobustFile.WriteAllText(path, "new");
			RobustFile.WriteAllText(path, "newer");

			Assert.That(File.ReadAllText(path), Is.EqualTo("newer"));
		}
#endif

		[Test]
		[Platform(Exclude = Unix, Reason = "the calls work on Unix if Mono.Unix is installed")]
		public void UnixFileReplacementIsAvailable_CallsDoNotWork_IsFalse()
		{
			Assert.That(UnixFileReplacement.IsAvailable, Is.False);
		}

		[Test]
		public void Write_FileDeletedMeanwhileByAnotherProgram_StillWrites()
		{
			AtomicFileReplacement.Write(_path, stream =>
			{
				stream.WriteByte((byte) 'n');
				File.Delete(_path);
			});

			AssertOnlyTargetRemains("n");
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "only Windows encrypts single files")]
		public void Write_EncryptedFile_StaysEncrypted()
		{
			try
			{
				File.Encrypt(_path);
			}
			catch (Exception e) when (e is IOException || e is UnauthorizedAccessException
				|| e is NotSupportedException)
			{
				Assert.Ignore("this computer cannot encrypt files: " + e.Message);
			}

			RobustFile.WriteAllText(_path, "new");

			Assert.That(File.GetAttributes(_path) & FileAttributes.Encrypted,
				Is.EqualTo(FileAttributes.Encrypted));
			AssertOnlyTargetRemains("new");
		}

		/// <summary>
		/// A virus scanner or a sync program can open the file just before it is replaced. Copying over
		/// the file once it is free again would empty it first, so it has to be a rename that waits.
		/// </summary>
		[TestCase(FileShare.Read)]
		[TestCase(FileShare.ReadWrite | FileShare.Delete)]
		[Platform(Exclude = Unix, Reason = "an open file can be replaced on Unix")]
		public void Write_FileOpenedBrieflyByAnotherProgram_IsStillReplacedInOneStep(FileShare share)
		{
			FileStream other = null;
			Task closing = null;
			using (var backups = new FileSystemWatcher(_folder.Path, "*.bak"))
			{
				bool copied = false;
				backups.Created += (sender, args) => copied = true;
				backups.EnableRaisingEvents = true;

				AtomicFileReplacement.Write(_path, stream =>
				{
					stream.WriteByte((byte) 'n');
					other = new FileStream(_path, FileMode.Open, FileAccess.Read, share);
					closing = Task.Delay(500).ContinueWith(_ => other.Dispose());
				});
				closing.Wait();
				Thread.Sleep(100); // for any event still on its way

				Assert.That(copied, Is.False, "the file was copied over, not replaced");
			}
			AssertOnlyTargetRemains("n");
		}

		[Test]
		[Platform(Include = Unix, Reason = "permission bits exist only on Unix")]
		public void Write_FileHasOwnPermissionBits_KeepsThem()
		{
			const uint mode = 0x1B0; // 0660: rw-rw----, which no usual umask gives
			Assert.That(UnixFilePermissions.TrySetMode(_path, mode), Is.True);

			RobustFile.WriteAllText(_path, "new");

			Assert.That(UnixFilePermissions.TryGetMode(_path, out uint result), Is.True);
			Assert.That(result, Is.EqualTo(mode));
			AssertOnlyTargetRemains("new");
		}

		[Test]
		[Platform(Include = "Linux", Reason = "this way of storing access control lists is Linux's")]
		public void Write_FileHasAccessControlList_KeepsIt()
		{
			// Version 2, then a tag, permissions and ID for each entry: the owner, user 12345, the
			// group, the mask and others.
			var list = new byte[] { 2, 0, 0, 0,
				1, 0, 6, 0, 255, 255, 255, 255,
				2, 0, 4, 0, 57, 48, 0, 0,
				4, 0, 4, 0, 255, 255, 255, 255,
				16, 0, 4, 0, 255, 255, 255, 255,
				32, 0, 0, 0, 255, 255, 255, 255 };
			AssertWriteKeepsAttribute("system.posix_acl_access", list);
		}

		[Test]
		[Platform(Include = "Linux", Reason = "only Linux names attributes this way")]
		public void Write_FileHasUserAttribute_KeepsIt()
		{
			AssertWriteKeepsAttribute("user.xdg.tags", Encoding.UTF8.GetBytes("Reviewed"));
		}

		private void AssertWriteKeepsAttribute(string name, byte[] value)
		{
			Assume.That(Syscall.setxattr(_path, name, value), Is.EqualTo(0),
				$"this file system does not support {name}");

			RobustFile.WriteAllText(_path, "new");

			var result = new byte[value.Length];
			Assert.That(Syscall.getxattr(_path, name, result), Is.EqualTo(value.Length));
			Assert.That(result, Is.EqualTo(value));
			AssertOnlyTargetRemains("new");
		}

		[Test]
		public void Write_SymbolicLink_WritesToItsTarget()
		{
			string link = Path.Combine(_folder.Path, "link.txt");
			MakeSymbolicLink(link);

			RobustFile.WriteAllText(link, "new");

			Assert.That(File.GetAttributes(link) & FileAttributes.ReparsePoint,
				Is.EqualTo(FileAttributes.ReparsePoint));
			File.Delete(link);
			AssertOnlyTargetRemains("new");
		}

		[Test]
		public void Write_SymbolicLinkToMissingFile_CreatesItsTarget()
		{
			File.Delete(_path);
			string link = Path.Combine(_folder.Path, "link.txt");
			MakeSymbolicLink(link);

			RobustFile.WriteAllText(link, "new");

			File.Delete(link);
			AssertOnlyTargetRemains("new");
		}

		/// <summary>
		/// File.Replace puts a new file in place of the previous backup, and so must this.
		/// </summary>
		[Test]
		public void Replace_PreviousBackupHasAnotherName_LeavesThatFileAlone()
		{
			string other = Path.Combine(_folder.Path, "other.txt");
			MakeHardLink(other);
			string backup = _path + ".bak";
			File.Move(_path, backup);
			File.WriteAllText(_path, "newer contents");

			RobustFile.Replace(MakeReplacement(), _path, backup);

			Assert.That(File.ReadAllText(_path), Is.EqualTo("new"));
			Assert.That(File.ReadAllText(backup), Is.EqualTo("newer contents"));
			Assert.That(File.ReadAllText(other), Is.EqualTo("old contents"));
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "access rules exist only on Windows")]
		public void DeleteIfPresent_SecondNameMayNotBeDeleted_FileKeepsItsAccessRules()
		{
			string other = Path.Combine(_folder.Path, "other.txt");
			MakeHardLink(other);
			using (new DeniedAccess(_folder.Path,
				FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles,
				InheritanceFlags.ObjectInherit))
			{
				string before = GetAccessRules(_path);

				AtomicFileReplacement.DeleteIfPresent(other);

				Assert.That(GetAccessRules(_path), Is.EqualTo(before));
			}
		}

		[TestCase("")]
		[TestCase(" ")]
		[Platform(Exclude = Unix, Reason = "this is about the Windows code")]
		public void Replace_BackupNameIsBlank_ThrowsAsFileDoesAndChangesNothing(string backup)
		{
			string source = MakeReplacement();
			Exception expected = Assert.Catch(() => File.Replace(source, _path, backup));

			Assert.That(() => RobustFile.Replace(source, _path, backup), Throws.TypeOf(expected.GetType()));

			AssertBothFilesUnchanged(source);
		}

		/// <summary>
		/// A copy would take long for a large file, and room on the disk.
		/// </summary>
		[Test]
		[Platform(Exclude = Unix, Reason = "fsutil is a Windows program")]
		public void Replace_WithBackup_BackupIsTheOldFileAndNotACopy()
		{
			string backup = _path + ".bak";
			string before = RunCommand($"fsutil file queryFileID \"{_path}\"");
			File.WriteAllText(backup, "a much older backup");

			RobustFile.Replace(MakeReplacement(), _path, backup);

			Assert.That(before, Does.Contain("0x"), "fsutil did not work");
			Assert.That(RunCommand($"fsutil file queryFileID \"{backup}\""), Is.EqualTo(before));
			Assert.That(File.ReadAllText(backup), Is.EqualTo("old contents"));
			// With a second name left over, the next save could not be protected.
			Assert.That(WindowsFileReplacement.CanBeReplaced(_path));
			Assert.That(WindowsFileReplacement.CanBeReplaced(backup));
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "only Windows has short names")]
		public void Replace_BackupIsReplacementUnderItsShortName_KeepsNewContents()
		{
			string source = Path.Combine(_folder.Path, "a long name for a source.txt");
			File.WriteAllText(source, "new");
			string shortSource = RunCommand($"for %I in (\"{source}\") do @echo %~sI");
			Assume.That(Path.GetFileName(shortSource), Is.Not.EqualTo(Path.GetFileName(source)),
				"this drive has no short names");

			try
			{
				RobustFile.Replace(source, _path, shortSource);
			}
			catch (IOException)
			{
				// File.Replace may refuse this, and then nothing may change.
				AssertBothFilesUnchanged(source);
				return;
			}

			Assert.That(File.ReadAllText(_path), Is.EqualTo("new"));
		}

		[Test]
		public void Write_FileWithTwoNames_WritesToBoth()
		{
			string other = Path.Combine(_folder.Path, "other.txt");
			MakeHardLink(other);

			RobustFile.WriteAllText(_path, "new");

			Assert.That(File.ReadAllText(other), Is.EqualTo("new"));
		}

		private string MakeReplacement()
		{
			string source = Path.Combine(_folder.Path, "source.txt");
			File.WriteAllText(source, "new");
			return source;
		}

		[TestCase(false)]
		[TestCase(true)]
		public void Replace_FileExists_ReplacesItAndKeepsBackupIfAsked(bool wantBackup)
		{
			string source = MakeReplacement();
			string backup = wantBackup ? Path.Combine(_folder.Path, "target.bak") : null;
			if (wantBackup)
				File.WriteAllText(backup, "a longer and much older backup");

			RobustFile.Replace(source, _path, backup);

			Assert.That(File.ReadAllText(_path), Is.EqualTo("new"));
			Assert.That(File.Exists(source), Is.False);
			if (wantBackup)
				Assert.That(File.ReadAllText(backup), Is.EqualTo("old contents"));
			Assert.That(Directory.GetFiles(_folder.Path), Has.Length.EqualTo(wantBackup ? 2 : 1));
		}

		/// <summary>
		/// File.Replace renames the destination away first, and a process killed then leaves no file.
		/// </summary>
		[TestCase(false)]
		[TestCase(true)]
		[Platform(Exclude = Unix, Reason = "File.Replace does this only on Windows")]
		public void Replace_FileExists_NeverRenamesItAway(bool wantBackup)
		{
			string source = MakeReplacement();
			using (var renames = new FileSystemWatcher(_folder.Path))
			using (var replaced = new ManualResetEventSlim())
			{
				bool renamedAway = false;
				renames.Renamed += (sender, args) =>
				{
					if (args.OldName == "target.txt")
						renamedAway = true;
					if (args.Name == "target.txt")
						replaced.Set();
				};
				renames.EnableRaisingEvents = true;

				RobustFile.Replace(source, _path, wantBackup ? _path + ".bak" : null);

				Assert.That(replaced.Wait(5000), "no rename was seen");
				Assert.That(renamedAway, Is.False);
			}
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "access rules and creation time are Windows's")]
		public void Replace_FileHasOwnAccessRules_FileAndBackupKeepThem()
		{
			AddGuestReadRule(_path);
			string before = GetAccessRules(_path);
			var created = new DateTime(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
			File.SetCreationTimeUtc(_path, created);
			string backup = _path + ".bak";

			RobustFile.Replace(MakeReplacement(), _path, backup);

			Assert.That(GetAccessRules(_path), Is.EqualTo(before));
			Assert.That(GetAccessRules(backup), Is.EqualTo(before));
			Assert.That(File.GetCreationTimeUtc(_path), Is.EqualTo(created));
			Assert.That(File.GetCreationTimeUtc(backup), Is.EqualTo(created));
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "access rules exist only on Windows")]
		public void WriteAndReplace_FileOnNetworkDrive_KeepsAccessRules()
		{
			string target = ToNetworkPath(_path);
			AddGuestReadRule(_path);
			string before = GetAccessRules(_path);

			RobustFile.WriteAllText(target, "written");

			Assert.That(File.ReadAllText(_path), Is.EqualTo("written"));
			Assert.That(GetAccessRules(_path), Is.EqualTo(before));

			RobustFile.Replace(ToNetworkPath(MakeReplacement()), target, target + ".bak");

			Assert.That(File.ReadAllText(_path), Is.EqualTo("new"));
			Assert.That(GetAccessRules(_path), Is.EqualTo(before));
			Assert.That(File.ReadAllText(_path + ".bak"), Is.EqualTo("written"));
			Assert.That(GetAccessRules(_path + ".bak"), Is.EqualTo(before));
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "an open file can be replaced on Unix")]
		public void Replace_FileBrieflyInUse_RetriesUntilItIsFree()
		{
			string source = MakeReplacement();
			var other = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read);
			var closing = Task.Delay(700).ContinueWith(_ => other.Dispose());

			RobustFile.Replace(source, _path, null);

			closing.Wait();
			AssertOnlyTargetRemains("new");
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "an open file can be replaced on Unix")]
		public void Replace_FileStaysInUse_FailsAfterOneRoundOfRetriesAndKeepsBothFiles()
		{
			string source = MakeReplacement();
			var timer = new Stopwatch();
			using (new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read))
			{
				timer.Start();
				Assert.That(() => RobustFile.Replace(source, _path, null), Throws.InstanceOf<IOException>());
				timer.Stop();
			}

			// One round is 9 waits of 200 ms.
			Assert.That(timer.Elapsed, Is.InRange(TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(3.5)));
			AssertBothFilesUnchanged(source);
		}

		/// <summary>
		/// File.Replace can do this and a rename cannot, so it has to go on working.
		/// </summary>
		[Test]
		[Platform(Exclude = Unix, Reason = "an open file can be replaced on Unix")]
		public void Replace_FileOpenForSharedDeletion_ReplacesItAtOnce()
		{
			string source = MakeReplacement();
			using (new FileStream(_path, FileMode.Open, FileAccess.Read,
				FileShare.ReadWrite | FileShare.Delete))
			{
				RobustFile.Replace(source, _path, null);
				Assert.That(File.ReadAllText(_path), Is.EqualTo("new"));
			}
		}

		[Test]
		public void Replace_FileOrReplacementMissing_ThrowsFileNotFound()
		{
			string source = MakeReplacement();
			string missing = Path.Combine(_folder.Path, "missing.txt");

			Assert.Throws<FileNotFoundException>(() => RobustFile.Replace(source, missing, null));
			Assert.Throws<FileNotFoundException>(() => RobustFile.Replace(missing, _path, null));

			AssertBothFilesUnchanged(source);
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "File.Replace refuses this only on Windows")]
		public void Replace_OneFileGivenTwice_ThrowsAndKeepsBothFiles()
		{
			string source = MakeReplacement();

			Assert.That(() => RobustFile.Replace(source, _path, source), Throws.InstanceOf<IOException>());
			Assert.That(() => RobustFile.Replace(source, _path, _path), Throws.InstanceOf<IOException>());
			Assert.That(() => RobustFile.Replace(source, source, null), Throws.InstanceOf<IOException>());

			AssertBothFilesUnchanged(source);
		}

		/// <summary>
		/// Some network drives refuse to replace a file that they let this user write to (BL-4436).
		/// </summary>
		[Test]
		[Platform(Exclude = Unix, Reason = "access rules exist only on Windows")]
		public void Replace_FileMayBeWrittenButNotReplaced_CopiesOverItAndKeepsBackup()
		{
			string source = MakeReplacement();
			string backup = _path + ".bak";
			using (new DeniedAccess(_folder.Path, FileSystemRights.DeleteSubdirectoriesAndFiles))
			using (new DeniedAccess(_path, FileSystemRights.Delete))
			{
				RobustFile.Replace(source, _path, backup);

				Assert.That(File.ReadAllText(_path), Is.EqualTo("new"));
				Assert.That(File.ReadAllText(backup), Is.EqualTo("old contents"));
				Assert.That(File.Exists(source), Is.False);
			}
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "an open file can be replaced on Unix")]
		public void Replace_FileStaysInUse_KeepsThePreviousBackup()
		{
			string source = MakeReplacement();
			string backup = _path + ".bak";
			File.WriteAllText(backup, "previous backup");

			using (new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read))
				Assert.That(() => RobustFile.Replace(source, _path, backup), Throws.InstanceOf<IOException>());

			Assert.That(File.ReadAllText(backup), Is.EqualTo("previous backup"));
		}

		[TestCase(FileShare.None)]
		[TestCase(FileShare.Read)]
		[TestCase(FileShare.ReadWrite)]
		[Platform(Exclude = Unix, Reason = "an open file can be moved on Unix")]
		public void Replace_ReplacementStaysInUse_KeepsThePreviousBackup(FileShare share)
		{
			string source = MakeReplacement();
			string backup = _path + ".bak";
			File.WriteAllText(backup, "previous backup");

			using (new FileStream(source, FileMode.Open, FileAccess.Read, share))
				Assert.That(() => RobustFile.Replace(source, _path, backup), Throws.InstanceOf<IOException>());

			Assert.That(File.ReadAllText(backup), Is.EqualTo("previous backup"));
			Assert.That(File.ReadAllText(_path), Is.EqualTo("old contents"));
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "only Windows has alternate streams")]
		public void Replace_FileHasAlternateStream_KeepsIt()
		{
			string source = MakeReplacement();
			// .NET Framework cannot name a stream, but the command prompt can.
			RunCommand($"echo extra>\"{_path}:stream\"");
			Assume.That(RunCommand($"more < \"{_path}:stream\""), Is.EqualTo("extra"),
				"this file system has no alternate streams");

			RobustFile.Replace(source, _path, null);

			Assert.That(RunCommand($"more < \"{_path}:stream\""), Is.EqualTo("extra"));
			AssertOnlyTargetRemains("new");
		}

		/// <summary>
		/// The way that this class replaces a read-only file needs to be able to delete the backup.
		/// </summary>
		[Test]
		[Platform(Exclude = Unix, Reason = "a read-only file can be replaced on Unix")]
		public void TempFileForSafeWriting_FileIsReadOnly_StillReplacesIt()
		{
			File.SetAttributes(_path, FileAttributes.ReadOnly);
			var writer = new TempFileForSafeWriting(_path);
			File.WriteAllText(writer.TempFilePath, "new");
			try
			{
				writer.WriteWasSuccessful();

				Assert.That(File.ReadAllText(_path), Is.EqualTo("new"));
			}
			finally
			{
				foreach (string file in Directory.GetFiles(_folder.Path))
					File.SetAttributes(file, FileAttributes.Normal);
			}
		}

		[Test]
		public void MoveOver_FileExists_ReplacesItAndKeepsOwnAttributes()
		{
			string source = MakeReplacement();
			if (Platform.IsWindows)
				File.SetAttributes(source, FileAttributes.Hidden);
			File.SetLastWriteTimeUtc(source, new DateTime(2001, 2, 3, 0, 0, 0, DateTimeKind.Utc));

			RobustFile.Move(source, _path, overWrite: true);

			AssertOnlyTargetRemains("new");
			Assert.That(File.GetLastWriteTimeUtc(_path).Year, Is.EqualTo(2001));
			if (Platform.IsWindows)
				Assert.That(File.GetAttributes(_path) & FileAttributes.Hidden, Is.EqualTo(FileAttributes.Hidden));
		}

		[Test]
		public void MoveOver_NoFileThere_MovesIt()
		{
			string source = MakeReplacement();
			File.Delete(_path);

			RobustFile.Move(source, _path, overWrite: true);

			AssertOnlyTargetRemains("new");
		}

		[Test]
		public void Move_FileExistsAndNoOverwrite_ThrowsAndKeepsBoth()
		{
			string source = MakeReplacement();

			Assert.That(() => RobustFile.Move(source, _path, overWrite: false), Throws.InstanceOf<IOException>());

			AssertBothFilesUnchanged(source);
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "this is about the Windows code")]
		public void MoveOver_FileExists_NeverDeletesIt()
		{
			string source = MakeReplacement();
			using (var stop = new CancellationTokenSource())
			using (var started = new ManualResetEventSlim())
			{
				Task<bool> sawNothing = Task.Run(() =>
				{
					bool missing = false;
					while (!stop.IsCancellationRequested)
					{
						missing |= !File.Exists(_path);
						started.Set();
					}
					return missing;
				});
				started.Wait();

				try
				{
					for (int i = 0; i < 200; i++)
					{
						File.WriteAllText(source, "new");
						RobustFile.Move(source, _path, overWrite: true);
					}
				}
				finally
				{
					stop.Cancel();
				}
				Assert.That(sawNothing.Result, Is.False);
			}
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "access rules and creation time are Windows's")]
		public void MoveOver_FileHasOwnAccessRules_MovedFileKeepsItsOwnAndTakesCreationTime()
		{
			string source = MakeReplacement();
			AddGuestReadRule(source);
			string sourceRules = GetAccessRules(source);
			var created = new DateTime(2001, 2, 3, 4, 5, 6, DateTimeKind.Utc);
			File.SetCreationTimeUtc(_path, created);
			Assume.That(GetAccessRules(_path), Is.Not.EqualTo(sourceRules));

			RobustFile.Move(source, _path, overWrite: true);

			Assert.That(GetAccessRules(_path), Is.EqualTo(sourceRules));
			Assert.That(File.GetCreationTimeUtc(_path), Is.EqualTo(created));
		}

		[Test]
		public void MoveOver_SourceMissing_ThrowsAndKeepsTheOther()
		{
			Assert.That(() => RobustFile.Move(_path + ".missing", _path, overWrite: true),
				Throws.TypeOf<FileNotFoundException>());

			AssertOnlyTargetRemains("old contents");
		}

		[TestCase("")]
		[TestCase(".")]
		public void MoveOver_OneFileGivenTwice_KeepsIt(string folder)
		{
			RobustFile.Move(_path, Path.Combine(_folder.Path, folder, "target.txt"), overWrite: true);

			AssertOnlyTargetRemains("old contents");
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "only Windows has drive letters")]
		public void MoveOver_OneFileByDriveAndNetworkPath_KeepsIt()
		{
			RobustFile.Move(_path, ToNetworkPath(_path), overWrite: true);

			AssertOnlyTargetRemains("old contents");
		}

		[TestCase(false)]
		[TestCase(true)]
		[Platform(Include = Unix, Reason = "Windows users may not create symbolic links")]
		public void MoveOver_OneFileThroughLinkedFolder_KeepsIt(bool hasOtherName)
		{
			using (var links = new TemporaryFolder("linksToFolder"))
			{
				string linkedFolder = Path.Combine(links.Path, "folder");
				Assert.That(Syscall.symlink(_folder.Path, linkedFolder), Is.EqualTo(0));
				if (hasOtherName)
					MakeHardLink(Path.Combine(links.Path, "other.txt"));

				RobustFile.Move(_path, Path.Combine(linkedFolder, "target.txt"), overWrite: true);

				AssertOnlyTargetRemains("old contents");
			}
		}

		[Test]
		[Platform(Include = Unix, Reason = "Windows users may not create symbolic links")]
		public void MoveOver_ParentOfLinkedFolder_ReplacesTheFileThatDotNetMeans()
		{
			// For .NET, this is the target. For the system, it is the source itself.
			string elsewhere = Path.Combine(_folder.Path, "elsewhere");
			Directory.CreateDirectory(Path.Combine(elsewhere, "folder"));
			string source = Path.Combine(elsewhere, "target.txt");
			File.WriteAllText(source, "new");
			Assert.That(Syscall.symlink(Path.Combine(elsewhere, "folder"), Path.Combine(_folder.Path, "link")),
				Is.EqualTo(0));

			RobustFile.Move(source, Path.Combine(_folder.Path, "link", "..", "target.txt"), overWrite: true);

			AssertOnlyTargetRemains("new");
			Assert.That(File.Exists(source), Is.False);
		}

		[Test]
		[Platform(Include = Unix, Reason = "Windows opens the file in only one way")]
		public void FlushToDisk_FileMayOnlyBeWritten_FlushesIt()
		{
			Assert.That(Syscall.chmod(_path, FilePermissions.S_IWUSR), Is.EqualTo(0));

			Assert.That(() => AtomicFileReplacement.FlushToDisk(_path), Throws.Nothing);
		}

		[Test]
		[Timeout(20000)]
		[Platform(Include = Unix, Reason = "Windows has no pipes with a path in a folder")]
		public void MoveOver_SourceIsPipe_DoesNotWaitForAReader()
		{
			string pipe = _path + ".pipe";
			Assert.That(Syscall.mkfifo(pipe, FilePermissions.S_IRUSR | FilePermissions.S_IWUSR), Is.EqualTo(0));

			RobustFile.Move(pipe, _path, overWrite: true);

			Assert.That(File.Exists(pipe), Is.False);
			Assert.That(Syscall.stat(_path, out Stat status), Is.EqualTo(0));
			Assert.That(status.st_mode & FilePermissions.S_IFMT, Is.EqualTo(FilePermissions.S_IFIFO));
		}

		[Test]
		public void MoveOver_FilesAreHardLinksOfOne_LeavesTheNewName()
		{
			string source = _path + ".new";
			MakeHardLink(source);

			RobustFile.Move(source, _path, overWrite: true);

			AssertOnlyTargetRemains("old contents");
		}

		[Test]
		public void MoveOver_FileHasAnotherName_LeavesThatAlone()
		{
			string source = MakeReplacement();
			string otherName = _path + ".link";
			MakeHardLink(otherName);

			RobustFile.Move(source, _path, overWrite: true);

			Assert.That(File.ReadAllText(_path), Is.EqualTo("new"));
			Assert.That(File.ReadAllText(otherName), Is.EqualTo("old contents"));
		}

		[Test]
		public void MoveOver_FileIsSymbolicLink_ReplacesTheLink()
		{
			string source = MakeReplacement();
			string link = Path.Combine(_folder.Path, "link.txt");
			MakeSymbolicLink(link);

			RobustFile.Move(source, link, overWrite: true);

			Assert.That(File.ReadAllText(link), Is.EqualTo("new"));
			Assert.That(File.ReadAllText(_path), Is.EqualTo("old contents"));
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "creation time is not kept on Unix")]
		public void MoveOver_SourceIsSymbolicLink_LeavesItsTargetAlone()
		{
			string replaced = MakeReplacement();
			string link = Path.Combine(_folder.Path, "link.txt");
			MakeSymbolicLink(link);
			File.SetCreationTimeUtc(replaced, new DateTime(2001, 2, 3, 0, 0, 0, DateTimeKind.Utc));
			DateTime created = File.GetCreationTimeUtc(_path);

			RobustFile.Move(link, replaced, overWrite: true);

			Assert.That(File.ReadAllText(replaced), Is.EqualTo("old contents"));
			Assert.That(File.GetCreationTimeUtc(_path), Is.EqualTo(created));
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "only Windows takes a network path for another drive")]
		public void MoveOver_FileIsOnAnotherDrive_ReplacesIt()
		{
			string source = MakeReplacement();

			RobustFile.Move(source, ToNetworkPath(_path), overWrite: true);

			AssertOnlyTargetRemains("new");
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "an open file can be replaced on Unix")]
		public void MoveOver_FileBrieflyInUse_RetriesUntilItIsFree()
		{
			string source = MakeReplacement();
			var reader = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read);
			Task closing = Task.Delay(500).ContinueWith(_ => reader.Dispose());

			RobustFile.Move(source, _path, overWrite: true);

			closing.Wait();
			AssertOnlyTargetRemains("new");
		}

		[TestCase(true)]
		[TestCase(false)]
		[Platform(Exclude = Unix, Reason = "an open file can be moved on Unix")]
		public void MoveOver_AFileStaysInUse_FailsAfterOneRoundOfRetriesAndKeepsBoth(bool sourceInUse)
		{
			string source = MakeReplacement();
			var time = Stopwatch.StartNew();
			using (new FileStream(sourceInUse ? source : _path, FileMode.Open, FileAccess.Read, FileShare.Read))
				Assert.That(() => RobustFile.Move(source, _path, overWrite: true), Throws.InstanceOf<IOException>());

			Assert.That(time.ElapsedMilliseconds, Is.InRange(1500, 3600));
			AssertBothFilesUnchanged(source);
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "an open file can be replaced on Unix")]
		public void MoveOver_FileOpenForSharedDeletion_ReplacesItAtOnce()
		{
			string source = MakeReplacement();
			using (new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
			{
				int failures = CountIOExceptions(() => RobustFile.Move(source, _path, overWrite: true));
				Assert.That(failures, Is.LessThan(RetryUtility.kDefaultMaxRetryAttempts), "a round of retries");
			}

			AssertOnlyTargetRemains("new");
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "an open file can be replaced on Unix")]
		public void MoveOver_NetworkFileBrieflyOpenForSharedDeletion_WaitsUntilItIsGone()
		{
			string source = ToNetworkPath(MakeReplacement());
			string target = ToNetworkPath(_path);
			// Deleting it succeeds, but the name stays taken until it is closed.
			var reader = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			Task closing = Task.Delay(500).ContinueWith(_ => reader.Dispose());

			RobustFile.Move(source, target, overWrite: true);

			closing.Wait();
			AssertOnlyTargetRemains("new");
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "a read-only file can be replaced on Unix")]
		public void MoveOver_FileIsReadOnly_ThrowsAndKeepsBoth()
		{
			string source = MakeReplacement();
			File.SetAttributes(_path, FileAttributes.ReadOnly);

			Assert.That(() => RobustFile.Move(source, _path, overWrite: true),
				Throws.TypeOf<UnauthorizedAccessException>());

			AssertBothFilesUnchanged(source);
		}

		[Test]
		[Platform(Exclude = Unix, Reason = "access rules exist only on Windows")]
		public void MoveOver_SourceMayNotBeMoved_ThrowsAndKeepsBoth()
		{
			string source = MakeReplacement();
			using (new DeniedAccess(source, FileSystemRights.Delete))
			using (new DeniedAccess(_folder.Path, FileSystemRights.DeleteSubdirectoriesAndFiles))
			{
				try
				{
					File.Move(source, source + ".moved");
					File.Move(source + ".moved", source);
					Assert.Ignore("this user has a privilege to move any file");
				}
				catch (UnauthorizedAccessException)
				{
				}
				Assert.That(() => RobustFile.Move(source, _path, overWrite: true),
					Throws.TypeOf<UnauthorizedAccessException>());
			}

			AssertBothFilesUnchanged(source);
		}
	}
}
