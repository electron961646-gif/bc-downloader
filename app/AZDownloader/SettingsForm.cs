using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows.Forms;

namespace AZDownloader
{
	internal class SettingsForm : Form
	{
		private readonly Settings result;

		private readonly TextBox folderBox;

		private readonly TextBox userAgentBox;

		private readonly CheckBox categoryFolders;

		private readonly CheckBox clipboard;

		private readonly CheckBox tray;

		private readonly CheckBox notify;

		private readonly CheckBox startup;

		private readonly CheckBox progressWindow;

		private readonly CheckBox completeWindow;

		private readonly CheckBox browserDialog;

		private readonly CheckBox startEnabled;

		private readonly CheckBox stopEnabled;

		private readonly NumericUpDown maxConcurrent;

		private readonly NumericUpDown connections;

		private readonly NumericUpDown speedLimit;

		private readonly NumericUpDown port;

		private readonly DateTimePicker startTime;

		private readonly DateTimePicker stopTime;

		private readonly ComboBox signInBrowser;

		private static readonly string[] SignInChoices = new string[8] { "Don't use", "Firefox", "Chrome", "Edge", "Brave", "Opera", "Vivaldi", "Chromium" };

		private static readonly string[] SignInValues = new string[8] { "", "firefox", "chrome", "edge", "brave", "opera", "vivaldi", "chromium" };

		private CheckBox lightTheme;

		private CheckBox turboEngine;

		private CheckBox autoUpdate;

		private CheckBox autoUpdateApp;

		private TextBox updateRepoBox;

		private TextBox cookiesFileBox;

		public Settings Result => result;

		public SettingsForm(Settings current, int initialTab)
		{
			result = current.Clone();
			Ui.StandardDialog(this, "Options");
			base.ClientSize = new Size(Ui.S(620), Ui.S(500));
			TabControl tabControl = new TabControl
			{
				Dock = DockStyle.Fill,
				Padding = new Point(Ui.S(12), Ui.S(4))
			};
			TableLayoutPanel tableLayoutPanel = Page(tabControl, "General");
			folderBox = new TextBox
			{
				Text = result.BaseFolder,
				Dock = DockStyle.Fill
			};
			EventHandler click = delegate
			{
				BrowseFolder();
			};
			Button button = Ui.Button("Browse...", click);
			button.MinimumSize = new Size(Ui.S(80), Ui.S(25));
			tableLayoutPanel.Controls.Add(Ui.Label("Download folder:"), 0, 0);
			tableLayoutPanel.Controls.Add(folderBox, 1, 0);
			tableLayoutPanel.Controls.Add(button, 2, 0);
			categoryFolders = Check(tableLayoutPanel, 1, "Sort downloads into category folders (Video, Music, Programs...)", result.UseCategoryFolders);
			clipboard = Check(tableLayoutPanel, 2, "Offer to download links copied to the clipboard", result.MonitorClipboard);
			tray = Check(tableLayoutPanel, 3, "Keep running in the notification area when the window is closed", result.MinimizeToTray);
			notify = Check(tableLayoutPanel, 4, "Show a notification when a download completes", result.NotifyOnComplete);
			startup = Check(tableLayoutPanel, 5, "Start with Windows (in the notification area)", Program.IsStartWithWindows());
			progressWindow = Check(tableLayoutPanel, 6, "Show a progress window when a download starts", result.ShowProgressWindow);
			completeWindow = Check(tableLayoutPanel, 7, "Show the \"Download complete\" window when a download finishes (untick: nothing stays on screen)", result.ShowCompleteDialog);
			lightTheme = Check(tableLayoutPanel, 8, "Light theme (classic look; takes effect after restarting the app)", result.LightTheme);
			TableLayoutPanel tableLayoutPanel2 = Page(tabControl, "Connection");
			maxConcurrent = Number(tableLayoutPanel2, 0, "Simultaneous downloads:", 1, 10, result.MaxConcurrent, "");
			connections = Number(tableLayoutPanel2, 1, "Connections per download:", 1, 32, result.Connections, "more connections usually means faster");
			speedLimit = Number(tableLayoutPanel2, 2, "Speed limit (KB/s):", 0, 10000000, result.SpeedLimitKB, "0 = unlimited");
			userAgentBox = new TextBox
			{
				Text = result.UserAgent,
				Dock = DockStyle.Fill
			};
			tableLayoutPanel2.Controls.Add(Ui.Label("User agent:"), 0, 3);
			tableLayoutPanel2.Controls.Add(userAgentBox, 1, 3);
			tableLayoutPanel2.SetColumnSpan(userAgentBox, 2);
			autoUpdate = Check(tableLayoutPanel2, 4, "Auto-update the video engine (yt-dlp) - recommended, YouTube changes often", result.AutoUpdateVideoEngine);
			autoUpdateApp = Check(tableLayoutPanel2, 6, "Update A-Z Downloader itself automatically (checked weekly, and when videos keep failing)", result.AutoUpdateApp);
			updateRepoBox = new TextBox
			{
				Text = (result.UpdateRepo ?? ""),
				Dock = DockStyle.Fill
			};
			Ui.SetCueBanner(updateRepoBox, "GitHub owner/repo that publishes A-Z Downloader releases");
			tableLayoutPanel2.Controls.Add(Ui.Label("Update source:"), 0, 7);
			tableLayoutPanel2.Controls.Add(updateRepoBox, 1, 7);
			tableLayoutPanel2.SetColumnSpan(updateRepoBox, 2);
			turboEngine = Check(tableLayoutPanel2, 5, "Turbo video engine: many connections (faster, less reliable; not for YouTube/Drive)", result.TurboVideoEngine);
			TableLayoutPanel tableLayoutPanel3 = Page(tabControl, "Scheduler");
			startEnabled = new CheckBox
			{
				Text = "Start all waiting and paused downloads at",
				AutoSize = true,
				Checked = result.ScheduleStartEnabled,
				Anchor = AnchorStyles.Left
			};
			startTime = TimePicker(result.ScheduleStartTime);
			stopEnabled = new CheckBox
			{
				Text = "Pause all downloads at",
				AutoSize = true,
				Checked = result.ScheduleStopEnabled,
				Anchor = AnchorStyles.Left
			};
			stopTime = TimePicker(result.ScheduleStopTime);
			tableLayoutPanel3.Controls.Add(startEnabled, 0, 0);
			tableLayoutPanel3.Controls.Add(startTime, 1, 0);
			tableLayoutPanel3.Controls.Add(stopEnabled, 0, 1);
			tableLayoutPanel3.Controls.Add(stopTime, 1, 1);
			Label control = Note("Use \"Download Later\" in the Add Download window to line up files for the scheduler. The app must be running (it can sit in the notification area). Tools > \"Shut down the computer when downloads finish\" turns the PC off afterwards.");
			tableLayoutPanel3.Controls.Add(control, 0, 2);
			tableLayoutPanel3.SetColumnSpan(control, 3);
			TableLayoutPanel tableLayoutPanel4 = Page(tabControl, "Browser");
			browserDialog = Check(tableLayoutPanel4, 0, "Show the Add Download window for downloads sent by the browser", result.ShowDialogForBrowser);
			port = Number(tableLayoutPanel4, 1, "Local port:", 1024, 65535, result.BridgePort, "must match the extension's setting");
			signInBrowser = new ComboBox
			{
				DropDownStyle = ComboBoxStyle.DropDownList,
				Width = Ui.S(160),
				Anchor = AnchorStyles.Left
			};
			signInBrowser.Items.AddRange(SignInChoices);
			signInBrowser.SelectedIndex = Math.Max(0, Array.IndexOf(SignInValues, result.CookiesFromBrowser ?? ""));
			tableLayoutPanel4.Controls.Add(Ui.Label("Sign-ins for pasted links:"), 0, 2);
			tableLayoutPanel4.Controls.Add(signInBrowser, 1, 2);
			cookiesFileBox = new TextBox
			{
				Text = (result.CookiesFile ?? ""),
				Dock = DockStyle.Fill
			};
			Ui.SetCueBanner(cookiesFileBox, "optional: cookies.txt exported from your browser");
			Button button4 = Ui.Button("Browse...", delegate
			{
				using (OpenFileDialog openFileDialog = new OpenFileDialog
				{
					Filter = "Cookies file (*.txt)|*.txt|All files|*.*",
					Title = "Choose a cookies.txt (Netscape format)"
				})
				{
					if (openFileDialog.ShowDialog(this) == DialogResult.OK)
					{
						cookiesFileBox.Text = openFileDialog.FileName;
					}
				}
			});
			button4.MinimumSize = new Size(Ui.S(80), Ui.S(25));
			tableLayoutPanel4.Controls.Add(Ui.Label("Cookies file:"), 0, 3);
			tableLayoutPanel4.Controls.Add(cookiesFileBox, 1, 3);
			tableLayoutPanel4.Controls.Add(button4, 2, 3);
			Label control2 = Note("Signed-in / restricted videos (private YouTube, Google Drive files shared with you, Facebook...): the easiest way is the browser extension's \"Download this video\" button, which sends your browser's sign-in for that site only. For links pasted here, pick a cookies.txt file (export it with a \"Get cookies.txt LOCALLY\" extension) or a browser to read sign-ins from. Chrome/Edge often lock their cookies while open; if reading fails the app simply continues without them.\n\nInstall the extension: chrome://extensions or edge://extensions > Developer mode > Load unpacked > pick extension\\chrome next to AZDownloader.exe. The app only listens on 127.0.0.1 and rejects requests from web pages.");
			tableLayoutPanel4.Controls.Add(control2, 0, 4);
			tableLayoutPanel4.SetColumnSpan(control2, 3);
			Button value = Ui.Button("Open extension folder", delegate
			{
				string text = Path.Combine(Application.StartupPath, "extension");
				if (Directory.Exists(text))
				{
					Process.Start("explorer.exe", "\"" + text + "\"");
				}
			});
			Button value2 = Ui.Button("Disconnect browsers", delegate(object s, EventArgs e)
			{
				result.BridgeToken = null;
				result.Normalize();
				((Button)s).Enabled = false;
			});
			FlowLayoutPanel flowLayoutPanel = new FlowLayoutPanel
			{
				AutoSize = true,
				WrapContents = false,
				Margin = Padding.Empty,
				Anchor = AnchorStyles.Left
			};
			flowLayoutPanel.Controls.Add(value);
			flowLayoutPanel.Controls.Add(value2);
			tableLayoutPanel4.Controls.Add(flowLayoutPanel, 0, 5);
			tableLayoutPanel4.SetColumnSpan(flowLayoutPanel, 3);
			Button button2 = Ui.Button("OK", delegate
			{
				Accept();
			});
			Button button3 = Ui.Button("Cancel", null);
			button3.DialogResult = DialogResult.Cancel;
			base.AcceptButton = button2;
			base.CancelButton = button3;
			FlowLayoutPanel flowLayoutPanel2 = Ui.ButtonRow(button2, button3);
			flowLayoutPanel2.Dock = DockStyle.Bottom;
			base.Controls.Add(tabControl);
			base.Controls.Add(flowLayoutPanel2);
			tabControl.SelectedIndex = Math.Max(0, Math.Min(initialTab, tabControl.TabCount - 1));
			Theme.Apply(this);
		}

		private static TableLayoutPanel Page(TabControl tabs, string title)
		{
			TabPage tabPage = new TabPage(title);
			tabPage.UseVisualStyleBackColor = true;
			tabPage.Padding = new Padding(Ui.S(12));
			TabPage tabPage2 = tabPage;
			TableLayoutPanel tableLayoutPanel = Ui.Grid(3);
			tableLayoutPanel.Dock = DockStyle.Top;
			tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
			tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
			tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
			tabPage2.Controls.Add(tableLayoutPanel);
			tabs.TabPages.Add(tabPage2);
			return tableLayoutPanel;
		}

		private static CheckBox Check(TableLayoutPanel grid, int row, string text, bool value)
		{
			CheckBox checkBox = new CheckBox();
			checkBox.Text = text;
			checkBox.AutoSize = true;
			checkBox.Checked = value;
			checkBox.Margin = new Padding(0, Ui.S(6), 0, Ui.S(2));
			CheckBox control = checkBox;
			grid.Controls.Add(control, 0, row);
			grid.SetColumnSpan(control, 3);
			return control;
		}

		private static NumericUpDown Number(TableLayoutPanel grid, int row, string label, int min, int max, int value, string hint)
		{
			NumericUpDown numericUpDown = new NumericUpDown();
			numericUpDown.Minimum = min;
			numericUpDown.Maximum = max;
			numericUpDown.Value = Math.Max(min, Math.Min(max, value));
			numericUpDown.Width = Ui.S(100);
			numericUpDown.Anchor = AnchorStyles.Left;
			numericUpDown.ThousandsSeparator = max > 9999;
			NumericUpDown value2 = numericUpDown;
			grid.Controls.Add(Ui.Label(label), 0, row);
			FlowLayoutPanel flowLayoutPanel = new FlowLayoutPanel();
			flowLayoutPanel.AutoSize = true;
			flowLayoutPanel.WrapContents = false;
			flowLayoutPanel.Margin = Padding.Empty;
			flowLayoutPanel.Anchor = AnchorStyles.Left;
			FlowLayoutPanel flowLayoutPanel2 = flowLayoutPanel;
			flowLayoutPanel2.Controls.Add(value2);
			if (hint.Length > 0)
			{
				Label label2 = Ui.Label(hint);
				label2.ForeColor = Theme.Muted;
				label2.Margin = new Padding(Ui.S(8), Ui.S(6), 0, 0);
				flowLayoutPanel2.Controls.Add(label2);
			}
			grid.Controls.Add(flowLayoutPanel2, 1, row);
			grid.SetColumnSpan(flowLayoutPanel2, 2);
			return value2;
		}

		private static DateTimePicker TimePicker(string value)
		{
			DateTimePicker dateTimePicker = new DateTimePicker();
			dateTimePicker.Format = DateTimePickerFormat.Custom;
			dateTimePicker.CustomFormat = "HH:mm";
			dateTimePicker.ShowUpDown = true;
			dateTimePicker.Width = Ui.S(80);
			dateTimePicker.Anchor = AnchorStyles.Left;
			DateTimePicker dateTimePicker2 = dateTimePicker;
			if (DateTime.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateTime))
			{
				dateTimePicker2.Value = DateTime.Today.Add(dateTime.TimeOfDay);
			}
			return dateTimePicker2;
		}

		private static Label Note(string text)
		{
			Label label = new Label();
			label.Text = text;
			label.AutoSize = true;
			label.MaximumSize = new Size(Ui.S(570), 0);
			label.ForeColor = Theme.Muted;
			label.Margin = new Padding(0, Ui.S(12), 0, Ui.S(8));
			return label;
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
					folderBox.Text = folderBrowserDialog2.SelectedPath;
				}
			}
		}

		private void Accept()
		{
			string text = folderBox.Text.Trim();
			try
			{
				Directory.CreateDirectory(text);
			}
			catch (Exception ex)
			{
				MessageBox.Show(this, "The download folder can't be used:\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
				return;
			}
			result.BaseFolder = text;
			result.UseCategoryFolders = categoryFolders.Checked;
			result.MonitorClipboard = clipboard.Checked;
			result.MinimizeToTray = tray.Checked;
			result.NotifyOnComplete = notify.Checked;
			result.StartWithWindows = startup.Checked;
			result.ShowProgressWindow = progressWindow.Checked;
			result.ShowCompleteDialog = completeWindow.Checked;
			result.MaxConcurrent = (int)maxConcurrent.Value;
			result.Connections = (int)connections.Value;
			result.SpeedLimitKB = (int)speedLimit.Value;
			result.UserAgent = userAgentBox.Text.Trim();
			result.ScheduleStartEnabled = startEnabled.Checked;
			result.ScheduleStartTime = startTime.Value.ToString("HH:mm");
			result.ScheduleStopEnabled = stopEnabled.Checked;
			result.ScheduleStopTime = stopTime.Value.ToString("HH:mm");
			result.ShowDialogForBrowser = browserDialog.Checked;
			result.BridgePort = (int)port.Value;
			result.CookiesFromBrowser = SignInValues[Math.Max(0, signInBrowser.SelectedIndex)];
			result.CookiesFile = cookiesFileBox.Text.Trim().Trim('"');
			result.LightTheme = lightTheme.Checked;
			result.TurboVideoEngine = turboEngine.Checked;
			result.AutoUpdateVideoEngine = autoUpdate.Checked;
			result.AutoUpdateApp = autoUpdateApp.Checked;
			result.UpdateRepo = updateRepoBox.Text.Trim();
			if (result.CookiesFile.Length > 0 && !File.Exists(result.CookiesFile))
			{
				MessageBox.Show(this, "The cookies file was not found:\n" + result.CookiesFile, Text, MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
				return;
			}
			result.Normalize();
			base.DialogResult = DialogResult.OK;
		}
	}
}
