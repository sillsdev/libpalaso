// Copyright (c) 2026 SIL Global
// This software is licensed under the MIT License (http://opensource.org/licenses/MIT)
using System;
using System.Diagnostics;
using System.Linq;
using Mono.Unix.Native;
using SIL.PlatformUtilities;

namespace SIL.IO
{
	/// <summary>
	/// The Unix calls needed to let one file take the place of another.
	/// </summary>
	internal static class UnixFileReplacement
	{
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

		private static bool HasAccessControlListOrUserAttributes(string path)
		{
			// Other attributes are no obstacle: SELinux, for one, gives every file its own.
			return Syscall.listxattr(path, out string[] names) == 0
				&& names.Any(name => name == "system.posix_acl_access"
					|| name.StartsWith("user.", StringComparison.Ordinal));
		}

		/// <summary>
		/// Waits until the names of the files in a directory are on the disk, so that a power failure
		/// cannot undo a rename. Does nothing on a platform where renaming can wait for that itself.
		/// </summary>
		internal static void FlushDirectory(string path)
		{
			if (!Platform.IsUnix)
				return;

			int directory = Syscall.open(path, OpenFlags.O_RDONLY);
			if (directory < 0 || Syscall.fsync(directory) != 0)
				Trace.TraceInformation($"Could not flush \"{path}\": {Stdlib.GetLastError()}");
			if (directory >= 0)
				Syscall.close(directory);
		}

		/// <summary>
		/// Gives a file the owner, group and permission bits of another, returning false if that is
		/// not allowed. Does nothing, successfully, on a platform without them.
		/// </summary>
		internal static bool TryCopyOwnerAndMode(string sourcePath, string destinationPath)
		{
			if (!Platform.IsUnix)
				return true;

			return Syscall.stat(sourcePath, out Stat status) == 0
				&& Syscall.chown(destinationPath, unchecked((int) status.st_uid),
					unchecked((int) status.st_gid)) == 0
				&& UnixFilePermissions.TrySetMode(destinationPath, (uint) status.st_mode);
		}
	}
}
