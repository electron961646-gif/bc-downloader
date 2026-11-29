namespace AZDownloader
{
	public class MediaOption
	{
		public string Label { get; set; }

		public string Format { get; set; }

		public string Sort { get; set; }

		public string Container { get; set; }

		public string AudioFormat { get; set; }

		public long SizeEstimate { get; set; }

		public override string ToString()
		{
			if (SizeEstimate <= 0)
			{
				return Label;
			}
			return Label + "   (~" + Util.FormatSize(SizeEstimate) + ")";
		}
	}
}
