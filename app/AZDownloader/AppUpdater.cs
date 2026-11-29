using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;

namespace AZDownloader
{
	// Keeps the whole app up to date without the user doing anything:
	//  - the app itself (and its browser extension) from the GitHub releases of Settings.UpdateRepo,
	//    checked once a week and right away when video downloads keep failing;
	//  - FFmpeg and Deno once a month (yt-dlp is handled daily by YtDlpUpdater).
	// Every download is checked against the publisher's SHA-256 before anything is replaced.
	internal static class AppUpdater
	{
		public class Release
		{
			public string Version;

			public string SetupPath;

			public string Notes;
		}

		private static readonly object gate = new object();

		// What the updater is doing right now (shown by the update window; works for background checks too).
		public static volatile string Status = "";

		public static volatile int Percent = -1;

		public static volatile bool Working;

		// True while the user is downloading or the browser is asking about videos: background updates then
		// wait, so they never slow down what the user is doing.
		public static Func<bool> UserBusy = () => false;

		[ThreadStatic]
		private static bool manualRun;

		private static void Report(string text, int percent)
		{
			Status = text;
			Percent = percent;
		}

		private static string Sha256Of(string path)
		{
			using (SHA256 sha = SHA256.Create())
			{
				using (FileStream stream = File.OpenRead(path))
				{
					return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
				}
			}
		}

		private static void WaitWhileUserBusy(string label)
		{
			while (!manualRun && UserBusy())
			{
				Report(label + " (paused while you are downloading)", -1);
				Thread.Sleep(5000);
			}
		}

		private static void DownloadWithProgress(string url, string path, string label)
		{
			WaitWhileUserBusy(label);
			HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
			req.UserAgent = "A-Z Downloader/" + Program.Version;
			req.AllowAutoRedirect = true;
			req.Timeout = 60000;
			req.ReadWriteTimeout = 60000;
			string part = path + ".part";
			using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
			{
				long total = resp.ContentLength;
				using (Stream input = resp.GetResponseStream())
				{
					using (FileStream output = File.Create(part))
					{
						byte[] buffer = new byte[262144];
						long done = 0L;
						int lastPercent = -2;
						int n;
						while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
						{
							output.Write(buffer, 0, n);
							done += n;
							if (!manualRun && UserBusy())
							{
								WaitWhileUserBusy(label);
							}
							int pct = (total > 0) ? (int)(done * 100 / total) : -1;
							if (pct != lastPercent)
							{
								lastPercent = pct;
								Report(label + "  " + (done / 1048576) + " MB" + ((total > 0) ? (" / " + (total / 1048576) + " MB") : ""), pct);
							}
						}
					}
				}
			}
			Util.TryDelete(path);
			File.Move(part, path);
		}

		private static readonly List<DateTime> failures = new List<DateTime>();

		private static DateTime lastForced = DateTime.MinValue;

		private static string StampPath(string name)
		{
			return Path.Combine(Settings.DataDir, "update-" + name + ".txt");
		}

		private static bool Due(string name, TimeSpan every)
		{
			try
			{
				string path = StampPath(name);
				return !File.Exists(path) || DateTime.UtcNow - File.GetLastWriteTimeUtc(path) > every;
			}
			catch (Exception)
			{
				return true;
			}
		}

		private static void Stamp(string name, string text)
		{
			try
			{
				File.WriteAllText(StampPath(name), DateTime.Now.ToString("u") + "\r\n" + text);
			}
			catch (Exception)
			{
			}
		}

		// A video failed: after a few failures in a short time, look for a fix right away.
		public static bool ReportFailure()
		{
			lock (failures)
			{
				failures.Add(DateTime.UtcNow);
				failures.RemoveAll((DateTime t) => DateTime.UtcNow - t > TimeSpan.FromHours(6));
				if (failures.Count >= 3 && DateTime.UtcNow - lastForced > TimeSpan.FromHours(12))
				{
					lastForced = DateTime.UtcNow;
					failures.Clear();
					return true;
				}
			}
			return false;
		}

		private static WebClient Client()
		{
			WebClient webClient = new WebClient();
			webClient.Headers[HttpRequestHeader.UserAgent] = "A-Z Downloader/" + Program.Version;
			return webClient;
		}

		public static Version ParseVersion(string text)
		{
			Match match = Regex.Match(text ?? "", "(\\d+)\\.(\\d+)(?:\\.(\\d+))?(?:\\.(\\d+))?");
			if (!match.Success)
			{
				return null;
			}
			return new Version(int.Parse(match.Groups[1].Value), int.Parse(match.Groups[2].Value), match.Groups[3].Success ? int.Parse(match.Groups[3].Value) : 0, match.Groups[4].Success ? int.Parse(match.Groups[4].Value) : 0);
		}

		// Returns a verified, downloaded newer installer, or null. Runs on a background thread.
		public static Release CheckApp(Settings settings, bool force)
		{
			string repo = (settings.UpdateRepo ?? "").Trim().Trim('/');
			if (!settings.AutoUpdateApp || !Regex.IsMatch(repo, "^[\\w.-]+/[\\w.-]+$"))
			{
				return null;
			}
			if (!Monitor.TryEnter(gate))
			{
				if (!force)
				{
					return null;
				}
				Monitor.Enter(gate);
			}
			try
			{
				if (!force && !Due("app", TimeSpan.FromDays(7)))
				{
					return null;
				}
				Working = true;
				manualRun = force;
				Report("Checking for a new version…", -1);
				Stamp("app", "checked " + repo);
				Dictionary<string, object> data;
				using (WebClient webClient = Client())
				{
					webClient.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
					data = Json.ParseObject(webClient.DownloadString((Environment.GetEnvironmentVariable("AZDL_UPDATE_API") ?? "https://api.github.com") + "/repos/" + repo + "/releases/latest"));
				}
				string tag = Json.GetString(data, "tag_name") ?? Json.GetString(data, "name");
				Version latest = ParseVersion(tag);
				Version current = ParseVersion(Program.Version);
				if (latest == null || current == null || latest <= current)
				{
					Stamp("app", "up to date (" + Program.Version + ", latest " + tag + ")");
					Report("You have the latest version (" + Program.Version + ").", 100);
					return null;
				}
				Report("Version " + latest.ToString(3) + " found, downloading…", 0);
				List<Dictionary<string, object>> assets = new List<Dictionary<string, object>>();
				if (data.TryGetValue("assets", out var value) && value is System.Collections.IEnumerable)
				{
					assets = ((System.Collections.IEnumerable)value).OfType<Dictionary<string, object>>().ToList();
				}
				Dictionary<string, object> setup = assets.FirstOrDefault((Dictionary<string, object> a) => Regex.IsMatch(Json.GetString(a, "name") ?? "", "^AZDownloader-Setup.*\\.exe$", RegexOptions.IgnoreCase));
				Dictionary<string, object> sums = assets.FirstOrDefault((Dictionary<string, object> a) => Regex.IsMatch(Json.GetString(a, "name") ?? "", "^SHA256SUMS(\\.txt)?$", RegexOptions.IgnoreCase));
				if (setup == null || sums == null)
				{
					throw new IOException("The release " + tag + " has no installer or no SHA256SUMS file.");
				}
				string setupName = Json.GetString(setup, "name");
				string dir = Path.Combine(Path.GetTempPath(), "AZDownloader-update");
				Directory.CreateDirectory(dir);
				string path = Path.Combine(dir, setupName);
				string expected;
				using (WebClient webClient2 = Client())
				{
					expected = Tools.ExpectedSha256(webClient2.DownloadString(Json.GetString(sums, "browser_download_url")), setupName);
					if (expected == null)
					{
						throw new IOException("SHA256SUMS doesn't list " + setupName + ".");
					}
				}
				if (!File.Exists(path) || !Sha256Of(path).Equals(expected, StringComparison.OrdinalIgnoreCase))
				{
					DownloadWithProgress(Json.GetString(setup, "browser_download_url"), path, "Downloading version " + latest.ToString(3) + "…");
				}
				Report("Checking the download is genuine (SHA-256)…", -1);
				string actual;
				using (SHA256 sha = SHA256.Create())
				{
					using (FileStream stream = File.OpenRead(path))
					{
						actual = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
					}
				}
				if (!actual.Equals(expected, StringComparison.OrdinalIgnoreCase))
				{
					Util.TryDelete(path);
					throw new IOException("The downloaded update doesn't match its checksum; it was not installed.");
				}
				Stamp("app", "downloaded " + tag);
				Log.Write("app update " + tag + " downloaded and verified");
				Report("Version " + latest.ToString(3) + " is ready to install.", 100);
				return new Release
				{
					Version = latest.ToString(3),
					SetupPath = path,
					Notes = Json.GetString(data, "body")
				};
			}
			catch (Exception ex)
			{
				Report("Update failed: " + ex.Message, 0);
				Log.Write("app update check failed: " + ex.Message);
				throw;
			}
			finally
			{
				Working = false;
				Monitor.Exit(gate);
			}
		}

		// FFmpeg and Deno: a fresh official build once a month (only when nothing is using them).
		public static void UpdateComponentsMonthly(Settings settings, Func<bool> idle)
		{
			if (!settings.AutoUpdateVideoEngine)
			{
				return;
			}
			// The installer just brought fresh FFmpeg/Deno: start the monthly clock instead of downloading again.
			if (!File.Exists(StampPath("components")))
			{
				Stamp("components", "installed with the app");
				return;
			}
			if (!Due("components", TimeSpan.FromDays(30)) || UserBusy())
			{
				return;
			}
			Stamp("components", "started");
			string text = "";
			ToolInfo[] array = new ToolInfo[2] { Tools.Deno, Tools.FFmpeg };
			foreach (ToolInfo tool in array)
			{
				if (!Tools.IsInstalled(tool) || !idle())
				{
					continue;
				}
				try
				{
					string before = Tools.GetVersion(tool);
					Tools.Install(tool, settings, delegate
					{
					}, () => false);
					text = text + tool.Name + ": " + before + " -> " + Tools.GetVersion(tool) + "\r\n";
				}
				catch (Exception ex)
				{
					text = text + tool.Name + ": " + ex.Message + "\r\n";
				}
			}
			Stamp("components", text);
		}

		public static string ExtensionVersion(string browser)
		{
			try
			{
				string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "extension", browser, "manifest.json");
				Match match = Regex.Match(File.ReadAllText(path), "\"version\"\\s*:\\s*\"([\\d.]+)\"");
				return match.Success ? match.Groups[1].Value : "";
			}
			catch (Exception)
			{
				return "";
			}
		}
	}
}
