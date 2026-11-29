using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace AZDownloader
{
	internal static class Util
	{
		private static readonly Regex ReservedNames = new Regex("^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])$", RegexOptions.IgnoreCase);

		private static readonly HashSet<string> MediaExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			".mp4", ".mkv", ".webm", ".mov", ".m4v", ".avi", ".wmv", ".flv", ".ts", ".m2ts",
			".3gp", ".mp3", ".m4a", ".aac", ".opus", ".ogg", ".oga", ".flac", ".wav", ".wma",
			".mka"
		};

		public static string NormalizeUserAgent(string ua)
		{
			if (string.IsNullOrWhiteSpace(ua))
			{
				return "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/142.0.0.0 Safari/537.36";
			}
			string text = Regex.Replace(ua, "\\s+(?:Edg|EdgA|EdgiOS|Edge|OPR)/[\\d.]+", "").Trim();
			if (text.Length <= 0)
			{
				return "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/142.0.0.0 Safari/537.36";
			}
			return text;
		}

		public static string FormatSize(long bytes)
		{
			if (bytes < 0)
			{
				return "Unknown";
			}
			string[] array = new string[5] { "B", "KB", "MB", "GB", "TB" };
			double num = bytes;
			int num2 = 0;
			while (num >= 1024.0 && num2 < array.Length - 1)
			{
				num /= 1024.0;
				num2++;
			}
			if (num2 == 0)
			{
				return bytes + " B";
			}
			string text = ((num >= 100.0) ? "0" : ((num >= 10.0) ? "0.0" : "0.00"));
			return num.ToString(text) + " " + array[num2];
		}

		public static string FormatSpeed(double bytesPerSecond)
		{
			if (bytesPerSecond < 1.0)
			{
				return "";
			}
			return FormatSize((long)bytesPerSecond) + "/s";
		}

		public static string FormatDuration(double seconds)
		{
			if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds < 0.0)
			{
				return "";
			}
			if (seconds > 356400.0)
			{
				return "> 99h";
			}
			TimeSpan timeSpan = TimeSpan.FromSeconds(Math.Ceiling(seconds));
			if (timeSpan.TotalHours >= 1.0)
			{
				return $"{(int)timeSpan.TotalHours}h {timeSpan.Minutes:00}m {timeSpan.Seconds:00}s";
			}
			if (timeSpan.TotalMinutes >= 1.0)
			{
				return $"{timeSpan.Minutes}m {timeSpan.Seconds:00}s";
			}
			return timeSpan.Seconds + "s";
		}

		public static string SanitizeFileName(string name)
		{
			if (string.IsNullOrEmpty(name))
			{
				return "";
			}
			char[] invalidFileNameChars = Path.GetInvalidFileNameChars();
			StringBuilder stringBuilder = new StringBuilder(name.Length);
			foreach (char c in name)
			{
				stringBuilder.Append((Array.IndexOf(invalidFileNameChars, c) >= 0) ? '_' : c);
			}
			string text = stringBuilder.ToString().Trim().TrimEnd('.', ' ');
			if (text.Length > 200)
			{
				string text2 = Path.GetExtension(text);
				if (text2.Length > 20)
				{
					text2 = "";
				}
				text = text.Substring(0, 200 - text2.Length) + text2;
			}
			int num = text.IndexOf('.');
			string input = ((num >= 0) ? text.Substring(0, num) : text).TrimEnd(' ');
			if (ReservedNames.IsMatch(input))
			{
				text = "_" + text;
			}
			return text;
		}

		public static string ShortenName(string name, int max)
		{
			if (string.IsNullOrEmpty(name) || name.Length <= max)
			{
				return name;
			}
			if (max < 8)
			{
				max = 8;
			}
			int num = max;
			if (char.IsLowSurrogate(name[num]))
			{
				num--;
			}
			int num2 = name.LastIndexOf(' ', num - 1, num);
			if (num2 >= max / 2)
			{
				num = num2;
			}
			return name.Substring(0, num).TrimEnd(' ', '.', '-', '_', '|', ',', '·', '#');
		}

		public static int MaxNameLength(params string[] dirs)
		{
			int num = 0;
			foreach (string text in dirs)
			{
				if (!string.IsNullOrEmpty(text))
				{
					num = Math.Max(num, text.Length);
				}
			}
			return Math.Max(20, Math.Min(120, 259 - num - 1 - 45));
		}

		public static string FileNameFromContentDisposition(string header)
		{
			if (string.IsNullOrEmpty(header))
			{
				return null;
			}
			Match match = Regex.Match(header, "filename\\*\\s*=\\s*([^']*)'[^']*'([^;]+)", RegexOptions.IgnoreCase);
			if (match.Success)
			{
				try
				{
					string text = match.Groups[1].Value.Trim();
					Encoding enc = ((text.Length == 0) ? Encoding.UTF8 : Encoding.GetEncoding(text));
					return PercentDecode(match.Groups[2].Value.Trim().Trim('"'), enc);
				}
				catch (Exception)
				{
				}
			}
			match = Regex.Match(header, "filename\\s*=\\s*\"([^\"]*)\"", RegexOptions.IgnoreCase);
			if (!match.Success)
			{
				match = Regex.Match(header, "filename\\s*=\\s*([^;]+)", RegexOptions.IgnoreCase);
			}
			if (!match.Success)
			{
				return null;
			}
			return FixUtf8ReadAsLatin1(match.Groups[1].Value.Trim());
		}

		public static string FileNameFromUrl(string url)
		{
			if (!Uri.TryCreate(url, UriKind.Absolute, out var result))
			{
				return null;
			}
			return FileNameFromUrl(result);
		}

		public static string FileNameFromUrl(Uri uri)
		{
			string absolutePath = uri.AbsolutePath;
			int num = absolutePath.LastIndexOf('/');
			string text = ((num >= 0) ? absolutePath.Substring(num + 1) : absolutePath);
			if (text.Length == 0)
			{
				return null;
			}
			try
			{
				text = PercentDecode(text, Encoding.UTF8);
			}
			catch (Exception)
			{
			}
			return text;
		}

		public static string ExtensionFromUrl(string url)
		{
			string text = FileNameFromUrl(url);
			if (string.IsNullOrEmpty(text))
			{
				return "";
			}
			int num = text.LastIndexOf('.');
			if (num < 0)
			{
				return "";
			}
			return text.Substring(num);
		}

		public static string ExtensionForContentType(string contentType)
		{
			if (string.IsNullOrEmpty(contentType))
			{
				return "";
			}
			switch (contentType.Split(';')[0].Trim().ToLowerInvariant())
			{
			case "application/pdf":
				return ".pdf";
			case "application/zip":
				return ".zip";
			case "application/x-zip-compressed":
				return ".zip";
			case "application/x-7z-compressed":
				return ".7z";
			case "application/vnd.rar":
			case "application/x-rar-compressed":
				return ".rar";
			case "application/x-msdownload":
				return ".exe";
			case "application/x-msi":
				return ".msi";
			case "video/mp4":
				return ".mp4";
			case "video/webm":
				return ".webm";
			case "video/x-matroska":
				return ".mkv";
			case "video/quicktime":
				return ".mov";
			case "video/x-msvideo":
				return ".avi";
			case "audio/mpeg":
				return ".mp3";
			case "audio/mp4":
				return ".m4a";
			case "audio/ogg":
				return ".ogg";
			case "audio/flac":
				return ".flac";
			case "audio/wav":
				return ".wav";
			case "image/jpeg":
				return ".jpg";
			case "image/png":
				return ".png";
			case "image/gif":
				return ".gif";
			case "image/webp":
				return ".webp";
			case "text/plain":
				return ".txt";
			case "text/html":
				return ".html";
			default:
				return "";
			}
		}

		public static string UniquePath(string path)
		{
			if (!File.Exists(path) && !File.Exists(path + ".azpart"))
			{
				return path;
			}
			string directoryName = Path.GetDirectoryName(path);
			string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(path);
			string extension = Path.GetExtension(path);
			int num = 1;
			string text;
			while (true)
			{
				text = Path.Combine(directoryName, $"{fileNameWithoutExtension} ({num}){extension}");
				if (!File.Exists(text) && !File.Exists(text + ".azpart"))
				{
					break;
				}
				num++;
			}
			return text;
		}

		public static bool IsHttpUrl(string text)
		{
			if (Uri.TryCreate(text, UriKind.Absolute, out var result))
			{
				if (!(result.Scheme == Uri.UriSchemeHttp))
				{
					return result.Scheme == Uri.UriSchemeHttps;
				}
				return true;
			}
			return false;
		}

		public static bool IsFtpUrl(string text)
		{
			if (Uri.TryCreate(text, UriKind.Absolute, out var result))
			{
				if (!(result.Scheme == "ftp"))
				{
					return result.Scheme == "ftps";
				}
				return true;
			}
			return false;
		}

		public static bool IsSupportedUrl(string text)
		{
			if (!IsHttpUrl(text))
			{
				return IsFtpUrl(text);
			}
			return true;
		}

		public static bool SameHost(string a, string b)
		{
			if (Uri.TryCreate(a, UriKind.Absolute, out var result) && Uri.TryCreate(b, UriKind.Absolute, out var result2))
			{
				return string.Equals(result.Host, result2.Host, StringComparison.OrdinalIgnoreCase);
			}
			return false;
		}

		public static bool IsCookieJar(string cookies)
		{
			if (cookies != null)
			{
				return cookies.StartsWith("# Netscape HTTP Cookie File", StringComparison.Ordinal);
			}
			return false;
		}

		// A cookie file from the browser extension (real domains): send each cookie only where the browser would.
		private static void ApplyCookieJar(HttpWebRequest req, string jar)
		{
			string host = req.RequestUri.Host.ToLowerInvariant();
			string path = req.RequestUri.AbsolutePath;
			bool https = req.RequestUri.Scheme == "https";
			StringBuilder stringBuilder = new StringBuilder();
			HashSet<string> hashSet = new HashSet<string>();
			string[] array = jar.Split('\n');
			foreach (string text in array)
			{
				string[] array2 = text.TrimEnd('\r').Split('\t');
				if (array2.Length < 7 || text.StartsWith("#"))
				{
					continue;
				}
				string text2 = array2[0].ToLowerInvariant();
				bool flag = text2.StartsWith(".") || array2[1] == "TRUE";
				string text3 = text2.TrimStart('.');
				if ((host == text3 || (flag && host.EndsWith("." + text3))) && path.StartsWith(array2[2], StringComparison.Ordinal) && (https || array2[3] != "TRUE") && hashSet.Add(array2[5]))
				{
					if (stringBuilder.Length > 0)
					{
						stringBuilder.Append("; ");
					}
					stringBuilder.Append(array2[5]).Append('=').Append(array2[6]);
				}
			}
			if (stringBuilder.Length > 0)
			{
				req.Headers[HttpRequestHeader.Cookie] = stringBuilder.ToString();
			}
		}

		public static void ApplyCookies(HttpWebRequest req, string cookies, string ownerUrl)
		{
			if (IsCookieJar(cookies))
			{
				try
				{
					ApplyCookieJar(req, cookies);
				}
				catch (Exception)
				{
				}
				return;
			}
			if (string.IsNullOrEmpty(cookies) || !SameHost(req.RequestUri.AbsoluteUri, ownerUrl))
			{
				return;
			}
			string host = req.RequestUri.Host;
			CookieContainer cookieContainer = new CookieContainer();
			try
			{
				string[] array = cookies.Split(';');
				foreach (string text in array)
				{
					int num = text.IndexOf('=');
					if (num > 0)
					{
						cookieContainer.Add(new Cookie(text.Substring(0, num).Trim(), text.Substring(num + 1).Trim(), "/", host));
					}
				}
				req.CookieContainer = cookieContainer;
			}
			catch (CookieException)
			{
				req.CookieContainer = null;
				req.Headers[HttpRequestHeader.Cookie] = cookies;
			}
		}

		public static string StripMediaExtension(string name)
		{
			if (string.IsNullOrEmpty(name))
			{
				return name;
			}
			if (!MediaExtensions.Contains(Path.GetExtension(name)))
			{
				return name;
			}
			return Path.GetFileNameWithoutExtension(name);
		}

		public static string CleanReferrer(string referrer)
		{
			if (!Uri.TryCreate(referrer, UriKind.Absolute, out var result))
			{
				return referrer;
			}
			return result.GetLeftPart(UriPartial.Path) + result.Query;
		}

		public static void TryDelete(string path)
		{
			if (string.IsNullOrEmpty(path))
			{
				return;
			}
			try
			{
				if (File.Exists(path))
				{
					File.Delete(path);
				}
			}
			catch (Exception)
			{
			}
		}

		public static void OpenFile(string path)
		{
			ProcessStartInfo processStartInfo = new ProcessStartInfo(path);
			processStartInfo.UseShellExecute = true;
			Process.Start(processStartInfo);
		}

		public static void ShowInFolder(string path)
		{
			if (File.Exists(path))
			{
				Process.Start("explorer.exe", "/select,\"" + path + "\"");
				return;
			}
			string directoryName = Path.GetDirectoryName(path);
			if (Directory.Exists(directoryName))
			{
				Process.Start("explorer.exe", "\"" + directoryName + "\"");
			}
		}

		private static string PercentDecode(string s, Encoding enc)
		{
			List<byte> list = new List<byte>(s.Length);
			for (int i = 0; i < s.Length; i++)
			{
				char c = s[i];
				if (c == '%' && i + 2 < s.Length && IsHex(s[i + 1]) && IsHex(s[i + 2]))
				{
					list.Add(Convert.ToByte(s.Substring(i + 1, 2), 16));
					i += 2;
				}
				else
				{
					list.AddRange(Encoding.UTF8.GetBytes(c.ToString()));
				}
			}
			return enc.GetString(list.ToArray());
		}

		private static bool IsHex(char c)
		{
			if ((c < '0' || c > '9') && (c < 'a' || c > 'f'))
			{
				if (c >= 'A')
				{
					return c <= 'F';
				}
				return false;
			}
			return true;
		}

		private static string FixUtf8ReadAsLatin1(string s)
		{
			bool flag = false;
			foreach (char c in s)
			{
				if (c > 'ÿ')
				{
					return s;
				}
				if (c >= '\u0080')
				{
					flag = true;
				}
			}
			if (!flag)
			{
				return s;
			}
			try
			{
				byte[] bytes = Encoding.GetEncoding(28591).GetBytes(s);
				return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes);
			}
			catch (Exception)
			{
				return s;
			}
		}
	}
}
