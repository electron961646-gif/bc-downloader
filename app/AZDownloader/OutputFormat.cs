using System.Collections.Generic;

namespace AZDownloader
{
	internal class OutputFormat
	{
		public string Name;

		public string Ext;

		public bool IsAudio;

		public string VideoCodec;

		public string AudioCodec;

		public string Muxer;

		public IEnumerable<string> RequiredEncoders
		{
			get
			{
				if (VideoCodec != null)
				{
					yield return VideoCodec;
				}
				if (AudioCodec != null)
				{
					yield return AudioCodec;
				}
			}
		}

		public override string ToString()
		{
			return (IsAudio ? "Audio  ·  " : "Video  ·  ") + Name + "   (." + Ext + ")";
		}
	}
}
