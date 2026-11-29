using System.Drawing;
using System.Windows.Forms;

namespace AZDownloader.Setup
{
	internal class UninstallForm : Form
	{
		private readonly CheckBox dataBox;

		public bool RemoveData => dataBox.Checked;

		public UninstallForm()
		{
			Text = "Uninstall A-Z Downloader";
			Font = new Font("Segoe UI", 9f);
			base.Icon = SetupProgram.AppIcon;
			base.FormBorderStyle = FormBorderStyle.FixedDialog;
			base.MaximizeBox = false;
			base.MinimizeBox = false;
			base.StartPosition = FormStartPosition.CenterScreen;
			base.AutoScaleMode = AutoScaleMode.None;
			AutoSize = true;
			base.AutoSizeMode = AutoSizeMode.GrowAndShrink;
			TableLayoutPanel tableLayoutPanel = new TableLayoutPanel
			{
				ColumnCount = 1,
				AutoSize = true,
				Padding = new Padding(Banner.S(16))
			};
			tableLayoutPanel.Controls.Add(new Label
			{
				Text = "Remove A-Z Downloader from this computer?",
				Font = new Font("Segoe UI Semibold", 11f),
				AutoSize = true
			});
			dataBox = new CheckBox
			{
				Text = "Also delete my settings and download list",
				AutoSize = true,
				Margin = new Padding(0, Banner.S(12), 0, Banner.S(12))
			};
			tableLayoutPanel.Controls.Add(dataBox);
			tableLayoutPanel.Controls.Add(new Label
			{
				Text = "Files you downloaded are never deleted.",
				AutoSize = true,
				ForeColor = SystemColors.GrayText
			});
			FlowLayoutPanel flowLayoutPanel = new FlowLayoutPanel
			{
				FlowDirection = FlowDirection.RightToLeft,
				AutoSize = true,
				Anchor = AnchorStyles.Right,
				Margin = new Padding(0, Banner.S(12), 0, 0)
			};
			Button button = new Button
			{
				Text = "Cancel",
				DialogResult = DialogResult.Cancel,
				AutoSize = true,
				MinimumSize = new Size(Banner.S(92), Banner.S(28))
			};
			Button button2 = new Button
			{
				Text = "Uninstall",
				DialogResult = DialogResult.OK,
				AutoSize = true,
				MinimumSize = new Size(Banner.S(92), Banner.S(28))
			};
			flowLayoutPanel.Controls.Add(button);
			flowLayoutPanel.Controls.Add(button2);
			tableLayoutPanel.Controls.Add(flowLayoutPanel);
			base.Controls.Add(tableLayoutPanel);
			base.AcceptButton = button2;
			base.CancelButton = button;
		}
	}
}
