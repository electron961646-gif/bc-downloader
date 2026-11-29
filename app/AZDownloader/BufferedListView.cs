using System.Windows.Forms;

namespace AZDownloader
{
	internal class BufferedListView : ListView
	{
		public BufferedListView()
		{
			DoubleBuffered = true;
		}
	}
}
