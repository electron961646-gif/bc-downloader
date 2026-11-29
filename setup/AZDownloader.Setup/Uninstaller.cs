using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AZDownloader.Setup
{
	internal static class Uninstaller
	{
		public static int Run(string[] args, bool silent)
		{
			bool flag = args.Any((string a) => a.Equals("/temp", StringComparison.OrdinalIgnoreCase));
			string fullPath = Path.GetFullPath(Application.ExecutablePath);
			string text = (from a in args
				where a.StartsWith("/dir=", StringComparison.OrdinalIgnoreCase)
				select a.Substring(5).Trim('"')).FirstOrDefault();
			string text2 = text ?? SetupProgram.ExistingInstallDir() ?? (flag ? null : Path.GetDirectoryName(fullPath));
			if (text2 == null || !IsInstallFolder(text2))
			{
				if (!silent)
				{
					MessageBox.Show("A-Z Downloader is not installed for this Windows account.", "A-Z Downloader", MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
				}
				if (flag)
				{
					ScheduleSelfDelete(fullPath);
				}
				return 1;
			}
			text2 = Path.GetFullPath(text2).TrimEnd('\\');
			if (!flag && fullPath.StartsWith(text2 + "\\", StringComparison.OrdinalIgnoreCase))
			{
				string text3 = Path.Combine(Path.GetTempPath(), "azdl-uninstall-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".exe");
				File.Copy(fullPath, text3, overwrite: true);
				Process.Start(text3, "/uninstall /temp \"/dir=" + text2 + "\"" + (silent ? " /S" : ""));
				return 0;
			}
			bool flag2 = false;
			if (!silent)
			{
				using (UninstallForm uninstallForm = new UninstallForm())
				{
					if (uninstallForm.ShowDialog() != DialogResult.OK)
					{
						ScheduleSelfDelete(fullPath);
						return 1;
					}
					flag2 = uninstallForm.RemoveData;
				}
			}
			SetupProgram.CloseRunningApp(text2);
			TryDeleteFile(SetupProgram.StartMenuShortcut);
			TryDeleteFile(SetupProgram.DesktopShortcut);
			using (RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run", writable: true))
			{
				if (registryKey != null && registryKey.GetValue("AZDownloader") != null)
				{
					registryKey.DeleteValue("AZDownloader");
				}
			}
			string[] mediaExtensions = SetupProgram.MediaExtensions;
			foreach (string ext in mediaExtensions)
			{
				Registry.CurrentUser.DeleteSubKeyTree(SetupProgram.VerbKey(ext), throwOnMissingSubKey: false);
			}
			Registry.CurrentUser.DeleteSubKeyTree("Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\AZDownloader", throwOnMissingSubKey: false);
			RemoveInstallFolder(text2);
			if (flag2)
			{
				DeleteDirectory(SetupProgram.DataDir);
			}
			if (!silent)
			{
				MessageBox.Show("A-Z Downloader was removed." + (flag2 ? "" : ("\n\nYour settings and download list were kept in " + SetupProgram.DataDir + ".")), "A-Z Downloader", MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
			}
			if (flag)
			{
				ScheduleSelfDelete(fullPath);
			}
			return 0;
		}

		public static bool IsInstallFolder(string dir)
		{
			try
			{
				string text = Path.GetFullPath(dir).TrimEnd('\\');
				if (Path.GetPathRoot(text).TrimEnd('\\').Equals(text, StringComparison.OrdinalIgnoreCase))
				{
					return false;
				}
				if (SetupProgram.IsProtectedFolder(text))
				{
					return false;
				}
				return File.Exists(Path.Combine(text, "AZDownloader.exe")) || File.Exists(Path.Combine(text, "install.manifest"));
			}
			catch (Exception)
			{
				return false;
			}
		}

		public static void RemoveInstallFolder(string dir)
		{
			if (!IsInstallFolder(dir))
			{
				return;
			}
			string root = Path.GetFullPath(dir).TrimEnd('\\') + "\\";
			string path = Path.Combine(root, "install.manifest");
			List<string> list = new List<string>();
			if (File.Exists(path))
			{
				list.AddRange(from l in File.ReadAllLines(path)
					where l.Trim().Length > 0
					select l);
			}
			else
			{
				list.AddRange(new string[3] { "AZDownloader.exe", "uninstall.exe", "README.md" });
			}
			string[] array = new string[2] { "tools", "extension" };
			foreach (string path2 in array)
			{
				string path3 = Path.Combine(root, path2);
				if (Directory.Exists(path3))
				{
					list.AddRange(from f in Directory.GetFiles(path3, "*", SearchOption.AllDirectories)
						select f.Substring(root.Length));
				}
			}
			list.Add("install.manifest");
			for (int num2 = 0; num2 < 5; num2++)
			{
				bool flag = true;
				foreach (string item in list)
				{
					string fullPath = Path.GetFullPath(Path.Combine(root, item));
					if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
					{
						continue;
					}
					try
					{
						if (File.Exists(fullPath))
						{
							File.Delete(fullPath);
						}
					}
					catch (Exception)
					{
						flag = false;
					}
				}
				if (flag)
				{
					break;
				}
				Thread.Sleep(500);
			}
			RemoveEmptyFolders(root.TrimEnd('\\'));
		}

		private static void RemoveEmptyFolders(string dir)
		{
			try
			{
				string[] directories = Directory.GetDirectories(dir);
				foreach (string dir2 in directories)
				{
					RemoveEmptyFolders(dir2);
				}
				if (!Directory.EnumerateFileSystemEntries(dir).Any())
				{
					Directory.Delete(dir);
				}
			}
			catch (Exception)
			{
			}
		}

		private static void DeleteDirectory(string dir)
		{
			for (int i = 0; i < 5; i++)
			{
				if (!Directory.Exists(dir))
				{
					break;
				}
				try
				{
					Directory.Delete(dir, recursive: true);
				}
				catch (Exception)
				{
					Thread.Sleep(500);
				}
			}
		}

		private static void TryDeleteFile(string path)
		{
			try
			{
				if (File.Exists(path))
				{
					File.Delete(path);
				}
			}
			catch (Exception)
			{
			}
		}

		private static void ScheduleSelfDelete(string path)
		{
			try
			{
				ProcessStartInfo processStartInfo = new ProcessStartInfo("cmd.exe", "/c ping 127.0.0.1 -n 3 > nul & del /f /q \"" + path + "\"");
				processStartInfo.CreateNoWindow = true;
				processStartInfo.UseShellExecute = false;
				processStartInfo.WindowStyle = ProcessWindowStyle.Hidden;
				Process.Start(processStartInfo);
			}
			catch (Exception)
			{
			}
		}
	}
}
