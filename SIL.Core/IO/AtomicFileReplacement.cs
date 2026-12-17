using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using SIL.Code;
using SIL.PlatformUtilities;

namespace SIL.IO
{
	/// <summary>
	/// Builds a file's new contents alongside the old one and swaps the two, so that a writer that is
	/// interrupted part way through cannot leave the file truncated or missing.
	/// </summary>
	/// <remarks>
	/// To write text, bytes or lines, call <see cref="RobustFile"/>, which does this itself. This class
	/// is for a caller that writes the new contents in its own way, such as to a stream: write them to
	/// the path that <see cref="GetTempPath"/> gives, flush them to the disk, and call
	/// <see cref="SwapIntoPlace"/>. If any of that throws, call <see cref="DeleteIfPresent"/>.
	/// </remarks>
	public static class AtomicFileReplacement
	{
		// Call the Unix classes only behind a test of Platform.IsUnix, even those that do nothing on
		// Windows: calling them loads Mono.Unix, which a Windows program may not have installed.

		private static readonly int s_processId = GetCurrentProcessId();

		private static int GetCurrentProcessId()
		{
			using (Process process = Process.GetCurrentProcess())
				return process.Id;
		}

		/// <summary>
		/// Writes a file that appears at its path complete, replacing any existing one in a single
		/// step, where that is possible without side effects, and otherwise writes in place. An
		/// existing file keeps its permissions.
		/// </summary>
		/// <param name="writeContents">Writes the contents. It is called again if it fails with an
		/// IOException.</param>
		/// <param name="evenIfOpen">Write in place, as File.WriteAllLines does, if this user may not
		/// read the file, or if another program goes on reading it and lets others write to it (as a
		/// log viewer does).</param>
		internal static void Write(string path, Action<Stream> writeContents, bool evenIfOpen = false)
		{
			bool wasInUse = false;
			bool CanBeSwappedInNow()
			{
				try
				{
					return CanBeSwappedIn(path);
				}
				catch (UnauthorizedAccessException) when (evenIfOpen)
				{
					return false;
				}
				catch (IOException e) when (evenIfOpen && IsInUse(e))
				{
					// Wait once, because most programs (a virus scanner, for one) are soon done with it,
					// and it can then be replaced.
					if (wasInUse && CanBeWrittenWhileOpen(path))
						return false;
					wasInUse = true;
					throw;
				}
			}

			// Waiting here for a locked file keeps it from being waited for again at each later step.
			if (RetryUtility.Retry(CanBeSwappedInNow, memo: $"Write {path}"))
			{
				string tempPath = GetTempPath(path, "tmp");
				try
				{
					if (RetryUtility.Retry(() => TryWriteReplacement(tempPath, path, writeContents),
						memo: $"Write {tempPath}"))
					{
						SwapIntoPlace(tempPath, path);
						return;
					}
				}
				finally
				{
					DeleteIfPresent(tempPath);
				}
			}

			RetryUtility.Retry(() =>
			{
				using (var stream = evenIfOpen
					? new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read,
						RobustFile.FileStreamBufferSize, FileOptions.WriteThrough)
					: RobustFile.Create(path))
					writeContents(stream);
			}, memo: $"Write {path}");
		}

		private static bool CanBeWrittenWhileOpen(string path)
		{
			try
			{
				new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.Read).Dispose();
				return true;
			}
			catch (IOException)
			{
				return false;
			}
		}

		/// <summary>
		/// Gets whether a finished file can be put at a path with nobody the wiser: there is nothing
		/// there yet, or a file that another can take the place of. A write in place is right for the
		/// rest: it follows a link to its target, and reports a path that cannot be written.
		/// </summary>
		/// <exception cref="IOException">The file is in use.</exception>
		private static bool CanBeSwappedIn(string path)
		{
			if (Platform.IsWindows && !WindowsFileReplacement.IsOrdinaryFileName(path))
				return false;
			if (Platform.IsUnix && !UnixFileReplacement.IsAvailable)
				return false;
			var file = new FileInfo(path);
			if (!file.Exists)
				return !Directory.Exists(path);
			if ((file.Attributes & FileAttributes.ReparsePoint) != 0)
				return false;

			if (Platform.IsWindows)
			{
				// Windows refuses to write over a hidden or system file in place, but would replace
				// one. (On Unix, "hidden" only means that the name starts with a dot.) A replacement
				// for an encrypted file would not be encrypted.
				const FileAttributes unsuitable =
					FileAttributes.Hidden | FileAttributes.System | FileAttributes.Encrypted;
				return (file.Attributes & unsuitable) == 0 && WindowsFileReplacement.CanBeReplaced(path);
			}

			// Unix lets a file be replaced even if it is locked or this user may not write to it, so
			// fail here as a write in place would. This comes first because Mono can empty a locked
			// file before it finds that a write in place has to fail.
			new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None).Dispose();
			return UnixFileReplacement.CanBeReplaced(path);
		}

		/// <summary>
		/// Writes the file that is to be put at <paramref name="path"/>. Returns false if this user
		/// cannot create a suitable one, though writing in place may still work.
		/// </summary>
		private static bool TryWriteReplacement(string tempPath, string path, Action<Stream> writeContents)
		{
			FileStream stream;
			try
			{
				stream = File.Create(tempPath);
			}
			catch (Exception e) when (e is UnauthorizedAccessException || IsUnusableName(e))
			{
				return false;
			}

			using (stream)
			{
				// Before the contents go in, so that nobody can read them who could not read the
				// original.
				if (File.Exists(path) && !(Platform.IsUnix
					? UnixFileReplacement.TryCopyOwnerAndMode(path, tempPath)
					: WindowsFileReplacement.TryCopyAccessRules(path, tempPath)))
					return false;

				writeContents(stream);
				// All the way to the disk, so that a power failure after the swap cannot lose them.
				stream.Flush(true);
			}
			return true;
		}

		/// <summary>
		/// Gets whether something failed because another program, or another part of this one, has the
		/// file open.
		/// </summary>
		private static bool IsInUse(IOException e)
		{
			const int linuxWouldBlock = 11;
			const int macWouldBlock = 35;
			return WindowsFileReplacement.IsInUse(e)
				|| Platform.IsUnix && (e.HResult == linuxWouldBlock || e.HResult == macWouldBlock);
		}

		/// <summary>
		/// Gets whether creating a file failed because of its name. The temporary name is longer than
		/// the real one, so it can be too long when the real one is not.
		/// </summary>
		private static bool IsUnusableName(Exception e)
		{
			const int errorInvalidName = unchecked((int) 0x8007007B);
			return e is PathTooLongException || e is DirectoryNotFoundException
				|| e.HResult == errorInvalidName;
		}

		/// <summary>
		/// Gets a path beside <paramref name="targetPath"/> to build a replacement in. The name is
		/// unique to the call, so writers sharing the directory cannot collide on it. A process ID alone
		/// would not do: it is unique only within its namespace, so two containers sharing a directory
		/// can hold the same ID. It is still there to say which process left a file behind.
		/// </summary>
		/// <param name="extension">
		/// Extension for the temporary file, without a leading dot. It must be one that nothing
		/// searching the directory looks for, so that a leftover is ignored rather than read.
		/// </param>
		public static string GetTempPath(string targetPath, string extension)
		{
			return $"{targetPath}.{s_processId}.{Guid.NewGuid():N}.{extension}";
		}

		/// <summary>
		/// Puts a freshly written file in place of the existing one, or in place of nothing if the
		/// target does not exist yet. Falls back to a copy when the file system cannot replace one file
		/// with another, which gives up atomicity but keeps the write working. On Unix, the file left
		/// in place has the permission bits of the replacement; on Windows, it has the access rules,
		/// attributes and creation time of the file that was there.
		/// </summary>
		public static void SwapIntoPlace(string tempPath, string targetPath)
		{
			// The replacement was created under whatever mask the caller intended, so its permission
			// bits are the ones to keep, and a swap done by copying does not. Read them before the
			// swap consumes it, and put them back afterwards.
			uint mode = 0;
			bool replacementMode = Platform.IsUnix && UnixFilePermissions.TryGetMode(tempPath, out mode);

			if (File.Exists(targetPath) || !TryMoveToNewPath(tempPath, targetPath))
				ReplaceExisting(tempPath, targetPath);

			if (replacementMode)
				UnixFilePermissions.TrySetMode(targetPath, mode);
			if (Platform.IsUnix)
				UnixFileReplacement.FlushDirectoryOf(targetPath);
		}

		/// <summary>
		/// Puts a freshly written file where there is none. Returns false if another process has
		/// created one there meanwhile.
		/// </summary>
		private static bool TryMoveToNewPath(string tempPath, string targetPath)
		{
			try
			{
				return RetryUtility.Retry(() =>
				{
					try
					{
						File.Move(tempPath, targetPath);
						return true;
					}
					catch (IOException) when (File.Exists(targetPath))
					{
						return false;
					}
				}, memo: $"Move to {targetPath}");
			}
			catch (UnauthorizedAccessException)
			{
				// The folder lets this user create files but not rename them.
				RobustFile.Copy(tempPath, targetPath, true);
				DeleteIfPresent(tempPath);
				return true;
			}
		}

		/// <summary>
		/// Moves a file, over any existing one, after which it has its own access rules and attributes.
		/// Does so in a single step if the file system can.
		/// </summary>
		internal static void MoveOver(string sourcePath, string destinationPath)
		{
			// The second step needs retries of its own: on a network drive, the name of a deleted file
			// stays taken until every program has closed it.
			if (!RetryUtility.Retry(() => RenameOverOrDeleteExisting(sourcePath, destinationPath),
				memo: $"Move over {destinationPath}"))
				RobustFile.Move(sourcePath, destinationPath);
		}

		/// <summary>
		/// Renames a file over an existing one. Where that is not possible, such as between drives,
		/// deletes the existing one instead. Returns false if File.Move still has to move the file or
		/// report what is wrong.
		/// </summary>
		/// <exception cref="IOException">One of the files is in use, for example.</exception>
		private static bool RenameOverOrDeleteExisting(string sourcePath, string destinationPath)
		{
			if (!File.Exists(sourcePath) || !File.Exists(destinationPath)
				|| Path.GetFullPath(sourcePath) == Path.GetFullPath(destinationPath))
				return false;

			try
			{
				// The new contents should be on the disk before the old ones are gone.
				FlushToDisk(sourcePath);
			}
			catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
			{
				// It is read-only or in use, and it may still be possible to move it.
			}

			try
			{
				if (Platform.IsWindows)
					WindowsFileReplacement.MoveOver(sourcePath, destinationPath);
				else if (UnixFileReplacement.IsAvailable
					&& UnixFileReplacement.AreSameFile(sourcePath, destinationPath, out bool hasOtherNames))
				{
					// Renaming one over the other would do nothing. If the file has only one name, File.Move
					// can still change its case.
					if (!hasOtherNames)
						return false;
					if (!UnixFileReplacement.AreSameName(sourcePath, destinationPath))
						File.Delete(sourcePath);
					// Where case does not matter, as on a Mac, that can have been the only name here.
					if (!File.Exists(destinationPath))
						return false;
				}
				else
				{
					File.Replace(sourcePath, destinationPath, null);
					if (UnixFileReplacement.IsAvailable)
						UnixFileReplacement.FlushDirectoryOf(destinationPath);
				}
				return true;
			}
			catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
			{
				// Do not delete the existing file if the other cannot take its place.
				if (!File.Exists(sourcePath)) // another process can have deleted it
					return false;
				if (Platform.IsWindows && (e is UnauthorizedAccessException || WindowsFileReplacement.IsInUse(e)))
					WindowsFileReplacement.CheckCanBeRenamed(sourcePath);
				// A network path and a drive letter can lead to one file.
				if (Platform.IsWindows && WindowsFileReplacement.IsOtherDrive(e)
					&& WindowsFileReplacement.AreSameName(sourcePath, destinationPath))
					return true;
				File.Delete(destinationPath);
				return false;
			}
		}

		/// <summary>
		/// Does what File.Replace does on Windows, but without its moment when there is no file at the
		/// destination. Returns false, with the source and destination still in place, if only
		/// File.Replace can do it or report what is wrong.
		/// </summary>
		internal static bool TryReplaceOnWindows(string sourcePath, string destinationPath,
			string backupPath)
		{
			string newBackupPath = null;
			try
			{
				if (!CanReplaceOnWindows(sourcePath, destinationPath, backupPath))
					return false;
				// The rename reaches the disk at once, so the contents must be there before it.
				FlushToDisk(sourcePath);
				if (backupPath != null)
				{
					// A second name keeps the old file itself when its first name goes to the new one.
					newBackupPath = GetTempPath(backupPath, "tmp");
					if (!WindowsFileReplacement.TryAddName(destinationPath, newBackupPath))
						CopyForBackup(destinationPath, newBackupPath);
				}
				// As with File.Replace, the name takes the case that the caller gives it.
				WindowsFileReplacement.RenameOver(sourcePath, destinationPath);
			}
			catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
			{
				DeleteIfPresent(newBackupPath);
				return false;
			}

			// Only now, so that the previous backup survives if the rename fails.
			if (backupPath != null)
				PutBackupInPlace(newBackupPath, backupPath);
			return true;
		}

		private static void CopyForBackup(string sourcePath, string newBackupPath)
		{
			File.Create(newBackupPath).Dispose();
			// Before the contents go in, so that nobody can read them who could not before.
			WindowsFileReplacement.CopyAccessRules(sourcePath, newBackupPath);
			File.Copy(sourcePath, newBackupPath, true);
			FlushToDisk(newBackupPath);
			WindowsFileReplacement.CopyProperties(new FileInfo(sourcePath), newBackupPath);
		}

		/// <summary>
		/// Puts a new backup in place of the previous one. CanReplaceOnWindows has found that this is
		/// possible, so a failure means that another program has opened the previous one since. It is
		/// only traced: the new contents are in place, and a caller told otherwise could undo that. The
		/// new backup then keeps its temporary name.
		/// </summary>
		private static void PutBackupInPlace(string newBackupPath, string backupPath)
		{
			try
			{
				RetryUtility.Retry(() => WindowsFileReplacement.Rename(newBackupPath, backupPath),
					memo: $"Replace {backupPath}");
			}
			catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
			{
				Trace.TraceError($"Could not replace the backup \"{backupPath}\", so the previous contents are in \"{newBackupPath}\": {e.Message}");
			}
		}

		/// <summary>
		/// Gets whether a rename can replace a file without losing anything, and whether another can
		/// replace the previous backup.
		/// </summary>
		/// <exception cref="IOException">One of the files is in use.</exception>
		private static bool CanReplaceOnWindows(string sourcePath, string destinationPath,
			string backupPath)
		{
			// A rename would replace a link itself, and would lose encryption and alternate streams.
			const FileAttributes unsuitable = FileAttributes.ReparsePoint | FileAttributes.Encrypted;
			return File.Exists(sourcePath) && File.Exists(destinationPath)
				&& !WindowsFileReplacement.AreSameFile(sourcePath, destinationPath)
				&& string.Equals(Path.GetPathRoot(Path.GetFullPath(sourcePath)),
					Path.GetPathRoot(Path.GetFullPath(destinationPath)), StringComparison.OrdinalIgnoreCase)
				&& (File.GetAttributes(destinationPath) & unsuitable) == 0
				&& WindowsFileReplacement.CanBeReplaced(sourcePath)
				&& WindowsFileReplacement.CanBeReplaced(destinationPath)
				&& !WindowsFileReplacement.HasAlternateStreams(destinationPath)
				&& (backupPath == null || CanBeBackup(backupPath, sourcePath, destinationPath));
		}

		private static bool CanBeBackup(string backupPath, string sourcePath, string destinationPath)
		{
			if (!File.Exists(backupPath))
				return !string.IsNullOrWhiteSpace(backupPath) && !Directory.Exists(backupPath);
			return !WindowsFileReplacement.AreSameFile(backupPath, sourcePath)
				&& !WindowsFileReplacement.AreSameFile(backupPath, destinationPath)
				&& WindowsFileReplacement.CanBeReplaced(backupPath);
		}

		internal static void FlushToDisk(string path)
		{
			if (Platform.IsUnix)
			{
				try
				{
					// To open a pipe only for writing would wait for a reader.
					FlushToDisk(path, FileAccess.ReadWrite);
					return;
				}
				catch (UnauthorizedAccessException)
				{
					// The user may not read it.
				}
			}
			FlushToDisk(path, FileAccess.Write);
		}

		private static void FlushToDisk(string path, FileAccess access)
		{
			using (var stream = new FileStream(path, FileMode.Open, access, FileShare.Read))
				stream.Flush(true);
		}

		/// <summary>
		/// Puts a replacement in place of a file that is already there, in a single step if the file
		/// system can do that.
		/// </summary>
		private static void ReplaceExisting(string tempPath, string targetPath)
		{
			try
			{
				RetryUtility.Retry(() =>
				{
					// File.Replace will not do on Windows: it renames the target out of the way first,
					// even if no backup is asked for, and a process killed at that moment leaves
					// nothing at the target's path. On Unix, without a backup, it is a single rename.
					if (Platform.IsWindows)
						WindowsFileReplacement.RenameOver(tempPath, WindowsFileReplacement.UseNameOnDisk(targetPath));
					else
						File.Replace(tempPath, targetPath, null);
				}, memo: $"Replace {targetPath}");
			}
			catch (Exception e) when (e is IOException || e is NotSupportedException
				|| e is UnauthorizedAccessException)
			{
				ReplaceByCopying(tempPath, targetPath);
			}
		}

		/// <summary>
		/// Copies a replacement over the target. That truncates the target before the first byte
		/// arrives, so its contents are put aside first, and go back if the copy fails.
		/// </summary>
		private static void ReplaceByCopying(string tempPath, string targetPath)
		{
			if (!File.Exists(targetPath)) // another process can have deleted it
			{
				RobustFile.Move(tempPath, targetPath);
				return;
			}

			string backupPath = GetTempPath(targetPath, "bak");
			try
			{
				if (Platform.IsWindows)
				{
					// Before the contents go in, so that nobody can read them who could not before.
					File.Create(backupPath).Dispose();
					WindowsFileReplacement.TryCopyAccessRules(targetPath, backupPath);
				}
				RobustFile.Copy(targetPath, backupPath, true);
			}
			catch
			{
				// The target is untouched, and the backup may be incomplete.
				DeleteIfPresent(backupPath);
				throw;
			}

			try
			{
				RobustFile.Copy(tempPath, targetPath, true);
			}
			catch
			{
				RestoreDisplacedContents(backupPath, targetPath);
				throw;
			}

			DeleteIfPresent(tempPath);
			DeleteIfPresent(backupPath);
		}

		/// <summary>
		/// Puts back the contents a failed swap displaced. A backup that survives this means the
		/// target was changed and could not be put back, so it is the only remaining copy of what was
		/// there; every other outcome leaves none behind.
		/// </summary>
		internal static void RestoreDisplacedContents(string backupPath, string targetPath)
		{
			try
			{
				// A copy refused before it wrote anything leaves the target as it was, and the backup
				// is then only a duplicate. Keeping it would leave another one behind on every save.
				if (File.Exists(targetPath)
					&& File.ReadAllBytes(targetPath).SequenceEqual(File.ReadAllBytes(backupPath)))
					RobustFile.Delete(backupPath);
				else
					RobustFile.Move(backupPath, targetPath, overWrite: true);
			}
			catch (Exception e)
			{
				Trace.TraceError(
					$"Could not put the previous contents of \"{targetPath}\" back: {e.Message}");
			}
		}

		/// <summary>
		/// Removes a temporary or backup file that is no longer needed, if it is there. A failure is
		/// only traced, because nothing reads a file at this path.
		/// </summary>
		public static void DeleteIfPresent(string tempPath)
		{
			try
			{
				if (!File.Exists(tempPath))
					return;
				try
				{
					RobustFile.Delete(tempPath);
				}
				catch (UnauthorizedAccessException) when (Platform.IsWindows)
				{
					// The folder lets this user create files but not delete them.
					WindowsFileReplacement.AllowOwnerEverything(tempPath);
					RobustFile.Delete(tempPath);
				}
			}
			catch (Exception e)
			{
				Trace.TraceInformation($"Could not remove the temporary file \"{tempPath}\": {e.Message}");
			}
		}
	}
}
