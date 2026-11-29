using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

namespace AZDownloader
{
	internal class MediaDownloader : IDownloadJob
	{
		private readonly DownloadItem item;

		private readonly Settings settings;

		private readonly SpeedLimiter limiter;

		private readonly List<Downloader> parts = new List<Downloader>();

		private volatile bool cancelled;

		private volatile Process process;

		private Thread thread;

		private string lastError;

		public DownloadItem Item => item;

		public event Action<IDownloadJob> Finished;

		public MediaDownloader(DownloadItem item, Settings settings, SpeedLimiter limiter)
		{
			this.item = item;
			this.settings = settings;
			this.limiter = limiter;
		}

		public void Start()
		{
			thread = new Thread(Run)
			{
				IsBackground = true,
				Name = "Media " + item.Id
			};
			thread.Start();
		}

		public void Stop()
		{
			cancelled = true;
			lock (parts)
			{
				foreach (Downloader part in parts)
				{
					part.Stop();
				}
			}
			Process process = this.process;
			if (process != null)
			{
				ProcessRunner.KillTree(process);
			}
		}

		public bool Join(int milliseconds)
		{
			if (thread != null)
			{
				return thread.Join(milliseconds);
			}
			return true;
		}

		public void Run()
		{
			try
			{
				if (!Media.IsAvailable)
				{
					throw new IOException("Video support is not installed. Open Tools > Components to install it.");
				}
				Directory.CreateDirectory(item.MediaWorkDir);
				if (string.IsNullOrEmpty(item.SaveDir))
				{
					item.SaveDir = Categories.FolderFor(settings, item.Category);
				}
				Directory.CreateDirectory(item.SaveDir);
				// Streams handed over by the browser extension straight from the player (Facebook, Google Drive...).
				if (!string.IsNullOrEmpty(item.AudioUrl) || (item.MediaChoice != null && item.MediaChoice.Format == "player"))
				{
					DownloadDirect(PlayerStreams());
					if (cancelled)
					{
						item.Status = DownloadStatus.Paused;
						return;
					}
					item.CompletedTicks = DateTime.Now.Ticks;
					item.Status = DownloadStatus.Completed;
					try
					{
						Directory.Delete(item.MediaWorkDir, recursive: true);
						return;
					}
					catch (Exception)
					{
						return;
					}
				}
				// Reliable engine (default): yt-dlp downloads the video itself, exactly like it would on the
				// command line. The "turbo" engine (many connections on the resolved stream URLs) is used
				// only when chosen in Options, and as a fallback.
				bool flag = Media.PrefersYtDlpEngine(item.Url);
				if (flag || !settings.TurboVideoEngine)
				{
					try
					{
						DownloadWithYtDlp();
					}
					catch (Exception)
					{
						if (cancelled || flag)
						{
							throw;
						}
						CleanWorkDir();
						item.StatusDetail = "Retrying with the turbo engine...";
						ResolveAndDownloadDirect(fallbackToYtDlp: false);
					}
				}
				else
				{
					ResolveAndDownloadDirect(fallbackToYtDlp: true);
				}
				if (cancelled)
				{
					item.Status = DownloadStatus.Paused;
					return;
				}
				item.CompletedTicks = DateTime.Now.Ticks;
				item.Status = DownloadStatus.Completed;
				try
				{
					Directory.Delete(item.MediaWorkDir, recursive: true);
				}
				catch (Exception)
				{
				}
			}
			catch (Exception ex5)
			{
				if (cancelled)
				{
					item.Status = DownloadStatus.Paused;
					return;
				}
				item.ErrorMessage = ex5.Message;
				item.Status = DownloadStatus.Error;
			}
			finally
			{
				item.Speed = 0.0;
				item.Connections = 0;
				item.StatusDetail = null;
				this.Finished?.Invoke(this);
			}
		}

		private void CleanWorkDir()
		{
			item.Parts = null;
			try
			{
				string[] files = Directory.GetFiles(item.MediaWorkDir);
				foreach (string path in files)
				{
					Util.TryDelete(path);
				}
			}
			catch (Exception)
			{
			}
		}

		private void ResolveAndDownloadDirect(bool fallbackToYtDlp)
		{
			{
				item.StatusDetail = "Analyzing video...";
				string title;
				string formatIds;
				List<ResolvedStream> list = Media.Resolve(item, out title, out formatIds);
				if (string.IsNullOrEmpty(item.Title))
				{
					item.Title = title;
				}
				if (cancelled)
				{
					item.Status = DownloadStatus.Paused;
					return;
				}
				if (list.All((ResolvedStream s) => s.IsDirect && !string.IsNullOrEmpty(s.Url)) && (list.Count == 1 || Tools.IsInstalled(Tools.FFmpeg)))
				{
					item.ResolvedFormat = formatIds;
					try
					{
						DownloadDirect(list);
					}
					catch (Exception)
					{
						if (cancelled || !fallbackToYtDlp)
						{
							throw;
						}
						item.Parts = null;
						try
						{
							string[] files = Directory.GetFiles(item.MediaWorkDir);
							foreach (string path in files)
							{
								Util.TryDelete(path);
							}
						}
						catch (Exception)
						{
						}
						item.StatusDetail = "Retrying via video engine...";
						DownloadWithYtDlp();
					}
				}
				else
				{
					if (!fallbackToYtDlp)
					{
						throw new IOException("This video can't be fetched with the turbo engine.");
					}
					DownloadWithYtDlp();
				}
			}
		}

		private List<ResolvedStream> PlayerStreams()
		{
			bool flag = !string.IsNullOrEmpty(item.AudioUrl);
			bool flag2 = item.MediaChoice != null && !string.IsNullOrEmpty(item.MediaChoice.AudioFormat);
			if ((flag || flag2) && !Tools.IsInstalled(Tools.FFmpeg))
			{
				throw new IOException("FFmpeg is needed to join this video with its sound. Open Tools > Components to install it.");
			}
			Func<string, string, ResolvedStream> func = (string url, string ext) => new ResolvedStream
			{
				FormatId = ((ext == "m4a") ? "audio" : "video"),
				Url = url,
				Ext = ext,
				Protocol = (url.StartsWith("https", StringComparison.OrdinalIgnoreCase) ? "https" : "http"),
				HasVideo = (ext != "m4a"),
				HasAudio = (ext == "m4a" || !flag),
				Headers = new Dictionary<string, string>(),
				// Google's stream servers refuse or throttle very large ranges: ask in 10 MB pieces.
				ChunkSize = ((url.IndexOf("google", StringComparison.OrdinalIgnoreCase) >= 0 || url.IndexOf("videoplayback", StringComparison.OrdinalIgnoreCase) >= 0) ? 10485760 : 0)
			};
			string text = Util.ExtensionFromUrl(item.Url).TrimStart('.').ToLowerInvariant();
			if (text != "webm")
			{
				text = "mp4";
			}
			List<ResolvedStream> list = new List<ResolvedStream>();
			list.Add(func(item.Url, (flag2 && !flag) ? "m4a" : text));
			if (flag)
			{
				list.Add(func(item.AudioUrl, "m4a"));
			}
			return list;
		}

		private void DownloadDirect(List<ResolvedStream> streams)
		{
			List<DownloadItem> list = item.Parts;
			bool flag = list != null && list.Count == streams.Count;
			if (!flag)
			{
				list = new List<DownloadItem>();
			}
			for (int i = 0; i < streams.Count; i++)
			{
				ResolvedStream resolvedStream = streams[i];
				DownloadItem downloadItem2;
				if (!flag)
				{
					DownloadItem downloadItem = new DownloadItem();
					downloadItem.SaveDir = item.MediaWorkDir;
					downloadItem.FileName = "stream" + i + "." + resolvedStream.Ext;
					downloadItem2 = downloadItem;
				}
				else
				{
					downloadItem2 = list[i];
				}
				DownloadItem downloadItem3 = downloadItem2;
				downloadItem3.Url = resolvedStream.Url;
				downloadItem3.Headers = resolvedStream.Headers;
				downloadItem3.Cookies = ((Util.IsCookieJar(item.Cookies) || Util.SameHost(resolvedStream.Url, item.Url)) ? item.Cookies : null);
				downloadItem3.Referrer = item.Referrer ?? item.Url;
				if (resolvedStream.Headers.TryGetValue("User-Agent", out var value))
				{
					downloadItem3.UserAgent = value;
				}
				else if (!string.IsNullOrEmpty(item.UserAgent))
				{
					downloadItem3.UserAgent = item.UserAgent;
				}
				downloadItem3.MaxRequestBytes = resolvedStream.ChunkSize;
				if (!flag)
				{
					list.Add(downloadItem3);
				}
			}
			item.Parts = list;
			item.StatusDetail = null;
			CountdownEvent finished = new CountdownEvent(list.Count);
			lock (parts)
			{
				parts.Clear();
				foreach (DownloadItem item in list)
				{
					if (item.Status == DownloadStatus.Completed && File.Exists(item.FullPath))
					{
						finished.Signal();
						continue;
					}
					item.Status = DownloadStatus.Downloading;
					Downloader downloader = new Downloader(item, settings, limiter);
					downloader.Finished += delegate
					{
						finished.Signal();
					};
					parts.Add(downloader);
				}
				if (cancelled)
				{
					return;
				}
				foreach (Downloader part in parts)
				{
					part.Start();
				}
			}
			while (!finished.Wait(250))
			{
				UpdateFromParts(list);
				if (!list.Any((DownloadItem p) => p.Status == DownloadStatus.Error))
				{
					continue;
				}
				lock (parts)
				{
					foreach (Downloader part2 in parts)
					{
						part2.Stop();
					}
				}
				finished.Wait();
				break;
			}
			UpdateFromParts(list);
			if (!cancelled)
			{
				DownloadItem downloadItem4 = list.FirstOrDefault((DownloadItem p) => p.Status != DownloadStatus.Completed);
				if (downloadItem4 != null)
				{
					throw new IOException(downloadItem4.ErrorMessage ?? "A stream did not finish.");
				}
				Finish(list.Select((DownloadItem p) => p.FullPath).ToList(), streams);
			}
		}

		private void UpdateFromParts(List<DownloadItem> partItems)
		{
			item.MediaBytes = partItems.Sum((DownloadItem p) => p.GetDownloaded());
			long num = 0L;
			foreach (DownloadItem partItem in partItems)
			{
				if (partItem.TotalSize <= 0)
				{
					num = -1L;
					break;
				}
				num += partItem.TotalSize;
			}
			if (num > 0)
			{
				item.TotalSize = num;
			}
			item.Connections = partItems.Sum((DownloadItem p) => p.Connections);
		}

		private void Finish(List<string> files, List<ResolvedStream> streams)
		{
			MediaOption mediaOption = item.MediaChoice ?? Media.DefaultChoice;
			string baseName = OutputBaseName();
			List<string> list = new List<string>();
			list.Add("-hide_banner");
			list.Add("-loglevel");
			list.Add("error");
			list.Add("-y");
			List<string> list2 = list;
			foreach (string file in files)
			{
				list2.Add("-i");
				list2.Add(file);
			}
			string text;
			if (!string.IsNullOrEmpty(mediaOption.AudioFormat))
			{
				string ext = streams[0].Ext;
				text = ((!(mediaOption.AudioFormat == "best")) ? mediaOption.AudioFormat : ((ext == "webm") ? "opus" : ext));
				list2.AddRange(new string[3] { "-vn", "-map", "0:a:0" });
				if (mediaOption.AudioFormat == "mp3")
				{
					list2.AddRange(new string[4] { "-c:a", "libmp3lame", "-q:a", "0" });
				}
				else if (mediaOption.AudioFormat == "m4a" && ext != "m4a")
				{
					list2.AddRange(new string[4] { "-c:a", "aac", "-b:a", "256k" });
				}
				else
				{
					list2.AddRange(new string[2] { "-c:a", "copy" });
				}
				item.StatusDetail = "Converting audio...";
			}
			else
			{
				text = mediaOption.Container ?? "mp4";
				if (files.Count == 1 && streams[0].Ext == text)
				{
					MoveToFinal(files[0], baseName, text);
					return;
				}
				int num = streams.FindIndex((ResolvedStream s) => s.HasVideo);
				int num2 = streams.FindLastIndex((ResolvedStream s) => s.HasAudio);
				if (num >= 0)
				{
					list2.Add("-map");
					list2.Add(num + ":v:0");
				}
				if (num2 >= 0)
				{
					list2.Add("-map");
					list2.Add(num2 + ":a:0");
				}
				list2.AddRange(new string[2] { "-c", "copy" });
				if (text == "mp4")
				{
					list2.AddRange(new string[2] { "-movflags", "+faststart" });
				}
				item.StatusDetail = ((files.Count > 1) ? "Joining video and audio..." : "Finishing...");
			}
			string source = Path.Combine(item.MediaWorkDir, "output." + text);
			list2.Add(source);
			RunFFmpeg(list2);
			if (!cancelled)
			{
				MoveToFinal(source, baseName, text);
			}
		}

		private void RunFFmpeg(List<string> args)
		{
			if (!Tools.IsInstalled(Tools.FFmpeg))
			{
				throw new IOException("FFmpeg is needed to finish this video. Open Tools > Components to install it.");
			}
			using (Process process = ProcessRunner.Start(Tools.PathOf(Tools.FFmpeg), ProcessRunner.Join(args)))
			{
				this.process = process;
				process.StandardOutput.ReadToEndAsync();
				string text = process.StandardError.ReadToEnd();
				process.WaitForExit();
				this.process = null;
				if (!cancelled && process.ExitCode != 0)
				{
					throw new IOException("FFmpeg could not finish the file: " + (ProcessRunner.LastErrorLine(text) ?? ("exit code " + process.ExitCode)));
				}
			}
		}

		private string OutputBaseName()
		{
			string text = ((!string.IsNullOrEmpty(item.FileName)) ? Util.StripMediaExtension(item.FileName) : Media.CleanTitle(item.Title));
			text = Util.SanitizeFileName(text ?? "");
			text = Util.SanitizeFileName(Util.ShortenName(text, Util.MaxNameLength(item.SaveDir, item.MediaWorkDir)));
			if (text.Length <= 0)
			{
				return "video";
			}
			return text;
		}

		private void MoveToFinal(string source, string baseName, string ext)
		{
			string text = Util.UniquePath(Path.Combine(item.SaveDir, baseName + "." + ext));
			File.Move(source, text);
			item.FileName = Path.GetFileName(text);
			item.MediaBytes = new FileInfo(text).Length;
			item.TotalSize = item.MediaBytes;
		}

		private void DownloadWithYtDlp()
		{
			int num = 0;
			while (true)
			{
				lastError = null;
				try
				{
					DownloadWithYtDlpOnce();
					return;
				}
				catch (IOException ex)
				{
					if (cancelled || num++ >= 3)
					{
						throw;
					}
					string message = lastError ?? ex.Message;
					if (Media.CookieDbError(message) && Media.DisableBrowserCookies())
					{
						item.StatusDetail = "Browser sign-ins unreadable, retrying without them...";
						continue;
					}
					if (!Media.IsTerminalError(message))
					{
						item.StatusDetail = "Updating the video engine (yt-dlp)...";
						if (YtDlpUpdater.TryUpdate(afterFailure: true))
						{
							item.StatusDetail = "Video engine updated, retrying...";
							continue;
						}
					}
					throw;
				}
			}
		}

		private void DownloadWithYtDlpOnce()
		{
			MediaOption mediaOption = item.MediaChoice ?? Media.DefaultChoice;
			string text = Path.Combine(item.MediaWorkDir, "result.txt");
			Util.TryDelete(text);
			string text2 = OutputBaseName();
			string text3;
			if (text2.Equals("video", StringComparison.OrdinalIgnoreCase))
			{
				text3 = "%(title)." + Util.MaxNameLength(item.SaveDir, item.MediaWorkDir) + "s.%(ext)s";
			}
			else
			{
				string text4 = text2;
				for (int i = 1; i < 1000; i++)
				{
					if (!NameTaken(item.SaveDir, text4))
					{
						break;
					}
					text4 = text2 + " (" + i + ")";
				}
				text3 = text4.Replace("%", "%%") + ".%(ext)s";
			}
			List<string> list = Media.CommonArgs(item.Referrer, item.Cookies, item.UserAgent, item.Url);
			list.AddRange(new string[20]
			{
				"--newline",
				"--progress-template",
				"download:AZDL|%(progress.downloaded_bytes)s|%(progress.total_bytes)s|%(progress.total_bytes_estimate)s|%(info.format_id)s",
				"--print-to-file",
				"after_move:filepath",
				text,
				"--concurrent-fragments",
				Math.Max(4, Math.Min(32, settings.Connections * 2)).ToString(),
				"--retries",
				"10",
				"--fragment-retries",
				"10",
				"-P",
				"home:" + item.SaveDir,
				"-P",
				"temp:" + item.MediaWorkDir,
				"-o",
				text3,
				"-f",
				Media.NormalizeFormat(mediaOption)
			});
			string value = Media.NormalizeSort(mediaOption);
			if (!string.IsNullOrEmpty(value))
			{
				list.Add("-S");
				list.Add(value);
			}
			if (!string.IsNullOrEmpty(mediaOption.AudioFormat))
			{
				list.AddRange(new string[5] { "-x", "--audio-format", mediaOption.AudioFormat, "--audio-quality", "0" });
			}
			else
			{
				string text5 = ((!string.IsNullOrEmpty(mediaOption.Container)) ? mediaOption.Container : "mp4");
				list.AddRange(new string[4] { "--merge-output-format", text5, "--remux-video", text5 });
			}
			if (limiter.LimitKB > 0)
			{
				list.Add("-r");
				list.Add(limiter.LimitKB + "K");
			}
			string url = Media.VideoPageFor(item.Url);
			if (Media.NeedsImpersonation(url))
			{
				list.Add("--impersonate");
				list.Add("chrome");
			}
			list.Add("--");
			list.Add(url);
			string text6 = null;
			long num = 0L;
			long num2 = 0L;
			item.StatusDetail = "Analyzing video...";
			using (Process process = ProcessRunner.Start(Tools.PathOf(Tools.YtDlp), ProcessRunner.Join(list)))
			{
				this.process = process;
				process.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
				{
					if (e.Data != null)
					{
						if (e.Data.IndexOf("403", StringComparison.OrdinalIgnoreCase) >= 0)
						{
							item.StatusDetail = "Access forbidden (HTTP 403)...";
						}
						if (e.Data.StartsWith("ERROR:"))
						{
							lastError = e.Data.Substring(6).Trim();
						}
					}
				};
				process.BeginErrorReadLine();
				string text7;
				while ((text7 = process.StandardOutput.ReadLine()) != null)
				{
					if (text7.StartsWith("AZDL|"))
					{
						string[] array = text7.Split('|');
						long num3 = ParseLong(array[1]);
						long num4 = ParseLong(array[2]);
						if (num4 <= 0)
						{
							num4 = ParseLong(array[3]);
						}
						if (array[4] != text6)
						{
							if (text6 != null)
							{
								num += num2;
							}
							text6 = array[4];
						}
						num2 = num3;
						item.MediaBytes = num + num3;
						if (num4 > 0)
						{
							item.TotalSize = num + num4;
						}
						item.Connections = Math.Max(4, Math.Min(32, settings.Connections * 2));
						item.StatusDetail = null;
					}
					else if (text7.StartsWith("[Merger]"))
					{
						item.StatusDetail = "Joining video and audio...";
					}
					else if (text7.StartsWith("[ExtractAudio]"))
					{
						item.StatusDetail = "Converting audio...";
					}
					else if (text7.StartsWith("[VideoRemuxer]") || text7.StartsWith("[FixupM3u8]"))
					{
						item.StatusDetail = "Finishing...";
					}
					else if (text7.StartsWith("ERROR:"))
					{
						lastError = text7.Substring(6).Trim();
						if (lastError.IndexOf("403", StringComparison.OrdinalIgnoreCase) >= 0)
						{
							item.StatusDetail = "Access forbidden (HTTP 403)...";
						}
					}
				}
				process.WaitForExit();
				this.process = null;
				Media.DeleteCookieFile(list);
				if (cancelled)
				{
					return;
				}
				if (process.ExitCode != 0 || !File.Exists(text))
				{
					if (lastError != null)
					{
						if (lastError.IndexOf("403", StringComparison.OrdinalIgnoreCase) >= 0 || lastError.IndexOf("range", StringComparison.OrdinalIgnoreCase) >= 0)
						{
							throw new IOException("The video host refused the download (HTTP 403). " + (Media.IsGoogleDrive(item.Url) ? "For Google Drive, open the file in your browser while signed in with an account that can view it, and use the extension's \"Download this video\" button (or set a cookies.txt file in Options > Browser)." : "Try again in a minute; if it keeps failing, open the video in your browser and use the extension's \"Download this video\" button. A VPN or Edge Secure Network on only one side (browser vs app) can also cause this.") + " [" + lastError + "]");
						}
						if (lastError.IndexOf("404", StringComparison.OrdinalIgnoreCase) >= 0)
						{
							throw new IOException("The stream URL was not found or has expired (HTTP 404). Refresh the video page and start the download right away.");
						}
					}
					throw new IOException(lastError ?? ("yt-dlp failed (exit code " + process.ExitCode + ")."));
				}
			}
			string text8 = (from l in File.ReadAllLines(text)
				select l.Trim()).LastOrDefault((string l) => l.Length > 0);
			if (text8 == null || !File.Exists(text8))
			{
				throw new IOException("The finished file could not be found.");
			}
			item.SaveDir = Path.GetDirectoryName(text8);
			item.FileName = Path.GetFileName(text8);
			item.MediaBytes = new FileInfo(text8).Length;
			item.TotalSize = item.MediaBytes;
		}

		private static bool NameTaken(string dir, string name)
		{
			try
			{
				return Directory.Exists(dir) && Directory.EnumerateFiles(dir, name + ".*").Any((string f) => Path.GetFileNameWithoutExtension(f).Equals(name, StringComparison.OrdinalIgnoreCase));
			}
			catch (Exception)
			{
				return false;
			}
		}

		private static long ParseLong(string s)
		{
			if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
			{
				return -1L;
			}
			return (long)result;
		}
	}
}
