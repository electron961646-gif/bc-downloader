using System;
using System.IO;
using System.Runtime.InteropServices;

namespace AZDownloader
{
	internal static class NativeMethods
	{
		[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
		public struct SHFILEINFO
		{
			public IntPtr hIcon;

			public int iIcon;

			public uint dwAttributes;

			[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
			public string szDisplayName;

			[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
			public string szTypeName;
		}

		public const int WM_CLIPBOARDUPDATE = 797;

		public const int EM_SETCUEBANNER = 5377;

		public const uint SHGFI_ICON = 256u;

		public const uint SHGFI_SMALLICON = 1u;

		public const uint SHGFI_USEFILEATTRIBUTES = 16u;

		public const uint FILE_ATTRIBUTE_NORMAL = 128u;

		private static readonly Guid DownloadsFolderId = new Guid("374DE290-123F-4565-9164-39C4925E467B");

		[DllImport("user32.dll")]
		public static extern bool SetProcessDPIAware();

		[DllImport("user32.dll", SetLastError = true)]
		public static extern bool AddClipboardFormatListener(IntPtr hwnd);

		[DllImport("user32.dll", SetLastError = true)]
		public static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

		[DllImport("user32.dll", CharSet = CharSet.Unicode)]
		public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

		[DllImport("user32.dll")]
		public static extern bool DestroyIcon(IntPtr hIcon);

		[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
		public static extern IntPtr SHGetFileInfo(string pszPath, uint dwFileAttributes, ref SHFILEINFO psfi, uint cbFileInfo, uint uFlags);

		[DllImport("user32.dll")]
		private static extern bool SetForegroundWindow(IntPtr hWnd);

		[DllImport("user32.dll")]
		private static extern IntPtr GetForegroundWindow();

		[DllImport("user32.dll")]
		private static extern uint GetWindowThreadProcessId(IntPtr hWnd, IntPtr processId);

		[DllImport("kernel32.dll")]
		private static extern uint GetCurrentThreadId();

		[DllImport("user32.dll")]
		private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

		[DllImport("user32.dll")]
		private static extern bool BringWindowToTop(IntPtr hWnd);

		public static void ForceForeground(IntPtr hwnd)
		{
			IntPtr foregroundWindow = GetForegroundWindow();
			if (foregroundWindow == hwnd)
			{
				return;
			}
			uint num = ((!(foregroundWindow == IntPtr.Zero)) ? GetWindowThreadProcessId(foregroundWindow, IntPtr.Zero) : 0u);
			uint currentThreadId = GetCurrentThreadId();
			bool flag = num != 0 && num != currentThreadId && AttachThreadInput(currentThreadId, num, fAttach: true);
			try
			{
				BringWindowToTop(hwnd);
				SetForegroundWindow(hwnd);
			}
			finally
			{
				if (flag)
				{
					AttachThreadInput(currentThreadId, num, fAttach: false);
				}
			}
		}

		[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
		private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid rfid, uint dwFlags, IntPtr hToken, out IntPtr ppszPath);

		public static string GetDownloadsFolder()
		{
			try
			{
				if (SHGetKnownFolderPath(DownloadsFolderId, 0u, IntPtr.Zero, out var ppszPath) == 0)
				{
					string result = Marshal.PtrToStringUni(ppszPath);
					Marshal.FreeCoTaskMem(ppszPath);
					return result;
				}
			}
			catch (Exception)
			{
			}
			return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
		}
	}
}
