using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace AZDownloader
{
	internal static class Converter
	{
		public static readonly OutputFormat[] Formats = new OutputFormat[40]
		{
			V("MP4 (H.264)", "mp4", "libx264", "aac"),
			V("MP4 (H.265 / HEVC)", "mp4", "libx265", "aac"),
			V("MKV (H.264)", "mkv", "libx264", "aac"),
			V("MKV (AV1)", "mkv", "libsvtav1", "libopus"),
			V("WebM (VP9)", "webm", "libvpx-vp9", "libopus"),
			V("MOV (QuickTime)", "mov", "libx264", "aac"),
			V("M4V (iTunes)", "m4v", "libx264", "aac", "mp4"),
			V("AVI (Xvid)", "avi", "mpeg4", "libmp3lame"),
			V("WMV (Windows Media)", "wmv", "wmv2", "wmav2"),
			V("ASF", "asf", "wmv2", "wmav2"),
			V("FLV (Flash)", "flv", "libx264", "aac"),
			V("MPEG-2 (MPG)", "mpg", "mpeg2video", "mp2", "vob"),
			V("VOB (DVD)", "vob", "mpeg2video", "ac3", "vob"),
			V("MPEG-TS (TS)", "ts", "libx264", "aac", "mpegts"),
			V("3GP (mobile)", "3gp", "libx264", "aac"),
			V("OGV (Theora)", "ogv", "libtheora", "libvorbis"),
			V("MXF (broadcast)", "mxf", "mpeg2video", "pcm_s16le"),
			V("GIF (animated)", "gif", "gif", null),
			V("APNG (animated PNG)", "apng", "apng", null),
			A("MP3", "mp3", "libmp3lame"),
			A("M4A (AAC)", "m4a", "aac", "ipod"),
			A("AAC (raw)", "aac", "aac", "adts"),
			A("M4A (Apple Lossless)", "m4a", "alac", "ipod"),
			A("WAV", "wav", "pcm_s16le"),
			A("FLAC", "flac", "flac"),
			A("OGG (Vorbis)", "ogg", "libvorbis"),
			A("Opus", "opus", "libopus"),
			A("WMA", "wma", "wmav2", "asf"),
			A("AIFF", "aiff", "pcm_s16be"),
			A("AC3 (Dolby Digital)", "ac3", "ac3"),
			A("E-AC3 (Dolby Digital Plus)", "eac3", "eac3"),
			A("DTS", "dts", "dca"),
			A("MP2", "mp2", "mp2"),
			A("AMR (voice)", "amr", "libopencore_amrnb"),
			A("WavPack", "wv", "wavpack"),
			A("TTA (True Audio)", "tta", "tta"),
			A("MKA (Matroska audio)", "mka", "libopus"),
			A("CAF (Apple Core Audio)", "caf", "alac"),
			A("AU (Sun audio)", "au", "pcm_s16be"),
			A("M4R (iPhone ringtone)", "m4r", "aac", "ipod")
		};

		public static readonly string[] Resolutions = new string[8] { "Original size", "2160p (4K)", "1440p", "1080p", "720p", "480p", "360p", "240p" };

		private static HashSet<string> encoders;

		public static readonly string[] TransportStreamExtensions = new string[6] { ".ts", ".m2ts", ".mts", ".m2t", ".tp", ".trp" };

		private static OutputFormat V(string name, string ext, string video, string audio, string muxer = null)
		{
			OutputFormat outputFormat = new OutputFormat();
			outputFormat.Name = name;
			outputFormat.Ext = ext;
			outputFormat.VideoCodec = video;
			outputFormat.AudioCodec = audio;
			outputFormat.Muxer = muxer;
			return outputFormat;
		}

		private static OutputFormat A(string name, string ext, string audio, string muxer = null)
		{
			OutputFormat outputFormat = new OutputFormat();
			outputFormat.Name = name;
			outputFormat.Ext = ext;
			outputFormat.IsAudio = true;
			outputFormat.AudioCodec = audio;
			outputFormat.Muxer = muxer;
			return outputFormat;
		}

		public static List<OutputFormat> AvailableFormats()
		{
			if (encoders == null)
			{
				HashSet<string> hashSet = new HashSet<string>();
				try
				{
					string text = ProcessRunner.Capture(Tools.PathOf(Tools.FFmpeg), "-hide_banner -encoders", 20000);
					string[] array = text.Split('\n');
					foreach (string text2 in array)
					{
						string[] array2 = text2.Trim().Split(new char[1] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
						if (array2.Length >= 2 && array2[0].Length == 6)
						{
							hashSet.Add(array2[1]);
						}
					}
				}
				catch (Exception)
				{
				}
				encoders = hashSet;
			}
			return Formats.Where((OutputFormat f) => f.RequiredEncoders.All(encoders.Contains)).ToList();
		}

		public static bool IsTransportStream(string path)
		{
			string value = Path.GetExtension(path ?? "").ToLowerInvariant();
			return TransportStreamExtensions.Contains(value);
		}

		public static MediaFileInfo Probe(string path)
		{
			string json = ProcessRunner.Capture(Tools.FFprobePath, "-v error -print_format json -show_format -show_streams " + ProcessRunner.Quote(path), 30000);
			Dictionary<string, object> dictionary = Json.ParseObject(json);
			MediaFileInfo mediaFileInfo = new MediaFileInfo();
			if (dictionary.TryGetValue("streams", out var value) && value is IEnumerable)
			{
				foreach (Dictionary<string, object> item in ((IEnumerable)value).OfType<Dictionary<string, object>>())
				{
					string text = Json.GetString(item, "codec_type");
					object value2;
					bool flag = item.TryGetValue("disposition", out value2) && value2 is Dictionary<string, object> && Json.GetString((Dictionary<string, object>)value2, "attached_pic") == "1";
					if (text == "video" && !flag && !mediaFileInfo.HasVideo)
					{
						mediaFileInfo.HasVideo = true;
						int.TryParse(Json.GetString(item, "width"), out mediaFileInfo.Width);
						int.TryParse(Json.GetString(item, "height"), out mediaFileInfo.Height);
					}
					if (text == "audio")
					{
						mediaFileInfo.HasAudio = true;
					}
				}
			}
			if (dictionary.TryGetValue("format", out var value3) && value3 is Dictionary<string, object>)
			{
				double.TryParse(Json.GetString((Dictionary<string, object>)value3, "duration"), NumberStyles.Float, CultureInfo.InvariantCulture, out mediaFileInfo.Duration);
			}
			if (mediaFileInfo.HasVideo && IsTransportStream(path))
			{
				double num = CountVideoDuration(path);
				if (num > 0.0)
				{
					mediaFileInfo.Duration = num;
				}
			}
			return mediaFileInfo;
		}

		private static double CountVideoDuration(string path)
		{
			try
			{
				string json = ProcessRunner.Capture(Tools.FFprobePath, "-v error -select_streams v:0 -count_packets -show_entries stream=nb_read_packets,avg_frame_rate,r_frame_rate -print_format json " + ProcessRunner.Quote(path), 300000);
				Dictionary<string, object> dictionary = Json.ParseObject(json);
				if (!dictionary.TryGetValue("streams", out var value) || !(value is IEnumerable))
				{
					return 0.0;
				}
				Dictionary<string, object> dictionary2 = ((IEnumerable)value).OfType<Dictionary<string, object>>().FirstOrDefault();
				if (dictionary2 == null)
				{
					return 0.0;
				}
				if (!double.TryParse(Json.GetString(dictionary2, "nb_read_packets"), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
				{
					return 0.0;
				}
				double num = ParseRate(Json.GetString(dictionary2, "avg_frame_rate"));
				if (num <= 0.0)
				{
					num = ParseRate(Json.GetString(dictionary2, "r_frame_rate"));
				}
				return (num > 0.0) ? (result / num) : 0.0;
			}
			catch (Exception)
			{
				return 0.0;
			}
		}

		private static double ParseRate(string rate)
		{
			if (string.IsNullOrEmpty(rate))
			{
				return 0.0;
			}
			string[] array = rate.Split('/');
			double result = 1.0;
			if (!double.TryParse(array[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var result2))
			{
				return 0.0;
			}
			if (array.Length > 1 && !double.TryParse(array[1], NumberStyles.Float, CultureInfo.InvariantCulture, out result))
			{
				return 0.0;
			}
			if (!(result > 0.0))
			{
				return 0.0;
			}
			return result2 / result;
		}

		public static List<string> BuildArgs(string input, MediaFileInfo source, string output, OutputFormat f, ConvertQuality quality, int resolutionIndex, bool copyStreams)
		{
			List<string> list = new List<string>();
			list.Add("-hide_banner");
			list.Add("-y");
			list.Add("-nostdin");
			list.Add("-loglevel");
			list.Add("error");
			list.Add("-progress");
			list.Add("pipe:1");
			list.Add("-nostats");
			List<string> list2 = list;
			if (IsTransportStream(input))
			{
				list2.AddRange(new string[2] { "-fflags", "+discardcorrupt" });
			}
			list2.AddRange(new string[2] { "-i", input });
			int num = (new int[8] { 0, 2160, 1440, 1080, 720, 480, 360, 240 })[Math.Max(0, Math.Min(7, resolutionIndex))];
			if (copyStreams)
			{
				if (f.IsAudio)
				{
					list2.AddRange(new string[5] { "-vn", "-map", "0:a:0", "-c:a", "copy" });
				}
				else
				{
					list2.AddRange(new string[8] { "-map", "0:v:0?", "-map", "0:a?", "-c", "copy", "-sn", "-dn" });
				}
			}
			else if (f.IsAudio)
			{
				if (!source.HasAudio)
				{
					throw new InvalidOperationException("This file has no sound to convert.");
				}
				list2.AddRange(new string[6] { "-vn", "-sn", "-map", "0:a:0", "-c:a", f.AudioCodec });
				list2.AddRange(AudioOptions(f.AudioCodec, (int)quality, insideVideo: false));
			}
			else if (f.VideoCodec == "gif" || f.VideoCodec == "apng")
			{
				string text = ((num > 0) ? ("scale=-2:'min(" + num + ",ih)':flags=lanczos") : "scale='min(480,iw)':-2:flags=lanczos");
				string text2 = ((f.VideoCodec == "gif") ? ",split[a][b];[a]palettegen[p];[b][p]paletteuse" : "");
				string text3 = (source.HasVideo ? ("[0:v:0]fps=12," + text) : "[0:a:0]showwaves=s=480x270:mode=cline:rate=12:colors=0x3d8bfd");
				list2.AddRange(new string[5]
				{
					"-filter_complex",
					text3 + text2 + "[v]",
					"-map",
					"[v]",
					"-an"
				});
				if (f.VideoCodec == "apng")
				{
					list2.AddRange(new string[4] { "-c:v", "apng", "-plays", "0" });
				}
			}
			else
			{
				if (source.HasVideo)
				{
					list2.AddRange(new string[2] { "-map", "0:v:0" });
					string text4 = ((num > 0) ? ("scale=-2:'min(" + num + ",trunc(ih/2)*2)'") : "scale=trunc(iw/2)*2:trunc(ih/2)*2");
					list2.AddRange(new string[2] { "-vf", text4 });
				}
				else
				{
					if (!source.HasAudio)
					{
						throw new InvalidOperationException("This file has no video or sound.");
					}
					int num2 = ((num > 0) ? Math.Min(num, 1080) : 720);
					int num3 = num2 * 16 / 9 / 2 * 2;
					list2.AddRange(new string[4]
					{
						"-filter_complex",
						"[0:a:0]showwaves=s=" + num3 + "x" + num2 + ":mode=cline:rate=25:colors=0x3d8bfd|0x7cc4ff,format=yuv420p[v]",
						"-map",
						"[v]"
					});
				}
				if (source.HasAudio && f.AudioCodec != null)
				{
					list2.AddRange(new string[2] { "-map", "0:a:0" });
				}
				list2.AddRange(new string[2] { "-c:v", f.VideoCodec });
				list2.AddRange(VideoOptions(f, (int)quality));
				if (source.HasAudio && f.AudioCodec != null)
				{
					list2.AddRange(new string[2] { "-c:a", f.AudioCodec });
					list2.AddRange(AudioOptions(f.AudioCodec, (int)quality, insideVideo: true));
				}
				if (!source.HasVideo)
				{
					list2.Add("-shortest");
				}
				list2.Add("-sn");
			}
			if (IsTransportStream(input))
			{
				list2.AddRange(new string[2] { "-max_muxing_queue_size", "4096" });
			}
			if (f.Ext == "mp4" || f.Ext == "m4v" || f.Ext == "mov" || f.Muxer == "ipod")
			{
				list2.AddRange(new string[2] { "-movflags", "+faststart" });
			}
			if (f.Muxer != null)
			{
				list2.AddRange(new string[2] { "-f", f.Muxer });
			}
			list2.Add(output);
			return list2;
		}

		private static IEnumerable<string> VideoOptions(OutputFormat f, int q)
		{
			switch (f.VideoCodec)
			{
			case "libx264":
			{
				List<string> list = new List<string>();
				list.Add("-preset");
				list.Add("medium");
				list.Add("-crf");
				list.Add((new string[3] { "18", "23", "28" })[q]);
				list.Add("-pix_fmt");
				list.Add("yuv420p");
				List<string> list2 = list;
				if (f.Ext == "3gp")
				{
					list2.AddRange(new string[4] { "-profile:v", "baseline", "-level", "3.0" });
				}
				return list2;
			}
			case "libx265":
				return new string[8]
				{
					"-preset",
					"medium",
					"-crf",
					(new string[3] { "22", "26", "30" })[q],
					"-pix_fmt",
					"yuv420p",
					"-tag:v",
					"hvc1"
				};
			case "libvpx-vp9":
				return new string[12]
				{
					"-crf",
					(new string[3] { "28", "33", "38" })[q],
					"-b:v",
					"0",
					"-row-mt",
					"1",
					"-deadline",
					"good",
					"-cpu-used",
					"4",
					"-pix_fmt",
					"yuv420p"
				};
			case "libsvtav1":
				return new string[6]
				{
					"-crf",
					(new string[3] { "28", "35", "42" })[q],
					"-preset",
					"8",
					"-pix_fmt",
					"yuv420p"
				};
			case "mpeg4":
				return new string[4]
				{
					"-q:v",
					(new string[3] { "2", "4", "7" })[q],
					"-tag:v",
					"XVID"
				};
			case "wmv2":
				return new string[2]
				{
					"-q:v",
					(new string[3] { "2", "4", "7" })[q]
				};
			case "mpeg2video":
				return new string[6]
				{
					"-q:v",
					(new string[3] { "2", "4", "7" })[q],
					"-r",
					"25",
					"-pix_fmt",
					"yuv420p"
				};
			case "libtheora":
				return new string[2]
				{
					"-q:v",
					(new string[3] { "9", "7", "5" })[q]
				};
			default:
				return new string[0];
			}
		}

		private static IEnumerable<string> AudioOptions(string codec, int q, bool insideVideo)
		{
			switch (codec)
			{
			case "aac":
				return new string[2]
				{
					"-b:a",
					insideVideo ? (new string[3] { "192k", "160k", "128k" })[q] : (new string[3] { "256k", "192k", "128k" })[q]
				};
			case "libmp3lame":
				return new string[2]
				{
					"-b:a",
					(new string[3] { "320k", "192k", "128k" })[q]
				};
			case "libvorbis":
				return new string[2]
				{
					"-q:a",
					(new string[3] { "8", "5", "3" })[q]
				};
			case "libopus":
				return new string[2]
				{
					"-b:a",
					(new string[3] { "192k", "128k", "96k" })[q]
				};
			case "wmav2":
				return new string[4]
				{
					"-b:a",
					(new string[3] { "256k", "192k", "128k" })[q],
					"-ac",
					"2"
				};
			case "ac3":
			case "eac3":
				return new string[2]
				{
					"-b:a",
					(new string[3] { "448k", "384k", "192k" })[q]
				};
			case "mp2":
				return new string[2]
				{
					"-b:a",
					(new string[3] { "384k", "256k", "192k" })[q]
				};
			case "dca":
				return new string[4] { "-strict", "-2", "-ar", "48000" };
			case "libopencore_amrnb":
				return new string[6] { "-ar", "8000", "-ac", "1", "-b:a", "12.2k" };
			case "flac":
				return new string[2] { "-compression_level", "5" };
			case "wavpack":
				return new string[2] { "-af", "asetnsamples=n=4096:p=0" };
			case "pcm_s16le":
				if (!insideVideo)
				{
					return new string[0];
				}
				return new string[2] { "-ar", "48000" };
			default:
				return new string[0];
			}
		}
	}
}
