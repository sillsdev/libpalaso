// Copyright (c) 2026 SIL Global
// This software is licensed under the MIT License (http://opensource.org/licenses/MIT)
using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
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
		private const int DaclSecurityInformation = 4;
		private const int MoveFileReplaceExisting = 1;
		private const int MoveFileWriteThrough = 8;
		private const uint GenericReadWrite = 0xC0000000;
		private const uint Delete = 0x00010000;
		private const int OpenExisting = 3;

		// Only the needed field of BY_HANDLE_FILE_INFORMATION.
		[StructLayout(LayoutKind.Explicit, Size = 52)]
		private struct FileInformation
		{
			[FieldOffset(40)] public uint NumberOfLinks;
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

		[DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "GetFileSecurityW")]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static extern bool GetFileSecurity(string path, int information, byte[] descriptor,
			int length, out int lengthNeeded);

		[DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "SetFileSecurityW")]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static extern bool SetFileSecurity(string path, int information, byte[] descriptor);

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
				if (error is UnauthorizedAccessException)
					return false;
				throw error;
			}
		}

		/// <summary>
		/// Renames a file over an existing one, whose access rules, attributes and creation time it
		/// takes on. If this throws, the existing one is untouched.
		/// </summary>
		/// <exception cref="IOException">The existing file is in use.</exception>
		internal static void RenameOver(string sourcePath, string destinationPath)
		{
			var destination = new FileInfo(destinationPath);
			if (destination.Exists) // another process can have deleted it
			{
				File.SetCreationTimeUtc(sourcePath, destination.CreationTimeUtc);
				File.SetAttributes(sourcePath, destination.Attributes & ~FileAttributes.ReadOnly);
			}

			byte[] ownRules = GetAccessRules(sourcePath);
			byte[] rules = GetAccessRules(destinationPath);
			// They are null where the file system has none.
			bool rulesDiffer = ownRules != null && rules != null && !rules.SequenceEqual(ownRules);
			if (rulesDiffer)
				SetAccessRules(sourcePath, rules);
			try
			{
				if (TryRenameOver(sourcePath, destinationPath, out Exception error))
					return;
				if (error is UnauthorizedAccessException)
				{
					// Windows says that access is denied even if the file is only in use. Opening it
					// tells the two apart, by throwing an IOException if it is in use.
					using (new FileStream(destinationPath, FileMode.Open, FileAccess.Read, FileShare.None)) { }
					// It may have been in use until just now.
					if (TryRenameOver(sourcePath, destinationPath, out error))
						return;
				}
				throw error;
			}
			catch
			{
				// The rules that stopped the rename could also stop the caller from deleting the source.
				if (rulesDiffer)
					SetAccessRules(sourcePath, ownRules);
				throw;
			}
		}

		private static bool TryRenameOver(string sourcePath, string destinationPath, out Exception error)
		{
			bool renamed = MoveFileEx(AllowLongPath(sourcePath), AllowLongPath(destinationPath),
				MoveFileReplaceExisting | MoveFileWriteThrough);
			error = renamed ? null : LastError(destinationPath);
			return renamed;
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

		private static byte[] GetAccessRules(string path)
		{
			path = AllowLongPath(path);
			GetFileSecurity(path, DaclSecurityInformation, null, 0, out int length);
			var rules = new byte[length];
			return length > 0 && GetFileSecurity(path, DaclSecurityInformation, rules, length, out _)
				? rules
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
