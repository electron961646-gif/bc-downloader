using System;
using System.Collections.Generic;
using System.Threading;

namespace AZDownloader
{
	// The browser asks about the same page several times (prefetch while playing, hovering the button,
	// the click itself). One yt-dlp run answers all of them, and a good answer is reused for 10 minutes.
	internal static class AnalyzeCache
	{
		private class Entry
		{
			public ManualResetEvent Done = new ManualResetEvent(initialState: false);

			public MediaInfo Info;

			public Exception Error;

			public DateTime Finished;
		}

		private static readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>();

		public static DateTime LastRequestUtc = DateTime.MinValue;

		public static MediaInfo Get(string url, Func<MediaInfo> analyze, int waitMs)
		{
			LastRequestUtc = DateTime.UtcNow;
			Entry entry;
			bool owner = false;
			lock (entries)
			{
				if (!entries.TryGetValue(url, out entry) || (entry.Done.WaitOne(0) && (entry.Error != null || DateTime.UtcNow - entry.Finished > TimeSpan.FromMinutes(10))))
				{
					entry = new Entry();
					entries[url] = entry;
					owner = true;
				}
			}
			if (owner)
			{
				Entry e = entry;
				Thread thread = new Thread((ThreadStart)delegate
				{
					DateTime now = DateTime.UtcNow;
					try
					{
						e.Info = analyze();
						Log.Write("analyze ok " + (int)(DateTime.UtcNow - now).TotalSeconds + "s " + Log.Short(url) + " -> " + e.Info.Options.Count + " options");
					}
					catch (Exception ex)
					{
						e.Error = ex;
						Log.Write("analyze FAILED " + (int)(DateTime.UtcNow - now).TotalSeconds + "s " + Log.Short(url) + " -> " + ex.Message);
					}
					e.Finished = DateTime.UtcNow;
					e.Done.Set();
				});
				thread.IsBackground = true;
				thread.Name = "Analyze";
				thread.Start();
			}
			if (!entry.Done.WaitOne(waitMs))
			{
				throw new TimeoutException("Still reading this page (sites can be slow the first time). Click Download again in a moment.");
			}
			if (entry.Error != null)
			{
				throw entry.Error;
			}
			return entry.Info;
		}
	}
}
