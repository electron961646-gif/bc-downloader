using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace AZDownloader
{
	internal class ConverterForm : Form
	{
		private const int ColFile = 0;

		private const int ColType = 1;

		private const int ColLength = 2;

		private const int ColStatus = 3;

		private const int ColProgress = 4;

		private const string VideoPatterns = "*.mp4;*.mkv;*.webm;*.avi;*.mov;*.wmv;*.asf;*.flv;*.m4v;*.mpg;*.mpeg;*.3gp;*.ogv;*.vob;*.mxf;*.gif";

		private const string TsPatterns = "*.ts;*.m2ts;*.mts;*.m2t;*.tp;*.trp";

		private const string AudioPatterns = "*.mp3;*.m4a;*.aac;*.wav;*.flac;*.ogg;*.opus;*.wma;*.aiff;*.ac3;*.eac3;*.dts;*.mp2;*.amr;*.wv;*.tta;*.mka;*.caf;*.au;*.m4r";

		private readonly Settings settings;

		private readonly BufferedListView list;

		private readonly ComboBox formatBox;

		private readonly ComboBox qualityBox;

		private readonly ComboBox resolutionBox;

		private readonly CheckBox copyBox;

		private readonly RadioButton sameFolder;

		private readonly RadioButton otherFolder;

		private readonly TextBox folderBox;

		private readonly Button convertButton;

		private readonly Button addButton;

		private readonly Button removeButton;

		private readonly System.Windows.Forms.Timer timer;

		private readonly List<ConvertJob> jobs = new List<ConvertJob>();

		private volatile ConvertJob current;

		private volatile bool stopRequested;

		private bool running;

		private string lastOutputDir;

		private string[] pendingFiles;

		private OutputFormat SelectedFormat => formatBox.SelectedItem as OutputFormat;

		public ConverterForm(Settings settings, IEnumerable<string> files)
		{
			this.settings = settings;
			Text = "Audio & Video Converter";
			Font = Ui.Font;
			base.Icon = Ui.AppIcon;
			base.AutoScaleMode = AutoScaleMode.None;
			base.StartPosition = FormStartPosition.CenterParent;
			base.ClientSize = new Size(Ui.S(820), Ui.S(560));
			MinimumSize = new Size(Ui.S(640), Ui.S(480));
			list = new BufferedListView
			{
				Dock = DockStyle.Fill,
				View = View.Details,
				FullRowSelect = true,
				HideSelection = false,
				OwnerDraw = true,
				AllowDrop = true,
				ShowItemToolTips = true
			};
			list.Columns.Add("File", Ui.S(280));
			list.Columns.Add("Type", Ui.S(60));
			list.Columns.Add("Length", Ui.S(70), HorizontalAlignment.Right);
			list.Columns.Add("Status", Ui.S(230));
			list.Columns.Add("Progress", Ui.S(120));
			list.DrawColumnHeader += delegate(object s, DrawListViewColumnHeaderEventArgs e)
			{
				e.DrawDefault = true;
			};
			list.DrawSubItem += delegate(object s, DrawListViewSubItemEventArgs e)
			{
				if (e.ColumnIndex != 4)
				{
					Theme.DrawCell(e, list);
				}
				else
				{
					ConvertJob convertJob = (ConvertJob)e.Item.Tag;
					Color color = ((convertJob.Error != null) ? Ui.Red : (convertJob.Done ? Ui.Green : Ui.Blue));
					Ui.DrawProgressCell(e, list, convertJob.Progress, color);
				}
			};
			list.DragEnter += delegate(object s, DragEventArgs e)
			{
				e.Effect = (e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None);
			};
			list.DragDrop += delegate(object s, DragEventArgs e)
			{
				AddFiles((string[])e.Data.GetData(DataFormats.FileDrop));
			};
			list.KeyDown += delegate(object s, KeyEventArgs e)
			{
				if (e.KeyCode == Keys.Delete)
				{
					RemoveSelected();
				}
			};
			list.DoubleClick += delegate
			{
				ConvertJob convertJob = ((list.SelectedItems.Count == 1) ? ((ConvertJob)list.SelectedItems[0].Tag) : null);
				if (convertJob != null && convertJob.Done)
				{
					Util.ShowInFolder(convertJob.Output);
				}
			};
			addButton = Ui.Button("Add Files...", delegate
			{
				BrowseFiles();
			});
			removeButton = Ui.Button("Remove", delegate
			{
				RemoveSelected();
			});
			Button button = Ui.Button("Clear Finished", delegate
			{
				ClearFinished();
			});
			FlowLayoutPanel flowLayoutPanel = new FlowLayoutPanel
			{
				Dock = DockStyle.Top,
				AutoSize = true,
				Padding = new Padding(Ui.S(8), Ui.S(8), Ui.S(8), 0)
			};
			flowLayoutPanel.Controls.AddRange(new Control[3] { addButton, removeButton, button });
			Label label = Ui.Label("or drag and drop audio and video files here");
			label.ForeColor = Theme.Muted;
			label.Margin = new Padding(Ui.S(8), Ui.S(8), 0, 0);
			flowLayoutPanel.Controls.Add(label);
			TableLayoutPanel tableLayoutPanel = Ui.Grid(4);
			tableLayoutPanel.Dock = DockStyle.Bottom;
			tableLayoutPanel.Padding = new Padding(Ui.S(12), Ui.S(10), Ui.S(12), 0);
			tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
			tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
			tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
			tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
			formatBox = new ComboBox
			{
				DropDownStyle = ComboBoxStyle.DropDownList,
				Dock = DockStyle.Fill,
				MaxDropDownItems = 24
			};
			qualityBox = new ComboBox
			{
				DropDownStyle = ComboBoxStyle.DropDownList,
				Width = Ui.S(200)
			};
			qualityBox.Items.AddRange(new object[3] { "High quality (bigger file)", "Standard", "Smaller file" });
			resolutionBox = new ComboBox
			{
				DropDownStyle = ComboBoxStyle.DropDownList,
				Width = Ui.S(160)
			};
			resolutionBox.Items.AddRange(Converter.Resolutions);
			copyBox = new CheckBox
			{
				Text = "Only change the container, don't re-encode (very fast, no quality loss; works when the codecs fit the new format)",
				AutoSize = true,
				MaximumSize = new Size(Ui.S(700), 0),
				Margin = new Padding(0, Ui.S(4), 0, Ui.S(4))
			};
			sameFolder = new RadioButton
			{
				Text = "Same folder as each file",
				AutoSize = true,
				Anchor = AnchorStyles.Left
			};
			otherFolder = new RadioButton
			{
				Text = "This folder:",
				AutoSize = true,
				Anchor = AnchorStyles.Left
			};
			folderBox = new TextBox
			{
				Dock = DockStyle.Fill
			};
			Button button2 = Ui.Button("Browse...", delegate
			{
				BrowseFolder();
			});
			button2.MinimumSize = new Size(Ui.S(80), Ui.S(25));
			tableLayoutPanel.Controls.Add(Ui.Label("Convert to:"), 0, 0);
			tableLayoutPanel.Controls.Add(formatBox, 1, 0);
			tableLayoutPanel.SetColumnSpan(formatBox, 3);
			tableLayoutPanel.Controls.Add(Ui.Label("Quality:"), 0, 1);
			FlowLayoutPanel flowLayoutPanel2 = new FlowLayoutPanel
			{
				AutoSize = true,
				WrapContents = false,
				Margin = Padding.Empty
			};
			flowLayoutPanel2.Controls.Add(qualityBox);
			Label label2 = Ui.Label("Video size:");
			label2.Margin = new Padding(Ui.S(16), Ui.S(6), Ui.S(8), 0);
			flowLayoutPanel2.Controls.Add(label2);
			flowLayoutPanel2.Controls.Add(resolutionBox);
			tableLayoutPanel.Controls.Add(flowLayoutPanel2, 1, 1);
			tableLayoutPanel.SetColumnSpan(flowLayoutPanel2, 3);
			tableLayoutPanel.Controls.Add(copyBox, 1, 2);
			tableLayoutPanel.SetColumnSpan(copyBox, 3);
			tableLayoutPanel.Controls.Add(Ui.Label("Save to:"), 0, 3);
			tableLayoutPanel.Controls.Add(sameFolder, 1, 3);
			tableLayoutPanel.SetColumnSpan(sameFolder, 3);
			tableLayoutPanel.Controls.Add(otherFolder, 0, 4);
			tableLayoutPanel.Controls.Add(folderBox, 1, 4);
			tableLayoutPanel.SetColumnSpan(folderBox, 2);
			tableLayoutPanel.Controls.Add(button2, 3, 4);
			convertButton = Ui.Button("Convert", delegate
			{
				if (running)
				{
					StopAll();
				}
				else
				{
					StartAll();
				}
			});
			Button button3 = Ui.Button("Open Output Folder", delegate
			{
				string text = lastOutputDir ?? (otherFolder.Checked ? folderBox.Text : null);
				if (text != null && Directory.Exists(text))
				{
					Process.Start("explorer.exe", "\"" + text + "\"");
				}
			});
			Button button4 = (Button)(base.CancelButton = Ui.Button("Close", delegate
			{
				Close();
			}));
			FlowLayoutPanel flowLayoutPanel3 = Ui.ButtonRow(convertButton, button3, button4);
			flowLayoutPanel3.Dock = DockStyle.Bottom;
			base.Controls.Add(list);
			base.Controls.Add(flowLayoutPanel);
			base.Controls.Add(tableLayoutPanel);
			base.Controls.Add(flowLayoutPanel3);
			sameFolder.Checked = string.IsNullOrEmpty(settings.ConvertFolder);
			otherFolder.Checked = !sameFolder.Checked;
			folderBox.Text = (string.IsNullOrEmpty(settings.ConvertFolder) ? Path.Combine(settings.BaseFolder, "Converted") : settings.ConvertFolder);
			qualityBox.SelectedIndex = Math.Max(0, Math.Min(2, settings.ConvertQuality));
			resolutionBox.SelectedIndex = Math.Max(0, Math.Min(Converter.Resolutions.Length - 1, settings.ConvertResolution));
			formatBox.SelectedIndexChanged += delegate
			{
				UpdateOptionState();
			};
			copyBox.CheckedChanged += delegate
			{
				UpdateOptionState();
			};
			folderBox.TextChanged += delegate
			{
				if (folderBox.Focused)
				{
					otherFolder.Checked = true;
				}
			};
			timer = new System.Windows.Forms.Timer
			{
				Interval = 300
			};
			timer.Tick += delegate
			{
				RefreshRows();
			};
			timer.Start();
			if (files != null)
			{
				pendingFiles = files.ToArray();
			}
			Theme.Apply(this);
		}

		protected override void OnShown(EventArgs e)
		{
			base.OnShown(e);
			if (!ComponentsForm.Ensure(this, settings, "The converter", Tools.FFmpeg))
			{
				Close();
				return;
			}
			List<OutputFormat> list = Converter.AvailableFormats();
			foreach (OutputFormat item in list)
			{
				formatBox.Items.Add(item);
			}
			OutputFormat outputFormat = list.FirstOrDefault((OutputFormat f) => f.Name == settings.ConvertFormat) ?? list.FirstOrDefault();
			if (outputFormat != null)
			{
				formatBox.SelectedItem = outputFormat;
			}
			UpdateOptionState();
			if (pendingFiles != null)
			{
				AddFiles(pendingFiles);
			}
		}

		protected override void OnFormClosing(FormClosingEventArgs e)
		{
			if (running)
			{
				if (MessageBox.Show(this, "Stop converting and close?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
				{
					e.Cancel = true;
					return;
				}
				StopAll();
			}
			timer.Stop();
			SaveChoices();
			base.OnFormClosing(e);
		}

		private void UpdateOptionState()
		{
			OutputFormat selectedFormat = SelectedFormat;
			bool flag = selectedFormat != null && !selectedFormat.IsAudio;
			resolutionBox.Enabled = flag && !copyBox.Checked;
			qualityBox.Enabled = !copyBox.Checked;
		}

		private void SaveChoices()
		{
			if (SelectedFormat != null)
			{
				settings.ConvertFormat = SelectedFormat.Name;
			}
			settings.ConvertQuality = qualityBox.SelectedIndex;
			settings.ConvertResolution = resolutionBox.SelectedIndex;
			settings.ConvertFolder = (otherFolder.Checked ? folderBox.Text.Trim() : "");
			settings.Save();
		}

		public void AddFiles(IEnumerable<string> paths)
		{
			foreach (string path in paths.Where(File.Exists))
			{
				List<ConvertJob> source = jobs;
				Func<ConvertJob, bool> predicate = (ConvertJob j) => !j.Done && string.Equals(j.Input, path, StringComparison.OrdinalIgnoreCase);
				if (source.Any(predicate))
				{
					continue;
				}
				ConvertJob job = new ConvertJob
				{
					Input = path
				};
				jobs.Add(job);
				ListViewItem listViewItem = new ListViewItem(new string[5]
				{
					Path.GetFileName(path),
					"",
					"",
					"Reading...",
					""
				});
				listViewItem.Tag = job;
				listViewItem.ToolTipText = path;
				ListViewItem value = listViewItem;
				list.Items.Add(value);
				Thread thread = new Thread((ThreadStart)delegate
				{
					try
					{
						job.Info = Converter.Probe(path);
						job.Status = "Waiting";
					}
					catch (Exception)
					{
						job.Status = "Not an audio or video file";
						job.Error = job.Status;
					}
				});
				thread.IsBackground = true;
				thread.Start();
			}
		}

		private void BrowseFiles()
		{
			OpenFileDialog openFileDialog = new OpenFileDialog();
			openFileDialog.Multiselect = true;
			openFileDialog.Title = "Add audio or video files";
			openFileDialog.Filter = "All audio and video|*.mp4;*.mkv;*.webm;*.avi;*.mov;*.wmv;*.asf;*.flv;*.m4v;*.mpg;*.mpeg;*.3gp;*.ogv;*.vob;*.mxf;*.gif;*.ts;*.m2ts;*.mts;*.m2t;*.tp;*.trp;*.mp3;*.m4a;*.aac;*.wav;*.flac;*.ogg;*.opus;*.wma;*.aiff;*.ac3;*.eac3;*.dts;*.mp2;*.amr;*.wv;*.tta;*.mka;*.caf;*.au;*.m4r|Video files|*.mp4;*.mkv;*.webm;*.avi;*.mov;*.wmv;*.asf;*.flv;*.m4v;*.mpg;*.mpeg;*.3gp;*.ogv;*.vob;*.mxf;*.gif|MPEG-TS streams (.ts, .m2ts, .mts)|*.ts;*.m2ts;*.mts;*.m2t;*.tp;*.trp|Audio files|*.mp3;*.m4a;*.aac;*.wav;*.flac;*.ogg;*.opus;*.wma;*.aiff;*.ac3;*.eac3;*.dts;*.mp2;*.amr;*.wv;*.tta;*.mka;*.caf;*.au;*.m4r|All files|*.*";
			using (OpenFileDialog openFileDialog2 = openFileDialog)
			{
				if (openFileDialog2.ShowDialog(this) == DialogResult.OK)
				{
					AddFiles(openFileDialog2.FileNames);
				}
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
					folderBox.Text = folderBrowserDialog2.SelectedPath;
					otherFolder.Checked = true;
				}
			}
		}

		private void RemoveSelected()
		{
			foreach (ListViewItem item in list.SelectedItems.Cast<ListViewItem>().ToList())
			{
				ConvertJob convertJob = (ConvertJob)item.Tag;
				if (convertJob != current)
				{
					jobs.Remove(convertJob);
					list.Items.Remove(item);
				}
			}
		}

		private void ClearFinished()
		{
			foreach (ListViewItem item in list.Items.Cast<ListViewItem>().ToList())
			{
				ConvertJob convertJob = (ConvertJob)item.Tag;
				if (convertJob.Done)
				{
					jobs.Remove(convertJob);
					list.Items.Remove(item);
				}
			}
		}

		private void StartAll()
		{
			OutputFormat format = SelectedFormat;
			if (format == null)
			{
				return;
			}
			List<ConvertJob> todo = jobs.Where((ConvertJob j) => !j.Done && j.Info != null).ToList();
			if (todo.Count == 0)
			{
				MessageBox.Show(this, "Add some audio or video files first.", Text, MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
				return;
			}
			string outputDir = (otherFolder.Checked ? folderBox.Text.Trim() : null);
			if (otherFolder.Checked && outputDir.Length == 0)
			{
				MessageBox.Show(this, "Choose a folder for the converted files.", Text, MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
				return;
			}
			SaveChoices();
			ConvertQuality quality = (ConvertQuality)qualityBox.SelectedIndex;
			int resolution = resolutionBox.SelectedIndex;
			bool copy = copyBox.Checked;
			foreach (ConvertJob item in todo)
			{
				item.Error = null;
				item.Progress = 0.0;
				item.Status = "Waiting";
			}
			running = true;
			stopRequested = false;
			convertButton.Text = "Stop";
			Thread thread = new Thread((ThreadStart)delegate
			{
				foreach (ConvertJob item2 in todo)
				{
					if (stopRequested)
					{
						break;
					}
					current = item2;
					item2.Run(format, quality, resolution, copy, outputDir);
					if (item2.Done)
					{
						lastOutputDir = Path.GetDirectoryName(item2.Output);
					}
				}
				current = null;
				try
				{
					BeginInvoke(new Action(Finished));
				}
				catch (InvalidOperationException)
				{
				}
			});
			thread.IsBackground = true;
			thread.Name = "Converter";
			thread.Start();
		}

		private void StopAll()
		{
			stopRequested = true;
			current?.Stop();
		}

		private void Finished()
		{
			running = false;
			convertButton.Text = "Convert";
			RefreshRows();
			int num = jobs.Count((ConvertJob j) => j.Done);
			int num2 = jobs.Count((ConvertJob j) => j.Error != null && j.Info != null);
			if (!stopRequested && num2 > 0)
			{
				MessageBox.Show(this, num + " converted, " + num2 + " failed. Hover over a file to see the full path; the Status column shows the reason.", Text, MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
			}
		}

		private void RefreshRows()
		{
			list.BeginUpdate();
			foreach (ListViewItem item in list.Items)
			{
				ConvertJob convertJob = (ConvertJob)item.Tag;
				MediaFileInfo info = convertJob.Info;
				SetText(item, 1, (info == null) ? "" : (info.HasVideo ? "Video" : (info.HasAudio ? "Audio" : "?")));
				SetText(item, 2, (info != null && info.Duration > 0.0) ? Util.FormatDuration(info.Duration) : "");
				string text = (convertJob.Done ? ("Done: " + Path.GetFileName(convertJob.Output)) : convertJob.Status);
				SetText(item, 3, text);
				SetText(item, 4, (convertJob.Progress > 0.0) ? ((convertJob.Progress * 100.0).ToString("0") + "%") : "");
				item.ToolTipText = convertJob.Input + ((convertJob.Output != null) ? ("\n→ " + convertJob.Output) : "") + ((convertJob.Error != null) ? ("\n" + convertJob.Error) : "");
			}
			list.EndUpdate();
			addButton.Enabled = true;
			removeButton.Enabled = list.SelectedItems.Count > 0;
		}

		private static void SetText(ListViewItem row, int column, string text)
		{
			if (row.SubItems[column].Text != text)
			{
				row.SubItems[column].Text = text;
			}
		}
	}
}
