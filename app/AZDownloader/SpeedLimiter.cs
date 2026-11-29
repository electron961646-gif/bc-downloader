using System;
using System.Threading;

namespace AZDownloader
{
	public class SpeedLimiter
	{
		private readonly object sync = new object();

		private double allowance;

		private DateTime last = DateTime.UtcNow;

		public volatile int LimitKB;

		public void Throttle(int bytes, Func<bool> cancelled)
		{
			int num = LimitKB * 1024;
			if (num > 0)
			{
				double value;
				lock (sync)
				{
					DateTime utcNow = DateTime.UtcNow;
					allowance = Math.Min(num, allowance + (utcNow - last).TotalSeconds * (double)num);
					last = utcNow;
					allowance -= bytes;
					value = ((allowance < 0.0) ? ((0.0 - allowance) / (double)num) : 0.0);
				}
				DateTime dateTime = DateTime.UtcNow.AddSeconds(value);
				while (DateTime.UtcNow < dateTime && !cancelled())
				{
					Thread.Sleep(50);
				}
			}
		}
	}
}
