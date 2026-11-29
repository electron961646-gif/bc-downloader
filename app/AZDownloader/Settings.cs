using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;

namespace AZDownloader
{
	public class Settings
	{
		public const string DefaultUserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/142.0.0.0 Safari/537.36";

		public string BaseFolder { get; set; }

		public bool UseCategoryFolders { get; set; }

		public int MaxConcurrent { get; set; }

		public int Connections { get; set; }

		public int SpeedLimitKB { get; set; }

		public bool MonitorClipboard { get; set; }

		public bool ShowDialogForBrowser { get; set; }

		public bool MinimizeToTray { get; set; }

		public bool NotifyOnComplete { get; set; }

		public int BridgePort { get; set; }

		public bool ScheduleStartEnabled { get; set; }

		public string ScheduleStartTime { get; set; }

		public bool ScheduleStopEnabled { get; set; }

		public string ScheduleStopTime { get; set; }

		public string UserAgent { get; set; }

		public bool StartWithWindows { get; set; }

		public bool ShowProgressWindow { get; set; }

		public bool ShowCompleteDialog { get; set; }

		public string BridgeToken { get; set; }

		public string CookiesFromBrowser { get; set; }

		public string CookiesFile { get; set; }

		public bool TurboVideoEngine { get; set; }

		public bool AutoUpdateVideoEngine { get; set; }

		public bool LightTheme { get; set; }

		public const string DefaultUpdateRepo = "electron961646-gif/bc-downloader";

		public bool AutoUpdateApp { get; set; }

		public string UpdateRepo { get; set; }

		public string ConvertFormat { get; set; }

		public int ConvertQuality { get; set; }

		public int ConvertResolution { get; set; }

		public string ConvertFolder { get; set; }

		public static string DataDir
		{
			get
			{
				string text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AZDownloader");
				Directory.CreateDirectory(text);
				return text;
			}
		}

		private static string FilePath => Path.Combine(DataDir, "settings.json");

		public Settings()
		{
			BaseFolder = NativeMethods.GetDownloadsFolder();
			UseCategoryFolders = true;
			MaxConcurrent = 3;
			Connections = 8;
			SpeedLimitKB = 0;
			MonitorClipboard = true;
			ShowDialogForBrowser = true;
			MinimizeToTray = true;
			NotifyOnComplete = true;
			BridgePort = 9614;
			ScheduleStartTime = "02:00";
			ScheduleStopTime = "08:00";
			UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/142.0.0.0 Safari/537.36";
			ShowProgressWindow = true;
			ShowCompleteDialog = true;
			ConvertFormat = "MP4 (H.264)";
			ConvertQuality = 1;
			AutoUpdateVideoEngine = true;
			AutoUpdateApp = true;
			UpdateRepo = DefaultUpdateRepo;
		}

		public static Settings Load()
		{
			Settings settings = null;
			try
			{
				if (File.Exists(FilePath))
				{
					settings = Json.Deserialize<Settings>(File.ReadAllText(FilePath));
				}
			}
			catch (Exception)
			{
			}
			if (settings == null)
			{
				settings = new Settings();
			}
			settings.Normalize();
			return settings;
		}

		public void Save()
		{
			try
			{
				Json.WriteFileAtomic(FilePath, Json.Serialize(this));
			}
			catch (Exception)
			{
			}
		}

		public Settings Clone()
		{
			Settings settings = new Settings();
			settings.CopyFrom(this);
			return settings;
		}

		public void CopyFrom(Settings other)
		{
			PropertyInfo[] properties = typeof(Settings).GetProperties();
			foreach (PropertyInfo propertyInfo in properties)
			{
				if (propertyInfo.CanRead && propertyInfo.CanWrite)
				{
					propertyInfo.SetValue(this, propertyInfo.GetValue(other));
				}
			}
			Normalize();
		}

		public void Normalize()
		{
			if (string.IsNullOrWhiteSpace(BaseFolder))
			{
				BaseFolder = NativeMethods.GetDownloadsFolder();
			}
			MaxConcurrent = Math.Max(1, Math.Min(10, MaxConcurrent));
			Connections = Math.Max(1, Math.Min(32, Connections));
			SpeedLimitKB = Math.Max(0, SpeedLimitKB);
			if (BridgePort < 1024 || BridgePort > 65535)
			{
				BridgePort = 9614;
			}
			if (string.IsNullOrWhiteSpace(UpdateRepo))
			{
				UpdateRepo = DefaultUpdateRepo;
			}
			if (string.IsNullOrWhiteSpace(UserAgent) || UserAgent.Contains("Chrome/130.0.0.0"))
			{
				UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/142.0.0.0 Safari/537.36";
			}
			ScheduleStartTime = NormalizeTime(ScheduleStartTime, "02:00");
			ScheduleStopTime = NormalizeTime(ScheduleStopTime, "08:00");
			if (string.IsNullOrEmpty(BridgeToken) || BridgeToken.Length < 32)
			{
				BridgeToken = NewToken();
			}
			if (Array.IndexOf(new string[7] { "firefox", "chrome", "edge", "brave", "opera", "vivaldi", "chromium" }, CookiesFromBrowser) < 0)
			{
				CookiesFromBrowser = "";
			}
		}

		private static string NewToken()
		{
			byte[] array = new byte[24];
			using (RandomNumberGenerator randomNumberGenerator = RandomNumberGenerator.Create())
			{
				randomNumberGenerator.GetBytes(array);
			}
			return BitConverter.ToString(array).Replace("-", "").ToLowerInvariant();
		}

		private static string NormalizeTime(string value, string fallback)
		{
			if (!DateTime.TryParseExact(value, "HH:mm", null, DateTimeStyles.None, out var result))
			{
				return fallback;
			}
			return result.ToString("HH:mm");
		}
	}
}
