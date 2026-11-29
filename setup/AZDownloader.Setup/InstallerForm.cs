using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace AZDownloader.Setup
{
	internal class InstallerForm : Form
	{
		private enum Stage
		{
			Options,
			Installing,
			Done
		}

		private readonly Panel optionsPage;

		private readonly Panel progressPage;

		private readonly Panel donePage;

		private readonly TextBox folderBox;

		private readonly CheckBox desktopBox;

		private readonly CheckBox startupBox;

		private readonly CheckBox launchBox;

		private readonly ProgressBar progress;

		private readonly Label progressLabel;

		private readonly Button nextButton;

		private readonly Button cancelButton;

		private Stage stage;

		public InstallerForm(string dir)
		{
			Text = "A-Z Downloader Setup";
			Font = new Font("Segoe UI", 9f);
			base.Icon = SetupProgram.AppIcon;
			base.FormBorderStyle = FormBorderStyle.FixedDialog;
			base.MaximizeBox = false;
			base.StartPosition = FormStartPosition.CenterScreen;
			base.AutoScaleMode = AutoScaleMode.None;
			base.ClientSize = new Size(S(640), S(400));
			Panel panel = new Panel
			{
				Dock = DockStyle.Fill,
				Padding = new Padding(S(24), S(20), S(24), 0)
			};
			FlowLayoutPanel flowLayoutPanel = new FlowLayoutPanel
			{
				Dock = DockStyle.Bottom,
				FlowDirection = FlowDirection.RightToLeft,
				Height = S(52),
				Padding = new Padding(S(12)),
				BackColor = SystemColors.Control
			};
			cancelButton = MakeButton("Cancel");
			Button button = cancelButton;
			EventHandler value = delegate
			{
				Close();
			};
			button.Click += value;
			nextButton = MakeButton("Install");
			nextButton.Click += delegate
			{
				Next();
			};
			flowLayoutPanel.Controls.Add(cancelButton);
			flowLayoutPanel.Controls.Add(nextButton);
			base.AcceptButton = nextButton;
			optionsPage = Page(panel, "Install A-Z Downloader", "A fast download manager with video downloads, FTP, a scheduler and an audio/video converter.\n\nIt is installed for your Windows account only, so no administrator rights are needed.");
			TableLayoutPanel tableLayoutPanel = new TableLayoutPanel
			{
				ColumnCount = 2,
				Dock = DockStyle.Top,
				AutoSize = true,
				Margin = new Padding(0, S(12), 0, 0)
			};
			tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
			tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
			Label control = new Label
			{
				Text = "Install folder:",
				AutoSize = true,
				Margin = new Padding(0, S(12), 0, S(4))
			};
			tableLayoutPanel.Controls.Add(control, 0, 0);
			tableLayoutPanel.SetColumnSpan(control, 2);
			folderBox = new TextBox
			{
				Text = (dir ?? Installer.DefaultDir),
				Dock = DockStyle.Fill,
				Margin = new Padding(0, S(2), S(6), 0)
			};
			Button button2 = MakeButton("Browse...");
			button2.Click += delegate
			{
				BrowseFolder();
			};
			tableLayoutPanel.Controls.Add(folderBox, 0, 1);
			tableLayoutPanel.Controls.Add(button2, 1, 1);
			desktopBox = Check("Create a desktop shortcut", value: true);
			startupBox = Check("Start with Windows (in the notification area)", value: false);
			launchBox = Check("Open A-Z Downloader when setup finishes", value: true);
			AddStack(optionsPage, tableLayoutPanel, desktopBox, startupBox, launchBox);
			progressPage = Page(panel, "Installing...", "Please wait while A-Z Downloader is installed.");
			progress = new ProgressBar
			{
				Dock = DockStyle.Top,
				Height = S(20),
				Margin = new Padding(0, S(16), 0, 0)
			};
			progressLabel = new Label
			{
				Dock = DockStyle.Top,
				AutoSize = true,
				ForeColor = SystemColors.GrayText,
				Margin = new Padding(0, S(8), 0, 0)
			};
			AddStack(progressPage, progress, progressLabel);
			donePage = Page(panel, "A-Z Downloader is installed", "You can find it in the Start menu and remove it from Settings > Apps like any other program.\n\nNext steps:\n  •  Browser integration: in the app, open Tools > Browser integration.\n  •  Video downloads and the converter are ready to use; their tools were installed with the app.");
			base.Controls.Add(panel);
			base.Controls.Add(new Banner());
			base.Controls.Add(flowLayoutPanel);
			ShowPage(optionsPage);
		}

		private static int S(int px)
		{
			return Banner.S(px);
		}

		private Button MakeButton(string text)
		{
			Button button = new Button();
			button.Text = text;
			button.AutoSize = true;
			button.MinimumSize = new Size(S(92), S(28));
			button.Margin = new Padding(S(6), 0, 0, 0);
			return button;
		}

		private static CheckBox Check(string text, bool value)
		{
			CheckBox checkBox = new CheckBox();
			checkBox.Text = text;
			checkBox.Checked = value;
			checkBox.AutoSize = true;
			checkBox.Dock = DockStyle.Top;
			checkBox.Margin = new Padding(0, S(10), 0, 0);
			checkBox.Padding = new Padding(0, S(8), 0, 0);
			return checkBox;
		}

		private static Panel Page(Panel host, string title, string text)
		{
			Panel panel = new Panel();
			panel.Dock = DockStyle.Fill;
			panel.Visible = false;
			Panel panel2 = panel;
			Label label = new Label();
			label.Text = title;
			label.Font = new Font("Segoe UI Semibold", 14f);
			label.AutoSize = true;
			label.Dock = DockStyle.Top;
			Label value = label;
			Label label2 = new Label();
			label2.Text = text;
			label2.AutoSize = true;
			label2.MaximumSize = new Size(S(420), 0);
			label2.Dock = DockStyle.Top;
			label2.Padding = new Padding(0, S(10), 0, 0);
			Label value2 = label2;
			panel2.Controls.Add(value2);
			panel2.Controls.Add(value);
			host.Controls.Add(panel2);
			return panel2;
		}

		private static void AddStack(Panel page, params Control[] controls)
		{
			foreach (Control control in controls)
			{
				page.Controls.Add(control);
				control.BringToFront();
			}
		}

		private void ShowPage(Panel page)
		{
			Panel[] array = new Panel[3] { optionsPage, progressPage, donePage };
			foreach (Panel panel in array)
			{
				panel.Visible = panel == page;
			}
		}

		private void BrowseFolder()
		{
			FolderBrowserDialog folderBrowserDialog = new FolderBrowserDialog();
			folderBrowserDialog.SelectedPath = folderBox.Text;
			folderBrowserDialog.ShowNewFolderButton = true;
			using (FolderBrowserDialog folderBrowserDialog2 = folderBrowserDialog)
			{
				if (folderBrowserDialog2.ShowDialog(this) == DialogResult.OK)
				{
					folderBox.Text = (folderBrowserDialog2.SelectedPath.EndsWith("A-Z Downloader") ? folderBrowserDialog2.SelectedPath : Path.Combine(folderBrowserDialog2.SelectedPath, "A-Z Downloader"));
				}
			}
		}

		private void Next()
		{
			if (stage == Stage.Done)
			{
				if (launchBox.Checked)
				{
					try
					{
						Process.Start(Path.Combine(folderBox.Text, "AZDownloader.exe"));
					}
					catch (Exception)
					{
					}
				}
				Close();
			}
			else
			{
				if (stage != Stage.Options)
				{
					return;
				}
				string dir = folderBox.Text.Trim();
				try
				{
					dir = Path.GetFullPath(dir);
				}
				catch (Exception)
				{
					MessageBox.Show(this, "Please choose a valid folder.", Text, MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
					return;
				}
				if (!SetupProgram.IsDirWritable(dir))
				{
					string perUserDir = Installer.PerUserDir;
					DialogResult dialogResult = MessageBox.Show(this, "The folder \"" + dir + "\" is not writable (it may require administrator rights).\n\nInstall to the recommended per-user location instead?\n" + perUserDir, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Exclamation);
					if (dialogResult != DialogResult.Yes)
					{
						return;
					}
					folderBox.Text = perUserDir;
					dir = perUserDir;
				}
				if (Process.GetProcessesByName("AZDownloader").Length > 0 && MessageBox.Show(this, "A-Z Downloader is running and will be closed. Its downloads are paused and resume later.", Text, MessageBoxButtons.OKCancel, MessageBoxIcon.Asterisk) != DialogResult.OK)
				{
					return;
				}
				stage = Stage.Installing;
				ShowPage(progressPage);
				nextButton.Enabled = false;
				cancelButton.Enabled = false;
				bool desktop = desktopBox.Checked;
				bool startup = startupBox.Checked;
				Thread thread = new Thread((ThreadStart)delegate
				{
					Exception error = null;
					try
					{
						Installer.Install(dir, desktop, startup, delegate(int p, string s)
						{
							BeginInvoke((Action)delegate
							{
								progress.Value = Math.Max(0, Math.Min(100, p));
								progressLabel.Text = s;
							});
						});
					}
					catch (Exception ex3)
					{
						error = ex3;
					}
					BeginInvoke((Action)delegate
					{
						Finished(error);
					});
				});
				thread.IsBackground = true;
				thread.Start();
			}
		}

		private void Finished(Exception error)
		{
			if (error != null)
			{
				MessageBox.Show(this, "Setup could not finish:\n\n" + error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
				stage = Stage.Options;
				ShowPage(optionsPage);
				nextButton.Enabled = true;
				cancelButton.Enabled = true;
			}
			else
			{
				stage = Stage.Done;
				ShowPage(donePage);
				launchBox.Parent = donePage;
				launchBox.BringToFront();
				nextButton.Text = "Finish";
				nextButton.Enabled = true;
				cancelButton.Visible = false;
			}
		}
	}
}
