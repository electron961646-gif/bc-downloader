using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace AZDownloader
{
	internal class DetailsForm : Form
	{
		private readonly DownloadManager manager;

		private readonly DownloadItem item;

		private readonly Dictionary<string, Label> values = new Dictionary<string, Label>();

		private readonly BufferedPanel progressBar;

		private readonly BufferedPanel map;

		private readonly Panel detailsPanel;

		private readonly ListView connections;

		private readonly Button detailsButton;

		private readonly Button pauseResume;

		private readonly Button cancelButton;

		private readonly CheckBox closeWhenDone;

		private readonly CheckBox openWhenDone;

		private readonly CheckBox folderWhenDone;

		private readonly CheckBox limitBox;

		private readonly NumericUpDown limitValue;

		private readonly Timer timer;

		private bool detailsShown = true;

		private bool completionHandled;

		private bool trayHintShown;

		private DownloadStatus lastStatus;

		public Action<string, string> Notify;

		public Action OpenMainWindow;

		private static readonly string[] Fields = new string[8] { "Address", "Status", "File size", "Downloaded", "Transfer rate", "Time left", "Resume capability", "Saved to" };

		public DetailsForm(DownloadManager manager, DownloadItem item)
		{
			DetailsForm detailsForm = this;
			this.manager = manager;
			this.item = item;
			Settings settings = manager.Settings;
			Text = item.DisplayName;
			Font = Ui.Font;
			base.Icon = Ui.AppIcon;
			base.AutoScaleMode = AutoScaleMode.None;
			base.StartPosition = FormStartPosition.CenterScreen;
			base.ShowInTaskbar = true;
			base.ClientSize = new Size(Ui.S(720), Ui.S(560));
			MinimumSize = new Size(Ui.S(700), Ui.S(330));
			lastStatus = item.Status;
			TabControl tabControl = new TabControl
			{
				Dock = DockStyle.Top,
				Height = Ui.S(250),
				Padding = new Point(Ui.S(10), Ui.S(4))
			};
			TabPage tabPage = new TabPage("Download status")
			{
				UseVisualStyleBackColor = true,
				Padding = new Padding(Ui.S(10))
			};
			TableLayoutPanel tableLayoutPanel = new TableLayoutPanel
			{
				Dock = DockStyle.Fill,
				ColumnCount = 2
			};
			tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
			tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
			for (int i = 0; i < Fields.Length; i++)
			{
				Label control = new Label
				{
					Text = Fields[i],
					AutoSize = true,
					Margin = new Padding(0, Ui.S(3), Ui.S(24), Ui.S(3))
				};
				Label label = new Label
				{
					AutoSize = false,
					AutoEllipsis = true,
					Dock = DockStyle.Fill,
					Height = Ui.S(20),
					Margin = new Padding(0, Ui.S(3), 0, Ui.S(3))
				};
				values[Fields[i]] = label;
				tableLayoutPanel.Controls.Add(control, 0, i);
				tableLayoutPanel.Controls.Add(label, 1, i);
			}
			values["Status"].ForeColor = Ui.Blue;
			values["Address"].UseMnemonic = false;
			values["Saved to"].UseMnemonic = false;
			tabPage.Controls.Add(tableLayoutPanel);
			tabControl.TabPages.Add(tabPage);
			TabPage tabPage2 = new TabPage("Speed Limiter")
			{
				UseVisualStyleBackColor = true,
				Padding = new Padding(Ui.S(14))
			};
			FlowLayoutPanel flowLayoutPanel = new FlowLayoutPanel
			{
				Dock = DockStyle.Fill,
				FlowDirection = FlowDirection.TopDown,
				WrapContents = false
			};
			FlowLayoutPanel flowLayoutPanel2 = new FlowLayoutPanel
			{
				AutoSize = true,
				WrapContents = false,
				Margin = Padding.Empty
			};
			limitBox = new CheckBox
			{
				Text = "Limit download speed to",
				AutoSize = true,
				Checked = (settings.SpeedLimitKB > 0),
				Margin = new Padding(0, Ui.S(5), Ui.S(6), 0)
			};
			limitValue = new NumericUpDown
			{
				Minimum = 16m,
				Maximum = 10000000m,
				Value = Math.Max(16, (settings.SpeedLimitKB > 0) ? settings.SpeedLimitKB : 1024),
				Width = Ui.S(100),
				ThousandsSeparator = true
			};
			flowLayoutPanel2.Controls.Add(limitBox);
			flowLayoutPanel2.Controls.Add(limitValue);
			flowLayoutPanel2.Controls.Add(new Label
			{
				Text = "KB/s",
				AutoSize = true,
				Margin = new Padding(Ui.S(6), Ui.S(6), 0, 0)
			});
			flowLayoutPanel.Controls.Add(flowLayoutPanel2);
			flowLayoutPanel.Controls.Add(new Label
			{
				Text = "The limit applies to all downloads together, so other programs keep some bandwidth. It is the same setting as Options > Connection.",
				AutoSize = true,
				MaximumSize = new Size(Ui.S(520), 0),
				ForeColor = Theme.Muted,
				Margin = new Padding(0, Ui.S(12), 0, 0)
			});
			EventHandler applyLimit = delegate
			{
				settings.SpeedLimitKB = (detailsForm.limitBox.Checked ? ((int)detailsForm.limitValue.Value) : 0);
				manager.Limiter.LimitKB = settings.SpeedLimitKB;
				settings.Save();
			};
			limitBox.CheckedChanged += applyLimit;
			limitValue.ValueChanged += delegate(object s, EventArgs e)
			{
				if (detailsForm.limitBox.Checked)
				{
					applyLimit(s, e);
				}
			};
			tabPage2.Controls.Add(flowLayoutPanel);
			tabControl.TabPages.Add(tabPage2);
			TabPage tabPage3 = new TabPage("Options on completion")
			{
				UseVisualStyleBackColor = true,
				Padding = new Padding(Ui.S(14))
			};
			FlowLayoutPanel flowLayoutPanel3 = new FlowLayoutPanel
			{
				Dock = DockStyle.Fill,
				FlowDirection = FlowDirection.TopDown,
				WrapContents = false
			};
			closeWhenDone = new CheckBox
			{
				Text = "Show the \"Download complete\" window when it finishes",
				AutoSize = true,
				Checked = settings.ShowCompleteDialog
			};
			openWhenDone = new CheckBox
			{
				Text = "Open the file when it finishes",
				AutoSize = true,
				Margin = new Padding(0, Ui.S(8), 0, 0)
			};
			folderWhenDone = new CheckBox
			{
				Text = "Open its folder when it finishes",
				AutoSize = true,
				Margin = new Padding(0, Ui.S(8), 0, 0)
			};
			closeWhenDone.CheckedChanged += delegate
			{
				settings.ShowCompleteDialog = detailsForm.closeWhenDone.Checked;
				settings.Save();
			};
			flowLayoutPanel3.Controls.AddRange(new Control[3] { closeWhenDone, openWhenDone, folderWhenDone });
			tabPage3.Controls.Add(flowLayoutPanel3);
			tabControl.TabPages.Add(tabPage3);
			progressBar = new BufferedPanel
			{
				Dock = DockStyle.Top,
				Height = Ui.S(26)
			};
			progressBar.Paint += PaintProgress;
			Panel panel = new Panel
			{
				Dock = DockStyle.Top,
				Height = Ui.S(44),
				Padding = new Padding(Ui.S(12), Ui.S(10), Ui.S(12), Ui.S(8))
			};
			panel.Controls.Add(progressBar);
			detailsButton = Ui.Button("<< Hide details", delegate
			{
				ToggleDetails();
			});
			pauseResume = Ui.Button("Pause", delegate
			{
				TogglePause();
			});
			cancelButton = Ui.Button("Cancel", delegate
			{
				CancelDownload();
			});
			Button control2 = Ui.Button("Hide to tray", delegate
			{
				HideToTray();
			});
			Button button = Ui.Button("Open A-Z Downloader", delegate
			{
				if (OpenMainWindow != null)
				{
					OpenMainWindow();
				}
			});
			button.Margin = new Padding(Ui.S(6), button.Margin.Top, 0, button.Margin.Bottom);
			TableLayoutPanel tableLayoutPanel2 = new TableLayoutPanel
			{
				Dock = DockStyle.Top,
				Height = Ui.S(46),
				ColumnCount = 6,
				Padding = new Padding(Ui.S(10), 0, Ui.S(10), Ui.S(6))
			};
			tableLayoutPanel2.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
			tableLayoutPanel2.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
			tableLayoutPanel2.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
			tableLayoutPanel2.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
			tableLayoutPanel2.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
			tableLayoutPanel2.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
			tableLayoutPanel2.Controls.Add(detailsButton, 0, 0);
			tableLayoutPanel2.Controls.Add(button, 1, 0);
			tableLayoutPanel2.Controls.Add(control2, 3, 0);
			tableLayoutPanel2.Controls.Add(pauseResume, 4, 0);
			tableLayoutPanel2.Controls.Add(cancelButton, 5, 0);
			detailsPanel = new Panel
			{
				Dock = DockStyle.Fill,
				Padding = new Padding(Ui.S(12), 0, Ui.S(12), Ui.S(12))
			};
			Label value = new Label
			{
				Text = "Start positions and download progress by connections",
				Dock = DockStyle.Top,
				Height = Ui.S(22),
				TextAlign = ContentAlignment.MiddleCenter
			};
			map = new BufferedPanel
			{
				Dock = DockStyle.Top,
				Height = Ui.S(18)
			};
			map.Paint += PaintMap;
			Panel value2 = new Panel
			{
				Dock = DockStyle.Top,
				Height = Ui.S(10)
			};
			connections = new BufferedListView
			{
				Dock = DockStyle.Fill,
				View = View.Details,
				FullRowSelect = true,
				HeaderStyle = ColumnHeaderStyle.Nonclickable
			};
			connections.Columns.Add("N.", Ui.S(44));
			connections.Columns.Add("Downloaded", Ui.S(130), HorizontalAlignment.Right);
			connections.Columns.Add("Info", Ui.S(380));
			connections.Resize += delegate
			{
				int num = connections.ClientSize.Width - connections.Columns[0].Width - connections.Columns[1].Width - 2;
				if (num > Ui.S(120))
				{
					connections.Columns[2].Width = num;
				}
			};
			detailsPanel.Controls.Add(connections);
			detailsPanel.Controls.Add(value2);
			detailsPanel.Controls.Add(map);
			detailsPanel.Controls.Add(value);
			base.Controls.Add(detailsPanel);
			base.Controls.Add(tableLayoutPanel2);
			base.Controls.Add(panel);
			base.Controls.Add(tabControl);
			timer = new Timer
			{
				Interval = 500
			};
			timer.Tick += delegate
			{
				RefreshValues();
			};
			timer.Start();
			RefreshValues();
			Theme.Apply(this);
		}

		protected override void OnResize(EventArgs e)
		{
			base.OnResize(e);
			if (base.WindowState == FormWindowState.Minimized && base.Visible)
			{
				base.WindowState = FormWindowState.Normal;
				HideToTray();
			}
		}

		protected override void OnFormClosed(FormClosedEventArgs e)
		{
			timer.Stop();
			timer.Dispose();
			base.OnFormClosed(e);
		}

		public void ShowAgain()
		{
			if (!base.Visible)
			{
				Show();
			}
			if (base.WindowState == FormWindowState.Minimized)
			{
				base.WindowState = FormWindowState.Normal;
			}
			Activate();
		}

		public void PopToFront()
		{
			if (!base.Visible)
			{
				Show();
			}
			if (base.WindowState == FormWindowState.Minimized)
			{
				base.WindowState = FormWindowState.Normal;
			}
			base.TopMost = true;
			NativeMethods.ForceForeground(base.Handle);
			Activate();
			Timer unpin = new Timer
			{
				Interval = 1500
			};
			unpin.Tick += delegate
			{
				unpin.Dispose();
				if (!base.IsDisposed)
				{
					base.TopMost = false;
				}
			};
			unpin.Start();
		}

		private void HideToTray()
		{
			Hide();
			if (!trayHintShown && Notify != null)
			{
				trayHintShown = true;
				Notify("Still downloading", item.DisplayName + "\nDouble-click it in the download list to show this window again.");
			}
		}

		private void ToggleDetails()
		{
			detailsShown = !detailsShown;
			detailsButton.Text = (detailsShown ? "<< Hide details" : "Show details >>");
			detailsPanel.Visible = detailsShown;
			if (base.WindowState == FormWindowState.Normal)
			{
				MinimumSize = new Size(Ui.S(700), detailsShown ? Ui.S(330) : 0);
				base.ClientSize = new Size(base.ClientSize.Width, detailsShown ? Ui.S(560) : Ui.S(340));
			}
		}

		private void TogglePause()
		{
			if (item.Status == DownloadStatus.Completed)
			{
				OpenFile();
				return;
			}
			if (item.Status == DownloadStatus.Downloading || item.Status == DownloadStatus.Queued)
			{
				manager.Pause(item);
			}
			else
			{
				manager.Resume(item);
			}
			RefreshValues();
		}

		private void CancelDownload()
		{
			if (item.Status == DownloadStatus.Completed)
			{
				Util.ShowInFolder(item.FullPath);
				return;
			}
			manager.Pause(item);
			Close();
		}

		private void OpenFile()
		{
			try
			{
				Util.OpenFile(item.FullPath);
			}
			catch (Exception ex)
			{
				MessageBox.Show(this, ex.Message, "A-Z Downloader");
			}
		}

		private void RefreshValues()
		{
			long downloaded = item.GetDownloaded();
			long totalSize = item.TotalSize;
			bool flag = item.Status == DownloadStatus.Downloading;
			double progress = item.GetProgress();
			Text = ((totalSize > 0 || item.Status == DownloadStatus.Completed) ? ((progress * 100.0).ToString("0") + "% ") : "") + item.DisplayName;
			Set("Address", item.Url);
			Set("Status", (item.Status == DownloadStatus.Downloading) ? (item.StatusDetail ?? ((item.Connections > 0) ? "Receiving data..." : "Connecting...")) : MainForm.StatusText(item));
			values["Status"].ForeColor = ((item.Status == DownloadStatus.Error) ? Ui.Red : ((item.Status == DownloadStatus.Completed) ? Ui.Green : Ui.Blue));
			Set("File size", (totalSize > 0) ? Util.FormatSize(totalSize) : "Unknown");
			Set("Downloaded", Util.FormatSize(downloaded) + ((totalSize > 0) ? ("  ( " + (100.0 * (double)downloaded / (double)totalSize).ToString("0.00") + " % )") : ""));
			Set("Transfer rate", flag ? Util.FormatSpeed(item.Speed) : "");
			Set("Time left", (flag && item.Speed > 0.0 && totalSize > 0) ? Util.FormatDuration((double)(totalSize - downloaded) / item.Speed) : "");
			Set("Resume capability", item.IsMedia ? "Yes" : ((item.TotalSize < 0 && item.Status != DownloadStatus.Completed) ? "Unknown" : (item.ResumeSupported ? "Yes" : "No")));
			Set("Saved to", item.FullPath ?? item.SaveDir ?? "(decided when the download starts)");
			bool flag2 = item.Status == DownloadStatus.Completed;
			pauseResume.Text = (flag2 ? "Open" : ((flag || item.Status == DownloadStatus.Queued) ? "Pause" : "Resume"));
			cancelButton.Text = (flag2 ? "Open Folder" : "Cancel");
			RefreshConnections();
			progressBar.Invalidate();
			map.Invalidate();
			if (flag2 && lastStatus != DownloadStatus.Completed && !completionHandled)
			{
				completionHandled = true;
				if (openWhenDone.Checked)
				{
					OpenFile();
				}
				if (folderWhenDone.Checked)
				{
					Util.ShowInFolder(item.FullPath);
				}
				BeginInvoke(new Action(base.Close));
			}
			lastStatus = item.Status;
		}

		private void RefreshConnections()
		{
			List<string[]> list = new List<string[]>();
			if (item.IsMedia && item.Parts != null && item.Parts.Count > 0)
			{
				for (int i = 0; i < this.item.Parts.Count; i++)
				{
					string text = ((item.Parts.Count == 1) ? "Video" : ((i == 0) ? "Video stream" : "Audio stream"));
					foreach (Segment item in from s in item.Parts[i].GetSegmentsSnapshot()
						orderby s.Start
						select s)
					{
						list.Add(new string[3]
						{
							"",
							Util.FormatSize(item.Downloaded),
							text + ": " + SegmentInfo(item, this.item.Parts[i])
						});
					}
				}
			}
			else if (this.item.IsMedia)
			{
				if (this.item.Status == DownloadStatus.Downloading)
				{
					list.Add(new string[3]
					{
						"",
						Util.FormatSize(this.item.GetDownloaded()),
						this.item.StatusDetail ?? ("Receiving stream fragments (" + Math.Max(1, this.item.Connections) + " at a time)...")
					});
				}
			}
			else
			{
				foreach (Segment item2 in from s in this.item.GetSegmentsSnapshot()
					orderby s.Start
					select s)
				{
					list.Add(new string[3]
					{
						"",
						Util.FormatSize(item2.Downloaded),
						SegmentInfo(item2, this.item)
					});
				}
			}
			for (int num = 0; num < list.Count; num++)
			{
				list[num][0] = (num + 1).ToString();
			}
			connections.BeginUpdate();
			while (connections.Items.Count > list.Count)
			{
				connections.Items.RemoveAt(connections.Items.Count - 1);
			}
			for (int num2 = 0; num2 < list.Count; num2++)
			{
				if (num2 >= connections.Items.Count)
				{
					connections.Items.Add(new ListViewItem(list[num2]));
					continue;
				}
				ListViewItem listViewItem = connections.Items[num2];
				for (int num3 = 0; num3 < 3; num3++)
				{
					if (listViewItem.SubItems[num3].Text != list[num2][num3])
					{
						listViewItem.SubItems[num3].Text = list[num2][num3];
					}
				}
			}
			connections.EndUpdate();
		}

		private static string SegmentInfo(Segment s, DownloadItem owner)
		{
			if (s.Remaining <= 0 || owner.Status == DownloadStatus.Completed)
			{
				return "Complete";
			}
			if (owner.Status != DownloadStatus.Downloading)
			{
				return MainForm.StatusText(owner);
			}
			if (!s.Active)
			{
				return "Waiting for a connection";
			}
			return "Receiving data...";
		}

		private void Set(string field, string text)
		{
			Label label = values[field];
			if (label.Text != text)
			{
				label.Text = text;
			}
		}

		private void PaintProgress(object sender, PaintEventArgs e)
		{
			Graphics graphics = e.Graphics;
			Rectangle clientRectangle = progressBar.ClientRectangle;
			clientRectangle.Width--;
			clientRectangle.Height--;
			using (SolidBrush brush = new SolidBrush(Theme.Track))
			{
				graphics.FillRectangle(brush, clientRectangle);
			}
			int num = (int)((double)clientRectangle.Width * item.GetProgress());
			Color color = ((item.Status == DownloadStatus.Completed) ? Ui.Green : ((item.Status == DownloadStatus.Error) ? Ui.Red : ((item.Status == DownloadStatus.Downloading) ? Ui.Blue : Ui.Amber)));
			if (num > 0)
			{
				using (SolidBrush brush2 = new SolidBrush(color))
				{
					graphics.FillRectangle(brush2, clientRectangle.X, clientRectangle.Y, num, clientRectangle.Height);
				}
			}
			using (Pen pen = new Pen(Theme.Border))
			{
				graphics.DrawRectangle(pen, clientRectangle);
			}
		}

		private void PaintMap(object sender, PaintEventArgs e)
		{
			Graphics graphics = e.Graphics;
			Rectangle clientRectangle = map.ClientRectangle;
			clientRectangle.Width--;
			clientRectangle.Height--;
			using (SolidBrush brush = new SolidBrush(Theme.TrackAlt))
			{
				graphics.FillRectangle(brush, clientRectangle);
			}
			List<KeyValuePair<DownloadItem, RectangleF>> list = new List<KeyValuePair<DownloadItem, RectangleF>>();
			if (item.IsMedia && item.Parts != null && item.Parts.Count > 0)
			{
				long num = Math.Max(1L, item.Parts.Sum((DownloadItem p) => Math.Max(0L, p.TotalSize)));
				float num2 = clientRectangle.X;
				foreach (DownloadItem part in item.Parts)
				{
					float num3 = (float)Math.Max(0L, part.TotalSize) / (float)num * (float)clientRectangle.Width;
					list.Add(new KeyValuePair<DownloadItem, RectangleF>(part, new RectangleF(num2, clientRectangle.Y, num3, clientRectangle.Height)));
					num2 += num3;
				}
			}
			else if (!item.IsMedia)
			{
				list.Add(new KeyValuePair<DownloadItem, RectangleF>(item, clientRectangle));
			}
			using (SolidBrush brush2 = new SolidBrush((item.Status == DownloadStatus.Completed) ? Ui.Green : Ui.Blue))
			{
				using (Pen pen = new Pen(Color.FromArgb(207, 34, 46)))
				{
					using (Pen pen2 = new Pen(Color.FromArgb(120, 130, 150)))
					{
						if (item.Status == DownloadStatus.Completed || (item.IsMedia && list.Count == 0))
						{
							graphics.FillRectangle(brush2, clientRectangle.X, clientRectangle.Y, (float)((double)clientRectangle.Width * item.GetProgress()), clientRectangle.Height);
						}
						foreach (KeyValuePair<DownloadItem, RectangleF> item in list)
						{
							DownloadItem key = item.Key;
							RectangleF value = item.Value;
							long totalSize = key.TotalSize;
							if (totalSize <= 0 || this.item.Status == DownloadStatus.Completed)
							{
								continue;
							}
							List<Segment> segmentsSnapshot = key.GetSegmentsSnapshot();
							foreach (Segment item2 in segmentsSnapshot)
							{
								float x = value.X + (float)item2.Start / (float)totalSize * value.Width;
								float num4 = (float)item2.Downloaded / (float)totalSize * value.Width;
								if (num4 > 0f)
								{
									graphics.FillRectangle(brush2, x, value.Y, Math.Max(1f, num4), value.Height);
								}
							}
							foreach (Segment item3 in segmentsSnapshot.Where((Segment s) => s.Start > 0))
							{
								float num5 = value.X + (float)item3.Start / (float)totalSize * value.Width;
								graphics.DrawLine(pen, num5, value.Y, num5, value.Bottom);
							}
							if (value.X > (float)clientRectangle.X)
							{
								graphics.DrawLine(pen2, value.X, value.Y, value.X, value.Bottom);
							}
						}
					}
				}
			}
			using (Pen pen3 = new Pen(Color.FromArgb(120, 130, 150)))
			{
				graphics.DrawRectangle(pen3, clientRectangle);
			}
		}
	}
}
