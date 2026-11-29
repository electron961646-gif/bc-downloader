using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace AZDownloader
{
	internal class CompleteForm : Form
	{
		private readonly DownloadItem item;

		private readonly Settings settings;

		private readonly CheckBox dontShow;

		public CompleteForm(DownloadItem item, Settings settings)
		{
			this.item = item;
			this.settings = settings;
			Ui.StandardDialog(this, "Download complete");
			base.StartPosition = FormStartPosition.CenterScreen;
			base.ShowInTaskbar = true;
			base.TopMost = true;
			string path = item.FullPath ?? "";
			long bytes = (File.Exists(path) ? new FileInfo(path).Length : Math.Max(0L, item.TotalSize));
			TableLayoutPanel tableLayoutPanel = Ui.Grid(2);
			tableLayoutPanel.Padding = new Padding(Ui.S(16), Ui.S(14), Ui.S(16), 0);
			tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
			tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Ui.S(520)));
			PictureBox pictureBox = new PictureBox
			{
				Size = new Size(Ui.S(40), Ui.S(40)),
				SizeMode = PictureBoxSizeMode.Zoom,
				Margin = new Padding(0, 0, Ui.S(12), Ui.S(10))
			};
			try
			{
				pictureBox.Image = Icon.ExtractAssociatedIcon(path).ToBitmap();
			}
			catch (Exception)
			{
				pictureBox.Image = Ui.AppIcon.ToBitmap();
			}
			Label control = new Label
			{
				Text = "Download complete\nDownloaded " + Util.FormatSize(bytes) + " (" + bytes.ToString("N0") + " Bytes)",
				AutoSize = true,
				Anchor = AnchorStyles.Left,
				Margin = new Padding(0, 0, 0, Ui.S(10))
			};
			tableLayoutPanel.Controls.Add(pictureBox, 0, 0);
			tableLayoutPanel.Controls.Add(control, 1, 0);
			tableLayoutPanel.Controls.Add(FieldLabel("Address"), 0, 1);
			tableLayoutPanel.SetColumnSpan(tableLayoutPanel.GetControlFromPosition(0, 1), 2);
			TextBox control2 = ReadOnlyBox(item.Url);
			tableLayoutPanel.Controls.Add(control2, 0, 2);
			tableLayoutPanel.SetColumnSpan(control2, 2);
			tableLayoutPanel.Controls.Add(FieldLabel("The file saved as"), 0, 3);
			tableLayoutPanel.SetColumnSpan(tableLayoutPanel.GetControlFromPosition(0, 3), 2);
			TextBox control3 = ReadOnlyBox(path);
			tableLayoutPanel.Controls.Add(control3, 0, 4);
			tableLayoutPanel.SetColumnSpan(control3, 2);
			Button button = Ui.Button("Open", delegate
			{
				Run(delegate
				{
					Util.OpenFile(path);
				});
			});
			Button button2 = Ui.Button("Open with...", delegate
			{
				Run(delegate
				{
					Process.Start("rundll32.exe", "shell32.dll,OpenAs_RunDLL " + path);
				});
			});
			Button button3 = Ui.Button("Open folder", delegate
			{
				Run(delegate
				{
					Util.ShowInFolder(path);
				});
			});
			Button button4 = Ui.Button("Close", delegate
			{
				Close();
			});
			Button[] array = new Button[4] { button, button2, button3, button4 };
			foreach (Button button5 in array)
			{
				button5.MinimumSize = new Size(Ui.S(110), Ui.S(30));
			}
			bool flag = File.Exists(path);
			button.Enabled = (button2.Enabled = flag);
			base.AcceptButton = button;
			base.CancelButton = button4;
			TableLayoutPanel tableLayoutPanel2 = new TableLayoutPanel
			{
				ColumnCount = 5,
				AutoSize = true,
				Dock = DockStyle.Fill,
				Margin = new Padding(0, Ui.S(14), 0, 0)
			};
			for (int num2 = 0; num2 < 5; num2++)
			{
				tableLayoutPanel2.ColumnStyles.Add(new ColumnStyle((num2 == 3) ? SizeType.Percent : SizeType.AutoSize, 100f));
			}
			tableLayoutPanel2.Controls.Add(button, 0, 0);
			tableLayoutPanel2.Controls.Add(button2, 1, 0);
			tableLayoutPanel2.Controls.Add(button3, 2, 0);
			tableLayoutPanel2.Controls.Add(button4, 4, 0);
			tableLayoutPanel.Controls.Add(tableLayoutPanel2, 0, 5);
			tableLayoutPanel.SetColumnSpan(tableLayoutPanel2, 2);
			dontShow = new CheckBox
			{
				Text = "Don't show this dialog again",
				AutoSize = true,
				Margin = new Padding(0, Ui.S(12), 0, Ui.S(14))
			};
			tableLayoutPanel.Controls.Add(dontShow, 0, 6);
			tableLayoutPanel.SetColumnSpan(dontShow, 2);
			base.Controls.Add(tableLayoutPanel);
			AutoSize = true;
			base.AutoSizeMode = AutoSizeMode.GrowAndShrink;
			Theme.Apply(this);
		}

		protected override void OnShown(EventArgs e)
		{
			base.OnShown(e);
			Activate();
			((Control)base.AcceptButton).Focus();
			base.TopMost = false;
		}

		protected override void OnFormClosed(FormClosedEventArgs e)
		{
			if (dontShow.Checked)
			{
				settings.ShowCompleteDialog = false;
				settings.Save();
			}
			base.OnFormClosed(e);
		}

		private void Run(Action action)
		{
			try
			{
				action();
				Close();
			}
			catch (Exception ex)
			{
				MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
			}
		}

		private static Label FieldLabel(string text)
		{
			Label label = new Label();
			label.Text = text;
			label.AutoSize = true;
			label.Margin = new Padding(0, Ui.S(6), 0, Ui.S(4));
			return label;
		}

		private static TextBox ReadOnlyBox(string text)
		{
			TextBox textBox = new TextBox();
			textBox.Text = text;
			textBox.ReadOnly = true;
			textBox.Dock = DockStyle.Fill;
			textBox.BackColor = Theme.Back;
			textBox.Margin = new Padding(0, 0, 0, Ui.S(4));
			return textBox;
		}
	}
}
