// Copyright (c) 2026 SIL Global
// This software is licensed under the MIT License (http://opensource.org/licenses/MIT)
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Mono.Unix.Native;
using SIL.PlatformUtilities;

namespace SIL.IO
{
	/// <summary>
	/// The Unix calls needed to let one file take the place of another. Call them, except
	/// IsAvailable, only behind a test of Platform.IsUnix.
	/// </summary>
	internal static class UnixFileReplacement
	{
		/// <summary>
		/// Gets whether the Unix calls work. Mono.Unix has a native library, which does not exist for
		/// every system (Alpine Linux, for one) and may not be installed.
		/// </summary>
		internal static bool IsAvailable => s_isAvailable.Value;

		private static readonly Lazy<bool> s_isAvailable = new Lazy<bool>(() =>
		{
			try
			{
				return CanCallUnix();
			}
			catch (Exception e)
			{
				Trace.TraceWarning($"Files are written in place, because Mono.Unix does not work: {e.Message}");
				return false;
			}
		});

		// Not inlined, so that what it throws while it is compiled can be caught.
		[MethodImpl(MethodImplOptions.NoInlining)]
		private static bool CanCallUnix()
		{
			return Syscall.stat("/", out _) == 0;
		}

		/// <summary>
		/// Gets whether a new file given the owner and permission bits of this one could stand in for
		/// it. Not so for a device or a pipe, a file that also has another name (a hard link), or one
		/// with an access control list or with attributes that a user gave it, such as tags.
		/// </summary>
		internal static bool CanBeReplaced(string path)
		{
			return Syscall.stat(path, out Stat status) == 0
				&& (status.st_mode & FilePermissions.S_IFMT) == FilePermissions.S_IFREG
				&& status.st_nlink == 1
				&& !(Platform.IsLinux && HasAccessControlListOrUserAttributes(path));
		}

		/// <summary>
		/// Gets whether two paths lead to one file, for example because one is a hard link or goes
		/// through a link to a folder. A symbolic link is a file of its own.
		/// </summary>
		/// <param name="hasOtherNames">Whether the file has more than one name (hard links).</param>
		internal static bool AreSameFile(string path1, string path2, out bool hasOtherNames)
		{
			// The system finds the parent of "link/.." after following the link, and .NET before.
			bool found = Syscall.lstat(Path.GetFullPath(path1), out Stat status1) == 0;
			hasOtherNames = found && status1.st_nlink > 1;
			return found && Syscall.lstat(Path.GetFullPath(path2), out Stat status2) == 0
				&& AreSame(status1, status2);
		}

		/// <summary>
		/// Gets whether two paths are the same name in the same folder.
		/// </summary>
		internal static bool AreSameName(string path1, string path2)
		{
			return Path.GetFileName(path1) == Path.GetFileName(path2)
				&& Syscall.stat(Path.GetDirectoryName(Path.GetFullPath(path1)), out Stat folder1) == 0
				&& Syscall.stat(Path.GetDirectoryName(Path.GetFullPath(path2)), out Stat folder2) == 0
				&& AreSame(folder1, folder2);
		}

		private static bool AreSame(Stat status1, Stat status2)
		{
			return status1.st_dev == status2.st_dev && status1.st_ino == status2.st_ino;
		}

		private static bool HasAccessControlListOrUserAttributes(string path)
		{
			// Other attributes are no obstacle: SELinux, for one, gives every file its own.
			return Syscall.listxattr(path, out string[] names) == 0
				&& names.Any(name => name == "system.posix_acl_access"
					|| name.StartsWith("user.", StringComparison.Ordinal));
		}

		/// <summary>
		/// Waits until the names of a file and of those beside it are on the disk, so that a power failure
		/// cannot undo a rename. (On Windows, renaming can wait for that itself.)
		/// </summary>
		internal static void FlushDirectoryOf(string filePath)
		{
			string path = Path.GetDirectoryName(Path.GetFullPath(filePath));
			int directory = Syscall.open(path, OpenFlags.O_RDONLY);
			if (directory < 0 || Syscall.fsync(directory) != 0)
				Trace.TraceInformation($"Could not flush \"{path}\": {Stdlib.GetLastError()}");
			if (directory >= 0)
				Syscall.close(directory);
		}

		/// <summary>
		/// Gives a file the owner, group and permission bits of another, returning false if that is
		/// not allowed.
		/// </summary>
		internal static bool TryCopyOwnerAndMode(string sourcePath, string destinationPath)
		{
			return Syscall.stat(sourcePath, out Stat status) == 0
				&& Syscall.chown(destinationPath, unchecked((int) status.st_uid),
					unchecked((int) status.st_gid)) == 0
				&& UnixFilePermissions.TrySetMode(destinationPath, (uint) status.st_mode);
		}
	}
}
