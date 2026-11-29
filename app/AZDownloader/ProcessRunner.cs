using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace AZDownloader
{
	internal static class ProcessRunner
	{
		public static string Capture(string exe, string args, int timeoutMs)
		{
			string stderr;
			int exitCode;
			string result = Capture(exe, args, timeoutMs, out stderr, out exitCode);
			if (exitCode != 0)
			{
				throw new IOException(LastErrorLine(stderr) ?? (Path.GetFileName(exe) + " failed (exit code " + exitCode + ")."));
			}
			return result;
		}

		public static string Capture(string exe, string args, int timeoutMs, out string stderr, out int exitCode)
		{
			Process p = Start(exe, args);
			try
			{
				StringBuilder err = new StringBuilder();
				p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
				{
					if (e.Data != null)
					{
						lock (err)
						{
							err.AppendLine(e.Data);
						}
					}
				};
				p.BeginErrorReadLine();
				Thread thread = null;
				string output = null;
				Thread thread2 = new Thread((ThreadStart)delegate
				{
					output = p.StandardOutput.ReadToEnd();
				});
				thread2.IsBackground = true;
				thread = thread2;
				thread.Start();
				if (!p.WaitForExit(timeoutMs))
				{
					KillTree(p);
					throw new TimeoutException(Path.GetFileName(exe) + " did not respond in time.");
				}
				thread.Join();
				p.WaitForExit();
				lock (err)
				{
					stderr = err.ToString();
				}
				exitCode = p.ExitCode;
				return output ?? "";
			}
			finally
			{
				if (p != null)
				{
					((IDisposable)p).Dispose();
				}
			}
		}

		public static Process Start(string exe, string args)
		{
			ProcessStartInfo processStartInfo = new ProcessStartInfo(exe, args);
			processStartInfo.UseShellExecute = false;
			processStartInfo.CreateNoWindow = true;
			processStartInfo.RedirectStandardOutput = true;
			processStartInfo.RedirectStandardError = true;
			processStartInfo.StandardOutputEncoding = Encoding.UTF8;
			processStartInfo.StandardErrorEncoding = Encoding.UTF8;
			processStartInfo.WorkingDirectory = Tools.Dir;
			ProcessStartInfo processStartInfo2 = processStartInfo;
			processStartInfo2.EnvironmentVariables["PYTHONUTF8"] = "1";
			processStartInfo2.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
			return Process.Start(processStartInfo2);
		}

		public static void KillTree(Process p)
		{
			try
			{
				if (!p.HasExited)
				{
					ProcessStartInfo processStartInfo = new ProcessStartInfo("taskkill", "/PID " + p.Id + " /T /F");
					processStartInfo.UseShellExecute = false;
					processStartInfo.CreateNoWindow = true;
					using (Process process = Process.Start(processStartInfo))
					{
						process.WaitForExit(5000);
					}
					if (!p.HasExited)
					{
						p.Kill();
					}
				}
			}
			catch (Exception)
			{
			}
		}

		public static string LastErrorLine(string text)
		{
			if (string.IsNullOrEmpty(text))
			{
				return null;
			}
			string[] source = (from l in text.Split('\n')
				select l.Trim() into l
				where l.Length > 0
				select l).ToArray();
			string text2 = source.LastOrDefault((string l) => l.StartsWith("ERROR:"));
			if (text2 != null)
			{
				return text2.Substring(6).Trim();
			}
			return source.LastOrDefault();
		}

		public static string Quote(string arg)
		{
			if (arg.Length > 0 && arg.IndexOfAny(new char[8] { ' ', '\t', '"', '&', '|', '<', '>', '^' }) < 0)
			{
				return arg;
			}
			StringBuilder stringBuilder = new StringBuilder("\"");
			int num = 0;
			foreach (char c in arg)
			{
				switch (c)
				{
				case '\\':
					num++;
					continue;
				case '"':
					stringBuilder.Append('\\', num * 2 + 1);
					break;
				default:
					stringBuilder.Append('\\', num);
					break;
				}
				num = 0;
				stringBuilder.Append(c);
			}
			stringBuilder.Append('\\', num * 2);
			stringBuilder.Append('"');
			return stringBuilder.ToString();
		}

		public static string Join(IEnumerable<string> args)
		{
			return string.Join(" ", args.Select(Quote));
		}
	}
}
