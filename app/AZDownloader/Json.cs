using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace AZDownloader
{
	internal static class Json
	{
		private static JavaScriptSerializer Create()
		{
			JavaScriptSerializer javaScriptSerializer = new JavaScriptSerializer();
			javaScriptSerializer.MaxJsonLength = int.MaxValue;
			javaScriptSerializer.RecursionLimit = 64;
			return javaScriptSerializer;
		}

		public static string Serialize(object value)
		{
			return Create().Serialize(value);
		}

		public static T Deserialize<T>(string json)
		{
			return Create().Deserialize<T>(json);
		}

		public static Dictionary<string, object> ParseObject(string json)
		{
			return Create().Deserialize<Dictionary<string, object>>(json);
		}

		public static string GetString(Dictionary<string, object> data, string key)
		{
			if (data == null || !data.TryGetValue(key, out var value) || value == null)
			{
				return null;
			}
			return value.ToString();
		}

		public static void WriteFileAtomic(string path, string content)
		{
			string text = path + ".tmp";
			File.WriteAllText(text, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			if (File.Exists(path))
			{
				try
				{
					File.Replace(text, path, null);
					return;
				}
				catch (IOException)
				{
					File.Delete(path);
				}
			}
			File.Move(text, path);
		}
	}
}
