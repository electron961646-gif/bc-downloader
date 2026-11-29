using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AZDownloader.Setup
{
	internal static class Installer
	{
		public const string ManifestName = "install.manifest";

		public static string PerUserDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "A-Z Downloader");

		public static string DefaultDir
		{
			get
			{
				string text = SetupProgram.ExistingInstallDir();
				if (!string.IsNullOrEmpty(text) && SetupProgram.IsDirWritable(text))
				{
					return text;
				}
				return PerUserDir;
			}
		}

		public static string ResolveInstallDir(string dir)
		{
			dir = Path.GetFullPath(dir.Trim().Trim('"')).TrimEnd('\\');
			if (Path.GetPathRoot(dir).TrimEnd('\\').Equals(dir, StringComparison.OrdinalIgnoreCase) || SetupProgram.IsProtectedFolder(dir))
			{
				return Path.Combine(dir + "\\", "A-Z Downloader");
			}
			if (Directory.Exists(dir) && Directory.EnumerateFileSystemEntries(dir).Any() && !File.Exists(Path.Combine(dir, "AZDownloader.exe")))
			{
				return Path.Combine(dir, "A-Z Downloader");
			}
			return dir;
		}

		public static void Install(string dir, bool desktopShortcut, bool startWithWindows, Action<int, string> progress)
		{
			Action<int, string> action = progress ?? ((Action<int, string>)delegate
			{
			});
			dir = ResolveInstallDir(dir);
			List<string> list = new List<string>();
			action(2, "Closing A-Z Downloader if it is running...");
			SetupProgram.CloseRunningApp(dir);
			Directory.CreateDirectory(dir);
			action(5, "Copying files...");
			using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
			{
				using (ZipArchive zipArchive = new ZipArchive(stream, ZipArchiveMode.Read))
				{
					long val = zipArchive.Entries.Sum((ZipArchiveEntry e) => e.Length);
					long num = 0L;
					string text = dir.TrimEnd('\\') + "\\";
					foreach (ZipArchiveEntry entry in zipArchive.Entries)
					{
						string fullPath = Path.GetFullPath(Path.Combine(dir, entry.FullName));
						if (fullPath.StartsWith(text, StringComparison.OrdinalIgnoreCase))
						{
							if (entry.FullName.EndsWith("/"))
							{
								Directory.CreateDirectory(fullPath);
								continue;
							}
							Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
							entry.ExtractToFile(fullPath, overwrite: true);
							list.Add(fullPath.Substring(text.Length));
							num += entry.Length;
							action(5 + (int)(55 * num / Math.Max(1L, val)), "Copying " + entry.FullName);
						}
					}
				}
			}
			action(88, "Creating the uninstaller...");
			string text2 = Path.Combine(dir, "uninstall.exe");
			if (!string.Equals(Path.GetFullPath(Application.ExecutablePath), text2, StringComparison.OrdinalIgnoreCase))
			{
				File.Copy(Application.ExecutablePath, text2, overwrite: true);
			}
			list.Add("uninstall.exe");
			File.WriteAllLines(Path.Combine(dir, "install.manifest"), list.Distinct(StringComparer.OrdinalIgnoreCase));
			action(92, "Creating shortcuts...");
			string text3 = Path.Combine(dir, "AZDownloader.exe");
			SetupProgram.CreateShortcut(SetupProgram.StartMenuShortcut, text3, null, "Download manager and converter");
			if (desktopShortcut)
			{
				SetupProgram.CreateShortcut(SetupProgram.DesktopShortcut, text3, null, "Download manager and converter");
			}
			else if (File.Exists(SetupProgram.DesktopShortcut))
			{
				File.Delete(SetupProgram.DesktopShortcut);
			}
			action(96, "Registering with Windows...");
			using (RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run"))
			{
				if (startWithWindows)
				{
					registryKey.SetValue("AZDownloader", "\"" + text3 + "\" --tray");
				}
				else if (registryKey.GetValue("AZDownloader") != null)
				{
					registryKey.DeleteValue("AZDownloader");
				}
			}
			string[] mediaExtensions = SetupProgram.MediaExtensions;
			foreach (string ext in mediaExtensions)
			{
				using (RegistryKey registryKey2 = Registry.CurrentUser.CreateSubKey(SetupProgram.VerbKey(ext)))
				{
					registryKey2.SetValue("", "Convert with A-Z Downloader");
					registryKey2.SetValue("Icon", text3 + ",0");
					using (RegistryKey registryKey3 = registryKey2.CreateSubKey("command"))
					{
						registryKey3.SetValue("", "\"" + text3 + "\" --convert \"%1\"");
					}
				}
			}
			long num3 = new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Sum((FileInfo f) => f.Length) / 1024;
			using (RegistryKey registryKey4 = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\AZDownloader"))
			{
				registryKey4.SetValue("DisplayName", "A-Z Downloader");
				registryKey4.SetValue("DisplayVersion", "1.3.4");
				registryKey4.SetValue("Publisher", "A-Z Downloader");
				registryKey4.SetValue("DisplayIcon", text3 + ",0");
				registryKey4.SetValue("InstallLocation", dir);
				registryKey4.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
				registryKey4.SetValue("UninstallString", "\"" + text2 + "\" /uninstall");
				registryKey4.SetValue("QuietUninstallString", "\"" + text2 + "\" /uninstall /S");
				registryKey4.SetValue("EstimatedSize", (int)num3, RegistryValueKind.DWord);
				registryKey4.SetValue("NoModify", 1, RegistryValueKind.DWord);
				registryKey4.SetValue("NoRepair", 1, RegistryValueKind.DWord);
			}
			action(100, "Done.");
		}
	}
}
