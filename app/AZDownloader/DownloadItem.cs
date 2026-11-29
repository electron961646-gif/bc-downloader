using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace AZDownloader
{
	public class DownloadItem
	{
		public const string TempExtension = ".azpart";

		[ScriptIgnore]
		public readonly object Sync = new object();

		[ScriptIgnore]
		public double Speed;

		[ScriptIgnore]
		public long LastSampleBytes;

		[ScriptIgnore]
		public int Connections;

		[ScriptIgnore]
		public string StatusDetail;

		public string Id { get; set; }

		public string Url { get; set; }

		public string Referrer { get; set; }

		public string Cookies { get; set; }

		public string UserAgent { get; set; }

		public string FileName { get; set; }

		public string SaveDir { get; set; }

		public string Category { get; set; }

		public string ErrorMessage { get; set; }

		public long TotalSize { get; set; }

		public bool ResumeSupported { get; set; }

		public DownloadStatus Status { get; set; }

		public long AddedTicks { get; set; }

		public long CompletedTicks { get; set; }

		public List<Segment> Segments { get; set; }

		public Dictionary<string, string> Headers { get; set; }

		public long MaxRequestBytes { get; set; }

		public bool IsMedia { get; set; }

		public string Title { get; set; }

		public MediaOption MediaChoice { get; set; }

		public string ResolvedFormat { get; set; }

		public string AudioUrl { get; set; }

		public List<DownloadItem> Parts { get; set; }

		public long MediaBytes { get; set; }

		[ScriptIgnore]
		public string FullPath
		{
			get
			{
				if (!string.IsNullOrEmpty(SaveDir) && !string.IsNullOrEmpty(FileName))
				{
					return Path.Combine(SaveDir, FileName);
				}
				return null;
			}
		}

		[ScriptIgnore]
		public string TempPath
		{
			get
			{
				string fullPath = FullPath;
				if (fullPath != null)
				{
					return fullPath + ".azpart";
				}
				return null;
			}
		}

		[ScriptIgnore]
		public string DisplayName
		{
			get
			{
				if (string.IsNullOrEmpty(FileName))
				{
					if (string.IsNullOrEmpty(Title))
					{
						return Url;
					}
					return Title;
				}
				return FileName;
			}
		}

		[ScriptIgnore]
		public string MediaWorkDir => Path.Combine(Settings.DataDir, "media", Id);

		[ScriptIgnore]
		public DateTime AddedAt => new DateTime(AddedTicks);

		public DownloadItem()
		{
			Id = Guid.NewGuid().ToString("N");
			TotalSize = -1L;
			Category = "General";
			AddedTicks = DateTime.Now.Ticks;
			Segments = new List<Segment>();
		}

		public long GetDownloaded()
		{
			if (IsMedia)
			{
				return MediaBytes;
			}
			lock (Sync)
			{
				long num = 0L;
				foreach (Segment segment in Segments)
				{
					num += segment.Downloaded;
				}
				return num;
			}
		}

		public double GetProgress()
		{
			if (Status == DownloadStatus.Completed)
			{
				return 1.0;
			}
			long totalSize = TotalSize;
			if (totalSize <= 0)
			{
				return 0.0;
			}
			return Math.Min(1.0, (double)GetDownloaded() / (double)totalSize);
		}

		public List<Segment> GetSegmentsSnapshot()
		{
			lock (Sync)
			{
				return Segments.Select((Segment s) => s.Copy()).ToList();
			}
		}

		public DownloadItem CloneForSave()
		{
			DownloadItem downloadItem = (DownloadItem)MemberwiseClone();
			downloadItem.Segments = GetSegmentsSnapshot();
			List<DownloadItem> parts = Parts;
			if (parts != null)
			{
				downloadItem.Parts = parts.Select((DownloadItem p) => p.CloneForSave()).ToList();
			}
			if (downloadItem.Status == DownloadStatus.Downloading)
			{
				downloadItem.Status = DownloadStatus.Paused;
			}
			return downloadItem;
		}
	}
}
