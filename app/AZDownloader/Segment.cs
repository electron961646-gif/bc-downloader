using System.Web.Script.Serialization;

namespace AZDownloader
{
	public class Segment
	{
		[ScriptIgnore]
		public bool Active;

		public long Start { get; set; }

		public long End { get; set; }

		public long Downloaded { get; set; }

		[ScriptIgnore]
		public long Remaining
		{
			get
			{
				if (End >= 0)
				{
					return End - Start + 1 - Downloaded;
				}
				return long.MaxValue;
			}
		}

		public Segment Copy()
		{
			Segment segment = new Segment();
			segment.Start = Start;
			segment.End = End;
			segment.Downloaded = Downloaded;
			segment.Active = Active;
			return segment;
		}
	}
}
