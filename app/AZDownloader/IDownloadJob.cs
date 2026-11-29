using System;

namespace AZDownloader
{
	internal interface IDownloadJob
	{
		DownloadItem Item { get; }

		event Action<IDownloadJob> Finished;

		void Start();

		void Stop();

		bool Join(int milliseconds);
	}
}
