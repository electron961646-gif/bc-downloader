using System.Windows.Forms;

namespace AZDownloader
{
	internal class BufferedPanel : Panel
	{
		public BufferedPanel()
		{
			DoubleBuffered = true;
			base.ResizeRedraw = true;
		}
	}
}
