using System.Collections.Generic;

namespace AZDownloader
{
	internal class MediaInfo
	{
		public string Title;

		public string Site;

		public double Duration;

		public string ResolvedUrl;

		public List<MediaOption> Options = new List<MediaOption>();
	}
}
