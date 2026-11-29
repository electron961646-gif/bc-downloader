using System;
using System.IO;

namespace AZDownloader
{
	// Plain text log in %LOCALAPPDATA%\AZDownloader\logs\app.log (Help > Open log folder), so a problem on
	// the user's PC can be seen afterwards: requests from the browser, yt-dlp results, updates.
	internal static class Log
	{
		private static readonly object gate = new object();

		public static string Folder => Path.Combine(Settings.DataDir, "logs");

		public static string FilePath => Path.Combine(Folder, "app.log");

		public static void Write(string text)
		{
			try
			{
				lock (gate)
				{
					Directory.CreateDirectory(Folder);
					FileInfo fileInfo = new FileInfo(FilePath);
					if (fileInfo.Exists && fileInfo.Length > 2097152)
					{
						string text2 = Path.Combine(Folder, "app.old.log");
						Util.TryDelete(text2);
						File.Move(FilePath, text2);
					}
					File.AppendAllText(FilePath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + Program.Version + "  " + text + Environment.NewLine);
				}
			}
			catch (Exception)
			{
			}
		}

		public static string Short(string url)
		{
			if (string.IsNullOrEmpty(url))
			{
				return "";
			}
			if (!Uri.TryCreate(url, UriKind.Absolute, out Uri result))
			{
				return (url.Length > 80) ? url.Substring(0, 80) : url;
			}
			string text = result.Host + result.AbsolutePath;
			return (text.Length > 100) ? text.Substring(0, 100) : text;
		}
	}
}
