using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace AZDownloader
{
	internal class ComponentsForm : Form
	{
		private readonly Settings settings;

		private readonly Dictionary<ToolInfo, Label> statusLabels = new Dictionary<ToolInfo, Label>();

		private readonly Dictionary<ToolInfo, Button> installButtons = new Dictionary<ToolInfo, Button>();

		private readonly ProgressBar progress;

		private readonly Label progressText;

		private readonly Button installAll;

		private readonly Button close;

		private readonly ToolInfo[] autoInstall;

		private volatile bool cancelled;

		private bool busy;

		public ComponentsForm(Settings settings, ToolInfo[] autoInstall)
		{
			this.settings = settings;
			this.autoInstall = autoInstall ?? new ToolInfo[0];
			Ui.StandardDialog(this, "Components");
			TableLayoutPanel tableLayoutPanel = Ui.Grid(3);
			tableLayoutPanel.Padding = new Padding(Ui.S(12), Ui.S(12), Ui.S(12), 0);
			tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Ui.S(330)));
			tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Ui.S(150)));
			tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
			Label control = new Label
			{
				Text = "Video downloads and the converter use these free, open-source programs. They are downloaded from their official GitHub releases into " + Tools.Dir + ".",
				AutoSize = true,
				MaximumSize = new Size(Ui.S(600), 0),
				Margin = new Padding(0, 0, 0, Ui.S(10))
			};
			tableLayoutPanel.Controls.Add(control, 0, 0);
			tableLayoutPanel.SetColumnSpan(control, 3);
			int num = 1;
			ToolInfo[] all = Tools.All;
			foreach (ToolInfo toolInfo in all)
			{
				Label control2 = new Label
				{
					Text = toolInfo.Name + "\n" + toolInfo.Purpose,
					AutoSize = true,
					MaximumSize = new Size(Ui.S(320), 0),
					Margin = new Padding(0, Ui.S(6), Ui.S(8), Ui.S(6))
				};
				Label label = new Label
				{
					AutoSize = true,
					Anchor = AnchorStyles.Left,
					ForeColor = Theme.Muted
				};
				ToolInfo t = toolInfo;
				Button value = Ui.Button("Install", delegate
				{
					InstallAsync(new ToolInfo[1] { t });
				});
				FlowLayoutPanel flowLayoutPanel = new FlowLayoutPanel
				{
					AutoSize = true,
					WrapContents = false,
					Anchor = AnchorStyles.Right
				};
				flowLayoutPanel.Controls.Add(value);
				Button value2 = Ui.Button("Remove", delegate
				{
					Tools.Remove(t);
					RefreshStatus();
				});
				flowLayoutPanel.Controls.Add(value2);
				statusLabels[toolInfo] = label;
				installButtons[toolInfo] = value;
				tableLayoutPanel.Controls.Add(control2, 0, num);
				tableLayoutPanel.Controls.Add(label, 1, num);
				tableLayoutPanel.Controls.Add(flowLayoutPanel, 2, num);
				num++;
			}
			progress = new ProgressBar
			{
				Width = Ui.S(600),
				Height = Ui.S(18),
				Visible = false,
				Margin = new Padding(0, Ui.S(10), 0, 0)
			};
			progressText = new Label
			{
				AutoSize = true,
				Margin = new Padding(0, Ui.S(4), 0, 0)
			};
			tableLayoutPanel.Controls.Add(progress, 0, num);
			tableLayoutPanel.SetColumnSpan(progress, 3);
			tableLayoutPanel.Controls.Add(progressText, 0, num + 1);
			tableLayoutPanel.SetColumnSpan(progressText, 3);
			installAll = Ui.Button("Install / Update All", delegate
			{
				InstallAsync(Tools.All);
			});
			close = Ui.Button("Close", delegate
			{
				Close();
			});
			base.CancelButton = close;
			Ui.Stack(this, tableLayoutPanel, Ui.ButtonRow(installAll, close));
			Theme.Apply(this);
		}

		protected override void OnShown(EventArgs e)
		{
			base.OnShown(e);
			RefreshStatus();
			ToolInfo[] array = autoInstall.Where((ToolInfo t) => !Tools.IsInstalled(t)).ToArray();
			if (array.Length > 0)
			{
				InstallAsync(array);
			}
		}

		protected override void OnFormClosing(FormClosingEventArgs e)
		{
			if (busy)
			{
				if (MessageBox.Show(this, "Stop the installation?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
				{
					e.Cancel = true;
					return;
				}
				cancelled = true;
			}
			base.OnFormClosing(e);
		}

		private void RefreshStatus()
		{
			ToolInfo[] all = Tools.All;
			foreach (ToolInfo toolInfo in all)
			{
				string version = Tools.GetVersion(toolInfo);
				statusLabels[toolInfo].Text = ((version == null) ? "Not installed" : ("Installed: " + version));
				statusLabels[toolInfo].ForeColor = ((version == null) ? Theme.Warn : Theme.Good);
				installButtons[toolInfo].Text = ((version == null) ? "Install" : "Update");
			}
		}

		private void InstallAsync(ToolInfo[] tools)
		{
			if (busy)
			{
				return;
			}
			busy = true;
			SetButtonsEnabled(enabled: false);
			progress.Visible = true;
			Thread thread = new Thread((ThreadStart)delegate
			{
				string error = null;
				ToolInfo[] array = tools;
				foreach (ToolInfo toolInfo in array)
				{
					if (cancelled)
					{
						break;
					}
					ToolInfo t = toolInfo;
					try
					{
						Tools.Install(t, settings, delegate(long done, long total)
						{
							Post(delegate
							{
								ShowProgress(t, done, total);
							});
						}, () => cancelled);
					}
					catch (OperationCanceledException)
					{
						break;
					}
					catch (Exception ex2)
					{
						error = t.Name + ": " + ex2.Message;
						break;
					}
				}
				Post(delegate
				{
					busy = false;
					SetButtonsEnabled(enabled: true);
					progress.Visible = false;
					progressText.Text = error ?? (cancelled ? "Cancelled." : "Done.");
					progressText.ForeColor = ((error == null) ? Theme.Text : Theme.Bad);
					RefreshStatus();
				});
			});
			thread.IsBackground = true;
			thread.Name = "Install components";
			Thread thread2 = thread;
			thread2.Start();
		}

		private void ShowProgress(ToolInfo tool, long done, long total)
		{
			progress.Value = (int)((total > 0) ? Math.Min(100L, done * 100 / total) : 0);
			progressText.ForeColor = Theme.Text;
			progressText.Text = "Downloading " + tool.Name + ": " + Util.FormatSize(done) + ((total > 0) ? (" of " + Util.FormatSize(total)) : "");
		}

		private void SetButtonsEnabled(bool enabled)
		{
			installAll.Enabled = enabled;
			foreach (Button value in installButtons.Values)
			{
				value.Enabled = enabled;
			}
		}

		private void Post(Action action)
		{
			if (base.IsDisposed || !base.IsHandleCreated)
			{
				return;
			}
			try
			{
				BeginInvoke(action);
			}
			catch (InvalidOperationException)
			{
			}
		}

		public static bool Ensure(IWin32Window owner, Settings settings, string purpose, params ToolInfo[] tools)
		{
			ToolInfo[] array = tools.Where((ToolInfo t) => !Tools.IsInstalled(t)).ToArray();
			if (array.Length == 0)
			{
				return true;
			}
			string text = string.Join(", ", array.Select((ToolInfo t) => t.Name));
			if (MessageBox.Show(owner, purpose + " needs " + text + " (free, open-source; about " + (array.Contains(Tools.FFmpeg) ? "200" : "60") + " MB download).\n\nDownload and install now?", "A-Z Downloader", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
			{
				return false;
			}
			using (ComponentsForm componentsForm = new ComponentsForm(settings, array))
			{
				componentsForm.ShowDialog(owner);
			}
			return tools.All(Tools.IsInstalled);
		}
	}
}
