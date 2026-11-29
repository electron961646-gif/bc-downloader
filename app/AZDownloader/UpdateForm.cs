using System;
using System.Drawing;
using System.Windows.Forms;

namespace AZDownloader
{
	// Small window that shows what an update is doing right now (checking, downloading %, installing),
	// so a click on "Check for update" is answered at once instead of seeming to do nothing.
	internal class UpdateForm : Form
	{
		private readonly Label status;

		private readonly Label detail;

		private readonly ProgressBar bar;

		private readonly Button primary;

		private readonly Button close;

		private Action primaryAction;

		public UpdateForm(string title)
		{
			Ui.StandardDialog(this, title);
			base.ShowInTaskbar = true;
			base.ClientSize = new Size(Ui.S(460), Ui.S(170));
			status = new Label
			{
				AutoSize = false,
				Font = new Font(Ui.Font.FontFamily, 10.5f, FontStyle.Bold),
				Location = new Point(Ui.S(18), Ui.S(16)),
				Size = new Size(Ui.S(424), Ui.S(26)),
				Text = "Starting…"
			};
			detail = new Label
			{
				AutoSize = false,
				ForeColor = Theme.Muted,
				Location = new Point(Ui.S(18), Ui.S(44)),
				Size = new Size(Ui.S(424), Ui.S(36))
			};
			bar = new ProgressBar
			{
				Location = new Point(Ui.S(18), Ui.S(84)),
				Size = new Size(Ui.S(424), Ui.S(14)),
				Style = ProgressBarStyle.Marquee,
				MarqueeAnimationSpeed = 30
			};
			primary = Ui.Button("Install now", delegate
			{
				Action action = primaryAction;
				primary.Enabled = false;
				action?.Invoke();
			});
			primary.Visible = false;
			close = Ui.Button("Hide", delegate
			{
				Close();
			});
			FlowLayoutPanel flowLayoutPanel = Ui.ButtonRow(primary, close);
			flowLayoutPanel.AutoSize = false;
			flowLayoutPanel.Dock = DockStyle.Bottom;
			flowLayoutPanel.Height = Ui.S(52);
			flowLayoutPanel.Padding = new Padding(Ui.S(12), Ui.S(8), Ui.S(12), Ui.S(8));
			base.Controls.Add(status);
			base.Controls.Add(detail);
			base.Controls.Add(bar);
			base.Controls.Add(flowLayoutPanel);
			base.CancelButton = close;
			Theme.Apply(this);
		}

		private void OnUi(Action action)
		{
			try
			{
				if (base.IsDisposed)
				{
					return;
				}
				if (base.InvokeRequired)
				{
					BeginInvoke(action);
				}
				else
				{
					action();
				}
			}
			catch (Exception)
			{
			}
		}

		// percent < 0: busy without a known amount.
		public void SetStatus(string text, int percent, string more = null)
		{
			OnUi(delegate
			{
				status.Text = text;
				if (more != null)
				{
					detail.Text = more;
				}
				if (percent < 0)
				{
					bar.Style = ProgressBarStyle.Marquee;
				}
				else
				{
					bar.Style = ProgressBarStyle.Continuous;
					bar.Value = Math.Max(0, Math.Min(100, percent));
				}
			});
		}

		public void Finish(string text, string more, bool ok, string actionLabel = null, Action action = null)
		{
			OnUi(delegate
			{
				status.Text = text;
				status.ForeColor = ok ? Theme.Good : Theme.Bad;
				detail.Text = more ?? "";
				bar.Style = ProgressBarStyle.Continuous;
				bar.Value = ok ? 100 : 0;
				close.Text = "Close";
				if (action != null)
				{
					primaryAction = action;
					primary.Text = actionLabel ?? "Install now";
					primary.Visible = true;
					primary.Enabled = true;
					Theme.AccentButton(primary);
					base.AcceptButton = primary;
				}
			});
		}
	}
}
