// Copyright (c) 2026 SIL Global
// This software is licensed under the MIT License (http://opensource.org/licenses/MIT)

using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

namespace SIL.Tests.IO
{
	/// <summary>
	/// Denies the current user some rights to a file or folder on Windows until it is disposed.
	/// </summary>
	internal sealed class DeniedAccess : IDisposable
	{
		private readonly string _path;
		private readonly FileSystemAccessRule _rule;

		internal DeniedAccess(string path, FileSystemRights rights,
			InheritanceFlags inheritance = InheritanceFlags.None)
		{
			_path = path;
			_rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User, rights, inheritance,
				PropagationFlags.None, AccessControlType.Deny);
			Change(security => security.AddAccessRule(_rule));
		}

		public void Dispose()
		{
			Change(security => security.RemoveAccessRule(_rule));
		}

		private void Change(Action<FileSystemSecurity> change)
		{
			if (Directory.Exists(_path))
			{
				var folder = new DirectoryInfo(_path);
				var security = folder.GetAccessControl();
				change(security);
				folder.SetAccessControl(security);
			}
			else
			{
				var file = new FileInfo(_path);
				var security = file.GetAccessControl();
				change(security);
				file.SetAccessControl(security);
			}
		}
	}
}
