using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;

namespace AZDownloader
{
	internal static class Tools
	{
		public static readonly ToolInfo YtDlp = new ToolInfo
		{
			Id = "yt-dlp",
			Name = "yt-dlp",
			Purpose = "Video downloads: YouTube, HLS (.m3u8), DASH (.mpd) and 1000+ sites",
			Url = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe",
			ExeName = "yt-dlp.exe",
			VersionArgs = "--version",
			ChecksumUrl = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/SHA2-256SUMS",
			ChecksumName = "yt-dlp.exe"
		};

		public static readonly ToolInfo FFmpeg = new ToolInfo
		{
			Id = "ffmpeg",
			Name = "FFmpeg",
			Purpose = "Audio/video converter, and joining video with audio after downloads",
			Url = "https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/ffmpeg-master-latest-win64-gpl.zip",
			ExeName = "ffmpeg.exe",
			ZipEntries = new string[2] { "ffmpeg.exe", "ffprobe.exe" },
			VersionArgs = "-version",
			ChecksumUrl = "https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/checksums.sha256",
			ChecksumName = "ffmpeg-master-latest-win64-gpl.zip"
		};

		public static readonly ToolInfo Deno = new ToolInfo
		{
			Id = "deno",
			Name = "Deno",
			Purpose = "JavaScript runtime yt-dlp needs to unlock all YouTube qualities",
			Url = "https://github.com/denoland/deno/releases/latest/download/deno-x86_64-pc-windows-msvc.zip",
			ExeName = "deno.exe",
			ZipEntries = new string[1] { "deno.exe" },
			VersionArgs = "--version",
			ChecksumUrl = "https://github.com/denoland/deno/releases/latest/download/deno-x86_64-pc-windows-msvc.zip.sha256sum",
			ChecksumName = "deno-x86_64-pc-windows-msvc.zip"
		};

		public static readonly ToolInfo[] All = new ToolInfo[3] { YtDlp, FFmpeg, Deno };

		public static string Dir
		{
			get
			{
				string text = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools");
				if (Directory.Exists(text))
				{
					return text;
				}
				string text2 = Path.Combine(Settings.DataDir, "tools");
				Directory.CreateDirectory(text2);
				return text2;
			}
		}

		public static string FFprobePath => Path.Combine(Dir, "ffprobe.exe");

		public static string PathOf(ToolInfo tool)
		{
			return Path.Combine(Dir, tool.ExeName);
		}

		public static bool IsInstalled(ToolInfo tool)
		{
			return File.Exists(PathOf(tool));
		}

		public static string GetVersion(ToolInfo tool)
		{
			if (!IsInstalled(tool))
			{
				return null;
			}
			try
			{
				string text = ProcessRunner.Capture(PathOf(tool), tool.VersionArgs, 15000);
				string text2 = (from l in text.Split('\n')
					select l.Trim()).FirstOrDefault((string l) => l.Length > 0) ?? "";
				if (tool == FFmpeg && text2.StartsWith("ffmpeg version "))
				{
					text2 = text2.Substring(15).Split(' ')[0];
				}
				if (tool == Deno && text2.StartsWith("deno "))
				{
					text2 = text2.Substring(5).Split(' ')[0];
				}
				return text2;
			}
			catch (Exception)
			{
				return "installed";
			}
		}

		public static void Install(ToolInfo tool, Settings settings, Action<long, long> progress, Func<bool> cancelled)
		{
			string text = Path.Combine(Dir, "download-" + tool.Id);
			if (Directory.Exists(text))
			{
				Directory.Delete(text, recursive: true);
			}
			Directory.CreateDirectory(text);
			try
			{
				string fileName = ((tool.ZipEntries == null) ? tool.ExeName : (tool.Id + ".zip"));
				DownloadItem downloadItem = new DownloadItem();
				downloadItem.Url = tool.Url;
				downloadItem.SaveDir = text;
				downloadItem.FileName = fileName;
				DownloadItem downloadItem2 = downloadItem;
				Downloader downloader = new Downloader(downloadItem2, settings, new SpeedLimiter());
				ManualResetEvent done = new ManualResetEvent(initialState: false);
				downloader.Finished += delegate
				{
					done.Set();
				};
				downloadItem2.Status = DownloadStatus.Downloading;
				downloader.Start();
				while (!done.WaitOne(200))
				{
					if (cancelled())
					{
						downloader.Stop();
					}
					progress(downloadItem2.GetDownloaded(), downloadItem2.TotalSize);
				}
				if (downloadItem2.Status == DownloadStatus.Paused)
				{
					throw new OperationCanceledException();
				}
				if (downloadItem2.Status != DownloadStatus.Completed)
				{
					throw new IOException(downloadItem2.ErrorMessage ?? "Download failed.");
				}
				VerifyChecksum(tool, downloadItem2.FullPath);
				if (tool.ZipEntries == null)
				{
					ReplaceFile(downloadItem2.FullPath, PathOf(tool));
					return;
				}
				using (ZipArchive zipArchive = ZipFile.OpenRead(downloadItem2.FullPath))
				{
					string[] zipEntries = tool.ZipEntries;
					foreach (string wanted in zipEntries)
					{
						ReadOnlyCollection<ZipArchiveEntry> entries = zipArchive.Entries;
						Func<ZipArchiveEntry, bool> predicate = (ZipArchiveEntry e) => e.Name.Equals(wanted, StringComparison.OrdinalIgnoreCase);
						ZipArchiveEntry zipArchiveEntry = entries.FirstOrDefault(predicate);
						if (zipArchiveEntry == null)
						{
							throw new IOException(wanted + " was not found in the download.");
						}
						string text2 = Path.Combine(text, wanted);
						zipArchiveEntry.ExtractToFile(text2, overwrite: true);
						ReplaceFile(text2, Path.Combine(Dir, wanted));
					}
				}
			}
			finally
			{
				try
				{
					Directory.Delete(text, recursive: true);
				}
				catch (Exception)
				{
				}
			}
		}

		public static void Remove(ToolInfo tool)
		{
			Util.TryDelete(PathOf(tool));
			if (tool == FFmpeg)
			{
				Util.TryDelete(FFprobePath);
			}
		}

		private static void VerifyChecksum(ToolInfo tool, string path)
		{
			if (tool.ChecksumUrl == null)
			{
				return;
			}
			string list;
			try
			{
				using (WebClient webClient = new WebClient())
				{
					webClient.Headers[HttpRequestHeader.UserAgent] = "A-Z Downloader";
					list = webClient.DownloadString(tool.ChecksumUrl);
				}
			}
			catch (Exception ex)
			{
				throw new IOException("Couldn't get the checksum to verify " + tool.Name + " (" + ex.Message + "). Nothing was changed.");
			}
			string text = ExpectedSha256(list, tool.ChecksumName);
			if (text == null)
			{
				throw new IOException("The checksum for " + tool.Name + " wasn't found. Nothing was changed.");
			}
			string text2;
			using (SHA256 sHA = SHA256.Create())
			{
				using (FileStream inputStream = File.OpenRead(path))
				{
					text2 = BitConverter.ToString(sHA.ComputeHash(inputStream)).Replace("-", "");
				}
			}
			if (text2.Equals(text, StringComparison.OrdinalIgnoreCase))
			{
				return;
			}
			throw new IOException("The " + tool.Name + " download doesn't match its published checksum. Nothing was changed.");
		}

		public static string ExpectedSha256(string list, string fileName)
		{
			Regex regex = new Regex("\\b[0-9a-fA-F]{64}\\b");
			List<string> list2 = new List<string>();
			string[] array = list.Split('\n');
			foreach (string text in array)
			{
				string text2 = text.Trim();
				Match match = regex.Match(text2);
				if (match.Success)
				{
					list2.Add(match.Value);
					string text3 = text2.Substring(match.Index + match.Length).Trim().TrimStart('*');
					if (text3.Equals(fileName, StringComparison.OrdinalIgnoreCase))
					{
						return match.Value;
					}
				}
			}
			List<string> list3 = list2.Select((string h) => h.ToLowerInvariant()).Distinct().ToList();
			if (list3.Count != 1)
			{
				return null;
			}
			return list3[0];
		}

		private static void ReplaceFile(string source, string target)
		{
			Util.TryDelete(target);
			File.Move(source, target);
		}
	}
}
