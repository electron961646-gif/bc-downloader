using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AZDownloader
{
	internal static class Program
	{
		public const string AppName = "A-Z Downloader";

		public const string Version = "1.3.6";

		private const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";

		[STAThread]
		private static int Main(string[] args)
		{
			try
			{
				NativeMethods.SetProcessDPIAware();
			}
			catch (Exception)
			{
			}
			ServicePointManager.DefaultConnectionLimit = 256;
			ThreadPool.SetMinThreads(48, 48);
			ServicePointManager.Expect100Continue = false;
			ServicePointManager.UseNagleAlgorithm = false;
			try
			{
				ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
			}
			catch
			{
			}
			try
			{
				ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls13;
			}
			catch
			{
			}
			bool createdNew;
			using (new Mutex(initiallyOwned: true, "Local\\AZDownloader.SingleInstance", out createdNew))
			{
				if (args.Contains("--quit"))
				{
					if (!createdNew)
					{
						BrowserBridge.Send(Settings.Load().BridgePort, "/quit", "");
					}
					return 0;
				}
				if (!createdNew)
				{
					ForwardToRunningInstance(args);
					return 0;
				}
				Application.EnableVisualStyles();
				Application.SetCompatibleTextRenderingDefault(defaultValue: false);
				Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
				{
					LogCrash(e.Exception);
					MessageBox.Show(e.Exception.Message, "A-Z Downloader", MessageBoxButtons.OK, MessageBoxIcon.Error);
				};
				AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
				{
					LogCrash(e.ExceptionObject as Exception);
				};
				Application.Run(new MainForm(args));
			}
			return 0;
		}

		private static void LogCrash(Exception ex)
		{
			if (ex == null)
			{
				return;
			}
			try
			{
				string text = Path.Combine(Settings.DataDir, "crash.log");
				if (File.Exists(text) && new FileInfo(text).Length > 1048576)
				{
					File.Delete(text);
				}
				File.AppendAllText(text, string.Concat(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), "  " + Version + "\r\n", ex, "\r\n\r\n"));
			}
			catch (Exception)
			{
			}
		}

		public static string[] ConvertArgs(string[] args)
		{
			int num = Array.IndexOf(args, "--convert");
			if (num >= 0)
			{
				return (from a in args.Skip(num + 1)
					where !a.StartsWith("--")
					select a).ToArray();
			}
			return null;
		}

		private static void ForwardToRunningInstance(string[] args)
		{
			int bridgePort = Settings.Load().BridgePort;
			string[] array = ConvertArgs(args);
			if (array != null)
			{
				BrowserBridge.Send(bridgePort, "/convert", Json.Serialize(new Dictionary<string, object> { { "files", array } }));
				return;
			}
			string text = args.FirstOrDefault(Util.IsSupportedUrl);
			if (text != null)
			{
				BrowserBridge.Send(bridgePort, "/add", Json.Serialize(new Dictionary<string, string> { { "url", text } }));
			}
			else
			{
				BrowserBridge.Send(bridgePort, "/show", "");
			}
		}

		public static bool IsStartWithWindows()
		{
			try
			{
				using (RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run"))
				{
					return registryKey != null && registryKey.GetValue("AZDownloader") != null;
				}
			}
			catch (Exception)
			{
				return false;
			}
		}

		public static void SetStartWithWindows(bool enabled)
		{
			try
			{
				using (RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run", writable: true) ?? Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run"))
				{
					if (enabled)
					{
						registryKey.SetValue("AZDownloader", "\"" + Application.ExecutablePath + "\" --tray");
					}
					else if (registryKey.GetValue("AZDownloader") != null)
					{
						registryKey.DeleteValue("AZDownloader");
					}
				}
			}
			catch (Exception)
			{
			}
		}
	}
}
