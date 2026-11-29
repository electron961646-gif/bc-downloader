using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AZDownloader.Setup
{
	internal class Banner : Panel
	{
		public Banner()
		{
			DoubleBuffered = true;
			Dock = DockStyle.Left;
			base.Width = S(170);
		}

		protected override void OnPaint(PaintEventArgs e)
		{
			using (LinearGradientBrush brush = new LinearGradientBrush(base.ClientRectangle, Color.FromArgb(56, 139, 253), Color.FromArgb(9, 70, 160), 90f))
			{
				e.Graphics.FillRectangle(brush, base.ClientRectangle);
			}
			e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
			int num = S(64);
			using (Icon icon = new Icon(SetupProgram.AppIcon, num, num))
			{
				e.Graphics.DrawIcon(icon, new Rectangle((base.Width - num) / 2, S(40), num, num));
			}
			using (Font font = new Font("Segoe UI Semibold", 13f))
			{
				TextRenderer.DrawText(e.Graphics, "A-Z Downloader", font, new Rectangle(0, S(115), base.Width, S(30)), Color.White, TextFormatFlags.HorizontalCenter);
			}
			using (Font font2 = new Font("Segoe UI", 9f))
			{
				TextRenderer.DrawText(e.Graphics, "Version 1.3.5", font2, new Rectangle(0, S(145), base.Width, S(20)), Color.FromArgb(220, 235, 255), TextFormatFlags.HorizontalCenter);
			}
		}

		public static int S(int px)
		{
			using (Graphics graphics = Graphics.FromHwnd(IntPtr.Zero))
			{
				return (int)Math.Round((float)px * graphics.DpiX / 96f);
			}
		}
	}
}
