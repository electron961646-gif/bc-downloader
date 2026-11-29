using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace AZDownloader
{
	internal class DownloadManager
	{
		private readonly SynchronizationContext ui;

		private readonly Dictionary<string, IDownloadJob> running = new Dictionary<string, IDownloadJob>();

		private readonly HashSet<string> deleteWhenStopped = new HashSet<string>();

		private DateTime lastSample = DateTime.UtcNow;

		private string lastScheduleStart;

		private string lastScheduleStop;

		private int ticks;

		public readonly List<DownloadItem> Items = new List<DownloadItem>();

		public readonly SpeedLimiter Limiter = new SpeedLimiter();

		public readonly Settings Settings;

		private static string StatePath => Path.Combine(Settings.DataDir, "downloads.json");

		public int ActiveCount => running.Count;

		public bool IsIdle
		{
			get
			{
				if (running.Count == 0)
				{
					return !Items.Any((DownloadItem i) => i.Status == DownloadStatus.Queued);
				}
				return false;
			}
		}

		public double TotalSpeed => running.Values.Sum((IDownloadJob d) => d.Item.Speed);

		public event Action ItemsChanged;

		public event Action<DownloadItem> ItemFinished;

		public event Action<DownloadItem> ItemStarted;

		public DownloadManager(Settings settings)
		{
			ui = SynchronizationContext.Current ?? new SynchronizationContext();
			Settings = settings;
			Limiter.LimitKB = settings.SpeedLimitKB;
			Load();
		}

		public bool IsRunning(DownloadItem item)
		{
			return running.ContainsKey(item.Id);
		}

		private void Load()
		{
			if (!File.Exists(StatePath))
			{
				return;
			}
			try
			{
				foreach (DownloadItem item in Json.Deserialize<List<DownloadItem>>(File.ReadAllText(StatePath)))
				{
					if (item.Segments == null)
					{
						item.Segments = new List<Segment>();
					}
					if (item.Status == DownloadStatus.Downloading)
					{
						item.Status = DownloadStatus.Paused;
					}
					Items.Add(item);
				}
			}
			catch (Exception)
			{
				try
				{
					File.Copy(StatePath, StatePath + ".bad", overwrite: true);
				}
				catch (Exception)
				{
				}
			}
		}

		public void Save()
		{
			try
			{
				List<DownloadItem> value = Items.Select((DownloadItem i) => i.CloneForSave()).ToList();
				Json.WriteFileAtomic(StatePath, Json.Serialize(value));
			}
			catch (Exception)
			{
			}
		}

		public DownloadItem Add(AddRequest request, bool startNow)
		{
			if (!Util.IsSupportedUrl(request.Url))
			{
				throw new ArgumentException("Only http://, https://, ftp:// and ftps:// addresses are supported.");
			}
			DownloadItem downloadItem = new DownloadItem();
			downloadItem.Url = new Uri(request.Url).AbsoluteUri;
			downloadItem.Referrer = request.Referrer;
			downloadItem.Cookies = request.Cookies;
			downloadItem.UserAgent = request.UserAgent;
			downloadItem.FileName = (string.IsNullOrWhiteSpace(request.FileName) ? null : Util.SanitizeFileName(request.FileName));
			downloadItem.SaveDir = (string.IsNullOrWhiteSpace(request.SaveDir) ? null : request.SaveDir.Trim());
			downloadItem.Status = ((!startNow) ? DownloadStatus.Stopped : DownloadStatus.Queued);
			DownloadItem downloadItem2 = downloadItem;
			if (request.Media)
			{
				downloadItem2.IsMedia = true;
				downloadItem2.Title = request.Title;
				downloadItem2.AudioUrl = request.AudioUrl;
				downloadItem2.MediaChoice = request.MediaChoice ?? Media.DefaultChoice;
				downloadItem2.Category = (string.IsNullOrEmpty(downloadItem2.MediaChoice.AudioFormat) ? "Video" : "Music");
			}
			else
			{
				downloadItem2.Category = Categories.ForFileName(downloadItem2.FileName ?? Util.FileNameFromUrl(downloadItem2.Url));
			}
			Items.Add(downloadItem2);
			Save();
			RaiseItemsChanged();
			Pump();
			return downloadItem2;
		}

		public void Resume(DownloadItem item)
		{
			if (!IsRunning(item) && item.Status != DownloadStatus.Completed)
			{
				item.Status = DownloadStatus.Queued;
				item.ErrorMessage = null;
				Pump();
			}
		}

		public void Pause(DownloadItem item)
		{
			if (running.TryGetValue(item.Id, out var value))
			{
				value.Stop();
			}
			else if (item.Status == DownloadStatus.Queued)
			{
				item.Status = DownloadStatus.Paused;
			}
		}

		public void PauseAll()
		{
			foreach (DownloadItem item in Items.ToList())
			{
				Pause(item);
			}
		}

		public void ResumeAll()
		{
			foreach (DownloadItem item in Items.ToList())
			{
				if (item.Status == DownloadStatus.Paused || item.Status == DownloadStatus.Stopped || item.Status == DownloadStatus.Error)
				{
					Resume(item);
				}
			}
		}

		public void Remove(IEnumerable<DownloadItem> items, bool deleteFile)
		{
			foreach (DownloadItem item in items.ToList())
			{
				Items.Remove(item);
				if (running.TryGetValue(item.Id, out var value))
				{
					deleteWhenStopped.Add(item.Id);
					value.Stop();
				}
				else
				{
					DeletePartialData(item);
				}
				if (deleteFile && item.Status == DownloadStatus.Completed)
				{
					Util.TryDelete(item.FullPath);
				}
			}
			Save();
			RaiseItemsChanged();
			Pump();
		}

		private static void DeletePartialData(DownloadItem item)
		{
			if (item.IsMedia)
			{
				try
				{
					if (Directory.Exists(item.MediaWorkDir))
					{
						Directory.Delete(item.MediaWorkDir, recursive: true);
					}
					return;
				}
				catch (Exception)
				{
					return;
				}
			}
			Util.TryDelete(item.TempPath);
		}

		public void Pump()
		{
			foreach (DownloadItem item in Items.ToList())
			{
				if (running.Count < Settings.MaxConcurrent)
				{
					if (item.Status == DownloadStatus.Queued && !IsRunning(item))
					{
						StartNow(item);
					}
					continue;
				}
				break;
			}
		}

		private bool UseNativeHls(DownloadItem item)
		{
			if (item.MediaChoice != null && !string.IsNullOrEmpty(item.MediaChoice.AudioFormat))
			{
				return false;
			}
			if (!string.IsNullOrEmpty(item.AudioUrl))
			{
				return false;
			}
			if (item.MediaChoice != null && item.MediaChoice.Format != null && item.MediaChoice.Format.StartsWith("native-hls"))
			{
				return true;
			}
			if (!HlsDownloader.IsHlsUrl(item.Url))
			{
				return HlsDownloader.IsSupportedPage(item.Url);
			}
			return true;
		}

		private void StartNow(DownloadItem item)
		{
			item.Status = DownloadStatus.Downloading;
			item.ErrorMessage = null;
			item.Speed = 0.0;
			item.LastSampleBytes = item.GetDownloaded();
			IDownloadJob downloadJob = ((!item.IsMedia) ? new Downloader(item, Settings, Limiter) : ((!UseNativeHls(item)) ? ((IDownloadJob)new MediaDownloader(item, Settings, Limiter)) : ((IDownloadJob)new HlsDownloader(item, Settings, Limiter))));
			downloadJob.Finished += delegate(IDownloadJob x)
			{
				ui.Post(delegate
				{
					OnFinished(x);
				}, null);
			};
			running[item.Id] = downloadJob;
			downloadJob.Start();
			if (this.ItemStarted != null)
			{
				this.ItemStarted(item);
			}
		}

		private void OnFinished(IDownloadJob d)
		{
			DownloadItem item = d.Item;
			running.Remove(item.Id);
			if (deleteWhenStopped.Remove(item.Id))
			{
				DeletePartialData(item);
			}
			Save();
			Pump();
			if (Items.Contains(item) && this.ItemFinished != null)
			{
				this.ItemFinished(item);
			}
		}

		public void Tick()
		{
			DateTime utcNow = DateTime.UtcNow;
			double totalSeconds = (utcNow - lastSample).TotalSeconds;
			lastSample = utcNow;
			if (totalSeconds > 0.0)
			{
				foreach (IDownloadJob value in running.Values)
				{
					DownloadItem item = value.Item;
					long downloaded = item.GetDownloaded();
					double num = Math.Max(0.0, (double)(downloaded - item.LastSampleBytes) / totalSeconds);
					item.Speed = ((item.Speed <= 0.0) ? num : (item.Speed * 0.6 + num * 0.4));
					item.LastSampleBytes = downloaded;
				}
			}
			if (++ticks % 5 == 0 && running.Count > 0)
			{
				Save();
			}
			CheckSchedule(DateTime.Now);
		}

		private void CheckSchedule(DateTime now)
		{
			string text = now.ToString("HH:mm");
			string text2 = now.ToString("yyyy-MM-dd HH:mm");
			if (Settings.ScheduleStartEnabled && text == Settings.ScheduleStartTime && lastScheduleStart != text2)
			{
				lastScheduleStart = text2;
				ResumeAll();
			}
			if (Settings.ScheduleStopEnabled && text == Settings.ScheduleStopTime && lastScheduleStop != text2)
			{
				lastScheduleStop = text2;
				PauseAll();
			}
		}

		public void Shutdown(int waitMilliseconds)
		{
			List<IDownloadJob> list = running.Values.ToList();
			foreach (IDownloadJob item in list)
			{
				item.Stop();
			}
			DateTime dateTime = DateTime.UtcNow.AddMilliseconds(waitMilliseconds);
			foreach (IDownloadJob item2 in list)
			{
				item2.Join(Math.Max(0, (int)(dateTime - DateTime.UtcNow).TotalMilliseconds));
			}
			Save();
		}

		private void RaiseItemsChanged()
		{
			if (this.ItemsChanged != null)
			{
				this.ItemsChanged();
			}
		}
	}
}
