using System.Collections.Generic;

namespace AZDownloader
{
	internal class ResolvedStream
	{
		public string FormatId;

		public string Url;

		public string Ext;

		public string Protocol;

		public bool HasVideo;

		public bool HasAudio;

		public bool Fragmented;

		public long ChunkSize;

		public Dictionary<string, string> Headers = new Dictionary<string, string>();

		public bool IsDirect
		{
			get
			{
				if (!Fragmented)
				{
					if (!(Protocol == "https"))
					{
						return Protocol == "http";
					}
					return true;
				}
				return false;
			}
		}
	}
}
