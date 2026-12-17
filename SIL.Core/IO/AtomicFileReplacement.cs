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
	internal static class AtomicFileReplacement
	{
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
		internal static void Write(string path, Action<Stream> writeContents)
		{
			// Waiting here for a locked file keeps it from being waited for again at each later step.
			if (RetryUtility.Retry(() => CanBeSwappedIn(path), memo: $"Write {path}"))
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
				using (var stream = RobustFile.Create(path))
					writeContents(stream);
			}, memo: $"Write {path}");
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
				// original. (On Windows, the swap copies the access rules.)
				if (Platform.IsUnix && File.Exists(path) && !UnixFileReplacement.TryCopyOwnerAndMode(path, tempPath))
					return false;

				writeContents(stream);
				// All the way to the disk, so that a power failure after the swap cannot lose them.
				stream.Flush(true);
			}
			return true;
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
		internal static string GetTempPath(string targetPath, string extension)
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
		internal static void SwapIntoPlace(string tempPath, string targetPath)
		{
			// The replacement was created under whatever mask the caller intended, so its permission
			// bits are the ones to keep, and a swap done by copying does not. Read them before the
			// swap consumes it, and put them back afterwards.
			bool replacementMode = UnixFilePermissions.TryGetMode(tempPath, out uint mode);

			if (File.Exists(targetPath))
			{
				ReplaceExisting(tempPath, targetPath);
			}
			else
			{
				try
				{
					RobustFile.Move(tempPath, targetPath);
				}
				catch (IOException) when (File.Exists(targetPath))
				{
					// Another process created it after the check above.
					ReplaceExisting(tempPath, targetPath);
				}
				catch (UnauthorizedAccessException)
				{
					// The folder lets this user create files but not rename or delete them, so the
					// temporary file has to stay.
					RobustFile.Copy(tempPath, targetPath, true);
					DeleteIfPresent(tempPath);
				}
			}

			if (replacementMode)
				UnixFilePermissions.TrySetMode(targetPath, mode);
			UnixFileReplacement.FlushDirectory(Path.GetDirectoryName(Path.GetFullPath(targetPath)));
		}

		/// <summary>
		/// Does what File.Replace does on Windows, but without its moment when there is no file at the
		/// destination. Returns false, with nothing changed, if only File.Replace can do it or report
		/// what is wrong.
		/// </summary>
		internal static bool TryReplaceOnWindows(string sourcePath, string destinationPath,
			string backupPath)
		{
			try
			{
				if (!CanReplaceOnWindows(sourcePath, destinationPath, backupPath))
					return false;
				if (backupPath != null)
				{
					File.Copy(destinationPath, backupPath, true);
					FlushToDisk(backupPath);
					WindowsFileReplacement.CopyAccessRules(destinationPath, backupPath);
				}
				// The rename reaches the disk at once, so the contents must be there before it.
				FlushToDisk(sourcePath);
				WindowsFileReplacement.RenameOver(sourcePath, destinationPath);
				return true;
			}
			catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
			{
				return false;
			}
		}

		/// <summary>
		/// Gets whether a rename can replace a file without losing anything. This has to be known
		/// before the previous backup is overwritten.
		/// </summary>
		/// <exception cref="IOException">The destination is in use.</exception>
		private static bool CanReplaceOnWindows(string sourcePath, string destinationPath,
			string backupPath)
		{
			bool IsSource(string path) => string.Equals(Path.GetFullPath(path),
				Path.GetFullPath(sourcePath), StringComparison.OrdinalIgnoreCase);

			// A rename would replace a link itself, and would lose encryption and alternate streams.
			const FileAttributes unsuitable = FileAttributes.ReparsePoint | FileAttributes.Encrypted;
			return File.Exists(sourcePath) && File.Exists(destinationPath)
				&& !IsSource(destinationPath) && (backupPath == null || !IsSource(backupPath))
				&& string.Equals(Path.GetPathRoot(Path.GetFullPath(sourcePath)),
					Path.GetPathRoot(Path.GetFullPath(destinationPath)), StringComparison.OrdinalIgnoreCase)
				&& (File.GetAttributes(destinationPath) & unsuitable) == 0
				&& WindowsFileReplacement.CanBeReplaced(destinationPath)
				&& !WindowsFileReplacement.HasAlternateStreams(destinationPath);
		}

		private static void FlushToDisk(string path)
		{
			using (var stream = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.Read))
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
						WindowsFileReplacement.RenameOver(tempPath, targetPath);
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
		internal static void DeleteIfPresent(string tempPath)
		{
			try
			{
				if (File.Exists(tempPath))
					RobustFile.Delete(tempPath);
			}
			catch (Exception e)
			{
				Trace.TraceInformation($"Could not remove the temporary file \"{tempPath}\": {e.Message}");
			}
		}
	}
}
