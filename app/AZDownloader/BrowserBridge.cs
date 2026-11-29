using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace AZDownloader
{
	internal class BrowserBridge
	{
		private const int MaxHeaderBytes = 32768;

		private const int MaxBodyBytes = 1048576;

		private static readonly HashSet<string> AllowedContainers = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "mp4", "mkv", "webm", "mov", "m4v", "ts" };

		private static readonly HashSet<string> AllowedAudioFormats = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "mp3", "m4a", "aac", "opus", "ogg", "flac", "wav", "best" };

		private readonly Action<AddRequest> onAdd;

		private readonly Action onShow;

		private readonly Action onQuit;

		private readonly Action<string[]> onConvert;

		private readonly Func<bool> onPair;

		private readonly Func<string> token;

		private readonly object pairLock = new object();

		private DateTime pairRefusedUntil = DateTime.MinValue;

		private TcpListener listener;

		public int Port { get; private set; }

		public string LastError { get; private set; }

		public bool IsRunning => listener != null;

		public BrowserBridge(Action<AddRequest> onAdd, Action onShow, Action onQuit, Action<string[]> onConvert, Func<bool> onPair, Func<string> token)
		{
			this.onAdd = onAdd;
			this.onShow = onShow;
			this.onQuit = onQuit;
			this.onConvert = onConvert;
			this.onPair = onPair;
			this.token = token;
		}

		public bool Start(int port)
		{
			Stop();
			try
			{
				TcpListener l = new TcpListener(IPAddress.Loopback, port);
				l.ExclusiveAddressUse = true;
				l.Start();
				listener = l;
				Port = port;
				LastError = null;
				Thread thread = new Thread((ThreadStart)delegate
				{
					AcceptLoop(l);
				});
				thread.IsBackground = true;
				thread.Name = "Browser bridge";
				thread.Start();
				return true;
			}
			catch (SocketException ex)
			{
				LastError = ex.Message;
				return false;
			}
		}

		public void Stop()
		{
			if (listener != null)
			{
				try
				{
					listener.Stop();
				}
				catch (Exception)
				{
				}
				listener = null;
			}
		}

		private void AcceptLoop(TcpListener l)
		{
			while (true)
			{
				TcpClient client;
				try
				{
					client = l.AcceptTcpClient();
				}
				catch (Exception)
				{
					break;
				}
				ThreadPool.QueueUserWorkItem(delegate
				{
					Handle(client);
				});
			}
		}

		private void Handle(TcpClient client)
		{
			using (client)
			{
				try
				{
					client.ReceiveTimeout = 5000;
					client.SendTimeout = 5000;
					NetworkStream stream = client.GetStream();
					if (ReadRequest(stream, out var method, out var path, out var headers, out var body))
					{
						headers.TryGetValue("origin", out var value);
						string text = ((IsExtensionOrigin(value) && IsLocalHost(headers)) ? value : null);
						if (method == "OPTIONS")
						{
							WriteResponse(stream, (text != null) ? 204 : 403, "", text);
							return;
						}
						int status;
						string json = Route(method, path, headers, body, out status);
						WriteResponse(stream, status, json, text);
					}
				}
				catch (Exception)
				{
				}
			}
		}

		private string Route(string method, string path, Dictionary<string, string> headers, string body, out int status)
		{
			if (!IsAllowed(headers))
			{
				status = 403;
				return "{\"error\":\"forbidden\"}";
			}
			int num = path.IndexOf('?');
			if (num >= 0)
			{
				path = path.Substring(0, num);
			}
			bool flag = headers.ContainsKey("origin");
			bool flag2 = !flag || HasValidToken(headers);
			status = 200;
			if (method == "GET" && path == "/ping")
			{
				return "{\"app\":\"A-Z Downloader\",\"version\":\"" + Program.Version + "\",\"extChrome\":\"" + AppUpdater.ExtensionVersion("chrome") + "\",\"extFirefox\":\"" + AppUpdater.ExtensionVersion("firefox") + "\",\"paired\":" + (flag2 ? "true" : "false") + "}";
			}
			if (method == "POST" && path == "/pair" && flag)
			{
				return Pair(out status);
			}
			if (!flag2)
			{
				status = 401;
				return "{\"error\":\"not paired\",\"pair\":true}";
			}
			if (method == "POST" && path == "/show")
			{
				onShow();
				return "{\"ok\":true}";
			}
			if (method == "POST" && path == "/quit" && !flag)
			{
				onQuit();
				return "{\"ok\":true}";
			}
			if (method == "POST" && path == "/convert" && !headers.ContainsKey("origin"))
			{
				Dictionary<string, object> dictionary;
				try
				{
					dictionary = Json.ParseObject(body);
				}
				catch (Exception)
				{
					dictionary = null;
				}
				if (dictionary == null || !dictionary.TryGetValue("files", out var value) || !(value is IEnumerable))
				{
					status = 400;
					return "{\"error\":\"files required\"}";
				}
				onConvert((from object f in (IEnumerable)value
					select Convert.ToString(f)).ToArray());
				return "{\"ok\":true}";
			}
			if (method == "POST" && path == "/add")
			{
				Dictionary<string, object> dictionary2;
				try
				{
					dictionary2 = Json.ParseObject(body);
				}
				catch (Exception)
				{
					dictionary2 = null;
				}
				string text = Json.GetString(dictionary2, "url");
				if (!Util.IsSupportedUrl(text))
				{
					status = 400;
					return "{\"error\":\"an http, https or ftp url is required\"}";
				}
				Log.Write("browser add " + Log.Short(text));
				AddRequest addRequest = new AddRequest();
				addRequest.Url = text;
				addRequest.Referrer = Json.GetString(dictionary2, "referrer");
				addRequest.Cookies = Json.GetString(dictionary2, "cookies");
				addRequest.UserAgent = Json.GetString(dictionary2, "userAgent");
				addRequest.FileName = Json.GetString(dictionary2, "filename");
				addRequest.Title = Json.GetString(dictionary2, "title");
				addRequest.Media = IsMediaRequest(dictionary2, text) && Util.IsHttpUrl(text);
				addRequest.FromBrowserDownload = IsTrue(dictionary2, "download");
				AddRequest addRequest2 = addRequest;
				if (addRequest2.FromBrowserDownload)
				{
					addRequest2.Media = false;
				}
				string text2 = Json.GetString(dictionary2, "audioUrl");
				if (!string.IsNullOrEmpty(text2))
				{
					if (!Util.IsHttpUrl(text2) || !Util.IsHttpUrl(text))
					{
						status = 400;
						return "{\"error\":\"audioUrl must be an http or https url\"}";
					}
					addRequest2.AudioUrl = text2;
					addRequest2.Media = true;
				}
				if (addRequest2.Media && dictionary2.TryGetValue("choice", out var value2) && value2 is Dictionary<string, object>)
				{
					Dictionary<string, object> data = (Dictionary<string, object>)value2;
					string text3 = Json.GetString(data, "container");
					string text4 = Json.GetString(data, "audioFormat");
					if ((!string.IsNullOrEmpty(text3) && !AllowedContainers.Contains(text3)) || (!string.IsNullOrEmpty(text4) && !AllowedAudioFormats.Contains(text4)))
					{
						status = 400;
						return "{\"error\":\"unsupported output format\"}";
					}
					addRequest2.MediaChoice = new MediaOption
					{
						Label = Json.GetString(data, "label"),
						Format = Json.GetString(data, "format"),
						Sort = Json.GetString(data, "sort"),
						Container = text3,
						AudioFormat = text4
					};
					addRequest2.StartDirectly = !string.IsNullOrEmpty(addRequest2.MediaChoice.Format);
				}
				onAdd(addRequest2);
				return "{\"ok\":true}";
			}
			if (method == "POST" && path == "/formats")
			{
				Dictionary<string, object> data2;
				try
				{
					data2 = Json.ParseObject(body);
				}
				catch (Exception)
				{
					data2 = null;
				}
				string text5 = Json.GetString(data2, "url");
				if (!Util.IsHttpUrl(text5))
				{
					status = 400;
					return "{\"error\":\"an http or https url is required\"}";
				}
				if (!Media.CanDownload(text5))
				{
					status = 503;
					return "{\"error\":\"Video support is not installed in A-Z Downloader.\"}";
				}
				try
				{
					string referrer = Json.GetString(data2, "referrer");
					string cookies = Json.GetString(data2, "cookies");
					string userAgent = Json.GetString(data2, "userAgent");
					MediaInfo mediaInfo = AnalyzeCache.Get(text5, () => (!HlsDownloader.IsHlsUrl(text5) && !HlsDownloader.IsSupportedPage(text5) && Media.IsAvailable) ? Media.Analyze(text5, referrer, cookies, userAgent) : HlsDownloader.Analyze(text5, referrer, cookies, userAgent), 120000);
					return Json.Serialize(new
					{
						title = mediaInfo.Title,
						site = mediaInfo.Site,
						duration = mediaInfo.Duration,
						streamUrl = mediaInfo.ResolvedUrl,
						options = mediaInfo.Options.Select((MediaOption o) => new
						{
							label = o.Label,
							format = o.Format,
							sort = o.Sort,
							container = o.Container,
							audioFormat = o.AudioFormat,
							size = o.SizeEstimate
						})
					});
				}
				catch (Exception ex4)
				{
					if (HlsDownloader.IsHlsUrl(text5))
					{
						return Json.Serialize(new
						{
							title = "video",
							site = "HLS stream",
							duration = 0,
							options = new[]
							{
								new
								{
									label = "Best quality (MP4)",
									format = "native-hls",
									sort = (string)null,
									container = "mp4",
									audioFormat = (string)null,
									size = 0L
								}
							}
						});
					}
					status = 422;
					return Json.Serialize(new
					{
						error = ex4.Message
					});
				}
			}
			status = 404;
			return "{\"error\":\"not found\"}";
		}

		private bool HasValidToken(Dictionary<string, string> headers)
		{
			string text = token();
			if (string.IsNullOrEmpty(text) || !headers.TryGetValue("x-azdl-token", out var value) || value == null)
			{
				return false;
			}
			int num = value.Length ^ text.Length;
			for (int i = 0; i < Math.Min(value.Length, text.Length); i++)
			{
				num |= value[i] ^ text[i];
			}
			return num == 0;
		}

		private string Pair(out int status)
		{
			Log.Write("browser asks to pair");
			lock (pairLock)
			{
				if (DateTime.UtcNow < pairRefusedUntil)
				{
					status = 403;
					return "{\"error\":\"pairing was declined\"}";
				}
				bool flag = false;
				try
				{
					flag = onPair();
				}
				catch (Exception)
				{
				}
				if (!flag)
				{
					pairRefusedUntil = DateTime.UtcNow.AddMinutes(1.0);
					status = 403;
					return "{\"error\":\"pairing was declined\"}";
				}
				status = 200;
				return Json.Serialize(new
				{
					token = token()
				});
			}
		}

		private static bool IsTrue(Dictionary<string, object> data, string key)
		{
			if (data == null || !data.TryGetValue(key, out var value) || value == null)
			{
				return false;
			}
			if (!(value is bool))
			{
				return string.Equals(Convert.ToString(value), "true", StringComparison.OrdinalIgnoreCase);
			}
			return (bool)value;
		}

		private static bool IsMediaRequest(Dictionary<string, object> data, string url)
		{
			if (data != null && data.ContainsKey("media"))
			{
				object obj = data["media"];
				if ((obj is bool) ? ((bool)obj) : string.Equals(Convert.ToString(obj), "true", StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}
			}
			if (Categories.IsDownloadableFile(url))
			{
				return false;
			}
			return Media.IsLikelyMedia(url);
		}

		private bool IsAllowed(Dictionary<string, string> headers)
		{
			headers.TryGetValue("x-azdl", out var value);
			headers.TryGetValue("origin", out var value2);
			if (value != "1" || !IsLocalHost(headers))
			{
				return false;
			}
			if (!string.IsNullOrEmpty(value2))
			{
				return IsExtensionOrigin(value2);
			}
			return true;
		}

		private bool IsLocalHost(Dictionary<string, string> headers)
		{
			headers.TryGetValue("host", out var value);
			if (!(value == "127.0.0.1:" + Port))
			{
				return value == "localhost:" + Port;
			}
			return true;
		}

		private static bool IsExtensionOrigin(string origin)
		{
			if (origin != null)
			{
				if (!origin.StartsWith("chrome-extension://") && !origin.StartsWith("moz-extension://"))
				{
					return origin.StartsWith("extension://");
				}
				return true;
			}
			return false;
		}

		private static bool ReadRequest(Stream stream, out string method, out string path, out Dictionary<string, string> headers, out string body)
		{
			method = (path = (body = null));
			headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			MemoryStream memoryStream = new MemoryStream();
			byte[] array = new byte[4096];
			int num = -1;
			while (num < 0)
			{
				int num2 = stream.Read(array, 0, array.Length);
				if (num2 <= 0)
				{
					return false;
				}
				memoryStream.Write(array, 0, num2);
				num = IndexOfHeaderEnd(memoryStream.GetBuffer(), (int)memoryStream.Length);
				if (num < 0 && memoryStream.Length > 32768)
				{
					return false;
				}
			}
			byte[] buffer = memoryStream.GetBuffer();
			string[] array2 = Encoding.ASCII.GetString(buffer, 0, num).Split(new string[1] { "\r\n" }, StringSplitOptions.None);
			string[] array3 = array2[0].Split(' ');
			if (array3.Length < 2)
			{
				return false;
			}
			method = array3[0].ToUpperInvariant();
			path = array3[1];
			for (int i = 1; i < array2.Length; i++)
			{
				int num3 = array2[i].IndexOf(':');
				if (num3 > 0)
				{
					headers[array2[i].Substring(0, num3).Trim()] = array2[i].Substring(num3 + 1).Trim();
				}
			}
			int result = 0;
			if (headers.TryGetValue("content-length", out var value) && !int.TryParse(value, out result))
			{
				return false;
			}
			if (result < 0 || result > 1048576)
			{
				return false;
			}
			int num4 = num + 4;
			MemoryStream memoryStream2 = new MemoryStream();
			memoryStream2.Write(buffer, num4, (int)memoryStream.Length - num4);
			while (memoryStream2.Length < result)
			{
				int num5 = stream.Read(array, 0, array.Length);
				if (num5 <= 0)
				{
					return false;
				}
				memoryStream2.Write(array, 0, num5);
			}
			body = Encoding.UTF8.GetString(memoryStream2.GetBuffer(), 0, Math.Min(result, (int)memoryStream2.Length));
			return true;
		}

		private static int IndexOfHeaderEnd(byte[] data, int length)
		{
			for (int i = 0; i + 3 < length; i++)
			{
				if (data[i] == 13 && data[i + 1] == 10 && data[i + 2] == 13 && data[i + 3] == 10)
				{
					return i;
				}
			}
			return -1;
		}

		private static void WriteResponse(Stream stream, int status, string json, string corsOrigin)
		{
			object obj;
			switch (status)
			{
			default:
				obj = "Not Found";
				break;
			case 503:
				obj = "Service Unavailable";
				break;
			case 422:
				obj = "Unprocessable Entity";
				break;
			case 403:
				obj = "Forbidden";
				break;
			case 401:
				obj = "Unauthorized";
				break;
			case 400:
				obj = "Bad Request";
				break;
			case 204:
				obj = "No Content";
				break;
			case 200:
				obj = "OK";
				break;
			}
			string text = (string)obj;
			byte[] bytes = Encoding.UTF8.GetBytes(json);
			string text2 = ((corsOrigin == null) ? "" : ("Access-Control-Allow-Origin: " + corsOrigin + "\r\nAccess-Control-Allow-Headers: X-AZDL, X-AZDL-Token, Content-Type\r\nAccess-Control-Allow-Methods: GET, POST\r\nAccess-Control-Max-Age: 600\r\nVary: Origin\r\n"));
			string s = "HTTP/1.1 " + status + " " + text + "\r\n" + text2 + "Content-Type: application/json; charset=utf-8\r\nContent-Length: " + bytes.Length + "\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";
			byte[] bytes2 = Encoding.ASCII.GetBytes(s);
			stream.Write(bytes2, 0, bytes2.Length);
			stream.Write(bytes, 0, bytes.Length);
		}

		public static bool Send(int port, string path, string json)
		{
			try
			{
				using (WebClient webClient = new WebClient())
				{
					webClient.Proxy = null;
					webClient.Encoding = Encoding.UTF8;
					webClient.Headers["X-AZDL"] = "1";
					webClient.Headers[HttpRequestHeader.ContentType] = "application/json";
					webClient.UploadString("http://127.0.0.1:" + port + path, json ?? "");
					return true;
				}
			}
			catch (Exception)
			{
				return false;
			}
		}
	}
}
