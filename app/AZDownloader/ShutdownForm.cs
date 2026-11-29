using System;
using System.Drawing;
using System.Windows.Forms;

namespace AZDownloader
{
	internal class ShutdownForm : Form
	{
		private readonly Label message;

		private readonly Timer timer;

		private int seconds = 60;

		public ShutdownForm()
		{
			Ui.StandardDialog(this, "A-Z Downloader");
			base.StartPosition = FormStartPosition.CenterScreen;
			base.TopMost = true;
			base.ShowInTaskbar = true;
			message = new Label
			{
				AutoSize = true,
				Padding = new Padding(Ui.S(16)),
				MinimumSize = new Size(Ui.S(380), 0)
			};
			EventHandler click = delegate
			{
				base.DialogResult = DialogResult.OK;
			};
			Button button = Ui.Button("Shut Down Now", click);
			Button button2 = Ui.Button("Cancel", null);
			button2.DialogResult = DialogResult.Cancel;
			base.CancelButton = button2;
			Ui.Stack(this, message, Ui.ButtonRow(button, button2));
			timer = new Timer
			{
				Interval = 1000
			};
			timer.Tick += delegate
			{
				if (--seconds <= 0)
				{
					base.DialogResult = DialogResult.OK;
				}
				else
				{
					UpdateText();
				}
			};
			UpdateText();
			timer.Start();
			Theme.Apply(this);
		}

		private void UpdateText()
		{
			message.Text = "All downloads have finished.\nThe computer will shut down in " + seconds + " seconds.";
		}

		protected override void OnFormClosed(FormClosedEventArgs e)
		{
			timer.Stop();
			base.OnFormClosed(e);
		}
	}
}
