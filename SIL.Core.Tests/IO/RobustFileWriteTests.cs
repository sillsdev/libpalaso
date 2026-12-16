// Copyright (c) 2026 SIL Global
// This software is licensed under the MIT License (http://opensource.org/licenses/MIT)

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Mono.Unix.Native;
using NUnit.Framework;
using SIL.IO;
using SIL.PlatformUtilities;
using SIL.TestUtilities;

namespace SIL.Tests.IO
{
	/// <summary>
	/// Tests what the RobustFile.WriteAll methods do to a file that already exists, and to the folder
	/// that it is in.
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

		private void MakeLink(string option, string link)
		{
			using (var mklink = Process.Start(new ProcessStartInfo("cmd.exe",
				$"/c mklink {option} \"{link}\" \"{_path}\"") { UseShellExecute = false, CreateNoWindow = true }))
				mklink.WaitForExit();
		}

		private void AssertOnlyTargetRemains(string expectedContents)
		{
			Assert.That(File.ReadAllText(_path), Is.EqualTo(expectedContents));
			Assert.That(Directory.GetFiles(_folder.Path), Is.EqualTo(new[] { _path }));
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
			var timer = new Stopwatch();
			using (new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read))
			{
				timer.Start();
				Assert.That(() => RobustFile.WriteAllText(_path, "new"), Throws.InstanceOf<IOException>());
				timer.Stop();
			}

			// One round is 9 waits of 200 ms.
			Assert.That(timer.Elapsed, Is.LessThan(TimeSpan.FromSeconds(3.5)));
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
			var info = new FileInfo(_path);
			var security = info.GetAccessControl();
			security.AddAccessRule(new FileSystemAccessRule(
				new SecurityIdentifier(WellKnownSidType.BuiltinGuestsSid, null),
				FileSystemRights.Read, AccessControlType.Allow));
			info.SetAccessControl(security);
			string Rules() => new FileInfo(_path).GetAccessControl()
				.GetSecurityDescriptorSddlForm(AccessControlSections.Access);
			string before = Rules();

			RobustFile.WriteAllText(_path, "new");

			Assert.That(Rules(), Is.EqualTo(before));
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
			var folder = new DirectoryInfo(_folder.Path);
			var security = folder.GetAccessControl();
			var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User, refused, inheritance,
				PropagationFlags.None, AccessControlType.Deny);
			security.AddAccessRule(rule);
			folder.SetAccessControl(security);
			try
			{
				// This looks at the rules and does not try the operation, which an administrator may be
				// allowed anyway.
				bool IsRefusedBy(FileSystemSecurity rules) =>
					rules.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
						.Any(r => r.AccessControlType == AccessControlType.Deny && (r.FileSystemRights & refused) != 0);
				Assert.That(IsRefusedBy(refused == FileSystemRights.CreateFiles
						? (FileSystemSecurity) folder.GetAccessControl()
						: new FileInfo(_path).GetAccessControl()),
					"the test needs a rule that refuses this");

				RobustFile.WriteAllText(_path, "new");

				AssertOnlyTargetRemains("new");
			}
			finally
			{
				security.RemoveAccessRule(rule);
				folder.SetAccessControl(security);
			}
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
			if (Platform.IsWindows)
			{
				MakeLink("", link);
				Assume.That(File.Exists(link), "this user may not create symbolic links");
			}
			else
				Assert.That(Syscall.symlink(_path, link), Is.EqualTo(0));

			RobustFile.WriteAllText(link, "new");

			Assert.That(File.GetAttributes(link) & FileAttributes.ReparsePoint,
				Is.EqualTo(FileAttributes.ReparsePoint));
			File.Delete(link);
			AssertOnlyTargetRemains("new");
		}

		[Test]
		public void Write_FileWithTwoNames_WritesToBoth()
		{
			string other = Path.Combine(_folder.Path, "other.txt");
			if (Platform.IsWindows)
				MakeLink("/H", other);
			else
				Assert.That(Syscall.link(_path, other), Is.EqualTo(0));
			Assert.That(File.Exists(other), Is.True);

			RobustFile.WriteAllText(_path, "new");

			Assert.That(File.ReadAllText(other), Is.EqualTo("new"));
		}
	}
}
