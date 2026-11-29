using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace AZDownloader
{
	internal static class Media
	{
		public const string DrmMessage = "This service protects its videos with DRM copy protection, which A-Z Downloader doesn't download.";

		public static readonly string[] VideoSites = new string[]
		{
			"youtube.com", "youtu.be", "youtube-nocookie.com", "drive.google.com", "docs.google.com", "youtube.googleapis.com", "photos.google.com", "threads.net", "threads.com", "bilibili.tv", "vidio.com", "likee.video", "snapchat.com", "vimeo.com", "dailymotion.com", "twitch.tv", "facebook.com", "fb.watch", "instagram.com", "twitter.com",
			"x.com", "tiktok.com", "soundcloud.com", "bilibili.com", "reddit.com", "v.redd.it", "streamable.com", "bandcamp.com", "rumble.com", "odysee.com",
			"ted.com", "mixcloud.com", "nicovideo.jp", "vk.com", "ok.ru", "bitchute.com", "kick.com", "loom.com", "imgur.com", "9gag.com",
			"pinterest.com", "linkedin.com", "bbc.co.uk", "cnn.com", "arte.tv", "lulustream.com", "luluvido.com", "pornhub.com", "xvideos.com", "xnxx.com",
			"spankbang.com", "redtube.com", "youporn.com", "eporner.com", "tube8.com"
		};

		private static readonly Regex FileExtension = new Regex("\\.(?:zip|rar|7z|tar|gz|tgz|bz2|xz|zst|iso|img|cab|pdf|docx?|xlsx?|pptx?|odt|ods|odp|rtf|txt|csv|epub|mobi|exe|msi|msix|appx|apk|dmg|pkg|deb|rpm|jar|sql|json|xml)(?:$|[?&#\"';\\s%])", RegexOptions.IgnoreCase);

		private static readonly Regex FileEndpoint = new Regex("/(?:api|[\\w-]+-api|ambry|dms/(?:document|prv/document)|attachments?|downloads?|files?|exercise-?files|export|dl)(?:/|$|\\?)", RegexOptions.IgnoreCase);

		public static string BrowserForSignIns = "";

		public static string CookiesFile = "";

		// Set once yt-dlp can't read the chosen browser's sign-ins (Chrome/Edge lock them while running,
		// and newer versions encrypt them). From then on links are tried without them instead of failing.
		public static volatile bool BrowserCookiesBroken;

		public static bool IsYouTube(string url)
		{
			if (!Uri.TryCreate(url, UriKind.Absolute, out Uri result))
			{
				return false;
			}
			string host = result.Host.ToLowerInvariant();
			return host == "youtu.be" || host == "youtube.com" || host.EndsWith(".youtube.com") || host.EndsWith("youtube-nocookie.com") || host == "youtube.googleapis.com";
		}

		public static bool IsGoogleDrive(string url)
		{
			if (!Uri.TryCreate(url, UriKind.Absolute, out Uri result))
			{
				return false;
			}
			string host = result.Host.ToLowerInvariant();
			if (host != "drive.google.com" && host != "docs.google.com" && host != "drive.usercontent.google.com")
			{
				return false;
			}
			return Regex.IsMatch(result.AbsolutePath + result.Query, "/file/d/|[?&]id=|/folders/|/open", RegexOptions.IgnoreCase);
		}

		public static string GoogleDriveId(string url)
		{
			Match match = Regex.Match(url ?? "", "(?:/file/d/|/folders/|[?&]id=)([\\w-]{10,})");
			if (!match.Success)
			{
				return null;
			}
			return match.Groups[1].Value;
		}

		// A Drive file that isn't a video (PDF, zip...): fetch it through Drive's own download address.
		public static string GoogleDriveDirectUrl(string url)
		{
			string text = GoogleDriveId(url);
			if (text == null || url.IndexOf("/folders/", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				return null;
			}
			return "https://drive.usercontent.google.com/download?id=" + text + "&export=download&confirm=t";
		}

		// yt-dlp downloads these itself: they need its client emulation, challenge solving and cookies
		// on every request, which plain multi-connection fetching of the stream URLs can't provide.
		public static bool PrefersYtDlpEngine(string url)
		{
			if (!IsYouTube(url))
			{
				return IsGoogleDrive(url);
			}
			return true;
		}

		public static bool LooksLikePlaylist(string url)
		{
			if (!Uri.TryCreate(url, UriKind.Absolute, out Uri result))
			{
				return false;
			}
			string text = (result.AbsolutePath + result.Query).ToLowerInvariant();
			if (IsYouTube(url))
			{
				return text.Contains("list=") || text.StartsWith("/playlist") || Regex.IsMatch(text, "^/(?:@[^/]+|c/[^/]+|channel/[^/]+|user/[^/]+)(?:/(?:videos|shorts|streams|playlists))?/?$");
			}
			if (IsGoogleDrive(url))
			{
				return text.Contains("/folders/");
			}
			return Regex.IsMatch(text, "playlist|/album/|/sets/|/showcase/|/channels?/|/series/|/course");
		}

		// Plain playlist pages (no single video in them): list them right away.
		public static bool IsPurePlaylist(string url)
		{
			if (!LooksLikePlaylist(url))
			{
				return false;
			}
			if (IsYouTube(url))
			{
				return !Regex.IsMatch(url, "[?&]v=|youtu\\.be/|/shorts/[\\w-]{6,}", RegexOptions.IgnoreCase);
			}
			return true;
		}

		public static bool CookieDbError(string message)
		{
			if (string.IsNullOrEmpty(message) || message.IndexOf("cookie", StringComparison.OrdinalIgnoreCase) < 0)
			{
				return false;
			}
			return Regex.IsMatch(message, "database|decrypt|DPAPI|could not copy|keyring|app.bound|permission|locked|unsupported browser|could not find|failed to (?:load|read)", RegexOptions.IgnoreCase);
		}

		public static bool DisableBrowserCookies(List<string> args = null)
		{
			bool result = !BrowserCookiesBroken && !string.IsNullOrEmpty(BrowserForSignIns);
			BrowserCookiesBroken = true;
			if (args != null)
			{
				int num = args.IndexOf("--cookies-from-browser");
				if (num >= 0 && num + 1 < args.Count)
				{
					args.RemoveRange(num, 2);
					return true;
				}
			}
			return result;
		}

		// Errors a newer yt-dlp can't change: don't waste an update check on them.
		public static bool IsTerminalError(string message)
		{
			if (string.IsNullOrEmpty(message))
			{
				return false;
			}
			return Regex.IsMatch(message, "DRM|Private video|private\\b|members[- ]only|join this channel|not available in your country|geo.?restrict|has been removed|account (?:associated|has been terminated)|copyright|This is a playlist|no video in this page|playlist kept pointing|Unsupported URL|did not respond in time|is not a valid URL|No such file|disk|space", RegexOptions.IgnoreCase);
		}

		private static readonly string[] DrmServices = new string[13]
		{
			"netflix.com", "disneyplus.com", "primevideo.com", "amazon.com", "max.com", "hbomax.com", "hulu.com", "tv.apple.com", "spotify.com", "peacocktv.com",
			"paramountplus.com", "crunchyroll.com", "hotstar.com"
		};

		private static readonly Dictionary<string, string> msnVideoPages = new Dictionary<string, string>();

		private static readonly HashSet<string> impersonateHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		private static readonly Dictionary<string, string> embedPages = new Dictionary<string, string>();

		private static readonly string[] MetaSites = new string[6] { "facebook.com", "fb.watch", "fb.com", "instagram.com", "threads.net", "threads.com" };

		public static readonly MediaOption DefaultChoice = new MediaOption
		{
			Label = "Best quality (MP4)",
			Format = "bv*+ba/b",
			Sort = "res,vcodec:h264,acodec:m4a",
			Container = "mp4"
		};

		public static bool IsAvailable => Tools.IsInstalled(Tools.YtDlp);

		public static bool IsStreamUrl(string url)
		{
			if (!Uri.TryCreate(url, UriKind.Absolute, out var result))
			{
				return false;
			}
			string text = result.AbsolutePath.ToLowerInvariant();
			if (!text.EndsWith(".m3u8") && !text.EndsWith(".mpd"))
			{
				return text.EndsWith(".m3u");
			}
			return true;
		}

		public static bool IsLikelyMedia(string url)
		{
			if (string.IsNullOrEmpty(url))
			{
				return false;
			}
			if (IsStreamUrl(url) || HlsDownloader.IsSupportedPage(url))
			{
				return true;
			}
			if (!Uri.TryCreate(url, UriKind.Absolute, out var result) || !Util.IsHttpUrl(url))
			{
				return false;
			}
			if (LooksLikeFile(result))
			{
				return false;
			}
			string host = result.Host.ToLowerInvariant();
			if (VideoSites.Any((string s) => host == s || host.EndsWith("." + s)))
			{
				return true;
			}
			string input = (result.AbsolutePath + result.Query).ToLowerInvariant();
			if (Regex.IsMatch(input, "(?:\\b|_)(?:video|view_video|watch|reel|shorts?|stream|embed|player|clip)(?:\\b|_|\\.|\\?|/|=)"))
			{
				return true;
			}
			if (Regex.IsMatch(input, "[?&](?:viewkey|v|video_id|vid|media_id|fbid|story_fbid)="))
			{
				return true;
			}
			return false;
		}

		public static bool LooksLikeFile(Uri uri)
		{
			if (IsGoogleDrive(uri.AbsoluteUri))
			{
				return false;
			}
			string input = Uri.UnescapeDataString(uri.AbsolutePath);
			if (FileExtension.IsMatch(input))
			{
				return true;
			}
			string input2 = Uri.UnescapeDataString(uri.Query);
			if (Regex.IsMatch(input2, "(?:file_?name|filename\\*?|response-content-disposition|attachment|download)=[^&]*\\.\\w{2,5}", RegexOptions.IgnoreCase) && FileExtension.IsMatch(input2))
			{
				return true;
			}
			if (FileEndpoint.IsMatch(input))
			{
				return !Regex.IsMatch(input, "/(?:video|videos|watch|reel|reels|shorts|posts?|status|embed|player)(?:/|$)", RegexOptions.IgnoreCase);
			}
			return false;
		}

		public static bool IsDrmService(string url)
		{
			if (!Uri.TryCreate(url, UriKind.Absolute, out var result))
			{
				return false;
			}
			string host = result.Host.ToLowerInvariant();
			if (host == "amazon.com" || host.EndsWith(".amazon.com"))
			{
				return result.AbsolutePath.IndexOf("/gp/video", StringComparison.OrdinalIgnoreCase) >= 0;
			}
			if (host == "tv.apple.com")
			{
				return true;
			}
			return DrmServices.Any((string s) => s != "amazon.com" && s != "tv.apple.com" && (host == s || host.EndsWith("." + s)));
		}

		public static bool CanDownload(string url)
		{
			if (!IsAvailable && !HlsDownloader.IsHlsUrl(url))
			{
				return HlsDownloader.IsSupportedPage(url);
			}
			return true;
		}

		public static MediaInfo NativeHlsInfo()
		{
			MediaInfo mediaInfo = new MediaInfo();
			mediaInfo.Title = "video";
			mediaInfo.Site = "HLS stream (built-in)";
			mediaInfo.Options.Add(new MediaOption
			{
				Label = "Best quality",
				Format = "native-hls",
				Container = "mp4"
			});
			return mediaInfo;
		}

		public static List<string> CommonArgs(string referrer, string cookies, string userAgent, string cookieOwner)
		{
			List<string> list = new List<string>();
			list.Add("--no-playlist");
			list.Add("--no-warnings");
			list.Add("--no-colors");
			List<string> list2 = list;
			bool flag = IsYouTube(cookieOwner);
			if (!string.IsNullOrWhiteSpace(userAgent) && !flag)
			{
				list2.Add("--user-agent");
				list2.Add(Util.NormalizeUserAgent(userAgent));
			}
			if (!string.IsNullOrEmpty(referrer) && !flag)
			{
				Uri result;
				string item = (Uri.TryCreate(referrer, UriKind.Absolute, out result) ? Util.CleanReferrer(referrer) : referrer);
				list2.Add("--referer");
				list2.Add(item);
				if (result != null)
				{
					list2.Add("--add-header");
					list2.Add("Origin:" + result.GetLeftPart(UriPartial.Authority));
				}
			}
			string text = WriteCookieFile(cookies, cookieOwner);
			if (text != null)
			{
				list2.Add("--cookies");
				list2.Add(text);
			}
			else if ((text = CopyCookiesFile()) != null)
			{
				list2.Add("--cookies");
				list2.Add(text);
			}
			else if (!string.IsNullOrEmpty(BrowserForSignIns) && !BrowserCookiesBroken)
			{
				list2.Add("--cookies-from-browser");
				list2.Add(BrowserForSignIns);
			}
			if (Tools.IsInstalled(Tools.Deno))
			{
				list2.Add("--js-runtimes");
				list2.Add("deno:" + Tools.PathOf(Tools.Deno));
			}
			if (Tools.IsInstalled(Tools.FFmpeg))
			{
				list2.Add("--ffmpeg-location");
				list2.Add(Tools.Dir);
			}
			return list2;
		}

		// yt-dlp rewrites the cookie file it is given, and the app deletes it afterwards: always work on a copy.
		private static string CopyCookiesFile()
		{
			try
			{
				if (string.IsNullOrEmpty(CookiesFile) || !File.Exists(CookiesFile))
				{
					return null;
				}
				string text = Path.Combine(Settings.DataDir, "media", "cookies");
				Directory.CreateDirectory(text);
				string text2 = Path.Combine(text, Guid.NewGuid().ToString("N") + ".txt");
				File.Copy(CookiesFile, text2, overwrite: true);
				return text2;
			}
			catch (Exception)
			{
				return null;
			}
		}

		private static string WriteCookieFile(string cookies, string ownerUrl)
		{
			if (Util.IsCookieJar(cookies))
			{
				try
				{
					string text0 = Path.Combine(Settings.DataDir, "media", "cookies");
					Directory.CreateDirectory(text0);
					string text1 = Path.Combine(text0, Guid.NewGuid().ToString("N") + ".txt");
					File.WriteAllText(text1, cookies.Replace("\r\n", "\n"));
					return text1;
				}
				catch (Exception)
				{
					return null;
				}
			}
			if (string.IsNullOrEmpty(cookies) || !Uri.TryCreate(ownerUrl, UriKind.Absolute, out var result) || !Util.IsHttpUrl(ownerUrl))
			{
				return null;
			}
			try
			{
				string text = Path.Combine(Settings.DataDir, "media", "cookies");
				Directory.CreateDirectory(text);
				string[] files = Directory.GetFiles(text, "*.txt");
				foreach (string path in files)
				{
					if (File.GetLastWriteTimeUtc(path) < DateTime.UtcNow.AddDays(-1.0))
					{
						Util.TryDelete(path);
					}
				}
				string value = "." + SiteDomain(result.Host);
				long value2 = (long)(DateTime.UtcNow.AddDays(1.0) - new DateTime(1970, 1, 1)).TotalSeconds;
				StringBuilder stringBuilder = new StringBuilder("# Netscape HTTP Cookie File\n");
				string[] array = cookies.Split(';');
				foreach (string text2 in array)
				{
					int num = text2.IndexOf('=');
					if (num > 0)
					{
						string text3 = text2.Substring(0, num).Trim();
						string text4 = text2.Substring(num + 1).Trim();
						if (text3.IndexOfAny(new char[3] { '\t', '\n', '\r' }) < 0 && text4.IndexOfAny(new char[3] { '\t', '\n', '\r' }) < 0)
						{
							stringBuilder.Append(value).Append("\tTRUE\t/\t").Append((result.Scheme == "https" || text3.StartsWith("__Secure-") || text3.StartsWith("__Host-")) ? "TRUE" : "FALSE").Append('\t').Append(value2)
								.Append('\t')
								.Append(text3)
								.Append('\t')
								.Append(text4)
								.Append('\n');
						}
					}
				}
				string text5 = Path.Combine(text, Guid.NewGuid().ToString("N") + ".txt");
				File.WriteAllText(text5, stringBuilder.ToString());
				return text5;
			}
			catch (Exception)
			{
				return null;
			}
		}

		private static string SiteDomain(string host)
		{
			string[] array = host.Split('.');
			if (array.Length <= 2)
			{
				return host;
			}
			int val = 2;
			if (array[array.Length - 1].Length == 2 && array[array.Length - 2].Length <= 3)
			{
				val = 3;
			}
			return string.Join(".", array.Skip(array.Length - Math.Min(val, array.Length)));
		}

		public static string VideoPageFor(string url)
		{
			if (!Uri.TryCreate(url, UriKind.Absolute, out var result))
			{
				return url;
			}
			string text = result.Host.ToLowerInvariant();
			lock (embedPages)
			{
				if (embedPages.TryGetValue(url, out var value))
				{
					return value;
				}
			}
			if (text != "msn.com" && !text.EndsWith(".msn.com"))
			{
				return url;
			}
			Match match = Regex.Match(result.AbsolutePath, "/ar-(AA[0-9A-Za-z]{4,10})(?:$|[/?])", RegexOptions.IgnoreCase);
			if (!match.Success)
			{
				return url;
			}
			lock (msnVideoPages)
			{
				if (msnVideoPages.TryGetValue(url, out var value2))
				{
					return value2;
				}
			}
			string text2 = ((result.Segments.Length > 1) ? result.Segments[1].Trim('/').ToLowerInvariant() : "");
			if (!Regex.IsMatch(text2, "^[a-z]{2}-[a-z]{2}$"))
			{
				text2 = "en-us";
			}
			string text3 = url;
			try
			{
				using (WebClient webClient = new WebClient())
				{
					webClient.Headers[HttpRequestHeader.UserAgent] = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/142.0.0.0 Safari/537.36";
					webClient.Encoding = Encoding.UTF8;
					string input = webClient.DownloadString("https://assets.msn.com/content/view/v2/Detail/" + text2 + "/" + match.Groups[1].Value);
					Match match2 = Regex.Match(input, "cms/api/amp/video/(AA[0-9A-Za-z]{4,10})");
					if (match2.Success)
					{
						text3 = "https://www.msn.com/" + text2 + "/news/video/x/vi-" + match2.Groups[1].Value;
					}
				}
			}
			catch (Exception)
			{
			}
			lock (msnVideoPages)
			{
				msnVideoPages[url] = text3;
				return text3;
			}
		}

		private static Dictionary<string, object> RunJson(List<string> args, string url)
		{
			string text = url;
			url = VideoPageFor(url);
			try
			{
				int num = 0;
				while (true)
				{
					try
					{
						try
						{
							return RunJsonOnce(args, url);
						}
						catch (IOException ex)
						{
							if (!IsNotFoundOnPage(ex.Message) || !Util.IsHttpUrl(text) || IsMetaSite(text) || IsYouTube(text) || IsGoogleDrive(text))
							{
								throw;
							}
							return FromEmbeddedPlayer(args, text, ex);
						}
					}
					catch (IOException ex3)
					{
						if (num++ < 3)
						{
							if (CookieDbError(ex3.Message) && DisableBrowserCookies(args))
							{
								continue;
							}
							if (!IsTerminalError(ex3.Message) && YtDlpUpdater.TryUpdate(afterFailure: true))
							{
								continue;
							}
						}
						throw;
					}
				}
			}
			catch (IOException ex2)
			{
				string message = ex2.Message;
				if (message.IndexOf("DRM", StringComparison.Ordinal) >= 0)
				{
					throw new IOException("This service protects its videos with DRM copy protection, which A-Z Downloader doesn't download.");
				}
				bool flag = IsMetaSite(url);
				if (message.IndexOf("--cookies", StringComparison.OrdinalIgnoreCase) >= 0 || message.IndexOf("logged-in", StringComparison.OrdinalIgnoreCase) >= 0 || message.IndexOf("log in", StringComparison.OrdinalIgnoreCase) >= 0 || message.IndexOf("login required", StringComparison.OrdinalIgnoreCase) >= 0 || message.IndexOf("registered users", StringComparison.OrdinalIgnoreCase) >= 0 || message.IndexOf("authentication is required", StringComparison.OrdinalIgnoreCase) >= 0 || (flag && (message.IndexOf("Cannot parse data", StringComparison.OrdinalIgnoreCase) >= 0 || message.IndexOf("Unable to extract", StringComparison.OrdinalIgnoreCase) >= 0 || message.IndexOf("No video formats", StringComparison.OrdinalIgnoreCase) >= 0)))
				{
					throw new IOException(((flag && string.IsNullOrEmpty(cookieArg(args))) ? "Facebook and Instagram only show most videos to signed-in users. " : "This site only shows the video to signed-in users (or the post is private). ") + "Open it in your browser (signed in) and use the \"Download this video\" button there, or in Options > Browser pick a cookies.txt file or a browser to read sign-ins from. For Google Drive: you must have at least view access to the file with the account you sign in with.");
				}
				if (message.IndexOf("403", StringComparison.OrdinalIgnoreCase) >= 0)
				{
					throw new IOException("The site refused the request (HTTP 403 Forbidden). Some sites block download tools: open the video in your browser and use the \"Download this video\" button there. If a VPN or Edge Secure Network is on in your browser, the app and browser may also be on different IPs.");
				}
				if (IsNotFoundOnPage(message))
				{
					throw new IOException("No video was found on this page. Open it in your browser, start the video, and use the \"Download this video\" button on the player.");
				}
				throw;
			}
			finally
			{
				DeleteCookieFile(args);
			}
		}

		private static Dictionary<string, object> RunJsonOnce(List<string> baseArgs, string url, int depth = 0)
		{
			if (depth > 2)
			{
				throw new IOException("Unsupported URL: the page's playlist kept pointing to other playlists");
			}
			List<string> list = new List<string>(baseArgs);
			list.Add("-J");
			list.Add("--");
			list.Add(url);
			List<string> args = list;
			string json;
			try
			{
				json = ProcessRunner.Capture(Tools.PathOf(Tools.YtDlp), ProcessRunner.Join(args), 180000);
			}
			catch (IOException ex)
			{
				if (ex.Message.IndexOf("403", StringComparison.Ordinal) < 0 || baseArgs.Contains("--impersonate"))
				{
					throw;
				}
				List<string> list2 = new List<string>(baseArgs);
				list2.Add("--impersonate");
				list2.Add("chrome");
				list2.Add("-J");
				list2.Add("--");
				list2.Add(url);
				List<string> args2 = list2;
				json = ProcessRunner.Capture(Tools.PathOf(Tools.YtDlp), ProcessRunner.Join(args2), 180000);
				lock (impersonateHosts)
				{
					impersonateHosts.Add(HostOf(url));
				}
			}
			Dictionary<string, object> dictionary = Json.ParseObject(json);
			if (Str(dictionary, "_type") != "playlist")
			{
				return dictionary;
			}
			List<Dictionary<string, object>> list3 = List(dictionary, "entries");
			foreach (Dictionary<string, object> item in list3)
			{
				if (List(item, "formats").Count > 0)
				{
					if (list3.Count > 1 && Str(item, "title") == null)
					{
						item["title"] = Str(dictionary, "title");
					}
					return item;
				}
			}
			foreach (Dictionary<string, object> item2 in list3)
			{
				string text = Str(item2, "url") ?? Str(item2, "webpage_url");
				if (!string.IsNullOrEmpty(text) && Util.IsHttpUrl(text) && text != url)
				{
					return RunJsonOnce(baseArgs, text, depth + 1);
				}
			}
			throw new IOException((list3.Count == 0) ? "Unsupported URL: no video in this page's playlist" : "This is a playlist. Open a single video to download it.");
		}

		public static bool NeedsImpersonation(string url)
		{
			lock (impersonateHosts)
			{
				return impersonateHosts.Contains(HostOf(url));
			}
		}

		private static string HostOf(string url)
		{
			if (!Uri.TryCreate(url, UriKind.Absolute, out var result))
			{
				return "";
			}
			return result.Host;
		}

		private static bool IsNotFoundOnPage(string msg)
		{
			if (msg.IndexOf("Unsupported URL", StringComparison.OrdinalIgnoreCase) < 0 && msg.IndexOf("No video formats found", StringComparison.OrdinalIgnoreCase) < 0 && msg.IndexOf("no video in this page", StringComparison.OrdinalIgnoreCase) < 0 && msg.IndexOf("Unable to extract", StringComparison.OrdinalIgnoreCase) < 0 && msg.IndexOf("Unable to find", StringComparison.OrdinalIgnoreCase) < 0 && msg.IndexOf("Unable to download JSON metadata", StringComparison.OrdinalIgnoreCase) < 0)
			{
				return msg.IndexOf("Unable to download API", StringComparison.OrdinalIgnoreCase) >= 0;
			}
			return true;
		}

		private static Dictionary<string, object> FromEmbeddedPlayer(List<string> baseArgs, string pageUrl, IOException original)
		{
			string html;
			try
			{
				html = FetchPage(pageUrl);
			}
			catch (Exception)
			{
				throw original;
			}
			List<string> source = FindEmbeddedVideos(html, pageUrl);
			foreach (string item in source.Take(6))
			{
				try
				{
					Dictionary<string, object> dictionary = RunJsonOnce(baseArgs, item);
					string text = PageTitle(html);
					string text2 = Str(dictionary, "title");
					string text3 = (Str(dictionary, "extractor_key") ?? "").ToLowerInvariant();
					bool flag = text3 == "generic" || text3.Contains("html5") || text3.Contains("jwplatform");
					if (text != null && (flag || text2 == null || text2.Length < 4 || Regex.IsMatch(text2, "^(master|index|playlist|video|manifest|[0-9a-f-]{16,})", RegexOptions.IgnoreCase)))
					{
						dictionary["title"] = text;
					}
					lock (embedPages)
					{
						embedPages[pageUrl] = item;
					}
					return dictionary;
				}
				catch (IOException)
				{
				}
			}
			throw original;
		}

		public static List<string> FindEmbeddedVideos(string html, string pageUrl)
		{
			List<string> found = new List<string>();
			Action<string> action = delegate(string u)
			{
				if (!string.IsNullOrEmpty(u))
				{
					u = WebUtility.HtmlDecode(u.Replace("\\/", "/")).Trim();
					if (u.StartsWith("//"))
					{
						u = "https:" + u;
					}
					if (Uri.TryCreate(new Uri(pageUrl), u, out var result) && Util.IsHttpUrl(result.AbsoluteUri) && !result.AbsoluteUri.Equals(pageUrl, StringComparison.OrdinalIgnoreCase) && !found.Contains(result.AbsoluteUri))
					{
						found.Add(result.AbsoluteUri);
					}
				}
			};
			Func<string, IEnumerable<string>> func = (string pattern) => from Match m in Regex.Matches(html, pattern, RegexOptions.IgnoreCase)
				select m.Groups[1].Value;
			foreach (Match item in Regex.Matches(html, "(?:https?:)?//(?:www\\.)?(?:youtube(?:-nocookie)?\\.com/embed/[\\w-]{11}|players\\.brightcove\\.net/\\d+/[\\w-]+/index\\.html\\?videoId=[\\w-]+|player\\.vimeo\\.com/video/\\d+|(?:www\\.)?dailymotion\\.com/embed/video/\\w+|cdn\\.jwplayer\\.com/(?:players|previews|v2/media)/[\\w-]+|content\\.jwplatform\\.com/(?:videos|players|manifests)/[\\w.-]+|fast\\.wistia\\.(?:net|com)/embed/(?:iframe|medias)/\\w+|streamable\\.com/e/\\w+|rumble\\.com/embed/[\\w.]+|embed\\.ted\\.com/talks/[\\w-]+)", RegexOptions.IgnoreCase))
			{
				action(item.Value);
			}
			foreach (Match item2 in Regex.Matches(html, "(?:https?:\\\\?/\\\\?/[\\w.-]+)?\\\\?/(?:video|videos|player)\\\\?/embed\\\\?/[\\w-]+\\\\?/?", RegexOptions.IgnoreCase))
			{
				action(item2.Value);
			}
			foreach (string item3 in func("<iframe[^>]+(?:data-)?src=[\"']([^\"']*(?:/embed/|/player/|player\\.|/video/)[^\"']*)[\"']"))
			{
				if (!Regex.IsMatch(item3, "doubleclick|googlesyndication|amazon-adsystem|safeframe|/ads?/|outbrain|taboola", RegexOptions.IgnoreCase))
				{
					action(item3);
				}
			}
			foreach (string item4 in func("\"embedUrl\"\\s*:\\s*\"([^\"]+)\""))
			{
				action(item4);
			}
			foreach (string item5 in func("\"contentUrl\"\\s*:\\s*\"([^\"]+\\.(?:m3u8|mpd|mp4|m4v|webm)[^\"]*)\""))
			{
				action(item5);
			}
			foreach (string item6 in func("<meta[^>]+(?:property|name)=[\"'](?:og:video(?::secure_url|:url)?|twitter:player:stream|twitter:player)[\"'][^>]+content=[\"']([^\"']+)[\"']"))
			{
				action(item6);
			}
			foreach (string item7 in func("<meta[^>]+content=[\"']([^\"']+)[\"'][^>]+(?:property|name)=[\"'](?:og:video(?::secure_url|:url)?|twitter:player:stream|twitter:player)[\"']"))
			{
				action(item7);
			}
			if (html.IndexOf("youtube", StringComparison.OrdinalIgnoreCase) >= 0)
			{
				foreach (string item8 in func("data-(?:video-id|youtube-id|yt-id|asset-id)=[\"']([\\w-]{11})[\"']"))
				{
					action("https://www.youtube.com/watch?v=" + item8);
				}
			}
			foreach (string item9 in func("\"file\"\\s*:\\s*\"(https?:\\\\?/\\\\?/[^\"]+?\\.(?:m3u8|mpd|mp4|m4v|webm)(?:\\?[^\"]*)?)\""))
			{
				action(item9);
			}
			foreach (string item10 in func("[\"'](https?:\\\\?/\\\\?/[^\"'\\s<>]+?\\.m3u8(?:\\?[^\"'\\s<>]*)?)[\"']"))
			{
				action(item10);
			}
			foreach (string item11 in func("[\"'](https?:\\\\?/\\\\?/[^\"'\\s<>]+?\\.mpd(?:\\?[^\"'\\s<>]*)?)[\"']"))
			{
				action(item11);
			}
			foreach (string item12 in func("<(?:video|source)[^>]+src=[\"'](https?://[^\"']+\\.(?:mp4|m4v|webm)[^\"']*)[\"']"))
			{
				action(item12);
			}
			return found;
		}

		private static string PageTitle(string html)
		{
			Match match = Regex.Match(html, "<meta[^>]+property=[\"']og:title[\"'][^>]+content=[\"']([^\"']+)[\"']", RegexOptions.IgnoreCase);
			if (!match.Success)
			{
				match = Regex.Match(html, "<title[^>]*>([^<]+)</title>", RegexOptions.IgnoreCase);
			}
			if (!match.Success)
			{
				return null;
			}
			return WebUtility.HtmlDecode(match.Groups[1].Value).Trim();
		}

		private static string FetchPage(string url)
		{
			string text = null;
			try
			{
				text = FetchPage(url, "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/142.0.0.0 Safari/537.36");
			}
			catch (WebException)
			{
			}
			if (text != null && !LooksBlocked(text))
			{
				return text;
			}
			string text2 = FetchPage(url, "Mozilla/5.0 (compatible; A-Z Downloader; +https://github.com/yt-dlp/yt-dlp)");
			if (!LooksBlocked(text2) || text == null)
			{
				return text2;
			}
			return text;
		}

		private static bool LooksBlocked(string html)
		{
			if (html.Length < 5000)
			{
				return Regex.IsMatch(html, "access denied|forbidden|not permitted|are you a robot|captcha|unusual traffic|cf-chl|just a moment", RegexOptions.IgnoreCase);
			}
			return false;
		}

		private static string FetchPage(string url, string userAgent)
		{
			HttpWebRequest httpWebRequest = (HttpWebRequest)WebRequest.Create(url);
			httpWebRequest.UserAgent = userAgent;
			httpWebRequest.Accept = "text/html,application/xhtml+xml,*/*";
			httpWebRequest.Headers["Accept-Language"] = "en-US,en;q=0.9";
			httpWebRequest.AutomaticDecompression = DecompressionMethods.Deflate | DecompressionMethods.GZip;
			httpWebRequest.Timeout = 15000;
			httpWebRequest.ReadWriteTimeout = 15000;
			using (HttpWebResponse httpWebResponse = (HttpWebResponse)httpWebRequest.GetResponse())
			{
				using (StreamReader streamReader = new StreamReader(httpWebResponse.GetResponseStream(), Encoding.UTF8))
				{
					return streamReader.ReadToEnd();
				}
			}
		}

		private static string cookieArg(List<string> args)
		{
			int num = args.IndexOf("--cookies");
			if (num < 0)
			{
				num = args.IndexOf("--cookies-from-browser");
			}
			if (num < 0 || num + 1 >= args.Count)
			{
				return null;
			}
			return args[num + 1];
		}

		public static void DeleteCookieFile(List<string> args)
		{
			int num = args.IndexOf("--cookies");
			if (num >= 0 && num + 1 < args.Count)
			{
				Util.TryDelete(args[num + 1]);
			}
		}

		public static bool IsMetaSite(string url)
		{
			if (!Uri.TryCreate(url, UriKind.Absolute, out var result))
			{
				return false;
			}
			string host = result.Host.ToLowerInvariant();
			return MetaSites.Any((string s) => host == s || host.EndsWith("." + s));
		}

		public static string CleanTitle(string title)
		{
			if (string.IsNullOrWhiteSpace(title))
			{
				return title;
			}
			string input = Regex.Replace(title, "[\\r\\n\\t]+", " ");
			input = Regex.Replace(input, "^(?:\\s*[\\d.,]+\\s*[KMB]?\\s+(?:views?|reactions?|comments?|shares?|plays?|likes?)\\s*[·•|]?\\s*)+\\|?\\s*", "", RegexOptions.IgnoreCase);
			input = Regex.Replace(input, "(?:\\s+#[^\\s#]+)+\\s*$", "");
			input = Regex.Replace(input, "\\s+\\(1\\)$", "");
			input = Regex.Replace(input, "\\s+[|\\-–]\\s+(?:[\\w.]+\\.(?:com|ca|co\\.uk|org|net)|BBC News|CNN|Reuters|AP News|Sky News|Al Jazeera|Euronews|France 24|The Guardian)$", "", RegexOptions.IgnoreCase);
			input = Regex.Replace(input, "\\s{2,}", " ").Trim(' ', '|', '·', '-');
			if (input.Length <= 0)
			{
				return title.Trim();
			}
			return input;
		}

		public static MediaInfo Analyze(string url, string referrer, string cookies, string userAgent)
		{
			if (IsDrmService(url))
			{
				throw new IOException("This service protects its videos with DRM copy protection, which A-Z Downloader doesn't download.");
			}
			Dictionary<string, object> d = RunJson(CommonArgs(referrer, cookies, userAgent, url), url);
			if (IsGoogleDrive(url))
			{
				List<Dictionary<string, object>> list0 = List(d, "formats");
				bool flag0 = list0.Count == 0 || list0.Any((Dictionary<string, object> f) => Regex.IsMatch(Str(f, "ext") ?? "", "^(?:mp4|m4v|webm|mkv|mov|flv|3gp|avi|wmv|mpg|mpeg|ts|m4a|mp3|aac|ogg|opus|wav|flac)$", RegexOptions.IgnoreCase) || (Str(f, "vcodec") != null && Str(f, "vcodec") != "none") || (Str(f, "acodec") != null && Str(f, "acodec") != "none"));
				if (!flag0)
				{
					throw new IOException("This Google Drive file is not a video (" + (Str(list0[0], "ext") ?? "file") + ").");
				}
			}
			MediaInfo info = new MediaInfo
			{
				Title = (CleanTitle(Str(d, "title")) ?? "video"),
				Site = Str(d, "extractor_key"),
				Duration = Num(d, "duration"),
				ResolvedUrl = url
			};
			List<Dictionary<string, object>> source = List(d, "formats");
			Func<Dictionary<string, object>, int> getRes = delegate(Dictionary<string, object> f)
			{
				int num = (int)Num(f, "width");
				int num2 = (int)Num(f, "height");
				if (num > 0 && num2 > 0)
				{
					return Math.Min(num, num2);
				}
				return (num2 <= 0) ? ((num > 0) ? num : 0) : num2;
			};
			List<Dictionary<string, object>> videos = source.Where((Dictionary<string, object> f) => getRes(f) > 0 && Str(f, "vcodec") != "none").ToList();
			List<Dictionary<string, object>> list = source.Where((Dictionary<string, object> f) => Str(f, "vcodec") == "none" && Str(f, "acodec") != "none" && Str(f, "acodec") != null).ToList();
			long bestAudio = list.Select((Dictionary<string, object> f) => Size(f, info.Duration)).DefaultIfEmpty(0L).Max();
			bool flag = list.Count > 0 || source.Any((Dictionary<string, object> f) => Str(f, "acodec") != "none");
			if (videos.Count > 0)
			{
				List<int> list2 = (from h in videos.Select((Dictionary<string, object> f) => getRes(f)).Distinct()
					orderby h descending
					select h).ToList();
				Func<int, long> func = (int h) => (from f in videos
					where getRes(f) == h
					select Size(f, info.Duration)).DefaultIfEmpty(0L).Max() + bestAudio;
				Func<int, string> func2 = delegate(int h)
				{
					List<string> list3 = (from f in videos
						where getRes(f) == h
						select (Str(f, "vcodec") ?? "").ToLowerInvariant()).ToList();
					if (list3.Count == 0 || list3.Any((string c) => c.StartsWith("avc") || c.StartsWith("h264") || c.Length == 0))
					{
						return "";
					}
					if (list3.Any((string c) => c.StartsWith("hev") || c.StartsWith("hvc") || c.StartsWith("h265") || c.StartsWith("bytevc1")))
					{
						return ", HEVC";
					}
					if (list3.Any((string c) => c.StartsWith("av01")))
					{
						return ", AV1";
					}
					return list3.Any((string c) => c.StartsWith("vp9") || c.StartsWith("vp09")) ? ", VP9" : "";
				};
				info.Options.Add(new MediaOption
				{
					Label = "Best quality (" + list2[0] + "p MP4" + func2(list2[0]) + ")",
					Format = "bv*+ba/b",
					Sort = "res,vcodec:h264,acodec:m4a",
					Container = "mp4",
					SizeEstimate = func(list2[0])
				});
				foreach (int item in (from h in list2.Skip(1)
					where h >= 144
					select h).Take(8))
				{
					info.Options.Add(new MediaOption
					{
						Label = item + "p MP4" + ((func2(item).Length > 0) ? (" (" + func2(item).Substring(2) + ")") : ""),
						Format = "bv*+ba/b",
						Sort = "res:" + item + ",vcodec:h264,acodec:m4a",
						Container = "mp4",
						SizeEstimate = func(item)
					});
				}
				info.Options.Add(new MediaOption
				{
					Label = "Best quality (" + list2[0] + "p MKV, original codecs)",
					Format = "bv*+ba/b",
					Container = "mkv",
					SizeEstimate = func(list2[0])
				});
			}
			else
			{
				List<Dictionary<string, object>> source2 = source.Where((Dictionary<string, object> f) => Str(f, "vcodec") != "none").ToList();
				Dictionary<string, object> dictionary = source2.FirstOrDefault((Dictionary<string, object> f) => string.Equals(Str(f, "format_id"), "hd", StringComparison.OrdinalIgnoreCase));
				Dictionary<string, object> dictionary2 = source2.FirstOrDefault((Dictionary<string, object> f) => string.Equals(Str(f, "format_id"), "sd", StringComparison.OrdinalIgnoreCase));
				info.Options.Add(new MediaOption
				{
					Label = "Best quality (MP4)",
					Format = "bv*+ba/b",
					Container = "mp4",
					SizeEstimate = ((dictionary != null) ? Size(dictionary, info.Duration) : 0)
				});
				if (dictionary != null)
				{
					info.Options.Add(new MediaOption
					{
						Label = "HD (High Definition MP4)",
						Format = "hd/b",
						Container = "mp4",
						SizeEstimate = Size(dictionary, info.Duration)
					});
				}
				if (dictionary2 != null)
				{
					info.Options.Add(new MediaOption
					{
						Label = "SD (Standard Definition MP4)",
						Format = "sd/b",
						Container = "mp4",
						SizeEstimate = Size(dictionary2, info.Duration)
					});
				}
			}
			if (flag)
			{
				info.Options.Add(new MediaOption
				{
					Label = "Audio only (MP3)",
					Format = "ba/b",
					AudioFormat = "mp3",
					SizeEstimate = bestAudio
				});
				info.Options.Add(new MediaOption
				{
					Label = "Audio only (M4A)",
					Format = "ba[ext=m4a]/ba/b",
					AudioFormat = "m4a",
					SizeEstimate = bestAudio
				});
				info.Options.Add(new MediaOption
				{
					Label = "Audio only (original format)",
					Format = "ba/b",
					AudioFormat = "best",
					SizeEstimate = bestAudio
				});
			}
			return info;
		}

		public static string NormalizeFormat(MediaOption choice, string resolvedFormat = null)
		{
			string text = ((!string.IsNullOrEmpty(resolvedFormat)) ? resolvedFormat : choice?.Format);
			if (string.IsNullOrEmpty(text) || text.StartsWith("native-hls", StringComparison.OrdinalIgnoreCase))
			{
				return "bv*+ba/b";
			}
			return text;
		}

		public static string NormalizeSort(MediaOption choice)
		{
			if (choice != null && !string.IsNullOrEmpty(choice.Sort))
			{
				return choice.Sort;
			}
			int result = -1;
			if (choice != null && !string.IsNullOrEmpty(choice.Format))
			{
				Match match = Regex.Match(choice.Format, "height<=(\\d+)");
				if (match.Success)
				{
					int.TryParse(match.Groups[1].Value, out result);
				}
			}
			if (result <= 0 && choice != null && !string.IsNullOrEmpty(choice.Label))
			{
				Match match2 = Regex.Match(choice.Label, "(\\d+)p");
				if (match2.Success)
				{
					int.TryParse(match2.Groups[1].Value, out result);
				}
			}
			if (result <= 0)
			{
				return "res,vcodec:h264,acodec:m4a";
			}
			return "res:" + result + ",vcodec:h264,acodec:m4a";
		}

		public static List<ResolvedStream> Resolve(DownloadItem item, out string title, out string formatIds)
		{
			List<string> list = CommonArgs(item.Referrer, item.Cookies, item.UserAgent, item.Url);
			MediaOption choice = item.MediaChoice ?? DefaultChoice;
			list.Add("-f");
			list.Add(NormalizeFormat(choice, item.ResolvedFormat));
			string text = (string.IsNullOrEmpty(item.ResolvedFormat) ? NormalizeSort(choice) : null);
			if (!string.IsNullOrEmpty(text))
			{
				list.Add("-S");
				list.Add(text);
			}
			Dictionary<string, object> dictionary = RunJson(list, item.Url);
			title = CleanTitle(Str(dictionary, "title"));
			List<Dictionary<string, object>> list2 = List(dictionary, "requested_formats");
			if (list2.Count == 0)
			{
				list2.Add(dictionary);
			}
			List<ResolvedStream> list3 = list2.Select((Dictionary<string, object> f) => new ResolvedStream
			{
				FormatId = Str(f, "format_id"),
				Url = Str(f, "url"),
				Ext = (Str(f, "ext") ?? "bin"),
				Protocol = (Str(f, "protocol") ?? ""),
				HasVideo = (Str(f, "vcodec") != "none"),
				HasAudio = (Str(f, "acodec") != "none"),
				Fragmented = (f.ContainsKey("fragments") && f["fragments"] != null),
				ChunkSize = (long)Num(Dict(f, "downloader_options"), "http_chunk_size"),
				Headers = Dict(f, "http_headers").ToDictionary((KeyValuePair<string, object> kv) => kv.Key, (KeyValuePair<string, object> kv) => Convert.ToString(kv.Value, CultureInfo.InvariantCulture))
			}).ToList();
			formatIds = string.Join("+", list3.Select((ResolvedStream s) => s.FormatId));
			return list3;
		}

		private static long Size(Dictionary<string, object> f, double duration)
		{
			double num = Num(f, "filesize");
			if (num <= 0.0)
			{
				num = Num(f, "filesize_approx");
			}
			if (num <= 0.0 && duration > 0.0)
			{
				num = Num(f, "tbr") * 1000.0 / 8.0 * duration;
			}
			return (long)num;
		}

		private static string Str(Dictionary<string, object> d, string key)
		{
			if (d == null || !d.TryGetValue(key, out var value) || value == null)
			{
				return null;
			}
			return Convert.ToString(value, CultureInfo.InvariantCulture);
		}

		private static double Num(Dictionary<string, object> d, string key)
		{
			if (d == null || !d.TryGetValue(key, out var value) || value == null)
			{
				return 0.0;
			}
			try
			{
				return Convert.ToDouble(value, CultureInfo.InvariantCulture);
			}
			catch (Exception)
			{
				return 0.0;
			}
		}

		private static Dictionary<string, object> Dict(Dictionary<string, object> d, string key)
		{
			if (d == null || !d.TryGetValue(key, out var value) || !(value is Dictionary<string, object>))
			{
				return new Dictionary<string, object>();
			}
			return (Dictionary<string, object>)value;
		}

		private static List<Dictionary<string, object>> List(Dictionary<string, object> d, string key)
		{
			if (d == null || !d.TryGetValue(key, out var value) || !(value is IEnumerable))
			{
				return new List<Dictionary<string, object>>();
			}
			return ((IEnumerable)value).OfType<Dictionary<string, object>>().ToList();
		}
			// Lists every video of a playlist, channel tab or Google Drive folder without opening each one.
		public static PlaylistInfo ListPlaylist(string url, string referrer, string cookies, string userAgent)
		{
			List<string> list = CommonArgs(referrer, cookies, userAgent, url);
			list.Remove("--no-playlist");
			list.AddRange(new string[5] { "--yes-playlist", "--flat-playlist", "-J", "--", url });
			string json;
			try
			{
				try
				{
					json = ProcessRunner.Capture(Tools.PathOf(Tools.YtDlp), ProcessRunner.Join(list), 180000);
				}
				catch (IOException ex)
				{
					if (CookieDbError(ex.Message) && DisableBrowserCookies(list))
					{
						json = ProcessRunner.Capture(Tools.PathOf(Tools.YtDlp), ProcessRunner.Join(list), 180000);
					}
					else
					{
						if (IsTerminalError(ex.Message) || !YtDlpUpdater.TryUpdate(afterFailure: true))
						{
							throw;
						}
						json = ProcessRunner.Capture(Tools.PathOf(Tools.YtDlp), ProcessRunner.Join(list), 180000);
					}
				}
			}
			finally
			{
				DeleteCookieFile(list);
			}
			Dictionary<string, object> dictionary = Json.ParseObject(json);
			PlaylistInfo playlistInfo = new PlaylistInfo
			{
				Title = CleanTitle(Str(dictionary, "title")) ?? "Playlist"
			};
			if (Str(dictionary, "_type") != "playlist")
			{
				return playlistInfo;
			}
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (Dictionary<string, object> item in List(dictionary, "entries"))
			{
				string text = Str(item, "url") ?? Str(item, "webpage_url");
				string text2 = Str(item, "id");
				string text3 = Str(item, "ie_key") ?? "";
				if ((string.IsNullOrEmpty(text) || !Util.IsHttpUrl(text)) && !string.IsNullOrEmpty(text2))
				{
					if (text3.Equals("Youtube", StringComparison.OrdinalIgnoreCase) || IsYouTube(url))
					{
						text = "https://www.youtube.com/watch?v=" + text2;
					}
					else if (text3.StartsWith("GoogleDrive", StringComparison.OrdinalIgnoreCase) || IsGoogleDrive(url))
					{
						text = "https://drive.google.com/file/d/" + text2 + "/view";
					}
				}
				if (string.IsNullOrEmpty(text) || !Util.IsHttpUrl(text) || !hashSet.Add(text))
				{
					continue;
				}
				string text4 = Str(item, "title");
				if (string.IsNullOrWhiteSpace(text4) || text4.StartsWith("[Private", StringComparison.OrdinalIgnoreCase) || text4.StartsWith("[Deleted", StringComparison.OrdinalIgnoreCase))
				{
					if (!string.IsNullOrWhiteSpace(text4))
					{
						continue;
					}
					text4 = null;
				}
				playlistInfo.Entries.Add(new PlaylistEntry
				{
					Url = text,
					Title = CleanTitle(text4)
				});
			}
			return playlistInfo;
		}
	}

	internal class PlaylistEntry
	{
		public string Url;

		public string Title;
	}

	internal class PlaylistInfo
	{
		public string Title;

		public List<PlaylistEntry> Entries = new List<PlaylistEntry>();

		public static List<MediaOption> Choices()
		{
			List<MediaOption> list = new List<MediaOption>();
			list.Add(new MediaOption
			{
				Label = "Best quality (MP4)",
				Format = "bv*+ba/b",
				Sort = "res,vcodec:h264,acodec:m4a",
				Container = "mp4"
			});
			int[] array = new int[6] { 2160, 1440, 1080, 720, 480, 360 };
			foreach (int num in array)
			{
				list.Add(new MediaOption
				{
					Label = "Up to " + num + "p MP4",
					Format = "bv*[height<=" + num + "]+ba/b[height<=" + num + "]/bv*+ba/b",
					Sort = "res:" + num + ",vcodec:h264,acodec:m4a",
					Container = "mp4"
				});
			}
			list.Add(new MediaOption
			{
				Label = "Audio only (MP3)",
				Format = "ba/b",
				AudioFormat = "mp3"
			});
			list.Add(new MediaOption
			{
				Label = "Audio only (M4A)",
				Format = "ba[ext=m4a]/ba/b",
				AudioFormat = "m4a"
			});
			return list;
		}
	}
}
