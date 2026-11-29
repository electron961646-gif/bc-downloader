using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace AZDownloader
{
	internal class AddUrlForm : Form
	{
		private readonly Settings settings;

		private readonly AddRequest source;

		private readonly TextBox urlBox;

		private readonly TextBox nameBox;

		private readonly TextBox folderBox;

		private readonly ComboBox qualityBox;

		private readonly Button findVideo;

		private readonly Label videoStatus;

		private readonly System.Windows.Forms.Timer analyzeDelay;

		private bool folderEdited;

		private bool settingFolder;

		private MediaInfo media;

		private string mediaUrl;

		private int analysisGeneration;

		private readonly CheckBox playlistBox;

		private PlaylistInfo playlist;

		private string playlistUrl;

		private string noVideoUrl;

		public AddRequest Request { get; private set; }

		// Set when a whole playlist / channel / Drive folder is added: one request per video.
		public List<AddRequest> Requests { get; private set; }

		public bool StartNow { get; private set; }

		private MediaOption SelectedOption
		{
			get
			{
				if (media == null)
				{
					return null;
				}
				return qualityBox.SelectedItem as MediaOption;
			}
		}

		public AddUrlForm(Settings settings, AddRequest source)
		{
			this.settings = settings;
			this.source = source;
			Ui.StandardDialog(this, "Add Download");
			TableLayoutPanel tableLayoutPanel = Ui.Grid(3);
			tableLayoutPanel.Padding = new Padding(Ui.S(12), Ui.S(12), Ui.S(12), 0);
			tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
			tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Ui.S(440)));
			tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
			urlBox = new TextBox
			{
				Dock = DockStyle.Fill
			};
			Ui.SetCueBanner(urlBox, "Paste any link: YouTube, Google Drive, Facebook, a playlist, a file...");
			nameBox = new TextBox
			{
				Dock = DockStyle.Fill
			};
			Ui.SetCueBanner(nameBox, "Automatic (name sent by the server)");
			folderBox = new TextBox
			{
				Dock = DockStyle.Fill
			};
			EventHandler click = delegate
			{
				BrowseFolder();
			};
			Button control = SideButton("Browse...", click);
			qualityBox = new ComboBox
			{
				Dock = DockStyle.Fill,
				DropDownStyle = ComboBoxStyle.DropDownList,
				Enabled = false
			};
			findVideo = SideButton("Find Video", delegate
			{
				Analyze(forced: true);
			});
			videoStatus = new Label
			{
				AutoSize = true,
				MaximumSize = new Size(Ui.S(440), 0),
				ForeColor = Theme.Muted,
				Margin = new Padding(0, 0, 0, Ui.S(6))
			};
			tableLayoutPanel.Controls.Add(Ui.Label("Address:"), 0, 0);
			tableLayoutPanel.Controls.Add(urlBox, 1, 0);
			tableLayoutPanel.SetColumnSpan(urlBox, 2);
			tableLayoutPanel.Controls.Add(Ui.Label("Video quality:"), 0, 1);
			tableLayoutPanel.Controls.Add(qualityBox, 1, 1);
			tableLayoutPanel.Controls.Add(findVideo, 2, 1);
			tableLayoutPanel.Controls.Add(videoStatus, 1, 2);
			tableLayoutPanel.SetColumnSpan(videoStatus, 2);
			playlistBox = new CheckBox
			{
				AutoSize = true,
				Visible = false,
				Margin = new Padding(0, 0, 0, Ui.S(6))
			};
			playlistBox.CheckedChanged += delegate
			{
				UpdatePlaylistChoices();
			};
			tableLayoutPanel.Controls.Add(playlistBox, 1, 3);
			tableLayoutPanel.SetColumnSpan(playlistBox, 2);
			tableLayoutPanel.Controls.Add(Ui.Label("File name:"), 0, 4);
			tableLayoutPanel.Controls.Add(nameBox, 1, 4);
			tableLayoutPanel.SetColumnSpan(nameBox, 2);
			tableLayoutPanel.Controls.Add(Ui.Label("Save to:"), 0, 5);
			tableLayoutPanel.Controls.Add(folderBox, 1, 5);
			tableLayoutPanel.Controls.Add(control, 2, 5);
			Button button = Ui.Button("Start Download", delegate
			{
				Accept(startNow: true);
			});
			Button button2 = Ui.Button("Download Later", delegate
			{
				Accept(startNow: false);
			});
			Button button3 = Ui.Button("Cancel", null);
			button3.DialogResult = DialogResult.Cancel;
			base.AcceptButton = button;
			base.CancelButton = button3;
			Ui.Stack(this, tableLayoutPanel, Ui.ButtonRow(button, button2, button3));
			Theme.Apply(this);
			Theme.AccentButton(button);
			analyzeDelay = new System.Windows.Forms.Timer
			{
				Interval = 700
			};
			analyzeDelay.Tick += delegate
			{
				analyzeDelay.Stop();
				Analyze(forced: false);
			};
			string text = source.Url;
			if (string.IsNullOrEmpty(text))
			{
				try
				{
					string text2 = (Clipboard.ContainsText() ? Clipboard.GetText().Trim() : "");
					if (Util.IsSupportedUrl(text2))
					{
						text = text2;
					}
				}
				catch (Exception)
				{
				}
			}
			urlBox.Text = text ?? "";
			nameBox.Text = source.FileName ?? "";
			if (!string.IsNullOrEmpty(source.SaveDir))
			{
				folderBox.Text = source.SaveDir;
				folderEdited = true;
			}
			ShowNoMedia(null);
			UpdateSuggestedFolder();
			urlBox.TextChanged += delegate
			{
				HidePlaylist();
				ShowNoMedia(null);
				UpdateSuggestedFolder();
				analyzeDelay.Stop();
				analyzeDelay.Start();
			};
			nameBox.TextChanged += delegate
			{
				UpdateSuggestedFolder();
			};
			folderBox.TextChanged += delegate
			{
				if (!settingFolder)
				{
					folderEdited = true;
				}
			};
			qualityBox.SelectedIndexChanged += delegate
			{
				UpdateSuggestedFolder();
			};
		}

		private static Button SideButton(string text, EventHandler click)
		{
			Button button = Ui.Button(text, click);
			button.MinimumSize = new Size(Ui.S(90), Ui.S(25));
			button.Margin = new Padding(Ui.S(6), Ui.S(2), 0, Ui.S(2));
			return button;
		}

		protected override void OnShown(EventArgs e)
		{
			base.OnShown(e);
			Activate();
			if (urlBox.Text.Length == 0)
			{
				urlBox.Focus();
			}
			else
			{
				((Control)base.AcceptButton).Focus();
			}
			Analyze(source.Media);
		}

		protected override void OnFormClosed(FormClosedEventArgs e)
		{
			analysisGeneration++;
			analyzeDelay.Dispose();
			base.OnFormClosed(e);
		}

		private bool WantsMedia(string url)
		{
			if (source.FromBrowserDownload && url == source.Url)
			{
				return false;
			}
			if (!Media.IsLikelyMedia(url))
			{
				if (source.Media)
				{
					return url == source.Url;
				}
				return false;
			}
			return true;
		}

		// Any web page that isn't plainly a file is worth asking yt-dlp about (1800+ sites).
		private bool ShouldProbe(string url)
		{
			if (!Media.IsAvailable || (source.FromBrowserDownload && url == source.Url))
			{
				return false;
			}
			if (!Uri.TryCreate(url, UriKind.Absolute, out Uri result) || Media.LooksLikeFile(result))
			{
				return false;
			}
			return result.AbsolutePath.Length > 1 || result.Query.Length > 1;
		}

		private void Analyze(bool forced)
		{
			string url = urlBox.Text.Trim();
			if (!Util.IsHttpUrl(url) || (!forced && !WantsMedia(url) && !ShouldProbe(url)))
			{
				return;
			}
			bool nativeHls = !Media.IsAvailable && (HlsDownloader.IsHlsUrl(url) || HlsDownloader.IsSupportedPage(url));
			if (!Media.IsAvailable && !nativeHls)
			{
				if (!forced)
				{
					ShowNoMedia("This looks like a video. Click \"Find Video\" to set up video downloads.");
					return;
				}
				if (!ComponentsForm.Ensure(this, settings, "Downloading videos", Tools.YtDlp, Tools.FFmpeg, Tools.Deno))
				{
					return;
				}
				nativeHls = !Media.IsAvailable && (HlsDownloader.IsHlsUrl(url) || HlsDownloader.IsSupportedPage(url));
			}
			int generation = ++analysisGeneration;
			media = null;
			qualityBox.Items.Clear();
			qualityBox.Enabled = false;
			findVideo.Enabled = false;
			videoStatus.ForeColor = Theme.Muted;
			videoStatus.Text = "Looking for video on this page...";
			string referrer = ((url == source.Url) ? source.Referrer : null);
			string cookies = ((url == source.Url) ? source.Cookies : null);
			string agent = ((url == source.Url) ? source.UserAgent : null);
			Thread thread = new Thread((ThreadStart)delegate
			{
				MediaInfo info = null;
				PlaylistInfo list = null;
				string error = null;
				bool flag = nativeHls || HlsDownloader.IsHlsUrl(url) || HlsDownloader.IsSupportedPage(url);
				if (!flag && Media.IsAvailable && Media.LooksLikePlaylist(url))
				{
					try
					{
						list = Media.ListPlaylist(url, referrer, cookies, agent);
						if (list.Entries.Count < 2)
						{
							list = null;
						}
					}
					catch (Exception)
					{
						list = null;
					}
				}
				if (list == null || !Media.IsPurePlaylist(url))
				{
					try
					{
						info = (flag ? HlsDownloader.Analyze(url, referrer, cookies, agent) : Media.Analyze(url, referrer, cookies, agent));
					}
					catch (Exception ex)
					{
						error = ex.Message;
						if (list == null && !flag && Media.IsAvailable && error.IndexOf("playlist", StringComparison.OrdinalIgnoreCase) >= 0)
						{
							try
							{
								list = Media.ListPlaylist(url, referrer, cookies, agent);
								if (list.Entries.Count == 0)
								{
									list = null;
								}
							}
							catch (Exception)
							{
								list = null;
							}
						}
					}
				}
				try
				{
					BeginInvoke((Action)delegate
					{
						if (generation == analysisGeneration && !base.IsDisposed)
						{
							findVideo.Enabled = true;
							if (info != null)
							{
								ShowMedia(url, info);
							}
							else if (list == null)
							{
								noVideoUrl = url;
								ShowNoMedia("No video found: " + error + (Media.IsGoogleDrive(url) ? "  (It will be downloaded as a normal Drive file.)" : ""));
							}
							if (list != null)
							{
								ShowPlaylist(url, list, info == null);
							}
						}
					});
				}
				catch (InvalidOperationException)
				{
				}
			});
			thread.IsBackground = true;
			thread.Name = "Analyze video";
			thread.Start();
		}

		private void ShowMedia(string url, MediaInfo info)
		{
			media = info;
			mediaUrl = url;
			qualityBox.Items.Clear();
			foreach (MediaOption option in info.Options)
			{
				qualityBox.Items.Add(option);
			}
			qualityBox.SelectedIndex = 0;
			qualityBox.Enabled = true;
			string text = ((info.Duration > 0.0) ? ("  ·  " + Util.FormatDuration(info.Duration)) : "");
			videoStatus.ForeColor = Theme.Good;
			videoStatus.Text = "▶ " + info.Title + ((info.Site != null) ? ("  ·  " + info.Site) : "") + text;
			if (!string.IsNullOrEmpty(info.Title) && !info.Title.Equals("video", StringComparison.OrdinalIgnoreCase) && (string.IsNullOrEmpty(nameBox.Text) || nameBox.Text.Equals("video", StringComparison.OrdinalIgnoreCase)))
			{
				nameBox.Text = info.Title;
			}
			Ui.SetCueBanner(nameBox, "Automatic (video title)");
			UpdateSuggestedFolder();
		}

		private void ShowNoMedia(string message)
		{
			media = null;
			qualityBox.Items.Clear();
			qualityBox.Items.Add("(not a video: downloads the file directly)");
			qualityBox.SelectedIndex = 0;
			qualityBox.Enabled = false;
			videoStatus.ForeColor = ((message != null && message.StartsWith("No video")) ? Theme.Warn : Theme.Muted);
			videoStatus.Text = message ?? "For YouTube and other video sites, or .m3u8/.mpd streams, use \"Find Video\".";
		}

		private void ShowPlaylist(string url, PlaylistInfo info, bool check)
		{
			playlist = info;
			playlistUrl = url;
			playlistBox.Text = "Download all " + info.Entries.Count + " videos of \"" + Util.ShortenName(info.Title ?? "playlist", 60) + "\" (saved in their own folder)";
			playlistBox.Visible = true;
			if (playlistBox.Checked == check)
			{
				UpdatePlaylistChoices();
			}
			else
			{
				playlistBox.Checked = check;
			}
		}

		private void HidePlaylist()
		{
			playlist = null;
			playlistUrl = null;
			noVideoUrl = null;
			playlistBox.Visible = false;
			playlistBox.Checked = false;
		}

		private void UpdatePlaylistChoices()
		{
			if (playlist == null || !playlistBox.Checked || (media != null && mediaUrl == playlistUrl && media.Site != "playlist"))
			{
				return;
			}
			media = new MediaInfo
			{
				Title = playlist.Title,
				Site = "playlist",
				Options = PlaylistInfo.Choices()
			};
			mediaUrl = playlistUrl;
			qualityBox.Items.Clear();
			foreach (MediaOption option in media.Options)
			{
				qualityBox.Items.Add(option);
			}
			qualityBox.SelectedIndex = 0;
			qualityBox.Enabled = true;
			videoStatus.ForeColor = Theme.Good;
			videoStatus.Text = "▶ Playlist / folder: " + playlist.Title + "  ·  " + playlist.Entries.Count + " videos";
			UpdateSuggestedFolder();
		}

		private void UpdateSuggestedFolder()
		{
			if (folderEdited)
			{
				return;
			}
			MediaOption selectedOption = SelectedOption;
			string category;
			if (selectedOption != null)
			{
				category = (string.IsNullOrEmpty(selectedOption.AudioFormat) ? "Video" : "Music");
			}
			else
			{
				string text = nameBox.Text.Trim();
				if (text.Length == 0)
				{
					text = Util.FileNameFromUrl(urlBox.Text.Trim()) ?? "";
				}
				category = Categories.ForFileName(text);
			}
			settingFolder = true;
			folderBox.Text = Categories.FolderFor(settings, category);
			settingFolder = false;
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

		private void AcceptPlaylist(MediaOption choice, bool startNow)
		{
			if (!ComponentsForm.Ensure(this, settings, "Downloading videos", Tools.YtDlp, Tools.FFmpeg))
			{
				return;
			}
			string text = folderBox.Text.Trim();
			if (text.Length == 0)
			{
				text = Categories.FolderFor(settings, string.IsNullOrEmpty(choice.AudioFormat) ? "Video" : "Music");
			}
			string text2 = Util.SanitizeFileName(Util.ShortenName(playlist.Title ?? "Playlist", 80));
			string saveDir = Path.Combine(text, (text2.Length > 0) ? text2 : "Playlist");
			bool flag = playlistUrl == source.Url;
			int width = Math.Max(2, playlist.Entries.Count.ToString().Length);
			List<AddRequest> list = new List<AddRequest>();
			for (int i = 0; i < playlist.Entries.Count; i++)
			{
				PlaylistEntry playlistEntry = playlist.Entries[i];
				list.Add(new AddRequest
				{
					Url = playlistEntry.Url,
					Referrer = (flag ? source.Referrer : null),
					Cookies = (flag ? source.Cookies : null),
					UserAgent = (flag ? source.UserAgent : null),
					FileName = (string.IsNullOrWhiteSpace(playlistEntry.Title) ? null : ((i + 1).ToString().PadLeft(width, '0') + " - " + playlistEntry.Title)),
					SaveDir = saveDir,
					Media = true,
					Title = playlistEntry.Title,
					MediaChoice = choice
				});
			}
			Requests = list;
			Request = list[0];
			StartNow = startNow;
			base.DialogResult = DialogResult.OK;
		}

		private void Accept(bool startNow)
		{
			string text = urlBox.Text.Trim();
			if (!Util.IsSupportedUrl(text))
			{
				MessageBox.Show(this, "Please enter a valid http://, https://, ftp:// or ftps:// address.", Text, MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
				urlBox.Focus();
				return;
			}
			MediaOption mediaOption = ((mediaUrl == text) ? SelectedOption : null);
			if (playlist != null && playlistUrl == text && playlistBox.Visible && playlistBox.Checked && playlist.Entries.Count > 0)
			{
				AcceptPlaylist(mediaOption ?? Media.DefaultChoice, startNow);
				return;
			}
			bool flag3 = text == source.Url;
			bool flag4 = false;
			if (mediaOption == null && noVideoUrl == text && Media.IsGoogleDrive(text))
			{
				string text3 = Media.GoogleDriveDirectUrl(text);
				if (text3 != null)
				{
					text = text3;
					flag4 = true;
				}
			}
			bool flag = !flag4 && (mediaOption != null || (Util.IsHttpUrl(text) && WantsMedia(text)));
			bool flag2 = (HlsDownloader.IsHlsUrl(text) || HlsDownloader.IsSupportedPage(text)) && !Media.IsAvailable && (mediaOption == null || string.IsNullOrEmpty(mediaOption.AudioFormat));
			if (!flag || flag2 || ComponentsForm.Ensure(this, settings, "Downloading videos", Tools.YtDlp, Tools.FFmpeg))
			{
				string text2 = folderBox.Text.Trim();
				if (folderEdited && text2.Length == 0)
				{
					folderEdited = false;
				}
				Request = new AddRequest
				{
					Url = text,
					Referrer = (flag3 ? source.Referrer : null),
					Cookies = (flag3 ? source.Cookies : null),
					UserAgent = (flag3 ? source.UserAgent : null),
					FileName = nameBox.Text.Trim(),
					SaveDir = (folderEdited ? text2 : null),
					Media = flag,
					Title = ((media != null && mediaUrl == text) ? media.Title : (flag3 ? source.Title : null)),
					MediaChoice = mediaOption
				};
				StartNow = startNow;
				base.DialogResult = DialogResult.OK;
			}
		}
	}
}
