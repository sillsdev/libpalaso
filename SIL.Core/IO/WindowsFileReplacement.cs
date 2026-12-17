// Copyright (c) 2026 SIL Global
// This software is licensed under the MIT License (http://opensource.org/licenses/MIT)
using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace SIL.IO
{
	/// <summary>
	/// The Windows calls needed to rename one file over another, which .NET Framework and .NET
	/// Standard 2.0 do not offer.
	/// </summary>
	internal static class WindowsFileReplacement
	{
		private const int ErrorAccessDenied = 5;
		private const int OwnerSecurityInformation = 1;
		private const int DaclSecurityInformation = 4;
		private const int MoveFileReplaceExisting = 1;
		private const int MoveFileWriteThrough = 8;
		private const uint GenericReadWrite = 0xC0000000;
		private const uint Delete = 0x00010000;
		private const int OpenExisting = 3;
		private const int ShareAll = 7;
		private const int OpenLinkItself = 0x00200000;
		private const int UsePrivileges = 0x02000000; // FILE_FLAG_BACKUP_SEMANTICS
		private static readonly IntPtr s_invalidHandle = new IntPtr(-1);
		// An extension or spaces after the name of a device make no difference.
		private static readonly Regex s_deviceName = new Regex(
			@"^(CON|PRN|AUX|NUL|CONIN\$|CONOUT\$|(COM|LPT)[0-9\u00b9\u00b2\u00b3]) *(\.|$)",
			RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

		// Only the needed fields of BY_HANDLE_FILE_INFORMATION.
		[StructLayout(LayoutKind.Explicit, Size = 52)]
		private struct FileInformation
		{
			[FieldOffset(28)] public uint VolumeSerialNumber;
			[FieldOffset(40)] public uint NumberOfLinks;
			[FieldOffset(44)] public ulong FileIndex;
		}

		[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
		private static extern SafeFileHandle CreateFile(string path, uint access, int share,
			IntPtr security, int creation, int flags, IntPtr template);

		[DllImport("kernel32.dll", SetLastError = true)]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static extern bool GetFileInformationByHandle(SafeFileHandle file, out FileInformation information);

		[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "MoveFileExW")]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static extern bool MoveFileEx(string existingPath, string newPath, int flags);

		[DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateHardLinkW")]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static extern bool CreateHardLink(string newPath, string existingPath, IntPtr security);

		[DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "GetFileSecurityW")]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static extern bool GetFileSecurity(string path, int information, byte[] descriptor,
			int length, out int lengthNeeded);

		[DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "SetFileSecurityW")]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static extern bool SetFileSecurity(string path, int information, byte[] descriptor);

		[DllImport("kernel32.dll", SetLastError = true)]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static extern bool DeviceIoControl(SafeFileHandle file, int code, ref short input,
			int inputLength, IntPtr output, int outputLength, out int returned, IntPtr overlapped);

		[DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "FindFirstFileW")]
		private static extern IntPtr FindFirstFile(string path, byte[] file);

		[DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "FindFirstStreamW")]
		private static extern IntPtr FindFirstStream(string path, int level, byte[] stream, int flags);

		[DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "FindNextStreamW")]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static extern bool FindNextStream(IntPtr search, byte[] stream);

		[DllImport("kernel32.dll")]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static extern bool FindClose(IntPtr search);

		/// <summary>
		/// Gets whether a path names a file, and not a device (such as NUL) or an alternate stream of
		/// a file ("name:stream"), beside which no temporary file can be made.
		/// </summary>
		internal static bool IsOrdinaryFileName(string path)
		{
			path = Path.GetFullPath(path);
			string fileName = path.Substring(path.LastIndexOf('\\') + 1);
			// The name is checked too, because GetFullPath does not see a device in a network folder,
			// where a file with that name can be made but hardly deleted.
			return fileName != "" && fileName.IndexOf(':') < 0
				&& !path.StartsWith(@"\\.\", StringComparison.Ordinal)
				&& !s_deviceName.IsMatch(fileName);
		}

		/// <summary>
		/// Gets whether this user may write to a file and delete it, which replacing it needs, and it
		/// has no other name (a hard link), which would go on naming the old file.
		/// </summary>
		/// <exception cref="IOException">The file is in use.</exception>
		internal static bool CanBeReplaced(string path)
		{
			using (SafeFileHandle file = CreateFile(AllowLongPath(path), GenericReadWrite | Delete, 0,
				IntPtr.Zero, OpenExisting, 0, IntPtr.Zero))
			{
				if (!file.IsInvalid)
					return GetFileInformationByHandle(file, out FileInformation information)
						&& information.NumberOfLinks == 1;

				Exception error = LastError(path);
				if (IsInUse(error))
					throw error;
				return false;
			}
		}

		/// <summary>
		/// Throws if this user may not rename a file now.
		/// </summary>
		/// <exception cref="IOException">The file is in use.</exception>
		internal static void CheckCanBeRenamed(string path)
		{
			using (SafeFileHandle file = CreateFile(AllowLongPath(path), Delete, ShareAll, IntPtr.Zero,
				OpenExisting, OpenLinkItself | UsePrivileges, IntPtr.Zero)) // as a rename does
			{
				if (file.IsInvalid)
					throw LastError(path);
			}
		}

		internal static bool IsInUse(Exception error)
		{
			const int errorSharingViolation = unchecked((int) 0x80070020);
			const int errorLockViolation = unchecked((int) 0x80070021);
			return error.HResult == errorSharingViolation || error.HResult == errorLockViolation;
		}

		/// <summary>
		/// Gets whether a rename failed because the two paths are not on one drive, as far as Windows
		/// can tell.
		/// </summary>
		internal static bool IsOtherDrive(Exception error)
		{
			const int errorNotSameDevice = unchecked((int) 0x80070011);
			return error.HResult == errorNotSameDevice;
		}

		/// <summary>
		/// Gives a file a second name on the same drive. Returns false if the file system cannot.
		/// </summary>
		internal static bool TryAddName(string existingPath, string newPath)
		{
			return CreateHardLink(AllowLongPath(newPath), AllowLongPath(existingPath), IntPtr.Zero);
		}

		/// <summary>
		/// Gets whether two paths lead to one file, for example because one has a short name in it or
		/// is a hard link.
		/// </summary>
		internal static bool AreSameFile(string path1, string path2)
		{
			return TryGetInformation(path1, out FileInformation file1)
				&& TryGetInformation(path2, out FileInformation file2)
				&& file1.VolumeSerialNumber == file2.VolumeSerialNumber
				&& file1.FileIndex == file2.FileIndex;
		}

		/// <summary>
		/// Gets whether two paths lead to one file that has no other name.
		/// </summary>
		internal static bool AreSameName(string path1, string path2)
		{
			return AreSameFile(path1, path2)
				&& TryGetInformation(path1, out FileInformation information)
				&& information.NumberOfLinks == 1
				&& information.FileIndex != 0; // some network drives do not number their files
		}

		private static bool TryGetInformation(string path, out FileInformation information)
		{
			information = default;
			// Asking for no access to the contents works even if the file is in use.
			using (SafeFileHandle file = CreateFile(AllowLongPath(path), 0, ShareAll, IntPtr.Zero,
				OpenExisting, 0, IntPtr.Zero))
				return !file.IsInvalid && GetFileInformationByHandle(file, out information);
		}

		/// <summary>
		/// Gets whether a file has alternate streams beside its contents.
		/// </summary>
		internal static bool HasAlternateStreams(string path)
		{
			var stream = new byte[600]; // WIN32_FIND_STREAM_DATA, whose fields are not needed
			IntPtr search = FindFirstStream(AllowLongPath(path), 0, stream, 0);
			if (search == s_invalidHandle)
				return false; // the file system has none
			try
			{
				return FindNextStream(search, stream); // the first is the contents
			}
			finally
			{
				FindClose(search);
			}
		}

		/// <summary>
		/// Gives a file the creation time, attributes and compression of another, but does not make it
		/// read-only.
		/// </summary>
		internal static void CopyProperties(FileInfo source, string destinationPath)
		{
			File.SetCreationTimeUtc(destinationPath, source.CreationTimeUtc);
			if ((source.Attributes & FileAttributes.Compressed) != 0)
				Compress(destinationPath);
			File.SetAttributes(destinationPath, source.Attributes & ~FileAttributes.ReadOnly);
		}

		private static void Compress(string path)
		{
			const int setCompression = 0x9C040; // FSCTL_SET_COMPRESSION
			short defaultFormat = 1;
			using (var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
			{
				// If this fails, the file takes more room, and that is all.
				DeviceIoControl(stream.SafeFileHandle, setCompression, ref defaultFormat, sizeof(short),
					IntPtr.Zero, 0, out _, IntPtr.Zero);
			}
		}

		/// <summary>
		/// Gives a path the file name that the disk has. The path can differ from it in case, or be a
		/// short name (LONGNA~1.TXT), and a rename to that would change the name.
		/// </summary>
		internal static string UseNameOnDisk(string path)
		{
			const int nameOffset = 44; // of cFileName in WIN32_FIND_DATA
			const int nameLength = 260 * sizeof(char);
			var file = new byte[592];
			path = Path.GetFullPath(path);
			IntPtr search = FindFirstFile(AllowLongPath(path), file);
			if (search == s_invalidHandle)
				return path;
			FindClose(search);
			string name = Encoding.Unicode.GetString(file, nameOffset, nameLength);
			return Path.Combine(Path.GetDirectoryName(path), name.Substring(0, name.IndexOf('\0')));
		}

		/// <summary>
		/// Replaces the access rules of a file that this user owns with one that allows the owner
		/// everything. An owner may always do this. A failure is ignored. Does nothing to a file with
		/// another name, which would get the same rules.
		/// </summary>
		internal static void AllowOwnerEverything(string path)
		{
			if (!TryGetInformation(path, out FileInformation information) || information.NumberOfLinks != 1)
				return;
			var descriptor = new RawSecurityDescriptor("D:P(A;;FA;;;OW)");
			var rules = new byte[descriptor.BinaryLength];
			descriptor.GetBinaryForm(rules, 0);
			SetFileSecurity(AllowLongPath(path), DaclSecurityInformation, rules);
		}

		/// <summary>
		/// Gives a new file the access rules of another. Returns false if that is not allowed or they
		/// have different owners: giving a file away takes a privilege.
		/// </summary>
		internal static bool TryCopyAccessRules(string sourcePath, string destinationPath)
		{
			const int both = OwnerSecurityInformation | DaclSecurityInformation;
			byte[] source = GetSecurity(sourcePath, both);
			byte[] destination = GetSecurity(destinationPath, both);
			if (!NeedsCopying(source, destination))
				return true;
			if (new RawSecurityDescriptor(source, 0).Owner != new RawSecurityDescriptor(destination, 0).Owner)
				return false;
			try
			{
				SetAccessRules(destinationPath, source); // ignores the owner
				return true;
			}
			catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
			{
				return false;
			}
		}

		/// <summary>
		/// Gives a file the access rules of another.
		/// </summary>
		internal static void CopyAccessRules(string sourcePath, string destinationPath)
		{
			byte[] rules = GetSecurity(sourcePath, DaclSecurityInformation);
			// On a network drive, this user may be refused even a change that changes nothing.
			if (NeedsCopying(rules, GetSecurity(destinationPath, DaclSecurityInformation)))
				SetAccessRules(destinationPath, rules);
		}

		// The file system may have no owners and rules. They are then null, and there is nothing to copy.
		private static bool NeedsCopying(byte[] security, byte[] existingSecurity)
		{
			return security != null && existingSecurity != null && !security.SequenceEqual(existingSecurity);
		}

		/// <summary>
		/// Renames a file over an existing one, whose access rules, attributes, compression and creation
		/// time it takes on. If this throws, the existing one is untouched.
		/// </summary>
		/// <exception cref="IOException">The existing file is in use.</exception>
		internal static void RenameOver(string sourcePath, string destinationPath)
		{
			var destination = new FileInfo(destinationPath);
			if (destination.Exists) // another process can have deleted it
				CopyProperties(destination, sourcePath);

			byte[] ownRules = GetSecurity(sourcePath, DaclSecurityInformation);
			byte[] rules = GetSecurity(destinationPath, DaclSecurityInformation);
			bool copyRules = NeedsCopying(rules, ownRules);
			if (copyRules)
				SetAccessRules(sourcePath, rules);
			try
			{
				Rename(sourcePath, destinationPath);
			}
			catch
			{
				// The rules that stopped the rename could also stop the caller from deleting the source.
				if (copyRules)
					SetAccessRules(sourcePath, ownRules);
				throw;
			}
		}

		/// <summary>
		/// Renames a file over an existing one, taking on only its creation time, as Windows makes a
		/// file do that gets the name of one just deleted.
		/// </summary>
		/// <exception cref="IOException">One of the files is in use.</exception>
		internal static void MoveOver(string sourcePath, string destinationPath)
		{
			var replaced = new FileInfo(destinationPath);
			bool existed = replaced.Exists; // another process can have deleted it
			Rename(sourcePath, destinationPath);
			try
			{
				// For a link, this could change its target.
				if (existed && (File.GetAttributes(destinationPath) & FileAttributes.ReparsePoint) == 0)
					File.SetCreationTimeUtc(destinationPath, replaced.CreationTimeUtc);
			}
			catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
			{
				// The move is done, and that is what matters.
			}
		}

		/// <summary>
		/// Renames a file, over any existing one.
		/// </summary>
		/// <exception cref="IOException">One of the files is in use.</exception>
		internal static void Rename(string sourcePath, string destinationPath)
		{
			const int maxAttempts = 10;
			const int maxShortWaits = 4; // the caller's own retries wait longer
			for (int attempt = 1; ; attempt++)
			{
				if (MoveFileEx(AllowLongPath(sourcePath), AllowLongPath(destinationPath),
					MoveFileReplaceExisting | MoveFileWriteThrough))
					return;
				Exception error = LastError(destinationPath);
				if (!(error is UnauthorizedAccessException) || attempt == maxAttempts)
					throw error;

				// Windows says that access is denied even if the file is only in use. Opening it tells
				// the two apart. If it is not in use, it may have been until just now, and a file that
				// others open all the time can do this repeatedly.
				try
				{
					if (File.Exists(destinationPath))
						new FileStream(destinationPath, FileMode.Open, FileAccess.Read, FileShare.None).Dispose();
				}
				catch (IOException e) when (IsInUse(e) && attempt <= maxShortWaits)
				{
					// Most programs close a file as soon as they have read it.
					Thread.Sleep(5);
				}
			}
		}

		/// <summary>
		/// Sets the access rules of a file exactly. (FileInfo.SetAccessControl would work out the
		/// inherited ones again from the folder.)
		/// </summary>
		private static void SetAccessRules(string path, byte[] rules)
		{
			// The control flags are the two bytes at offset 2. Windows keeps the "auto-inherited"
			// flag (0x0400) only if the "auto-inherit requested" flag (0x0100) asks for it.
			var request = (byte[]) rules.Clone();
			if ((request[3] & 0x04) != 0)
				request[3] |= 0x01;
			if (!SetFileSecurity(AllowLongPath(path), DaclSecurityInformation, request))
				throw LastError(path);
		}

		private static byte[] GetSecurity(string path, int information)
		{
			path = AllowLongPath(path);
			// Do not save the first call by passing a buffer that is usually big enough: on a network
			// drive, a call that succeeds gives a length of 0.
			GetFileSecurity(path, information, null, 0, out int length);
			var security = new byte[length];
			return length > 0 && GetFileSecurity(path, information, security, length, out _)
				? security
				: null;
		}

		/// <summary>
		/// Puts a path in the form in which Windows accepts more than 260 characters, as .NET does
		/// for its own calls.
		/// </summary>
		private static string AllowLongPath(string path)
		{
			path = Path.GetFullPath(path);
			if (path.Length < 248 || path.StartsWith(@"\\?\", StringComparison.Ordinal))
				return path;
			return path.StartsWith(@"\\", StringComparison.Ordinal)
				? @"\\?\UNC\" + path.Substring(2)
				: @"\\?\" + path;
		}

		private static Exception LastError(string path)
		{
			var error = new Win32Exception(Marshal.GetLastWin32Error());
			string message = $"{error.Message}: \"{path}\"";
			return error.NativeErrorCode == ErrorAccessDenied
				? (Exception) new UnauthorizedAccessException(message, error)
				: new IOException(message, unchecked((int) 0x80070000) | error.NativeErrorCode);
		}
	}
}
