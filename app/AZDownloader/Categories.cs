using System;
using System.Collections.Generic;
using System.IO;

namespace AZDownloader
{
	internal static class Categories
	{
		public const string General = "General";

		public static readonly string[] All;

		private static readonly Dictionary<string, string> byExtension;

		static Categories()
		{
			All = new string[6] { "Compressed", "Documents", "Music", "Programs", "Video", "General" };
			byExtension = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			Register("Compressed", "zip rar 7z tar gz tgz bz2 xz lz lzh z iso img cab arj ace zst");
			Register("Documents", "pdf doc docx xls xlsx ppt pptx odt ods odp rtf txt csv epub mobi chm djvu");
			Register("Music", "mp3 wav flac aac ogg oga m4a wma opus aif aiff mid midi");
			Register("Programs", "exe msi msix msixbundle appx appxbundle apk dmg pkg deb rpm jar");
			Register("Video", "mp4 mkv avi mov wmv flv webm m4v mpg mpeg 3gp ts m2ts mts m2t vob ogv rm rmvb");
		}

		private static void Register(string category, string extensions)
		{
			string[] array = extensions.Split(' ');
			foreach (string text in array)
			{
				byExtension["." + text] = category;
			}
		}

		public static string ForFileName(string fileName)
		{
			if (string.IsNullOrEmpty(fileName))
			{
				return "General";
			}
			string extension;
			try
			{
				extension = Path.GetExtension(fileName);
			}
			catch (ArgumentException)
			{
				return "General";
			}
			if (extension == null || !byExtension.TryGetValue(extension, out var value))
			{
				return "General";
			}
			return value;
		}

		public static bool IsKnownFileUrl(string url)
		{
			string text = Util.ExtensionFromUrl(url);
			if (text.Length > 0)
			{
				return byExtension.ContainsKey(text);
			}
			return false;
		}

		public static bool IsDownloadableFile(string url)
		{
			string text = Util.ExtensionFromUrl(url);
			if (text.Length > 0 && byExtension.TryGetValue(text, out var value))
			{
				if (!(value == "Compressed") && !(value == "Documents"))
				{
					return value == "Programs";
				}
				return true;
			}
			return false;
		}

		public static string FolderFor(Settings settings, string category)
		{
			if (!settings.UseCategoryFolders || category == "General")
			{
				return settings.BaseFolder;
			}
			return Path.Combine(settings.BaseFolder, category);
		}
	}
}
