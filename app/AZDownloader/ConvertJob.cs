using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace AZDownloader
{
	internal class ConvertJob
	{
		public string Input;

		public string Output;

		public MediaFileInfo Info;

		public double Progress;

		public string Status = "Waiting";

		public string Error;

		public bool Done;

		private volatile Process process;

		private volatile bool stopped;

		public void Run(OutputFormat format, ConvertQuality quality, int resolution, bool copy, string outputDir)
		{
			try
			{
				Status = "Starting...";
				if (Info == null)
				{
					Info = Converter.Probe(Input);
				}
				string text = (string.IsNullOrEmpty(outputDir) ? Path.GetDirectoryName(Input) : outputDir);
				Directory.CreateDirectory(text);
				Output = Util.UniquePath(Path.Combine(text, Path.GetFileNameWithoutExtension(Input) + "." + format.Ext));
				List<string> args = Converter.BuildArgs(Input, Info, Output, format, quality, resolution, copy);
				Status = "Converting";
				using (Process process = ProcessRunner.Start(Tools.PathOf(Tools.FFmpeg), ProcessRunner.Join(args)))
				{
					this.process = process;
					StringBuilder err = new StringBuilder();
					process.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
					{
						if (e.Data != null)
						{
							lock (err)
							{
								err.AppendLine(e.Data);
							}
						}
					};
					process.BeginErrorReadLine();
					string text2;
					while ((text2 = process.StandardOutput.ReadLine()) != null)
					{
						if (text2.StartsWith("out_time_us=") || text2.StartsWith("out_time_ms="))
						{
							if (Info.Duration > 0.0 && double.TryParse(text2.Substring(12), NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
							{
								Progress = Math.Max(0.0, Math.Min(0.999, result / 1000000.0 / Info.Duration));
							}
						}
						else if (text2 == "progress=end")
						{
							Progress = 1.0;
						}
					}
					process.WaitForExit();
					this.process = null;
					string text3;
					lock (err)
					{
						text3 = err.ToString();
					}
					if (stopped)
					{
						Util.TryDelete(Output);
						Status = "Stopped";
						return;
					}
					if (process.ExitCode != 0)
					{
						Util.TryDelete(Output);
						throw new IOException(ProcessRunner.LastErrorLine(text3) ?? ("FFmpeg failed (exit code " + process.ExitCode + ")."));
					}
				}
				Progress = 1.0;
				Done = true;
				Status = "Done";
			}
			catch (Exception ex)
			{
				Error = ex.Message;
				Status = "Error: " + ex.Message;
			}
		}

		public void Stop()
		{
			stopped = true;
			Process process = this.process;
			if (process != null)
			{
				ProcessRunner.KillTree(process);
			}
		}
	}
}
