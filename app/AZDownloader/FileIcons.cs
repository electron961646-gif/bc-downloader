using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AZDownloader
{
	internal class FileIcons
	{
		public readonly ImageList List = new ImageList
		{
			ColorDepth = ColorDepth.Depth32Bit
		};

		public FileIcons()
		{
			// Taller than the icon so list rows get comfortable spacing; the icon is drawn centered.
			List.ImageSize = new Size(Ui.S(18), Ui.S(28));
		}

		private Bitmap Centered(Bitmap icon)
		{
			Bitmap bitmap = new Bitmap(List.ImageSize.Width, List.ImageSize.Height);
			using (Graphics graphics = Graphics.FromImage(bitmap))
			{
				graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
				int num = Ui.S(16);
				graphics.DrawImage(icon, (bitmap.Width - num) / 2, (bitmap.Height - num) / 2, num, num);
			}
			icon.Dispose();
			return bitmap;
		}

		public string KeyFor(string fileName)
		{
			string text = "";
			try
			{
				text = Path.GetExtension(fileName ?? "").ToLowerInvariant();
			}
			catch (ArgumentException)
			{
			}
			string text2 = ((text.Length == 0) ? "(none)" : text);
			if (List.Images.ContainsKey(text2))
			{
				return text2;
			}
			NativeMethods.SHFILEINFO psfi = default(NativeMethods.SHFILEINFO);
			IntPtr intPtr = IntPtr.Zero;
			try
			{
				intPtr = NativeMethods.SHGetFileInfo("file" + text, 128u, ref psfi, (uint)Marshal.SizeOf(psfi), 273u);
			}
			catch (Exception)
			{
				intPtr = IntPtr.Zero;
				psfi = default(NativeMethods.SHFILEINFO);
			}
			if (intPtr != IntPtr.Zero && psfi.hIcon != IntPtr.Zero)
			{
				using (Icon icon = Icon.FromHandle(psfi.hIcon))
				{
					List.Images.Add(text2, Centered(icon.ToBitmap()));
				}
				NativeMethods.DestroyIcon(psfi.hIcon);
			}
			else
			{
				List.Images.Add(text2, Centered(SystemIcons.Application.ToBitmap()));
			}
			return text2;
		}
	}
}
