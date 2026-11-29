using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace AZDownloader
{
	internal class HlsDownloader : IDownloadJob
	{
		private class MediaPlaylist
		{
			public List<Segment2> Segments = new List<Segment2>();

			public string InitUrl;

			public bool IsFmp4;

			public double TargetDuration;
		}

		private class Segment2
		{
			public string Url;

			public byte[] Key;

			public byte[] Iv;

			public double Duration;
		}

		private const int MaxRetries = 5;

		private readonly DownloadItem item;

		private readonly Settings settings;

		private readonly SpeedLimiter limiter;

		private readonly List<HttpWebRequest> active = new List<HttpWebRequest>();

		private volatile bool cancelled;

		private volatile bool stopRequested;

		private volatile MediaDownloader fallbackJob;

		private volatile int fallbackRefererMode;

		private string cookieOwner;

		private Thread thread;

		private int nextSegment;

		private long[] segmentSizes;

		private string workDir;

		private readonly object refreshLock = new object();

		private static readonly string[] AdSegmentHosts = new string[1] { "googlevideo.com" };

		public DownloadItem Item => item;

		private bool UserCancelled => stopRequested;

		public event Action<IDownloadJob> Finished;

		public HlsDownloader(DownloadItem item, Settings settings, SpeedLimiter limiter)
		{
			this.item = item;
			this.settings = settings;
			this.limiter = limiter;
		}

		public static bool IsHlsUrl(string url)
		{
			if (!Uri.TryCreate(url, UriKind.Absolute, out var result))
			{
				return false;
			}
			string text = result.AbsolutePath.ToLowerInvariant();
			if (!text.EndsWith(".m3u8"))
			{
				return text.EndsWith(".m3u");
			}
			return true;
		}

		public static bool IsSupportedPage(string url)
		{
			if (!Uri.TryCreate(url, UriKind.Absolute, out var result))
			{
				return false;
			}
			string text = result.Host.ToLowerInvariant();
			if (!text.Contains("lulustream") && !text.Contains("luluvido") && !text.Contains("streamwish") && !text.Contains("filelions") && !text.Contains("vidguard"))
			{
				return text.Contains("vidhide");
			}
			return true;
		}

		public static string TryExtractFileCode(string url)
		{
			if (string.IsNullOrEmpty(url))
			{
				return null;
			}
			Match match = Regex.Match(url, "/([a-zA-Z0-9]{8,24})(_[a-z0-9]+)?/(master|index)\\.m3u8", RegexOptions.IgnoreCase);
			if (match.Success)
			{
				return match.Groups[1].Value;
			}
			Match match2 = Regex.Match(url, "[?&]fr?=([a-zA-Z0-9]{8,24})", RegexOptions.IgnoreCase);
			if (match2.Success)
			{
				return match2.Groups[1].Value;
			}
			return null;
		}

		public static string ResolveCandidatePageUrl(string streamUrl, string referrer)
		{
			if (!string.IsNullOrEmpty(referrer) && Uri.TryCreate(referrer, UriKind.Absolute, out var result) && result.AbsolutePath.Length > 1 && result.AbsolutePath != "/")
			{
				return referrer;
			}
			string text = TryExtractFileCode(streamUrl);
			if (!string.IsNullOrEmpty(text))
			{
				if (!string.IsNullOrEmpty(referrer) && Uri.TryCreate(referrer, UriKind.Absolute, out var result2))
				{
					return result2.GetLeftPart(UriPartial.Authority) + "/" + text;
				}
				return "https://luluvido.com/" + text;
			}
			return referrer;
		}

		public static string ExtractTitleFromHtml(string html)
		{
			if (string.IsNullOrEmpty(html))
			{
				return null;
			}
			Match match = Regex.Match(html, "<title>([^<]+)</title>", RegexOptions.IgnoreCase);
			if (match.Success)
			{
				string input = WebUtility.HtmlDecode(match.Groups[1].Value.Trim());
				input = Regex.Replace(input, "\\s*[-–|]\\s*(LuluStream|Luluvido|Streamtape|Watch Video Online|Watch Online|Free Download).*?$", "", RegexOptions.IgnoreCase).Trim();
				if (!string.IsNullOrEmpty(input))
				{
					return input;
				}
			}
			return null;
		}

		public static string GetYtDlpFallbackUrl(string url, string referrer)
		{
			if (string.IsNullOrEmpty(url))
			{
				url = "";
			}
			string text = url + " " + (referrer ?? "");
			if (text.IndexOf("dailymotion.com", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				Match match = Regex.Match(text, "(?:video/|manifest/video/)([a-zA-Z0-9]+)");
				if (match.Success)
				{
					return "https://www.dailymotion.com/video/" + match.Groups[1].Value;
				}
				if (!string.IsNullOrEmpty(referrer) && referrer.IndexOf("/video/", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					return referrer;
				}
			}
			if ((text.IndexOf("googlevideo.com", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("youtube.com", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("youtu.be", StringComparison.OrdinalIgnoreCase) >= 0) && !string.IsNullOrEmpty(referrer) && (referrer.IndexOf("watch?v=", StringComparison.OrdinalIgnoreCase) >= 0 || referrer.IndexOf("/shorts/", StringComparison.OrdinalIgnoreCase) >= 0 || referrer.IndexOf("youtu.be/", StringComparison.OrdinalIgnoreCase) >= 0))
			{
				return referrer;
			}
			if (text.IndexOf("vimeo.com", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				Match match2 = Regex.Match(text, "vimeo\\.com/(?:video/)?(\\d+)");
				if (match2.Success)
				{
					return "https://vimeo.com/" + match2.Groups[1].Value;
				}
				if (!string.IsNullOrEmpty(referrer))
				{
					return referrer;
				}
			}
			if (!string.IsNullOrEmpty(referrer) && Uri.TryCreate(referrer, UriKind.Absolute, out var result))
			{
				string refHost = result.Host.ToLowerInvariant();
				if (Media.VideoSites.Any((string s) => refHost == s || refHost.EndsWith("." + s)))
				{
					return referrer;
				}
			}
			return null;
		}

		public static MediaInfo Analyze(string url, string referrer, string cookies, string userAgent)
		{
			MediaInfo mediaInfo = new MediaInfo();
			mediaInfo.Title = "video";
			mediaInfo.Site = "HLS stream (built-in)";
			mediaInfo.ResolvedUrl = url;
			MediaInfo mediaInfo2 = mediaInfo;
			string text = url;
			try
			{
				string text2 = null;
				string text3 = ResolveCandidatePageUrl(url, referrer);
				if (!IsHlsUrl(url))
				{
					string title;
					string text4 = TryExtractFreshStream(url, cookies, userAgent, out title);
					if (!string.IsNullOrEmpty(text4))
					{
						referrer = url;
						url = text4;
						if (!string.IsNullOrEmpty(title))
						{
							mediaInfo2.Title = title;
						}
					}
				}
				else if (!string.IsNullOrEmpty(text3))
				{
					TryExtractFreshStream(text3, cookies, userAgent, out var title2, text);
					if (!string.IsNullOrEmpty(title2))
					{
						mediaInfo2.Title = title2;
					}
				}
				try
				{
					text2 = DownloadTextStatic(url, referrer, cookies, userAgent, text);
				}
				catch (WebException ex)
				{
					if (ex.Response is HttpWebResponse httpWebResponse && httpWebResponse.StatusCode == HttpStatusCode.Forbidden)
					{
						if (!string.IsNullOrEmpty(text3))
						{
							string title3;
							string text5 = TryExtractFreshStream(text3, cookies, userAgent, out title3, text);
							if (!string.IsNullOrEmpty(text5))
							{
								url = text5;
								referrer = text3;
								if (!string.IsNullOrEmpty(title3))
								{
									mediaInfo2.Title = title3;
								}
								text2 = DownloadTextStatic(url, referrer, cookies, userAgent, text);
							}
						}
						if (text2 == null && Tools.IsInstalled(Tools.YtDlp))
						{
							string ytDlpFallbackUrl = GetYtDlpFallbackUrl(url, referrer);
							if (!string.IsNullOrEmpty(ytDlpFallbackUrl))
							{
								return Media.Analyze(ytDlpFallbackUrl, referrer, cookies, userAgent);
							}
						}
					}
					if (text2 == null)
					{
						throw;
					}
				}
				if (text2 != null && text2.IndexOf("#EXT-X-STREAM-INF", StringComparison.Ordinal) >= 0)
				{
					mediaInfo2.ResolvedUrl = url;
					List<int> list = new List<int>();
					string[] array = text2.Split('\n');
					for (int i = 0; i < array.Length; i++)
					{
						string text6 = array[i].Trim();
						if (!text6.StartsWith("#EXT-X-STREAM-INF", StringComparison.Ordinal))
						{
							continue;
						}
						string text7 = Attr(text6, "RESOLUTION");
						if (text7 != null)
						{
							string[] array2 = text7.Split('x');
							if (array2.Length == 2 && int.TryParse(array2[1], out var result) && result > 0 && !list.Contains(result))
							{
								list.Add(result);
							}
						}
					}
					list.Sort((int a, int b) => b.CompareTo(a));
					if (list.Count > 0)
					{
						mediaInfo2.Options.Add(new MediaOption
						{
							Label = "Best quality (" + list[0] + "p MP4)",
							Format = "native-hls:height<=" + list[0],
							Container = "mp4"
						});
						foreach (int item in list.Skip(1))
						{
							mediaInfo2.Options.Add(new MediaOption
							{
								Label = item + "p MP4",
								Format = "native-hls:height<=" + item,
								Container = "mp4"
							});
						}
					}
				}
			}
			catch (Exception)
			{
			}
			if (mediaInfo2.Options.Count == 0)
			{
				mediaInfo2.Options.Add(new MediaOption
				{
					Label = "Best quality (MP4)",
					Format = "native-hls",
					Container = "mp4"
				});
			}
			return mediaInfo2;
		}

		public static string TryExtractFreshStream(string pageUrl, string cookies, string userAgent, out string title, string cookieOwner = null)
		{
			title = null;
			if (string.IsNullOrEmpty(pageUrl) || !Util.IsHttpUrl(pageUrl))
			{
				return null;
			}
			if (cookieOwner == null)
			{
				cookieOwner = pageUrl;
			}
			try
			{
				string text = DownloadTextStatic(pageUrl, null, cookies, userAgent, cookieOwner);
				title = ExtractTitleFromHtml(text);
				string text2 = ExtractFromHtml(text, pageUrl);
				if (!string.IsNullOrEmpty(text2))
				{
					return text2;
				}
				Match match = Regex.Match(text, "<iframe[^>]+src=[\"']([^\"']+)[\"']", RegexOptions.IgnoreCase);
				if (match.Success)
				{
					string value = match.Groups[1].Value;
					if (Uri.TryCreate(new Uri(pageUrl), value, out var result))
					{
						string html = DownloadTextStatic(result.AbsoluteUri, pageUrl, cookies, userAgent, cookieOwner);
						if (string.IsNullOrEmpty(title))
						{
							title = ExtractTitleFromHtml(html);
						}
						text2 = ExtractFromHtml(html, result.AbsoluteUri);
						if (!string.IsNullOrEmpty(text2))
						{
							return text2;
						}
					}
				}
			}
			catch (Exception)
			{
			}
			return null;
		}

		public static string TryExtractFreshStream(string pageUrl, string cookies, string userAgent, string cookieOwner)
		{
			string title;
			return TryExtractFreshStream(pageUrl, cookies, userAgent, out title, cookieOwner);
		}

		private static string ExtractFromHtml(string html, string pageUrl)
		{
			if (string.IsNullOrEmpty(html))
			{
				return null;
			}
			MatchCollection matchCollection = Regex.Matches(html, "eval\\(function\\(p,a,c,k,e,d\\)[\\s\\S]*?\\.split\\('\\|'\\)\\)\\)");
			foreach (Match item in matchCollection)
			{
				string text = Unpack(item.Value);
				if (!string.IsNullOrEmpty(text))
				{
					string text2 = FindStreamUrl(text);
					if (!string.IsNullOrEmpty(text2))
					{
						return text2;
					}
				}
			}
			return FindStreamUrl(html);
		}

		private static string FindStreamUrl(string text)
		{
			if (string.IsNullOrEmpty(text))
			{
				return null;
			}
			Match match = Regex.Match(text, "https?://[^\\s\"'<>]+\\.m3u8[^\\s\"'<>]*", RegexOptions.IgnoreCase);
			if (match.Success)
			{
				return match.Value.Replace("\\/", "/");
			}
			return null;
		}

		private static string Unpack(string script)
		{
			try
			{
				Match match = Regex.Match(script, "\\}\\('(.*)',(\\d+),(\\d+),'(.*)'\\.split\\('\\|'\\)");
				if (!match.Success)
				{
					return null;
				}
				string text = match.Groups[1].Value;
				int radix = int.Parse(match.Groups[2].Value);
				int num = int.Parse(match.Groups[3].Value);
				string[] array = match.Groups[4].Value.Split('|');
				while (num-- > 0)
				{
					string text2 = UtilItoa(num, radix);
					string replacement = ((num < array.Length && !string.IsNullOrEmpty(array[num])) ? array[num] : text2);
					text = Regex.Replace(text, "\\b" + text2 + "\\b", replacement);
				}
				return text;
			}
			catch
			{
				return null;
			}
		}

		private static string UtilItoa(int num, int radix)
		{
			string text = "";
			do
			{
				int num2 = num % radix;
				char c = ((num2 > 35) ? ((char)(num2 + 29)) : ((num2 > 9) ? ((char)(num2 + 87)) : ((char)(num2 + 48))));
				text = c + text;
				num /= radix;
			}
			while (num > 0);
			return text;
		}

		private static string DownloadTextStatic(string url, string referrer, string cookies, string userAgent, string cookieOwner)
		{
			HttpWebRequest httpWebRequest = (HttpWebRequest)WebRequest.Create(url);
			httpWebRequest.UserAgent = Util.NormalizeUserAgent(userAgent);
			httpWebRequest.Accept = "*/*";
			if (!string.IsNullOrEmpty(referrer))
			{
				if (Uri.TryCreate(referrer, UriKind.Absolute, out var result))
				{
					string text = result.GetLeftPart(UriPartial.Path);
					if (!string.IsNullOrEmpty(result.Query))
					{
						text += result.Query;
					}
					httpWebRequest.Referer = text;
					if (Util.SameHost(url, referrer))
					{
						httpWebRequest.Headers["Origin"] = result.GetLeftPart(UriPartial.Authority);
					}
				}
				else
				{
					httpWebRequest.Referer = referrer;
				}
			}
			Util.ApplyCookies(httpWebRequest, cookies, cookieOwner);
			httpWebRequest.AutomaticDecompression = DecompressionMethods.Deflate | DecompressionMethods.GZip;
			httpWebRequest.Timeout = 15000;
			httpWebRequest.ReadWriteTimeout = 15000;
			try
			{
				using (HttpWebResponse httpWebResponse = (HttpWebResponse)httpWebRequest.GetResponse())
				{
					using (StreamReader streamReader = new StreamReader(httpWebResponse.GetResponseStream(), Encoding.UTF8))
					{
						return streamReader.ReadToEnd();
					}
				}
			}
			catch (WebException ex)
			{
				if (ex.Response is HttpWebResponse httpWebResponse2 && httpWebResponse2.StatusCode == HttpStatusCode.Forbidden && !string.IsNullOrEmpty(referrer))
				{
					return DownloadTextStatic(url, null, cookies, userAgent, cookieOwner);
				}
				throw;
			}
		}

		public void Start()
		{
			thread = new Thread(Run)
			{
				IsBackground = true,
				Name = "HLS " + item.Id
			};
			thread.Start();
		}

		public void Stop()
		{
			stopRequested = true;
			cancelled = true;
			fallbackJob?.Stop();
			lock (active)
			{
				foreach (HttpWebRequest item in active)
				{
					item.Abort();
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

		private void TryRefreshPlaylistSegments(MediaPlaylist playlist)
		{
			lock (refreshLock)
			{
				try
				{
					string text = ResolveCandidatePageUrl(item.Url, item.Referrer);
					string text2 = TryExtractFreshStream(text, item.Cookies, item.UserAgent, cookieOwner);
					if (!string.IsNullOrEmpty(text2) && Uri.TryCreate(text2, UriKind.Absolute, out var result) && !string.IsNullOrEmpty(result.Query))
					{
						string query = result.Query;
						item.Url = text2;
						item.Referrer = text;
						for (int i = 0; i < playlist.Segments.Count; i++)
						{
							string url = playlist.Segments[i].Url;
							int num = url.IndexOf('?');
							playlist.Segments[i].Url = ((num >= 0) ? url.Substring(0, num) : url) + query;
						}
					}
				}
				catch
				{
				}
			}
		}

		private void Run()
		{
			try
			{
				cookieOwner = item.Url;
				workDir = item.MediaWorkDir;
				Directory.CreateDirectory(workDir);
				if (string.IsNullOrEmpty(item.SaveDir))
				{
					item.SaveDir = Categories.FolderFor(settings, "Video");
				}
				Directory.CreateDirectory(item.SaveDir);
				item.StatusDetail = "Reading the stream playlist...";
				string text = ResolveCandidatePageUrl(item.Url, item.Referrer);
				if (!IsHlsUrl(item.Url))
				{
					string title;
					string text2 = TryExtractFreshStream(item.Url, item.Cookies, item.UserAgent, out title, cookieOwner);
					if (!string.IsNullOrEmpty(text2))
					{
						item.Referrer = item.Url;
						item.Url = text2;
						if (!string.IsNullOrEmpty(title) && (string.IsNullOrEmpty(item.Title) || item.Title == "video"))
						{
							item.Title = title;
						}
					}
				}
				MediaPlaylist playlist;
				try
				{
					playlist = ResolvePlaylist(item.Url);
				}
				catch (Exception ex)
				{
					if (!ex.Message.Contains("(403)"))
					{
						throw;
					}
					if (string.IsNullOrEmpty(text))
					{
						goto IL_0242;
					}
					item.StatusDetail = "Refreshing video stream link...";
					string title2;
					string text3 = TryExtractFreshStream(text, item.Cookies, item.UserAgent, out title2, cookieOwner);
					if (string.IsNullOrEmpty(text3) || !(text3 != item.Url))
					{
						goto IL_0242;
					}
					item.Referrer = text;
					item.Url = text3;
					if (!string.IsNullOrEmpty(title2) && (string.IsNullOrEmpty(item.Title) || item.Title == "video"))
					{
						item.Title = title2;
					}
					playlist = ResolvePlaylist(item.Url);
					goto end_IL_015a;
					IL_0242:
					if (Tools.IsInstalled(Tools.YtDlp))
					{
						string ytDlpFallbackUrl = GetYtDlpFallbackUrl(item.Url, item.Referrer);
						if (!string.IsNullOrEmpty(ytDlpFallbackUrl))
						{
							item.Url = ytDlpFallbackUrl;
							item.StatusDetail = "Downloading via video engine...";
							if (item.MediaChoice != null && (string.IsNullOrEmpty(item.MediaChoice.Format) || item.MediaChoice.Format.StartsWith("native-hls", StringComparison.OrdinalIgnoreCase)))
							{
								int targetHeight = GetTargetHeight(item.MediaChoice);
								item.MediaChoice.Format = "bv*+ba/b";
								item.MediaChoice.Sort = ((targetHeight > 0) ? ("res:" + targetHeight + ",vcodec:h264,acodec:m4a") : "res,vcodec:h264,acodec:m4a");
								item.MediaChoice.Container = "mp4";
							}
							RunFallback();
							return;
						}
					}
					throw;
					end_IL_015a:;
				}
				DropInsertedAds(playlist);
				item.ResumeSupported = false;
				item.TotalSize = -1L;
				if (UserCancelled)
				{
					item.Status = DownloadStatus.Paused;
					return;
				}
				DownloadSegments(playlist);
				if (UserCancelled)
				{
					item.Status = DownloadStatus.Paused;
					return;
				}
				int num = segmentSizes.Count((long s) => s == 0);
				if (num > 0)
				{
					throw new IOException(num + " of " + segmentSizes.Length + " stream pieces could not be downloaded. Resume to try again.");
				}
				item.StatusDetail = "Finishing...";
				Assemble(playlist);
				MaybeRemux();
				item.CompletedTicks = DateTime.Now.Ticks;
				item.Status = DownloadStatus.Completed;
				try
				{
					Directory.Delete(workDir, recursive: true);
				}
				catch (Exception)
				{
				}
			}
			catch (Exception ex3)
			{
				if (UserCancelled)
				{
					item.Status = DownloadStatus.Paused;
					return;
				}
				bool flag;
				try
				{
					flag = Tools.IsInstalled(Tools.YtDlp);
				}
				catch (Exception)
				{
					flag = false;
				}
				if (flag)
				{
					string ytDlpFallbackUrl2 = GetYtDlpFallbackUrl(item.Url, item.Referrer);
					if (!string.IsNullOrEmpty(ytDlpFallbackUrl2) && !item.Url.Equals(ytDlpFallbackUrl2, StringComparison.OrdinalIgnoreCase))
					{
						try
						{
							item.Url = ytDlpFallbackUrl2;
							item.StatusDetail = "Downloading via video engine...";
							if (item.MediaChoice != null && (string.IsNullOrEmpty(item.MediaChoice.Format) || item.MediaChoice.Format.StartsWith("native-hls", StringComparison.OrdinalIgnoreCase)))
							{
								int targetHeight2 = GetTargetHeight(item.MediaChoice);
								item.MediaChoice.Format = "bv*+ba/b";
								item.MediaChoice.Sort = ((targetHeight2 > 0) ? ("res:" + targetHeight2 + ",vcodec:h264,acodec:m4a") : "res,vcodec:h264,acodec:m4a");
								item.MediaChoice.Container = "mp4";
							}
							RunFallback();
							return;
						}
						catch (Exception)
						{
						}
					}
				}
				string text4 = ex3.Message;
				if (text4.Contains("(403)") && (item.Url.Contains("?t=") || item.Url.Contains("&t=") || item.Url.Contains("token=") || item.Url.Contains("expire=")))
				{
					text4 = "Video stream link expired (403 Forbidden). Please play the video in your browser and click Download for a fresh link.";
				}
				item.ErrorMessage = text4;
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

		private void DropInsertedAds(MediaPlaylist playlist)
		{
			Uri uri;
			Func<string, bool> isAd = (string u) => Uri.TryCreate(u, UriKind.Absolute, out uri) && AdSegmentHosts.Any((string h) => uri.Host.Equals(h, StringComparison.OrdinalIgnoreCase) || uri.Host.EndsWith("." + h, StringComparison.OrdinalIgnoreCase));
			if (!item.Url.Contains("dai.google.com") && !item.Url.Contains("pubads.g.doubleclick.net"))
			{
				return;
			}
			int num = playlist.Segments.Count((Segment2 s) => isAd(s.Url));
			if (num != 0 && num != playlist.Segments.Count)
			{
				playlist.Segments.RemoveAll((Segment2 s) => isAd(s.Url));
				log("Skipped " + num + " inserted ad segment(s)");
			}
		}

		private static void log(string s)
		{
		}

		private MediaPlaylist ResolvePlaylist(string url)
		{
			string text = DownloadText(url);
			if (text.IndexOf("#EXT-X-STREAM-INF", StringComparison.Ordinal) >= 0)
			{
				int targetHeight = GetTargetHeight(item.MediaChoice);
				string text2 = PickVariant(text, url, targetHeight);
				if (text2 == null)
				{
					throw new IOException("The stream playlist has no playable quality.");
				}
				text = DownloadText(text2);
				url = text2;
			}
			return ParseMediaPlaylist(text, url);
		}

		private static int GetTargetHeight(MediaOption choice)
		{
			if (choice == null)
			{
				return -1;
			}
			if (!string.IsNullOrEmpty(choice.Format))
			{
				Match match = Regex.Match(choice.Format, "height<=(\\d+)");
				if (match.Success)
				{
					return int.Parse(match.Groups[1].Value);
				}
			}
			if (!string.IsNullOrEmpty(choice.Label))
			{
				Match match2 = Regex.Match(choice.Label, "(\\d+)p");
				if (match2.Success)
				{
					return int.Parse(match2.Groups[1].Value);
				}
			}
			return -1;
		}

		private static string PickVariant(string master, string baseUrl, int targetHeight)
		{
			string text = null;
			long num = -1L;
			string text2 = null;
			string text3 = null;
			long num2 = long.MaxValue;
			string[] array = master.Split('\n');
			for (int i = 0; i < array.Length; i++)
			{
				string text4 = array[i].Trim();
				if (!text4.StartsWith("#EXT-X-STREAM-INF", StringComparison.Ordinal))
				{
					continue;
				}
				long num3 = ParseLong(Attr(text4, "BANDWIDTH"));
				long num4 = 0L;
				long num5 = 0L;
				string text5 = Attr(text4, "RESOLUTION");
				if (text5 != null)
				{
					string[] array2 = text5.Split('x');
					if (array2.Length == 2)
					{
						long num6 = ParseLong(array2[0]);
						num5 = ParseLong(array2[1]);
						num4 = num6 * num5;
					}
				}
				long num7 = ((num4 > 0) ? (num4 * 1000000 + num3) : num3);
				for (int j = i + 1; j < array.Length; j++)
				{
					string text6 = array[j].Trim();
					if (text6.Length == 0 || text6.StartsWith("#", StringComparison.Ordinal))
					{
						continue;
					}
					string text7 = Resolve(baseUrl, text6);
					if (targetHeight > 0 && num5 > 0)
					{
						if (num5 == targetHeight)
						{
							text2 = text7;
						}
						else if (num5 <= targetHeight && targetHeight - num5 < num2)
						{
							num2 = targetHeight - num5;
							text3 = text7;
						}
					}
					if (num7 > num)
					{
						num = num7;
						text = text7;
					}
					break;
				}
			}
			return text2 ?? text3 ?? text;
		}

		private MediaPlaylist ParseMediaPlaylist(string text, string baseUrl)
		{
			MediaPlaylist mediaPlaylist = new MediaPlaylist();
			byte[] array = null;
			byte[] array2 = null;
			long num = 0L;
			int num2 = 0;
			double duration = 0.0;
			string[] array3 = text.Split('\n');
			foreach (string text2 in array3)
			{
				string text3 = text2.Trim();
				if (text3.Length == 0)
				{
					continue;
				}
				if (text3.StartsWith("#EXT-X-MEDIA-SEQUENCE", StringComparison.Ordinal))
				{
					num = ParseLong(text3.Substring(text3.IndexOf(':') + 1));
				}
				else if (text3.StartsWith("#EXT-X-TARGETDURATION", StringComparison.Ordinal))
				{
					mediaPlaylist.TargetDuration = ParseDouble(text3.Substring(text3.IndexOf(':') + 1));
				}
				else if (text3.StartsWith("#EXT-X-MAP", StringComparison.Ordinal))
				{
					string text4 = Attr(text3, "URI");
					if (text4 != null)
					{
						mediaPlaylist.InitUrl = Resolve(baseUrl, text4);
						mediaPlaylist.IsFmp4 = true;
					}
				}
				else if (text3.StartsWith("#EXT-X-KEY", StringComparison.Ordinal))
				{
					string text5 = Attr(text3, "METHOD");
					if (text5 == "NONE")
					{
						array = null;
						array2 = null;
						continue;
					}
					if (!(text5 == "AES-128"))
					{
						throw new IOException("This stream uses encryption A-Z Downloader can't open (" + text5 + ").");
					}
					string text6 = Attr(text3, "URI");
					if (text6 != null)
					{
						string text7 = Resolve(baseUrl, text6);
						try
						{
							array = DownloadBytes(text7);
						}
						catch (Exception ex)
						{
							if (ex.Message.Contains("(403)") && !string.IsNullOrEmpty(item.Referrer))
							{
								string text8 = TryExtractFreshStream(item.Referrer, item.Cookies, item.UserAgent, cookieOwner);
								if (!string.IsNullOrEmpty(text8) && Uri.TryCreate(text8, UriKind.Absolute, out var result) && !string.IsNullOrEmpty(result.Query))
								{
									int num3 = text7.IndexOf('?');
									text7 = ((num3 >= 0) ? text7.Substring(0, num3) : text7) + result.Query;
									array = DownloadBytes(text7);
								}
							}
							if (array == null)
							{
								throw;
							}
						}
					}
					string text9 = Attr(text3, "IV");
					array2 = ((text9 != null) ? HexToBytes(IvHex(text9)) : null);
				}
				else if (text3.StartsWith("#EXTINF", StringComparison.Ordinal))
				{
					duration = ParseDouble(text3.Substring(8).Split(',')[0]);
				}
				else if (!text3.StartsWith("#", StringComparison.Ordinal))
				{
					Segment2 segment = new Segment2();
					segment.Url = Resolve(baseUrl, text3);
					segment.Key = array;
					segment.Duration = duration;
					Segment2 segment2 = segment;
					if (array != null)
					{
						segment2.Iv = array2 ?? SequenceIv(num + num2);
					}
					mediaPlaylist.Segments.Add(segment2);
					num2++;
					duration = 0.0;
				}
			}
			if (mediaPlaylist.Segments.Count == 0)
			{
				throw new IOException("The stream playlist has no segments. Live streams aren't supported.");
			}
			if (!mediaPlaylist.IsFmp4 && mediaPlaylist.Segments[0].Url.ToLowerInvariant().Contains(".mp4"))
			{
				mediaPlaylist.IsFmp4 = true;
			}
			return mediaPlaylist;
		}

		private void DownloadSegments(MediaPlaylist playlist)
		{
			int count = playlist.Segments.Count;
			segmentSizes = new long[count];
			item.StatusDetail = null;
			nextSegment = 0;
			long num = 0L;
			string[] files = Directory.GetFiles(workDir, "*.tmp");
			foreach (string path in files)
			{
				Util.TryDelete(path);
			}
			string text = ((count > 0) ? playlist.Segments[0].Url : "");
			int num2 = text.IndexOf('?');
			string text2 = count + "\n" + ((num2 >= 0) ? text.Substring(0, num2) : text);
			string path2 = Path.Combine(workDir, "playlist.id");
			if (!File.Exists(path2) || File.ReadAllText(path2) != text2)
			{
				string[] files2 = Directory.GetFiles(workDir, "seg*.part");
				foreach (string path3 in files2)
				{
					Util.TryDelete(path3);
				}
				Util.TryDelete(Path.Combine(workDir, "init.mp4"));
				File.WriteAllText(path2, text2);
			}
			for (int k = 0; k < count; k++)
			{
				string text3 = Path.Combine(workDir, "seg" + k.ToString("D6") + ".part");
				if (File.Exists(text3))
				{
					segmentSizes[k] = new FileInfo(text3).Length;
					num += segmentSizes[k];
				}
			}
			if (playlist.InitUrl != null)
			{
				string path4 = Path.Combine(workDir, "init.mp4");
				if (!File.Exists(path4))
				{
					WriteAtomic(path4, DownloadBytes(playlist.InitUrl));
				}
			}
			if (count > 0 && segmentSizes[0] == 0)
			{
				try
				{
					byte[] array = DownloadBytes(playlist.Segments[0].Url);
					if (playlist.Segments[0].Key != null)
					{
						array = DecryptAes(array, playlist.Segments[0].Key, playlist.Segments[0].Iv);
					}
					string path5 = Path.Combine(workDir, "seg000000.part");
					WriteAtomic(path5, array);
					segmentSizes[0] = array.Length;
				}
				catch
				{
				}
			}
			int num3 = Math.Max(1, Math.Min(settings.Connections, count));
			List<Thread> list = new List<Thread>();
			Exception failure = null;
			for (int l = 0; l < num3; l++)
			{
				Thread thread = new Thread((ThreadStart)delegate
				{
					try
					{
						SegmentWorker(playlist);
					}
					catch (Exception value)
					{
						Interlocked.CompareExchange(ref failure, value, null);
						cancelled = true;
					}
				});
				thread.IsBackground = true;
				Thread thread2 = thread;
				thread2.Start();
				list.Add(thread2);
			}
			foreach (Thread item in list)
			{
				item.Join();
			}
			if (failure != null && !UserCancelled)
			{
				throw failure;
			}
			this.item.MediaBytes = segmentSizes.Sum();
		}

		private static void WriteAtomic(string path, byte[] data)
		{
			string text = path + ".tmp";
			File.WriteAllBytes(text, data);
			if (File.Exists(path))
			{
				File.Delete(path);
			}
			File.Move(text, path);
		}

		private void RunFallback()
		{
			if (stopRequested)
			{
				item.Status = DownloadStatus.Paused;
				return;
			}
			MediaDownloader mediaDownloader = (fallbackJob = new MediaDownloader(item, settings, limiter));
			if (stopRequested)
			{
				item.Status = DownloadStatus.Paused;
			}
			else
			{
				mediaDownloader.Run();
			}
		}

		private void SegmentWorker(MediaPlaylist playlist)
		{
			int count = playlist.Segments.Count;
			while (!cancelled)
			{
				int num = Interlocked.Increment(ref nextSegment) - 1;
				if (num >= count)
				{
					break;
				}
				string path = Path.Combine(workDir, "seg" + num.ToString("D6") + ".part");
				if (File.Exists(path) && segmentSizes[num] > 0)
				{
					continue;
				}
				Segment2 segment = playlist.Segments[num];
				byte[] array = null;
				for (int i = 0; i <= 5 && !cancelled; i++)
				{
					try
					{
						array = DownloadBytes(segment.Url);
					}
					catch (OperationCanceledException)
					{
						return;
					}
					catch (Exception ex2)
					{
						if (cancelled)
						{
							return;
						}
						if (i == 5)
						{
							throw;
						}
						if (ex2.Message.Contains("(403)") && !string.IsNullOrEmpty(item.Referrer))
						{
							TryRefreshPlaylistSegments(playlist);
						}
						Wait(1000 * (i + 1));
						continue;
					}
					break;
				}
				if (cancelled || array == null)
				{
					break;
				}
				if (segment.Key != null)
				{
					array = DecryptAes(array, segment.Key, segment.Iv);
				}
				WriteAtomic(path, array);
				segmentSizes[num] = array.Length;
				item.Connections = Math.Max(1, Math.Min(settings.Connections, count - num));
				item.MediaBytes = segmentSizes.Sum();
				long num2 = segmentSizes.Count((long s) => s > 0);
				if (num2 > 0)
				{
					item.TotalSize = (long)((double)segmentSizes.Sum() / (double)num2 * (double)count);
				}
			}
		}

		private void Assemble(MediaPlaylist playlist)
		{
			string text = (playlist.IsFmp4 ? ".mp4" : ".ts");
			string text2 = ((!string.IsNullOrEmpty(item.FileName) && !item.FileName.Equals("video.mp4", StringComparison.OrdinalIgnoreCase) && !item.FileName.Equals("video.ts", StringComparison.OrdinalIgnoreCase) && !item.FileName.Equals("video", StringComparison.OrdinalIgnoreCase)) ? Util.StripMediaExtension(item.FileName) : null);
			string text3 = ((!string.IsNullOrEmpty(item.Title) && !item.Title.Equals("video", StringComparison.OrdinalIgnoreCase)) ? item.Title : null);
			string name = text2 ?? text3 ?? ((!string.IsNullOrEmpty(item.FileName)) ? Util.StripMediaExtension(item.FileName) : "video");
			string text4 = Util.SanitizeFileName(Util.ShortenName(Util.SanitizeFileName(name), Util.MaxNameLength(item.SaveDir)));
			if (text4.Length == 0)
			{
				text4 = "video";
			}
			string text5 = Util.UniquePath(Path.Combine(item.SaveDir, text4 + text));
			using (FileStream output = new FileStream(text5, FileMode.Create, FileAccess.Write))
			{
				if (playlist.IsFmp4)
				{
					string path = Path.Combine(workDir, "init.mp4");
					if (File.Exists(path))
					{
						AppendFile(output, path);
					}
				}
				for (int i = 0; i < playlist.Segments.Count; i++)
				{
					string path2 = Path.Combine(workDir, "seg" + i.ToString("D6") + ".part");
					if (File.Exists(path2))
					{
						AppendFile(output, path2);
					}
				}
			}
			item.SaveDir = Path.GetDirectoryName(text5);
			item.FileName = Path.GetFileName(text5);
			item.MediaBytes = new FileInfo(text5).Length;
			item.TotalSize = item.MediaBytes;
		}

		private void MaybeRemux()
		{
			if (!item.FileName.EndsWith(".ts", StringComparison.OrdinalIgnoreCase) || !Tools.IsInstalled(Tools.FFmpeg))
			{
				return;
			}
			try
			{
				string fullPath = item.FullPath;
				string text = Util.UniquePath(Path.ChangeExtension(fullPath, ".mp4"));
				List<string> list = new List<string>();
				list.Add("-hide_banner");
				list.Add("-loglevel");
				list.Add("error");
				list.Add("-y");
				list.Add("-i");
				list.Add(fullPath);
				list.Add("-map");
				list.Add("0:v?");
				list.Add("-map");
				list.Add("0:a?");
				list.Add("-c");
				list.Add("copy");
				list.Add("-movflags");
				list.Add("+faststart");
				list.Add(text);
				List<string> args = list;
				item.StatusDetail = "Converting to MP4...";
				ProcessRunner.Capture(Tools.PathOf(Tools.FFmpeg), ProcessRunner.Join(args), 600000, out var stderr, out var exitCode);
				if (exitCode != 0)
				{
					Util.TryDelete(text);
					List<string> list2 = new List<string>();
					list2.Add("-hide_banner");
					list2.Add("-loglevel");
					list2.Add("error");
					list2.Add("-y");
					list2.Add("-err_detect");
					list2.Add("ignore_err");
					list2.Add("-i");
					list2.Add(fullPath);
					list2.Add("-map");
					list2.Add("0:v?");
					list2.Add("-map");
					list2.Add("0:a?");
					list2.Add("-c:v");
					list2.Add("copy");
					list2.Add("-c:a");
					list2.Add("aac");
					list2.Add("-b:a");
					list2.Add("192k");
					list2.Add("-movflags");
					list2.Add("+faststart");
					list2.Add(text);
					List<string> args2 = list2;
					ProcessRunner.Capture(Tools.PathOf(Tools.FFmpeg), ProcessRunner.Join(args2), 600000, out stderr, out exitCode);
				}
				if (exitCode == 0 && File.Exists(text))
				{
					Util.TryDelete(fullPath);
					item.FileName = Path.GetFileName(text);
					item.MediaBytes = new FileInfo(text).Length;
					item.TotalSize = item.MediaBytes;
				}
				else
				{
					Util.TryDelete(text);
				}
			}
			catch (Exception)
			{
			}
		}

		private static void AppendFile(Stream output, string path)
		{
			using (FileStream fileStream = new FileStream(path, FileMode.Open, FileAccess.Read))
			{
				byte[] array = new byte[131072];
				int count;
				while ((count = fileStream.Read(array, 0, array.Length)) > 0)
				{
					output.Write(array, 0, count);
				}
			}
		}

		private HttpWebRequest Create(string url, int refererMode = -1)
		{
			if (refererMode < 0)
			{
				refererMode = fallbackRefererMode;
			}
			HttpWebRequest httpWebRequest = (HttpWebRequest)WebRequest.Create(url);
			httpWebRequest.UserAgent = Util.NormalizeUserAgent(string.IsNullOrEmpty(item.UserAgent) ? settings.UserAgent : item.UserAgent);
			httpWebRequest.Accept = "*/*";
			if (refererMode == 0 && !string.IsNullOrEmpty(item.Referrer))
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
			else if (refererMode == 1)
			{
				try
				{
					string uriString = ((!string.IsNullOrEmpty(item.Url)) ? item.Url : url);
					Uri uri = new Uri(uriString);
					httpWebRequest.Referer = uri.GetLeftPart(UriPartial.Authority) + "/";
				}
				catch
				{
				}
			}
			if (item.Headers != null)
			{
				foreach (KeyValuePair<string, string> header in item.Headers)
				{
					if (!header.Key.Equals("Origin", StringComparison.OrdinalIgnoreCase) || refererMode <= 0)
					{
						try
						{
							httpWebRequest.Headers[header.Key] = header.Value;
						}
						catch
						{
						}
					}
				}
			}
			Util.ApplyCookies(httpWebRequest, item.Cookies, cookieOwner ?? item.Url);
			httpWebRequest.AutomaticDecompression = DecompressionMethods.Deflate | DecompressionMethods.GZip;
			httpWebRequest.Timeout = 30000;
			httpWebRequest.ReadWriteTimeout = 30000;
			return httpWebRequest;
		}

		private byte[] DownloadBytes(string url)
		{
			int num = fallbackRefererMode;
			while (true)
			{
				HttpWebRequest httpWebRequest = Create(url, num);
				lock (active)
				{
					active.Add(httpWebRequest);
					if (cancelled)
					{
						httpWebRequest.Abort();
					}
				}
				try
				{
					using (HttpWebResponse httpWebResponse = (HttpWebResponse)httpWebRequest.GetResponse())
					{
						using (Stream stream = httpWebResponse.GetResponseStream())
						{
							using (MemoryStream memoryStream = new MemoryStream())
							{
								byte[] array = new byte[65536];
								int num2;
								while ((num2 = stream.Read(array, 0, array.Length)) > 0)
								{
									if (cancelled)
									{
										throw new OperationCanceledException();
									}
									memoryStream.Write(array, 0, num2);
									limiter.Throttle(num2, () => cancelled);
								}
								return memoryStream.ToArray();
							}
						}
					}
				}
				catch (WebException ex)
				{
					if (!(ex.Response is HttpWebResponse httpWebResponse2) || httpWebResponse2.StatusCode != HttpStatusCode.Forbidden || num >= 2 || cancelled)
					{
						throw;
					}
					num = (fallbackRefererMode = num + 1);
				}
				finally
				{
					lock (active)
					{
						active.Remove(httpWebRequest);
					}
				}
			}
		}

		private string DownloadText(string url)
		{
			return Encoding.UTF8.GetString(DownloadBytes(url)).Replace("\r", "");
		}

		private void Wait(int ms)
		{
			DateTime dateTime = DateTime.UtcNow.AddMilliseconds(ms);
			while (!cancelled && DateTime.UtcNow < dateTime)
			{
				Thread.Sleep(100);
			}
		}

		private static byte[] DecryptAes(byte[] data, byte[] key, byte[] iv)
		{
			if (key == null || key.Length != 16)
			{
				throw new IOException("The stream's AES-128 key is invalid (" + ((key != null) ? key.Length : 0) + " bytes).");
			}
			if (iv == null || iv.Length != 16)
			{
				throw new IOException("The stream's AES-128 IV is invalid (" + ((iv != null) ? iv.Length : 0) + " bytes).");
			}
			using (Aes aes = Aes.Create())
			{
				aes.Key = key;
				aes.IV = iv;
				aes.Mode = CipherMode.CBC;
				aes.Padding = PaddingMode.PKCS7;
				using (ICryptoTransform cryptoTransform = aes.CreateDecryptor())
				{
					return cryptoTransform.TransformFinalBlock(data, 0, data.Length);
				}
			}
		}

		private static byte[] SequenceIv(long sequence)
		{
			return new byte[16]
			{
				0,
				0,
				0,
				0,
				0,
				0,
				0,
				0,
				0,
				0,
				0,
				0,
				(byte)(sequence >> 24),
				(byte)(sequence >> 16),
				(byte)(sequence >> 8),
				(byte)sequence
			};
		}

		private static string IvHex(string text)
		{
			string text2 = text.Trim();
			if (text2.StartsWith("0x") || text2.StartsWith("0X"))
			{
				text2 = text2.Substring(2);
			}
			if (text2.Length >= 32)
			{
				return text2;
			}
			return text2.PadLeft(32, '0');
		}

		private static byte[] HexToBytes(string hex)
		{
			hex = hex.Trim();
			if (hex.StartsWith("0x") || hex.StartsWith("0X"))
			{
				hex = hex.Substring(2);
			}
			if (hex.Length % 2 == 1)
			{
				hex = "0" + hex;
			}
			byte[] array = new byte[hex.Length / 2];
			for (int i = 0; i < array.Length; i++)
			{
				array[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
			}
			return array;
		}

		private static string Attr(string line, string name)
		{
			Match match = Regex.Match(line, name + "=\"([^\"]*)\"");
			if (match.Success)
			{
				return match.Groups[1].Value;
			}
			match = Regex.Match(line, name + "=([^,]+)");
			if (!match.Success)
			{
				return null;
			}
			return match.Groups[1].Value.Trim();
		}

		private static string Resolve(string baseUrl, string reference)
		{
			if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var result))
			{
				return reference;
			}
			if (!Uri.TryCreate(result, reference, out var result2))
			{
				return reference;
			}
			if (string.IsNullOrEmpty(result2.Query) && !string.IsNullOrEmpty(result.Query))
			{
				return result2.AbsoluteUri + result.Query;
			}
			return result2.AbsoluteUri;
		}

		private static long ParseLong(string s)
		{
			if (!long.TryParse((s ?? "").Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
			{
				return 0L;
			}
			return result;
		}

		private static double ParseDouble(string s)
		{
			if (!double.TryParse((s ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
			{
				return 0.0;
			}
			return result;
		}
	}
}
