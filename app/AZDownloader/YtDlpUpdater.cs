using System;
using System.IO;
using System.Threading;

namespace AZDownloader
{
	// Sites (YouTube above all) change every few weeks and an old yt-dlp simply stops working.
	// This keeps yt-dlp current on its own: a quiet check once a day, and an immediate update
	// (followed by one retry) whenever a video fails in a way a newer yt-dlp might fix.
	internal static class YtDlpUpdater
	{
		private static readonly object gate = new object();

		private static DateTime lastAttemptUtc = DateTime.MinValue;

		public static bool Enabled = true;

		public static string LastResult { get; private set; }

		public static bool Busy { get; private set; }

		private static string StampPath => Path.Combine(Settings.DataDir, "yt-dlp-last-update.txt");

		public static void StartDailyCheck()
		{
			Thread thread = new Thread((ThreadStart)delegate
			{
				try
				{
					Thread.Sleep(5000);
					if (Enabled && IsStale(TimeSpan.FromHours(20)))
					{
						TryUpdate(afterFailure: false);
					}
				}
				catch (Exception)
				{
				}
			});
			thread.IsBackground = true;
			thread.Name = "yt-dlp daily update";
			thread.Start();
		}

		private static bool IsStale(TimeSpan age)
		{
			try
			{
				return !File.Exists(StampPath) || DateTime.UtcNow - File.GetLastWriteTimeUtc(StampPath) > age;
			}
			catch (Exception)
			{
				return true;
			}
		}

		// Returns true when a newer yt-dlp was installed (so a retry is worth it).
		public static bool TryUpdate(bool afterFailure)
		{
			if (!Enabled || !Tools.IsInstalled(Tools.YtDlp))
			{
				return false;
			}
			if (!System.Threading.Monitor.TryEnter(gate, afterFailure ? 0 : 200000))
			{
				return false;
			}
			try
			{
				if (afterFailure && DateTime.UtcNow - lastAttemptUtc < TimeSpan.FromMinutes(30))
				{
					return false;
				}
				lastAttemptUtc = DateTime.UtcNow;
				Busy = true;
				try
				{
					string before = Tools.GetVersion(Tools.YtDlp);
					string stderr;
					int exitCode;
					string output = "";
					try
					{
						output = ProcessRunner.Capture(Tools.PathOf(Tools.YtDlp), "-U --update-to stable", 180000, out stderr, out exitCode);
					}
					catch (Exception ex)
					{
						LastResult = "Update check failed: " + ex.Message;
						return false;
					}
					string after = Tools.GetVersion(Tools.YtDlp);
					try
					{
						File.WriteAllText(StampPath, (after ?? "") + "\r\n" + DateTime.Now.ToString("u") + "\r\n" + output);
					}
					catch (Exception)
					{
					}
					bool changed = !string.IsNullOrEmpty(after) && after != "installed" && !string.Equals(before, after, StringComparison.Ordinal);
					LastResult = changed ? ("yt-dlp updated " + before + " -> " + after) : ("yt-dlp " + after + " is up to date");
					return changed;
				}
				finally
				{
					Busy = false;
					Log.Write("yt-dlp update: " + LastResult);
				}
			}
			finally
			{
				System.Threading.Monitor.Exit(gate);
			}
		}
	}
}
