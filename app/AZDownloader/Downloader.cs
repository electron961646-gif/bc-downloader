using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;

namespace AZDownloader
{
	internal class Downloader : IDownloadJob
	{
		private const int BufferSize = 262144;

		private const long MinSegmentSize = 1048576L;

		private const int MaxRetries = 5;

		private const string PlainUserAgent = "AZDownloader/1.0";

		private const int RampIntervalMs = 1000;

		private readonly DownloadItem item;

		private readonly Settings settings;

		private readonly SpeedLimiter limiter;

		private readonly List<WebRequest> activeRequests = new List<WebRequest>();

		private readonly object primedLock = new object();

		private volatile bool cancelled;

		private volatile string lastError;

		private string resolvedUrl;

		private int connections;

		private volatile string agentOverride;

		private bool probeWithoutRange;

		private Thread thread;

		private WebRequest primedRequest;

		private WebResponse primedResponse;

		private volatile bool refused;

		public DownloadItem Item => item;

		private bool IsFtp => Util.IsFtpUrl(item.Url);

		public event Action<IDownloadJob> Finished;

		public Downloader(DownloadItem item, Settings settings, SpeedLimiter limiter)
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
				Name = "Download " + item.Id
			};
			thread.Start();
		}

		public void Stop()
		{
			cancelled = true;
			lock (activeRequests)
			{
				foreach (WebRequest activeRequest in activeRequests)
				{
					activeRequest.Abort();
				}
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

		private bool IsCancelled()
		{
			return cancelled;
		}

		private void Run()
		{
			try
			{
				ProbeWithRetries();
				item.StatusDetail = null;
				if (!cancelled)
				{
					if (item.ResumeSupported && item.TotalSize > 0)
					{
						DownloadSegmented();
					}
					else
					{
						DownloadSingle();
					}
				}
				if (cancelled)
				{
					item.Status = DownloadStatus.Paused;
				}
				else
				{
					Complete();
				}
			}
			catch (Exception ex)
			{
				if (cancelled)
				{
					item.Status = DownloadStatus.Paused;
				}
				else
				{
					item.ErrorMessage = Describe(ex);
					item.Status = DownloadStatus.Error;
				}
			}
			finally
			{
				DropPrimed();
			}
			item.Speed = 0.0;
			item.Connections = 0;
			item.StatusDetail = null;
			this.Finished?.Invoke(this);
		}

		private void ProbeWithRetries()
		{
			bool flag = false;
			int num = 1;
			while (true)
			{
				item.StatusDetail = ((num == 1) ? "Connecting..." : ("Connecting (retry " + (num - 1) + " of " + 5 + ")..."));
				try
				{
					if (IsFtp)
					{
						ProbeFtp();
					}
					else
					{
						ProbeHttp();
					}
					break;
				}
				catch (WebException ex)
				{
					bool flag2 = IsPermanent(ex);
					bool flag3 = ex.Response == null;
					HttpWebResponse httpWebResponse = ex.Response as HttpWebResponse;
					bool flag4 = httpWebResponse != null && httpWebResponse.StatusCode == HttpStatusCode.Forbidden;
					bool flag5 = httpWebResponse != null && httpWebResponse.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable;
					if (ex.Response != null)
					{
						ex.Response.Close();
					}
					if (cancelled)
					{
						throw;
					}
					if (flag5 && !probeWithoutRange)
					{
						probeWithoutRange = true;
						num--;
					}
					else if (!IsFtp && !flag && string.IsNullOrEmpty(item.UserAgent) && (flag3 || flag4))
					{
						flag = true;
						agentOverride = "AZDownloader/1.0";
						num--;
					}
					else
					{
						if (num == 1 && agentOverride == "AZDownloader/1.0")
						{
							agentOverride = null;
						}
						if (flag2 || num > 5)
						{
							throw;
						}
						Wait(2000 * num);
						if (cancelled)
						{
							break;
						}
					}
				}
				num++;
			}
		}

		private static bool IsPermanent(WebException ex)
		{
			if (ex.Response is HttpWebResponse httpWebResponse)
			{
				int statusCode = (int)httpWebResponse.StatusCode;
				if (statusCode >= 400 && statusCode < 500 && statusCode != 408)
				{
					return statusCode != 429;
				}
				return false;
			}
			if (ex.Response is FtpWebResponse ftpWebResponse)
			{
				return ftpWebResponse.StatusCode >= FtpStatusCode.CommandSyntaxError;
			}
			return false;
		}

		private void ProbeHttp()
		{
			HttpWebRequest httpWebRequest = CreateHttpRequest(item.Url);
			if (!probeWithoutRange)
			{
				httpWebRequest.AddRange(0L);
			}
			HttpWebResponse httpWebResponse = null;
			bool flag = false;
			try
			{
				Register(httpWebRequest);
				httpWebResponse = (HttpWebResponse)httpWebRequest.GetResponse();
				resolvedUrl = httpWebResponse.ResponseUri.AbsoluteUri;
				bool ranges = false;
				string text = httpWebResponse.Headers["Content-Range"] ?? "";
				long num;
				if (httpWebResponse.StatusCode == HttpStatusCode.PartialContent)
				{
					num = ParseContentRangeTotal(text);
					ranges = num > 0;
				}
				else
				{
					num = httpWebResponse.ContentLength;
				}
				string text2 = Util.FileNameFromContentDisposition(httpWebResponse.Headers["Content-Disposition"]);
				if (string.IsNullOrEmpty(text2))
				{
					text2 = Util.FileNameFromUrl(httpWebResponse.ResponseUri);
				}
				if (string.IsNullOrEmpty(text2))
				{
					text2 = Util.FileNameFromUrl(item.Url);
				}
				text2 = Util.SanitizeFileName(text2);
				if (text2.Length == 0)
				{
					text2 = "download";
				}
				string text3 = Path.GetExtension(text2).ToLowerInvariant();
				string text4 = Util.ExtensionForContentType(httpWebResponse.ContentType);
				if (string.IsNullOrEmpty(text3))
				{
					text2 += text4;
				}
				else
				{
					switch (text3)
					{
					case ".php":
					case ".asp":
					case ".aspx":
					case ".jsp":
					case ".cgi":
					case ".ashx":
						if (!string.IsNullOrEmpty(text4))
						{
							text2 = Path.GetFileNameWithoutExtension(text2) + text4;
						}
						break;
					}
				}
				bool flag2 = ApplyProbe(text2, num, ranges);
				bool flag3 = httpWebResponse.StatusCode == HttpStatusCode.OK || (httpWebResponse.StatusCode == HttpStatusCode.PartialContent && text.StartsWith("bytes 0-"));
				if (!flag2 && flag3 && item.MaxRequestBytes <= 0)
				{
					lock (primedLock)
					{
						primedRequest = httpWebRequest;
						primedResponse = httpWebResponse;
					}
					flag = true;
				}
			}
			finally
			{
				if (!flag)
				{
					Unregister(httpWebRequest);
					httpWebRequest.Abort();
					httpWebResponse?.Close();
				}
			}
		}

		private void ProbeFtp()
		{
			resolvedUrl = item.Url;
			long num = -1L;
			FtpWebRequest ftpWebRequest = CreateFtpRequest(item.Url, "SIZE");
			try
			{
				Register(ftpWebRequest);
				using (FtpWebResponse ftpWebResponse = (FtpWebResponse)ftpWebRequest.GetResponse())
				{
					num = ftpWebResponse.ContentLength;
				}
			}
			catch (WebException ex)
			{
				if (!(ex.Response is FtpWebResponse ftpWebResponse2) || ftpWebResponse2.StatusCode == FtpStatusCode.ActionNotTakenFileUnavailable || ftpWebResponse2.StatusCode == FtpStatusCode.NotLoggedIn)
				{
					throw;
				}
				ftpWebResponse2.Close();
			}
			finally
			{
				Unregister(ftpWebRequest);
			}
			string text = Util.SanitizeFileName(Util.FileNameFromUrl(item.Url));
			if (text.Length == 0)
			{
				text = "download";
			}
			ApplyProbe(text, num, num > 0);
		}

		private bool ApplyProbe(string name, long total, bool ranges)
		{
			string tempPath = item.TempPath;
			bool flag = item.GetDownloaded() > 0 && tempPath != null && File.Exists(tempPath);
			bool flag2 = flag && ranges && item.ResumeSupported && total == item.TotalSize && new FileInfo(tempPath).Length == total;
			lock (item.Sync)
			{
				if (!flag2)
				{
					Util.TryDelete(tempPath);
					item.Segments.Clear();
					if (string.IsNullOrEmpty(item.FileName))
					{
						item.FileName = name;
					}
					item.Category = Categories.ForFileName(item.FileName);
					if (string.IsNullOrEmpty(item.SaveDir))
					{
						item.SaveDir = Categories.FolderFor(settings, item.Category);
					}
					Directory.CreateDirectory(item.SaveDir);
					if (!flag)
					{
						item.FileName = Path.GetFileName(Util.UniquePath(item.FullPath));
					}
				}
				item.TotalSize = total;
				item.ResumeSupported = ranges;
				return flag2;
			}
		}

		private void DownloadSegmented()
		{
			long totalSize = item.TotalSize;
			lock (item.Sync)
			{
				if (item.Segments.Count == 0)
				{
					item.Segments.Add(new Segment
					{
						Start = 0L,
						End = totalSize - 1
					});
				}
				foreach (Segment segment in item.Segments)
				{
					segment.Active = false;
				}
			}
			if (!File.Exists(item.TempPath) || new FileInfo(item.TempPath).Length != totalSize)
			{
				using (FileStream fileStream = new FileStream(item.TempPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
				{
					fileStream.SetLength(totalSize);
				}
			}
			int num = Math.Max(1, settings.Connections);
			List<Thread> workers = new List<Thread>();
			Action action = delegate
			{
				Thread thread = new Thread(SegmentWorker)
				{
					IsBackground = true,
					Name = "Segment worker"
				};
				thread.Start();
				workers.Add(thread);
			};
			action();
			Queue<KeyValuePair<DateTime, long>> queue = new Queue<KeyValuePair<DateTime, long>>();
			bool flag = num > 1;
			int num2 = 0;
			double num3 = 0.0;
			DateTime dateTime = DateTime.UtcNow.AddMilliseconds(1000.0);
			while (workers.Any((Thread t) => t.IsAlive))
			{
				Thread.Sleep(100);
				if (cancelled || !flag)
				{
					continue;
				}
				DateTime utcNow = DateTime.UtcNow;
				long downloaded = item.GetDownloaded();
				queue.Enqueue(new KeyValuePair<DateTime, long>(utcNow, downloaded));
				while ((utcNow - queue.Peek().Key).TotalMilliseconds > 1000.0)
				{
					queue.Dequeue();
				}
				if (utcNow < dateTime)
				{
					continue;
				}
				dateTime = utcNow.AddMilliseconds(1000.0);
				if (refused || workers.Count((Thread t) => t.IsAlive) >= num)
				{
					flag = false;
					continue;
				}
				KeyValuePair<DateTime, long> keyValuePair = queue.Peek();
				double totalSeconds = (utcNow - keyValuePair.Key).TotalSeconds;
				double num4 = ((totalSeconds > 0.3) ? ((double)(downloaded - keyValuePair.Value) / totalSeconds) : 0.0);
				if (num3 > 0.0 && num4 < num3 * 1.1)
				{
					if (++num2 >= 2)
					{
						flag = false;
					}
					continue;
				}
				num2 = 0;
				num3 = Math.Max(num3, num4);
				if (HasSplittableWork())
				{
					action();
				}
			}
			if (cancelled || item.GetDownloaded() >= totalSize)
			{
				return;
			}
			throw new IOException(lastError ?? "The download did not finish.");
		}

		private bool HasSplittableWork()
		{
			lock (item.Sync)
			{
				foreach (Segment segment in item.Segments)
				{
					if (!segment.Active && segment.Remaining > 0)
					{
						return true;
					}
					if (segment.Active && segment.Remaining >= 2097152)
					{
						return true;
					}
				}
				return false;
			}
		}

		private void SegmentWorker()
		{
			Segment segment;
			while (!cancelled && (segment = NextSegment()) != null)
			{
				bool flag = DownloadSegment(segment);
				lock (item.Sync)
				{
					segment.Active = false;
				}
				if (!flag)
				{
					break;
				}
			}
		}

		private Segment NextSegment()
		{
			lock (item.Sync)
			{
				foreach (Segment segment3 in item.Segments)
				{
					if (!segment3.Active && segment3.Remaining > 0)
					{
						segment3.Active = true;
						return segment3;
					}
				}
				Segment segment = null;
				foreach (Segment segment4 in item.Segments)
				{
					if (segment4.Active && (segment == null || segment4.Remaining > segment.Remaining))
					{
						segment = segment4;
					}
				}
				if (segment == null || segment.Remaining < 2097152)
				{
					return null;
				}
				long num = segment.Start + segment.Downloaded + segment.Remaining / 2;
				Segment segment2 = new Segment();
				segment2.Start = num;
				segment2.End = segment.End;
				segment2.Active = true;
				Segment result = segment2;
				segment.End = num - 1;
				item.Segments.Add(result);
				return result;
			}
		}

		private bool DownloadSegment(Segment seg)
		{
			int num = 0;
			byte[] buffer = new byte[262144];
			while (!cancelled)
			{
				long num2;
				long end;
				lock (item.Sync)
				{
					if (seg.Remaining <= 0)
					{
						return true;
					}
					num2 = seg.Start + seg.Downloaded;
					end = seg.End;
				}
				long num3 = ((item.MaxRequestBytes > 0) ? Math.Min(end, num2 + item.MaxRequestBytes - 1) : end);
				WebRequest req = null;
				WebResponse resp = null;
				bool flag = false;
				try
				{
					Stream stream = ((num2 == 0) ? TakePrimed(needRange: true, out req, out resp) : null);
					if (stream == null)
					{
						try
						{
							stream = OpenRange(num2, num3, out req, out resp);
						}
						catch (Exception ex)
						{
							if (!cancelled && Thread.VolatileRead(ref connections) > 0)
							{
								lastError = Describe(ex);
								refused = true;
								return false;
							}
							throw;
						}
					}
					flag = true;
					item.Connections = Interlocked.Increment(ref connections);
					long downloaded;
					lock (item.Sync)
					{
						downloaded = seg.Downloaded;
					}
					Receive(stream, seg, num2, buffer);
					if (cancelled)
					{
						return false;
					}
					lock (item.Sync)
					{
						if (seg.Downloaded > downloaded)
						{
							num = 0;
						}
						if (seg.Remaining <= 0)
						{
							return true;
						}
						if (num3 < end && seg.Start + seg.Downloaded > num3)
						{
							continue;
						}
					}
					throw new IOException("The server closed the connection early.");
				}
				catch (Exception ex2)
				{
					if (cancelled)
					{
						return false;
					}
					lastError = Describe(ex2);
					if (++num > 5)
					{
						return false;
					}
					Wait(1000 * num);
				}
				finally
				{
					if (flag)
					{
						item.Connections = Interlocked.Decrement(ref connections);
					}
					Close(req, resp);
				}
			}
			return false;
		}

		private void DownloadSingle()
		{
			int num = 0;
			byte[] buffer = new byte[262144];
			while (!cancelled)
			{
				Segment segment = new Segment();
				segment.Start = 0L;
				segment.End = ((item.TotalSize > 0) ? (item.TotalSize - 1) : (-1));
				Segment segment2 = segment;
				lock (item.Sync)
				{
					item.Segments.Clear();
					item.Segments.Add(segment2);
				}
				WebRequest req = null;
				WebResponse resp = null;
				try
				{
					Stream input = TakePrimed(needRange: false, out req, out resp) ?? OpenWhole(out req, out resp);
					item.Connections = 1;
					using (new FileStream(item.TempPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite))
					{
					}
					Receive(input, segment2, 0L, buffer);
					if (cancelled)
					{
						break;
					}
					if (item.TotalSize <= 0 || segment2.Downloaded >= item.TotalSize)
					{
						lock (item.Sync)
						{
							item.TotalSize = segment2.Downloaded;
							segment2.End = segment2.Downloaded - 1;
							break;
						}
					}
					throw new IOException("The server closed the connection early.");
				}
				catch (Exception ex)
				{
					if (cancelled)
					{
						break;
					}
					lastError = Describe(ex);
					if (++num > 5)
					{
						throw;
					}
					Wait(1000 * num);
				}
				finally
				{
					item.Connections = 0;
					Close(req, resp);
				}
			}
		}

		private void Receive(Stream input, Segment seg, long pos, byte[] buffer)
		{
			using (FileStream fileStream = new FileStream(item.TempPath, FileMode.Open, FileAccess.Write, FileShare.ReadWrite, 1))
			{
				fileStream.Position = pos;
				while (!cancelled)
				{
					int num = input.Read(buffer, 0, ReadSize());
					if (num <= 0)
					{
						break;
					}
					int num2;
					lock (item.Sync)
					{
						num2 = (int)Math.Min(num, seg.Remaining);
					}
					if (num2 > 0)
					{
						fileStream.Write(buffer, 0, num2);
						lock (item.Sync)
						{
							seg.Downloaded += num2;
						}
						limiter.Throttle(num2, IsCancelled);
					}
					if (num2 < num)
					{
						break;
					}
					lock (item.Sync)
					{
						if (seg.Remaining <= 0)
						{
							break;
						}
					}
				}
			}
		}

		private Stream TakePrimed(bool needRange, out WebRequest req, out WebResponse resp)
		{
			lock (primedLock)
			{
				req = null;
				resp = null;
				if (primedResponse == null)
				{
					return null;
				}
				HttpWebResponse httpWebResponse = primedResponse as HttpWebResponse;
				if (needRange && (httpWebResponse == null || httpWebResponse.StatusCode != HttpStatusCode.PartialContent))
				{
					return null;
				}
				req = primedRequest;
				resp = primedResponse;
				primedRequest = null;
				primedResponse = null;
			}
			return resp.GetResponseStream();
		}

		private void DropPrimed()
		{
			WebRequest req;
			WebResponse resp;
			lock (primedLock)
			{
				req = primedRequest;
				resp = primedResponse;
				primedRequest = null;
				primedResponse = null;
			}
			Close(req, resp);
		}

		private Stream OpenRange(long pos, long end, out WebRequest req, out WebResponse resp)
		{
			resp = null;
			if (IsFtp)
			{
				FtpWebRequest ftpWebRequest = CreateFtpRequest(resolvedUrl ?? item.Url, "RETR");
				ftpWebRequest.ContentOffset = pos;
				req = ftpWebRequest;
				Register(req);
				resp = req.GetResponse();
				return resp.GetResponseStream();
			}
			HttpWebRequest httpWebRequest = CreateHttpRequest(resolvedUrl ?? item.Url);
			httpWebRequest.AddRange(pos, end);
			req = httpWebRequest;
			Register(req);
			HttpWebResponse httpWebResponse = (HttpWebResponse)(resp = (HttpWebResponse)req.GetResponse());
			string text = httpWebResponse.Headers["Content-Range"] ?? "";
			if (httpWebResponse.StatusCode != HttpStatusCode.PartialContent || !text.StartsWith("bytes " + pos + "-"))
			{
				throw new IOException("The server stopped accepting range requests.");
			}
			return httpWebResponse.GetResponseStream();
		}

		private Stream OpenWhole(out WebRequest req, out WebResponse resp)
		{
			req = (IsFtp ? ((WebRequest)CreateFtpRequest(resolvedUrl ?? item.Url, "RETR")) : ((WebRequest)CreateHttpRequest(resolvedUrl ?? item.Url)));
			resp = null;
			Register(req);
			resp = req.GetResponse();
			return resp.GetResponseStream();
		}

		private void Close(WebRequest req, WebResponse resp)
		{
			if (req != null)
			{
				Unregister(req);
				try
				{
					req.Abort();
				}
				catch (Exception)
				{
				}
			}
			if (resp != null)
			{
				try
				{
					resp.Close();
				}
				catch (Exception)
				{
				}
			}
		}

		private void Complete()
		{
			string text = item.FullPath;
			if (File.Exists(text))
			{
				text = Util.UniquePath(text);
				item.FileName = Path.GetFileName(text);
			}
			File.Move(item.TempPath, text);
			item.CompletedTicks = DateTime.Now.Ticks;
			item.Status = DownloadStatus.Completed;
		}

		private HttpWebRequest CreateHttpRequest(string url)
		{
			HttpWebRequest httpWebRequest = (HttpWebRequest)WebRequest.Create(url);
			httpWebRequest.Method = "GET";
			httpWebRequest.UserAgent = agentOverride ?? Util.NormalizeUserAgent(string.IsNullOrEmpty(item.UserAgent) ? settings.UserAgent : item.UserAgent);
			httpWebRequest.Accept = "*/*";
			if (!string.IsNullOrEmpty(item.Referrer))
			{
				if (Uri.TryCreate(item.Referrer, UriKind.Absolute, out var result))
				{
					string text = result.GetLeftPart(UriPartial.Path);
					if (!string.IsNullOrEmpty(result.Query))
					{
						text += result.Query;
					}
					httpWebRequest.Referer = text;
					if (Util.SameHost(url, item.Referrer))
					{
						httpWebRequest.Headers["Origin"] = result.GetLeftPart(UriPartial.Authority);
					}
				}
				else
				{
					httpWebRequest.Referer = item.Referrer;
				}
			}
			Util.ApplyCookies(httpWebRequest, item.Cookies, item.Url);
			if (item.Headers != null)
			{
				ApplyHeaders(httpWebRequest, item.Headers);
			}
			httpWebRequest.AllowAutoRedirect = true;
			httpWebRequest.MaximumAutomaticRedirections = 20;
			httpWebRequest.AutomaticDecompression = DecompressionMethods.None;
			httpWebRequest.Timeout = 30000;
			httpWebRequest.ReadWriteTimeout = 30000;
			httpWebRequest.KeepAlive = true;
			return httpWebRequest;
		}

		private static void ApplyHeaders(HttpWebRequest req, Dictionary<string, string> headers)
		{
			foreach (KeyValuePair<string, string> header in headers)
			{
				switch (header.Key.ToLowerInvariant())
				{
				case "user-agent":
					req.UserAgent = header.Value;
					continue;
				case "accept":
					req.Accept = header.Value;
					continue;
				case "referer":
					req.Referer = header.Value;
					continue;
				case "accept-encoding":
				case "range":
				case "host":
				case "connection":
				case "content-length":
					continue;
				}
				try
				{
					req.Headers[header.Key] = header.Value;
				}
				catch (ArgumentException)
				{
				}
			}
		}

		private static FtpWebRequest CreateFtpRequest(string url, string method)
		{
			bool flag = url.StartsWith("ftps://", StringComparison.OrdinalIgnoreCase);
			if (flag)
			{
				url = "ftp://" + url.Substring(7);
			}
			Uri uri = new Uri(url);
			FtpWebRequest ftpWebRequest = (FtpWebRequest)WebRequest.Create(uri);
			ftpWebRequest.Method = method;
			ftpWebRequest.UseBinary = true;
			ftpWebRequest.UsePassive = true;
			ftpWebRequest.KeepAlive = false;
			ftpWebRequest.EnableSsl = flag;
			ftpWebRequest.Proxy = null;
			ftpWebRequest.Timeout = 30000;
			ftpWebRequest.ReadWriteTimeout = 30000;
			if (uri.UserInfo.Length > 0)
			{
				string[] array = uri.UserInfo.Split(new char[1] { ':' }, 2);
				ftpWebRequest.Credentials = new NetworkCredential(Uri.UnescapeDataString(array[0]), (array.Length > 1) ? Uri.UnescapeDataString(array[1]) : "");
			}
			else
			{
				ftpWebRequest.Credentials = new NetworkCredential("anonymous", "azdownloader@example.com");
			}
			return ftpWebRequest;
		}

		private int ReadSize()
		{
			int num = limiter.LimitKB * 1024;
			if (num <= 0)
			{
				return 262144;
			}
			return Math.Max(1024, Math.Min(262144, num / 8));
		}

		private void Register(WebRequest req)
		{
			lock (activeRequests)
			{
				activeRequests.Add(req);
				if (cancelled)
				{
					req.Abort();
				}
			}
		}

		private void Unregister(WebRequest req)
		{
			lock (activeRequests)
			{
				activeRequests.Remove(req);
			}
		}

		private void Wait(int milliseconds)
		{
			DateTime dateTime = DateTime.UtcNow.AddMilliseconds(milliseconds);
			while (!cancelled && DateTime.UtcNow < dateTime)
			{
				Thread.Sleep(100);
			}
		}

		private static long ParseContentRangeTotal(string header)
		{
			if (string.IsNullOrEmpty(header))
			{
				return -1L;
			}
			Match match = Regex.Match(header, "/(\\d+)\\s*$");
			if (!match.Success || !long.TryParse(match.Groups[1].Value, out var result))
			{
				return -1L;
			}
			return result;
		}

		private static string Describe(Exception ex)
		{
			if (!(ex is WebException ex2))
			{
				return ex.Message;
			}
			if (ex2.Response is HttpWebResponse httpWebResponse)
			{
				string result = $"HTTP {(int)httpWebResponse.StatusCode} {httpWebResponse.StatusDescription}";
				httpWebResponse.Close();
				return result;
			}
			if (ex2.Response is FtpWebResponse ftpWebResponse)
			{
				string result2 = string.Format("FTP {0} {1}", (int)ftpWebResponse.StatusCode, (ftpWebResponse.StatusDescription ?? "").Trim());
				ftpWebResponse.Close();
				return result2;
			}
			return ex2.Message;
		}
	}
}
