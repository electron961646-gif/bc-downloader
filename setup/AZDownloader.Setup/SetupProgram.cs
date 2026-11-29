using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AZDownloader.Setup
{
	internal static class SetupProgram
	{
		public const string AppName = "A-Z Downloader";

		public const string Publisher = "A-Z Downloader";

		public const string ExeName = "AZDownloader.exe";

		public const string UninstallKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\AZDownloader";

		public const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";

		public const string ConvertVerb = "AZDownloaderConvert";

		public static readonly string[] MediaExtensions = new string[32]
		{
			".mp4", ".mkv", ".webm", ".avi", ".mov", ".wmv", ".flv", ".m4v", ".mpg", ".mpeg",
			".3gp", ".ogv", ".vob", ".ts", ".m2ts", ".mts", ".m2t", ".tp", ".trp", ".mp3",
			".m4a", ".aac", ".wav", ".flac", ".ogg", ".opus", ".wma", ".aiff", ".ac3", ".amr",
			".wv", ".mka"
		};

		public static string StartMenuShortcut => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "A-Z Downloader.lnk");

		public static string DesktopShortcut => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "A-Z Downloader.lnk");

		public static string DataDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AZDownloader");

		public static Icon AppIcon
		{
			get
			{
				try
				{
					return Icon.ExtractAssociatedIcon(Application.ExecutablePath);
				}
				catch (Exception)
				{
					return SystemIcons.Application;
				}
			}
		}

		public static string VerbKey(string ext)
		{
			return "Software\\Classes\\SystemFileAssociations\\" + ext + "\\shell\\AZDownloaderConvert";
		}

		[DllImport("user32.dll")]
		private static extern bool SetProcessDPIAware();

		[STAThread]
		private static int Main(string[] args)
		{
			try
			{
				SetProcessDPIAware();
			}
			catch (Exception)
			{
			}
			try
			{
				ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
			}
			catch (Exception)
			{
			}
			Application.EnableVisualStyles();
			Application.SetCompatibleTextRenderingDefault(defaultValue: false);
			bool flag = args.Any((string a) => a.Equals("/S", StringComparison.OrdinalIgnoreCase));
			string text = ParseDirArg(args);
			try
			{
				if (args.Any((string a) => a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase)))
				{
					return Uninstaller.Run(args, flag);
				}
				if (flag)
				{
					string dir = text ?? Installer.DefaultDir;
					if (!IsDirWritable(dir))
					{
						dir = Installer.PerUserDir;
					}
					// Silent install is also how the app updates itself: keep the user's choices as they were.
					bool update = args.Any((string a) => a.Equals("/run", StringComparison.OrdinalIgnoreCase));
					bool startup = false;
					try
					{
						using (Microsoft.Win32.RegistryKey key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey))
						{
							startup = key != null && key.GetValue("AZDownloader") != null;
						}
					}
					catch (Exception)
					{
					}
					Installer.Install(dir, desktopShortcut: !update || File.Exists(DesktopShortcut), startWithWindows: startup, null);
					if (update)
					{
						try
						{
							Process.Start(new ProcessStartInfo(Path.Combine(Installer.ResolveInstallDir(dir), "AZDownloader.exe"), "--updated") { UseShellExecute = false });
						}
						catch (Exception)
						{
						}
					}
					return 0;
				}
				Application.Run(new InstallerForm(text));
				return 0;
			}
			catch (Exception ex3)
			{
				if (!flag)
				{
					MessageBox.Show(ex3.Message, "A-Z Downloader Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
				}
				return 1;
			}
		}

		public static void CloseRunningApp(string installDir)
		{
			string text = Path.Combine(installDir, "AZDownloader.exe");
			if (File.Exists(text))
			{
				try
				{
					ProcessStartInfo processStartInfo = new ProcessStartInfo(text, "--quit");
					processStartInfo.UseShellExecute = false;
					using (Process process = Process.Start(processStartInfo))
					{
						process.WaitForExit(5000);
					}
				}
				catch (Exception)
				{
				}
			}
			DateTime dateTime = DateTime.UtcNow.AddSeconds(8.0);
			while (DateTime.UtcNow < dateTime && Process.GetProcessesByName("AZDownloader").Length > 0)
			{
				Thread.Sleep(200);
			}
			Process[] processesByName = Process.GetProcessesByName("AZDownloader");
			foreach (Process process2 in processesByName)
			{
				try
				{
					process2.Kill();
					process2.WaitForExit(3000);
				}
				catch (Exception)
				{
				}
			}
		}

		public static bool IsProtectedFolder(string dir)
		{
			string a = Path.GetFullPath(dir).TrimEnd('\\');
			Environment.SpecialFolder[] array = new Environment.SpecialFolder[15]
			{
				Environment.SpecialFolder.UserProfile,
				Environment.SpecialFolder.MyDocuments,
				Environment.SpecialFolder.Desktop,
				Environment.SpecialFolder.DesktopDirectory,
				Environment.SpecialFolder.LocalApplicationData,
				Environment.SpecialFolder.ApplicationData,
				Environment.SpecialFolder.ProgramFiles,
				Environment.SpecialFolder.ProgramFilesX86,
				Environment.SpecialFolder.Windows,
				Environment.SpecialFolder.System,
				Environment.SpecialFolder.MyMusic,
				Environment.SpecialFolder.MyVideos,
				Environment.SpecialFolder.MyPictures,
				Environment.SpecialFolder.Programs,
				Environment.SpecialFolder.StartMenu
			};
			Environment.SpecialFolder[] array2 = array;
			foreach (Environment.SpecialFolder folder in array2)
			{
				string folderPath = Environment.GetFolderPath(folder);
				if (!string.IsNullOrEmpty(folderPath) && string.Equals(a, folderPath.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}
			}
			string b = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
			string b2 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs");
			if (!string.Equals(a, b, StringComparison.OrdinalIgnoreCase) && !string.Equals(a, b2, StringComparison.OrdinalIgnoreCase))
			{
				return string.Equals(a, Path.GetTempPath().TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}

		private static string ParseDirArg(string[] args)
		{
			string commandLine = Environment.CommandLine;
			int num = commandLine.IndexOf(" /D=", StringComparison.OrdinalIgnoreCase);
			if (num >= 0)
			{
				string text = commandLine.Substring(num + 4).Trim().Trim('"');
				if (text.Length > 0)
				{
					return text;
				}
			}
			return (from a in args
				where a.StartsWith("/D=", StringComparison.OrdinalIgnoreCase)
				select a.Substring(3)).FirstOrDefault();
		}

		public static string ExistingInstallDir()
		{
			using (RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\AZDownloader"))
			{
				string text = ((registryKey == null) ? null : (registryKey.GetValue("InstallLocation") as string));
				return string.IsNullOrEmpty(text) ? null : text;
			}
		}

		public static bool IsDirWritable(string dir)
		{
			try
			{
				dir = Path.GetFullPath(dir);
				string text = dir;
				while (!Directory.Exists(text))
				{
					string directoryName = Path.GetDirectoryName(text);
					if (string.IsNullOrEmpty(directoryName) || directoryName == text)
					{
						return false;
					}
					text = directoryName;
				}
				string path = Path.Combine(text, ".azdl-write-test-" + Guid.NewGuid().ToString("N").Substring(0, 8));
				File.WriteAllText(path, "");
				File.Delete(path);
				return true;
			}
			catch (Exception)
			{
				return false;
			}
		}

		public static void CreateShortcut(string path, string target, string arguments, string description)
		{
			Type typeFromProgID = Type.GetTypeFromProgID("WScript.Shell");
			dynamic val = Activator.CreateInstance(typeFromProgID);
			try
			{
				dynamic val2 = val.CreateShortcut(path);
				val2.TargetPath = target;
				val2.Arguments = arguments ?? "";
				val2.WorkingDirectory = Path.GetDirectoryName(target);
				val2.IconLocation = target + ",0";
				val2.Description = description;
				val2.Save();
				Marshal.FinalReleaseComObject(val2);
			}
			finally
			{
				Marshal.FinalReleaseComObject(val);
			}
		}
	}
}
