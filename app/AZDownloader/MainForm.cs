using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AZDownloader
{
	internal class MainForm : Form
	{
		private const int ColName = 0;

		private const int ColSize = 1;

		private const int ColProgress = 2;

		private const int ColStatus = 3;

		private const int ColSpeed = 4;

		private const int ColLeft = 5;

		private const int ColAdded = 6;

		private readonly Settings settings;

		private readonly DownloadManager manager;

		private readonly BrowserBridge bridge;

		private readonly FileIcons icons = new FileIcons();

		private readonly Dictionary<string, ListViewItem> rows = new Dictionary<string, ListViewItem>();

		private readonly Dictionary<string, DetailsForm> detailWindows = new Dictionary<string, DetailsForm>();

		private readonly string[] startupArgs;

		private BufferedListView list;

		private TreeView tree;

		private SplitContainer split;

		private ToolStripStatusLabel countsLabel;

		private ToolStripStatusLabel speedLabel;

		private ToolStripStatusLabel bridgeLabel;

		private NotifyIcon tray;

		private Timer timer;

		private ToolStripMenuItem shutdownWhenDone;

		private readonly List<ToolStripItem> needsSelection = new List<ToolStripItem>();

		private readonly List<ToolStripItem> needsResumable = new List<ToolStripItem>();

		private readonly List<ToolStripItem> needsPausable = new List<ToolStripItem>();

		private readonly List<ToolStripItem> needsCompleted = new List<ToolStripItem>();

		private string filter = "All";

		private bool allowShow;

		private bool initialized;

		private ConverterForm converter;

		private string lastClipboardText;

		private bool exiting;

		private bool trayHintShown;

		private DownloadItem lastCompleted;

		public MainForm(string[] args)
		{
			startupArgs = args;
			allowShow = !args.Contains("--tray");
			settings = Settings.Load();
			settings.Save();
			Media.BrowserForSignIns = settings.CookiesFromBrowser;
			Media.CookiesFile = settings.CookiesFile ?? "";
			YtDlpUpdater.Enabled = settings.AutoUpdateVideoEngine;
			Theme.Init(!settings.LightTheme);
			Text = "A-Z Downloader";
			Font = Ui.Font;
			base.Icon = Ui.AppIcon;
			base.AutoScaleMode = AutoScaleMode.None;
			base.ClientSize = new Size(Ui.S(1100), Ui.S(640));
			MinimumSize = new Size(Ui.S(640), Ui.S(360));
			base.StartPosition = FormStartPosition.CenterScreen;
			manager = new DownloadManager(settings);
			manager.ItemsChanged += RebuildList;
			manager.ItemFinished += OnItemFinished;
			manager.ItemStarted += OnItemStarted;
			Action<AddRequest> onAdd = delegate(AddRequest req)
			{
				BeginInvoke((Action)delegate
				{
					OnBrowserAdd(req);
				});
			};
			bridge = new BrowserBridge(onAdd, delegate
			{
				BeginInvoke(new Action(ShowFromTray));
			}, delegate
			{
				BeginInvoke((Action)delegate
				{
					exiting = true;
					Close();
				});
			}, delegate(string[] files)
			{
				BeginInvoke((Action)delegate
				{
					ShowConverter(files);
				});
			}, () => (bool)Invoke(new Func<bool>(ConfirmPairing)), () => settings.BridgeToken);
			BuildLayout();
			BuildTray();
			timer = new Timer
			{
				Interval = 1000
			};
			timer.Tick += delegate
			{
				OnTimer();
			};
			timer.Start();
		}

		private void BuildLayout()
		{
			SuspendLayout();
			MenuStrip menuStrip = new MenuStrip();
			ToolStripMenuItem toolStripMenuItem = new ToolStripMenuItem("&Tasks");
			toolStripMenuItem.DropDownItems.Add(MenuItem("&Add URL...", Keys.N | Keys.Control, delegate
			{
				ShowAddDialog(new AddRequest());
			}));
			toolStripMenuItem.DropDownItems.Add(new ToolStripSeparator());
			toolStripMenuItem.DropDownItems.Add(MenuItem("E&xit", Keys.None, delegate
			{
				ExitApp();
			}));
			ToolStripMenuItem toolStripMenuItem2 = new ToolStripMenuItem("&Downloads");
			AddDownloadCommands(toolStripMenuItem2.DropDownItems);
			ToolStripMenuItem toolStripMenuItem3 = new ToolStripMenuItem("T&ools");
			toolStripMenuItem3.DropDownItems.Add(MenuItem("Audio && Video &Converter...", Keys.K | Keys.Control, delegate
			{
				ShowConverter(null);
			}));
			toolStripMenuItem3.DropDownItems.Add(MenuItem("&Components (video support, FFmpeg)...", Keys.None, delegate
			{
				ShowComponents();
			}));
			toolStripMenuItem3.DropDownItems.Add(MenuItem("&Update video engine (yt-dlp) now", Keys.F5 | Keys.Control, delegate
			{
				UpdateEngineNow();
			}));
			toolStripMenuItem3.DropDownItems.Add(MenuItem("Check for &app update now", Keys.None, delegate
			{
				CheckAppUpdateNow();
			}));
			toolStripMenuItem3.DropDownItems.Add(new ToolStripSeparator());
			toolStripMenuItem3.DropDownItems.Add(MenuItem("&Options...", Keys.None, delegate
			{
				ShowOptions(0);
			}));
			toolStripMenuItem3.DropDownItems.Add(MenuItem("&Scheduler...", Keys.None, delegate
			{
				ShowOptions(2);
			}));
			toolStripMenuItem3.DropDownItems.Add(MenuItem("&Browser integration...", Keys.None, delegate
			{
				ShowBrowserHelp();
			}));
			toolStripMenuItem3.DropDownItems.Add(new ToolStripSeparator());
			shutdownWhenDone = new ToolStripMenuItem("Shut down the computer when downloads finish")
			{
				CheckOnClick = true
			};
			toolStripMenuItem3.DropDownItems.Add(shutdownWhenDone);
			ToolStripMenuItem toolStripMenuItem4 = new ToolStripMenuItem("&Help");
			toolStripMenuItem4.DropDownItems.Add(MenuItem("Open &log folder", Keys.None, delegate
			{
				try
				{
					System.IO.Directory.CreateDirectory(Log.Folder);
					System.Diagnostics.Process.Start("explorer.exe", "\"" + Log.Folder + "\"");
				}
				catch (Exception)
				{
				}
			}));
			toolStripMenuItem4.DropDownItems.Add(MenuItem("&About", Keys.None, delegate
			{
				ShowAbout();
			}));
			menuStrip.Items.AddRange(new ToolStripItem[4] { toolStripMenuItem, toolStripMenuItem2, toolStripMenuItem3, toolStripMenuItem4 });
			base.MainMenuStrip = menuStrip;
			ToolStrip toolStrip = new ToolStrip();
			toolStrip.GripStyle = ToolStripGripStyle.Hidden;
			toolStrip.ImageScalingSize = new Size(Ui.S(16), Ui.S(16));
			toolStrip.Padding = new Padding(Ui.S(6), Ui.S(4), Ui.S(6), Ui.S(4));
			toolStrip.RenderMode = (Theme.Dark ? ToolStripRenderMode.ManagerRenderMode : ToolStripRenderMode.System);
			ToolStrip toolStrip2 = toolStrip;
			toolStrip2.Items.Add(ToolButton("＋  Add URL", delegate
			{
				ShowAddDialog(new AddRequest());
			}));
			toolStrip2.Items.Add(new ToolStripSeparator());
			needsResumable.Add(toolStrip2.Items[toolStrip2.Items.Add(ToolButton("▶  Resume", delegate
			{
				ForSelected(manager.Resume);
			}))]);
			needsPausable.Add(toolStrip2.Items[toolStrip2.Items.Add(ToolButton("❚❚  Pause", delegate
			{
				ForSelected(manager.Pause);
			}))]);
			toolStrip2.Items.Add(ToolButton("❚❚  Pause All", delegate
			{
				manager.PauseAll();
			}));
			toolStrip2.Items.Add(ToolButton("▶  Resume All", delegate
			{
				manager.ResumeAll();
			}));
			toolStrip2.Items.Add(new ToolStripSeparator());
			needsSelection.Add(toolStrip2.Items[toolStrip2.Items.Add(ToolButton("✕  Delete", delegate
			{
				DeleteSelected();
			}))]);
			toolStrip2.Items.Add(ToolButton("✓  Clear Completed", delegate
			{
				DeleteCompleted();
			}));
			toolStrip2.Items.Add(new ToolStripSeparator());
			toolStrip2.Items.Add(ToolButton("⇄  Converter", delegate
			{
				ShowConverter(null);
			}));
			toolStrip2.Items.Add(ToolButton("⚙  Options", delegate
			{
				ShowOptions(0);
			}));
			toolStrip2.Items.Add(ToolButton("◷  Scheduler", delegate
			{
				ShowOptions(2);
			}));
			tree = new TreeView
			{
				Dock = DockStyle.Fill,
				HideSelection = false,
				FullRowSelect = true,
				ShowLines = false,
				BorderStyle = BorderStyle.None,
				ItemHeight = Ui.S(30),
				Indent = Ui.S(14)
			};
			tree.Font = new Font(Ui.Font.FontFamily, 9.75f);
			TreeNode treeNode = tree.Nodes.Add("All", "All Downloads");
			string[] all = Categories.All;
			foreach (string text in all)
			{
				treeNode.Nodes.Add(text, text);
			}
			tree.Nodes.Add("Unfinished", "Unfinished");
			tree.Nodes.Add("Finished", "Finished");
			treeNode.Expand();
			tree.SelectedNode = treeNode;
			tree.AfterSelect += delegate(object s, TreeViewEventArgs e)
			{
				filter = e.Node.Name;
				RebuildList();
			};
			list = new BufferedListView
			{
				Dock = DockStyle.Fill,
				View = View.Details,
				FullRowSelect = true,
				HideSelection = false,
				OwnerDraw = true,
				BorderStyle = BorderStyle.None,
				SmallImageList = icons.List
			};
			list.Columns.Add("File Name", Ui.S(250));
			list.Columns.Add("Size", Ui.S(75), HorizontalAlignment.Right);
			list.Columns.Add("Progress", Ui.S(130));
			list.Columns.Add("Status", Ui.S(190));
			list.Columns.Add("Speed", Ui.S(80), HorizontalAlignment.Right);
			list.Columns.Add("Time Left", Ui.S(75), HorizontalAlignment.Right);
			list.Columns.Add("Added", Ui.S(115));
			list.ShowItemToolTips = true;
			list.Resize += delegate
			{
				FitNameColumn();
			};
			list.DrawColumnHeader += delegate(object s, DrawListViewColumnHeaderEventArgs e)
			{
				e.DrawDefault = true;
			};
			list.DrawSubItem += DrawSubItem;
			list.DoubleClick += delegate
			{
				OpenSelected();
			};
			list.SelectedIndexChanged += delegate
			{
				UpdateCommands();
			};
			list.KeyDown += delegate(object s, KeyEventArgs e)
			{
				if (e.KeyCode == Keys.Delete)
				{
					DeleteSelected();
				}
				else if (e.KeyCode == Keys.Enter)
				{
					OpenSelected();
				}
				else if (e.KeyCode == Keys.A && e.Control)
				{
					foreach (ListViewItem item in list.Items)
					{
						item.Selected = true;
					}
				}
			};
			ContextMenuStrip contextMenuStrip = new ContextMenuStrip();
			AddDownloadCommands(contextMenuStrip.Items);
			contextMenuStrip.Opening += delegate
			{
				UpdateCommands();
			};
			list.ContextMenuStrip = contextMenuStrip;
			split = new SplitContainer
			{
				Dock = DockStyle.Fill,
				FixedPanel = FixedPanel.Panel1
			};
			split.Panel1.Controls.Add(tree);
			split.Panel2.Controls.Add(list);
			StatusStrip statusStrip = new StatusStrip();
			countsLabel = new ToolStripStatusLabel
			{
				Spring = true,
				TextAlign = ContentAlignment.MiddleLeft
			};
			speedLabel = new ToolStripStatusLabel();
			bridgeLabel = new ToolStripStatusLabel
			{
				BorderSides = ToolStripStatusLabelBorderSides.Left
			};
			statusStrip.Items.AddRange(new ToolStripItem[3] { countsLabel, speedLabel, bridgeLabel });
			Control header = BuildHeader();
			base.Controls.Add(split);
			base.Controls.Add(toolStrip2);
			base.Controls.Add(header);
			base.Controls.Add(menuStrip);
			base.Controls.Add(statusStrip);
			Theme.Apply(this);
			if (Theme.Dark)
			{
				split.Panel1.BackColor = Theme.Back;
				tree.BackColor = Theme.Back;
				header.BackColor = Theme.Surface;
				quickUrl.BackColor = Theme.Raised;
				Theme.AccentButton(quickGo);
			}
			ResumeLayout(performLayout: true);
		}

		private TextBox quickUrl;

		private Button quickGo;

		// The big "paste any link" bar at the top: one place for YouTube, Drive, playlists and plain files.
		private Control BuildHeader()
		{
			Panel panel = new Panel
			{
				Dock = DockStyle.Top,
				Height = Ui.S(78),
				Padding = new Padding(Ui.S(16), Ui.S(12), Ui.S(16), Ui.S(12))
			};
			panel.Paint += delegate(object s, PaintEventArgs e)
			{
				using (Pen pen = new Pen(Theme.Border))
				{
					e.Graphics.DrawLine(pen, 0, panel.Height - 1, panel.Width, panel.Height - 1);
				}
			};
			TableLayoutPanel tableLayoutPanel = new TableLayoutPanel
			{
				Dock = DockStyle.Fill,
				ColumnCount = 3,
				RowCount = 1,
				Margin = Padding.Empty,
				BackColor = Color.Transparent
			};
			tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Ui.S(240)));
			tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
			tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Ui.S(140)));
			tableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
			Panel brand = new Panel
			{
				Width = Ui.S(230),
				Dock = DockStyle.Fill,
				Margin = new Padding(0, 0, Ui.S(12), 0),
				BackColor = Color.Transparent
			};
			brand.Paint += delegate(object s, PaintEventArgs e)
			{
				e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
				int num = Ui.S(38);
				Rectangle rect = new Rectangle(0, (brand.Height - num) / 2, num, num);
				using (System.Drawing.Drawing2D.LinearGradientBrush brush = new System.Drawing.Drawing2D.LinearGradientBrush(rect, Color.FromArgb(47, 129, 247), Color.FromArgb(137, 87, 229), 45f))
				{
					using (System.Drawing.Drawing2D.GraphicsPath path = Theme.Rounded(rect, Ui.S(9)))
					{
						e.Graphics.FillPath(brush, path);
					}
				}
				using (Font font = new Font("Segoe UI", 10.5f, FontStyle.Bold))
				{
					TextRenderer.DrawText(e.Graphics, "A–Z", font, rect, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
				}
				using (Font font2 = new Font("Segoe UI Semibold", 12.5f))
				{
					TextRenderer.DrawText(e.Graphics, "A-Z Downloader", font2, new Point(num + Ui.S(10), rect.Top - Ui.S(2)), Theme.Text);
				}
				using (Font font3 = new Font("Segoe UI", 8.25f))
				{
					TextRenderer.DrawText(e.Graphics, "Videos · Playlists · Drive · Files", font3, new Point(num + Ui.S(11), rect.Top + Ui.S(21)), Theme.Muted);
				}
			};
			quickUrl = new TextBox
			{
				Dock = DockStyle.None,
				Anchor = (AnchorStyles.Left | AnchorStyles.Right),
				Font = new Font("Segoe UI", 11.25f),
				Margin = new Padding(0, Ui.S(2), Ui.S(10), 0)
			};
			Ui.SetCueBanner(quickUrl, "Paste any link — YouTube, Google Drive, Facebook, a playlist/folder, or a file URL… then press Enter");
			quickUrl.KeyDown += delegate(object s, KeyEventArgs e)
			{
				if (e.KeyCode == Keys.Return)
				{
					e.SuppressKeyPress = true;
					QuickAdd();
				}
			};
			quickGo = new Button
			{
				Text = "⬇  Download",
				AutoSize = false,
				Size = new Size(Ui.S(140), Ui.S(34)),
				Anchor = AnchorStyles.Right,
				Margin = Padding.Empty
			};
			quickGo.Click += delegate
			{
				QuickAdd();
			};
			tableLayoutPanel.Controls.Add(brand, 0, 0);
			tableLayoutPanel.Controls.Add(quickUrl, 1, 0);
			tableLayoutPanel.Controls.Add(quickGo, 2, 0);
			panel.Controls.Add(tableLayoutPanel);
			return panel;
		}

		private void QuickAdd()
		{
			string text = quickUrl.Text.Trim();
			if (text.Length == 0)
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
			if (text.Length > 0 && !text.Contains("://"))
			{
				text = "https://" + text;
			}
			quickUrl.Text = "";
			ShowAddDialog(new AddRequest
			{
				Url = ((text.Length > 0) ? text : null)
			});
		}

		private void UpdateEngineNow()
		{
			UpdateForm form = new UpdateForm("Update video engine");
			form.Show(this);
			form.SetStatus("Updating the video engine (yt-dlp)…", -1, "Asking GitHub for the newest yt-dlp. This usually takes 5-30 seconds.");
			System.Threading.Thread thread = new System.Threading.Thread((System.Threading.ThreadStart)delegate
			{
				string before = Tools.GetVersion(Tools.YtDlp) ?? "not installed";
				bool enabled = YtDlpUpdater.Enabled;
				YtDlpUpdater.Enabled = true;
				bool changed = YtDlpUpdater.TryUpdate(afterFailure: false);
				YtDlpUpdater.Enabled = enabled;
				string after = Tools.GetVersion(Tools.YtDlp) ?? "not installed";
				string result = YtDlpUpdater.LastResult ?? "";
				bool ok = changed || result.IndexOf("up to date", StringComparison.OrdinalIgnoreCase) >= 0;
				form.Finish(changed ? ("Updated: yt-dlp " + before + " → " + after) : (ok ? ("Already up to date: yt-dlp " + after) : "Couldn't update yt-dlp"), ok ? "Videos will use this version from now on." : result, ok);
			});
			thread.IsBackground = true;
			thread.Start();
		}

		// "Check for app update now": a window answers at once and shows each step and the download %.
		private void CheckAppUpdateNow()
		{
			UpdateForm form = new UpdateForm("A-Z Downloader update");
			form.Show(this);
			form.SetStatus("Checking for a new version…", -1, "Installed: " + Program.Version + "   ·   Source: github.com/" + settings.UpdateRepo);
			bool finished = false;
			Timer poll = new Timer
			{
				Interval = 300
			};
			poll.Tick += delegate
			{
				if (finished || form.IsDisposed)
				{
					poll.Stop();
					poll.Dispose();
					return;
				}
				if (AppUpdater.Working && !string.IsNullOrEmpty(AppUpdater.Status))
				{
					form.SetStatus(AppUpdater.Status, AppUpdater.Percent);
				}
			};
			poll.Start();
			System.Threading.Thread thread = new System.Threading.Thread((System.Threading.ThreadStart)delegate
			{
				try
				{
					if (!settings.AutoUpdateApp)
					{
						settings.AutoUpdateApp = true;
					}
					AppUpdater.Release release = AppUpdater.CheckApp(settings, force: true);
					finished = true;
					if (release == null)
					{
						form.Finish("You have the latest version (" + Program.Version + ").", "Nothing to install. The app keeps checking by itself every week.", ok: true);
						return;
					}
					form.Finish("Version " + release.Version + " is downloaded and verified.", (manager.ActiveCount > 0) ? "Downloads in progress will pause and resume after the update. The app restarts by itself." : "The app closes, installs it and opens again by itself (about 10-20 seconds).", ok: true, "Install now", delegate
					{
						form.SetStatus("Installing version " + release.Version + "…", -1, "The app will close and reopen by itself.");
						InstallRelease(release);
					});
				}
				catch (Exception ex)
				{
					finished = true;
					form.Finish("Update check failed", ex.Message + "\nCheck the internet connection and try again.", ok: false);
				}
			});
			thread.IsBackground = true;
			thread.Start();
		}

		private void InstallRelease(AppUpdater.Release release)
		{
			try
			{
				manager.PauseAll();
				manager.Save();
				string text = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
				System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(release.SetupPath, "/S /run /D=" + text)
				{
					UseShellExecute = false
				});
				exiting = true;
				Close();
			}
			catch (Exception ex)
			{
				MessageBox.Show(this, "The update could not be started: " + ex.Message, "A-Z Downloader", MessageBoxButtons.OK, MessageBoxIcon.Warning);
			}
		}

		private void AddDownloadCommands(ToolStripItemCollection items)
		{
			needsCompleted.Add(items[items.Add(MenuItem("&Open", Keys.None, delegate
			{
				OpenSelected();
			}))]);
			needsSelection.Add(items[items.Add(MenuItem("Open &Folder", Keys.None, delegate
			{
				ForSelected(delegate(DownloadItem i)
				{
					ShowInFolder(i);
				});
			}))]);
			needsCompleted.Add(items[items.Add(MenuItem("Con&vert...", Keys.None, delegate
			{
				ShowConverter(from i in SelectedItems()
					where i.Status == DownloadStatus.Completed
					select i.FullPath);
			}))]);
			items.Add(new ToolStripSeparator());
			needsResumable.Add(items[items.Add(MenuItem("&Resume", Keys.None, delegate
			{
				ForSelected(manager.Resume);
			}))]);
			needsPausable.Add(items[items.Add(MenuItem("&Pause", Keys.None, delegate
			{
				ForSelected(manager.Pause);
			}))]);
			items.Add(MenuItem("Pause &All", Keys.None, delegate
			{
				manager.PauseAll();
			}));
			items.Add(MenuItem("Resume A&ll", Keys.None, delegate
			{
				manager.ResumeAll();
			}));
			items.Add(new ToolStripSeparator());
			needsSelection.Add(items[items.Add(MenuItem("&Delete...", Keys.None, delegate
			{
				DeleteSelected();
			}))]);
			items.Add(MenuItem("Delete &Completed", Keys.None, delegate
			{
				DeleteCompleted();
			}));
			items.Add(new ToolStripSeparator());
			needsSelection.Add(items[items.Add(MenuItem("Copy &URL", Keys.None, delegate
			{
				CopyUrls();
			}))]);
			needsSelection.Add(items[items.Add(MenuItem("&Details", Keys.None, delegate
			{
				ForSelected(ShowDetails);
			}))]);
		}

		private void FitNameColumn()
		{
			int num = 0;
			for (int i = 1; i < list.Columns.Count; i++)
			{
				num += list.Columns[i].Width;
			}
			int num2 = list.ClientSize.Width - num - 1;
			if (num2 >= Ui.S(150) && list.Columns[0].Width != num2)
			{
				list.Columns[0].Width = num2;
			}
		}

		private static ToolStripMenuItem MenuItem(string text, Keys keys, EventHandler click)
		{
			ToolStripMenuItem toolStripMenuItem = new ToolStripMenuItem(text, null, click);
			if (keys != Keys.None)
			{
				toolStripMenuItem.ShortcutKeys = keys;
			}
			return toolStripMenuItem;
		}

		private static ToolStripButton ToolButton(string text, EventHandler click)
		{
			ToolStripButton toolStripButton = new ToolStripButton(text, null, click);
			toolStripButton.DisplayStyle = ToolStripItemDisplayStyle.Text;
			toolStripButton.Padding = new Padding(Ui.S(6), Ui.S(2), Ui.S(6), Ui.S(2));
			return toolStripButton;
		}

		private void BuildTray()
		{
			ContextMenuStrip contextMenuStrip = new ContextMenuStrip();
			contextMenuStrip.Items.Add("Open A-Z Downloader", null, delegate
			{
				ShowFromTray();
			});
			contextMenuStrip.Items.Add("Add URL...", null, delegate
			{
				ShowAddDialog(new AddRequest());
			});
			contextMenuStrip.Items.Add("Pause All", null, delegate
			{
				manager.PauseAll();
			});
			contextMenuStrip.Items.Add(new ToolStripSeparator());
			contextMenuStrip.Items.Add("Exit", null, delegate
			{
				ExitApp();
			});
			((ToolStripMenuItem)contextMenuStrip.Items[0]).Font = new Font(contextMenuStrip.Font, FontStyle.Bold);
			tray = new NotifyIcon
			{
				Icon = base.Icon,
				Text = "A-Z Downloader",
				ContextMenuStrip = contextMenuStrip,
				Visible = true
			};
			tray.DoubleClick += delegate
			{
				ShowFromTray();
			};
			tray.BalloonTipClicked += delegate
			{
				if (lastCompleted != null)
				{
					ShowInFolder(lastCompleted);
				}
			};
		}

		protected override void SetVisibleCore(bool value)
		{
			if (!allowShow)
			{
				value = false;
				if (!base.IsHandleCreated)
				{
					CreateHandle();
				}
				Initialize();
			}
			base.SetVisibleCore(value);
		}

		protected override void OnLoad(EventArgs e)
		{
			base.OnLoad(e);
			Initialize();
		}

		protected override void OnShown(EventArgs e)
		{
			base.OnShown(e);
			try
			{
				split.SplitterDistance = Ui.S(170);
			}
			catch (Exception)
			{
			}
		}

		private void Initialize()
		{
			if (initialized)
			{
				return;
			}
			initialized = true;
			try
			{
				split.SplitterDistance = Ui.S(170);
			}
			catch (Exception)
			{
			}
			FitNameColumn();
			StartBridge();
			RebuildList();
			manager.Pump();
			AppUpdater.UserBusy = () => manager.ActiveCount > 0 || DateTime.UtcNow - AnalyzeCache.LastRequestUtc < TimeSpan.FromMinutes(3);
			Log.Write("started (yt-dlp " + (Tools.IsInstalled(Tools.YtDlp) ? "installed" : "missing") + ", update source " + settings.UpdateRepo + ")");
			YtDlpUpdater.StartDailyCheck();
			StartUpdateLoop();
			if (startupArgs.Contains("--updated"))
			{
				BeginInvoke((Action)delegate
				{
					tray.ShowBalloonTip(4000, "A-Z Downloader updated", "Now running version " + Program.Version + ". Reload the browser extension if Chrome asks.", ToolTipIcon.Info);
				});
			}
			string[] convert = Program.ConvertArgs(startupArgs);
			if (convert != null)
			{
				BeginInvoke((Action)delegate
				{
					ShowConverter(convert);
				});
			}
			string url = startupArgs.FirstOrDefault(Util.IsSupportedUrl);
			if (url != null)
			{
				BeginInvoke((Action)delegate
				{
					ShowAddDialog(new AddRequest
					{
						Url = url
					});
				});
			}
		}

		protected override void OnHandleCreated(EventArgs e)
		{
			base.OnHandleCreated(e);
			Initialize();
			try
			{
				NativeMethods.AddClipboardFormatListener(base.Handle);
			}
			catch (Exception)
			{
			}
		}

		protected override void OnHandleDestroyed(EventArgs e)
		{
			try
			{
				NativeMethods.RemoveClipboardFormatListener(base.Handle);
			}
			catch (Exception)
			{
			}
			base.OnHandleDestroyed(e);
		}

		protected override void WndProc(ref Message m)
		{
			if (m.Msg == 797)
			{
				BeginInvoke(new Action(CheckClipboard));
			}
			base.WndProc(ref m);
		}

		protected override void OnFormClosing(FormClosingEventArgs e)
		{
			if (!exiting && settings.MinimizeToTray && e.CloseReason == CloseReason.UserClosing)
			{
				e.Cancel = true;
				Hide();
				if (!trayHintShown)
				{
					trayHintShown = true;
					tray.ShowBalloonTip(4000, "A-Z Downloader", "Still running in the notification area so browser downloads keep working. Right-click the icon to exit.", ToolTipIcon.Info);
				}
			}
			else
			{
				timer.Stop();
				manager.Shutdown(3000);
				bridge.Stop();
				settings.Save();
				tray.Visible = false;
				base.OnFormClosing(e);
			}
		}

		private AppUpdater.Release pendingUpdate;

		// Background upkeep: app updates weekly (or right away after repeated failures), FFmpeg/Deno monthly.
		private void StartUpdateLoop()
		{
			System.Threading.Thread thread = new System.Threading.Thread((System.Threading.ThreadStart)delegate
			{
				System.Threading.Thread.Sleep(60000);
				while (true)
				{
					CheckForUpdate(force: false, report: false);
					try
					{
						AppUpdater.UpdateComponentsMonthly(settings, () => manager.ActiveCount == 0);
					}
					catch (Exception)
					{
					}
					System.Threading.Thread.Sleep(TimeSpan.FromHours(6));
				}
			});
			thread.IsBackground = true;
			thread.Name = "Updates";
			thread.Start();
		}

		private void CheckForUpdate(bool force, bool report)
		{
			string message = null;
			try
			{
				AppUpdater.Release release = AppUpdater.CheckApp(settings, force);
				if (release != null)
				{
					BeginInvoke((Action)delegate
					{
						pendingUpdate = release;
						tray.ShowBalloonTip(4000, "A-Z Downloader " + release.Version + " is ready", "It installs by itself when no download is running (the app restarts).", ToolTipIcon.Info);
						TryInstallPending();
					});
					return;
				}
				message = (string.IsNullOrWhiteSpace(settings.UpdateRepo) ? "No update source is set (Options > Connection > Update source)." : ("You have the latest version (" + Program.Version + ")."));
			}
			catch (Exception ex)
			{
				message = "Update check failed: " + ex.Message;
			}
			if (report)
			{
				try
				{
					BeginInvoke((Action)delegate
					{
						MessageBox.Show(this, message, "A-Z Downloader", MessageBoxButtons.OK, MessageBoxIcon.Information);
					});
				}
				catch (Exception)
				{
				}
			}
		}

		// Installs a downloaded update once nothing is downloading and no window is open.
		private void TryInstallPending()
		{
			if (pendingUpdate == null || manager.ActiveCount > 0 || Application.OpenForms.Count > 1)
			{
				return;
			}
			AppUpdater.Release release = pendingUpdate;
			pendingUpdate = null;
			try
			{
				tray.ShowBalloonTip(3000, "Updating A-Z Downloader", "Installing version " + release.Version + "; the app restarts by itself.", ToolTipIcon.Info);
				manager.Save();
				string text = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
				System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(release.SetupPath, "/S /run /D=" + text)
				{
					UseShellExecute = false
				});
				exiting = true;
				Close();
			}
			catch (Exception ex)
			{
				tray.ShowBalloonTip(4000, "Update not installed", ex.Message, ToolTipIcon.Warning);
			}
		}

		private void ExitApp()
		{
			if (manager.ActiveCount > 0)
			{
				ShowFromTray();
				if (MessageBox.Show(this, "Downloads in progress will be paused and can be resumed next time. Exit now?", "A-Z Downloader", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
				{
					return;
				}
			}
			exiting = true;
			Close();
		}

		private void ShowFromTray()
		{
			allowShow = true;
			Show();
			if (base.WindowState == FormWindowState.Minimized)
			{
				base.WindowState = FormWindowState.Normal;
			}
			Activate();
		}

		private bool ConfirmPairing()
		{
			Form form = new Form();
			form.TopMost = true;
			form.ShowInTaskbar = false;
			form.StartPosition = FormStartPosition.CenterScreen;
			form.Size = new Size(1, 1);
			form.FormBorderStyle = FormBorderStyle.None;
			form.Opacity = 0.0;
			try
			{
				tray.ShowBalloonTip(8000, "Allow the browser extension?", "A-Z Downloader is asking whether the browser may connect. Click Yes in its window.", ToolTipIcon.Info);
			}
			catch (Exception)
			{
			}
			using (Form form2 = form)
			{
				form2.Show();
				form2.Activate();
				NativeMethods.ForceForeground(form2.Handle);
				return MessageBox.Show(form2, "A browser extension wants to connect to A-Z Downloader so it can send downloads to it.\n\nAllow it only if you just installed or reloaded the A-Z Downloader extension in your browser.", "A-Z Downloader", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
			}
		}

		private void StartBridge()
		{
			if (bridge.Start(settings.BridgePort))
			{
				bridgeLabel.Text = "Browser integration: port " + bridge.Port;
			}
			else
			{
				bridgeLabel.Text = "Browser integration off (port " + settings.BridgePort + " busy)";
			}
		}

		private bool Matches(DownloadItem item)
		{
			switch (filter)
			{
			case "All":
				return true;
			case "Unfinished":
				return item.Status != DownloadStatus.Completed;
			case "Finished":
				return item.Status == DownloadStatus.Completed;
			default:
				return item.Category == filter;
			}
		}

		private void RebuildList()
		{
			HashSet<string> hashSet = new HashSet<string>(from i in SelectedItems()
				select i.Id);
			list.BeginUpdate();
			list.Items.Clear();
			rows.Clear();
			foreach (DownloadItem item in manager.Items.Where(Matches))
			{
				ListViewItem listViewItem = new ListViewItem(new string[7]);
				listViewItem.Tag = item;
				ListViewItem listViewItem2 = listViewItem;
				rows[item.Id] = listViewItem2;
				list.Items.Add(listViewItem2);
				listViewItem2.Selected = hashSet.Contains(item.Id);
			}
			list.EndUpdate();
			RefreshRows();
		}

		private void RefreshRows()
		{
			if (manager.Items.Count(Matches) != rows.Count || rows.Values.Any((ListViewItem r) => !Matches((DownloadItem)r.Tag)))
			{
				RebuildList();
				return;
			}
			list.BeginUpdate();
			foreach (ListViewItem value in rows.Values)
			{
				DownloadItem downloadItem = (DownloadItem)value.Tag;
				long downloaded = downloadItem.GetDownloaded();
				bool flag = downloadItem.Status == DownloadStatus.Downloading;
				SetText(value, 0, downloadItem.DisplayName);
				SetText(value, 1, (downloadItem.TotalSize > 0) ? Util.FormatSize(downloadItem.TotalSize) : "");
				SetText(value, 2, ProgressText(downloadItem, downloaded));
				string text = StatusText(downloadItem);
				SetText(value, 3, text);
				string text2 = downloadItem.DisplayName + "\n" + text;
				if (value.ToolTipText != text2)
				{
					value.ToolTipText = text2;
				}
				SetText(value, 4, flag ? Util.FormatSpeed(downloadItem.Speed) : "");
				SetText(value, 5, (flag && downloadItem.TotalSize > 0 && downloadItem.Speed > 0.0) ? Util.FormatDuration((double)(downloadItem.TotalSize - downloaded) / downloadItem.Speed) : "");
				SetText(value, 6, downloadItem.AddedAt.ToString("yyyy-MM-dd HH:mm"));
				string fileName = downloadItem.FileName ?? ((!downloadItem.IsMedia) ? Util.FileNameFromUrl(downloadItem.Url) : ((downloadItem.MediaChoice != null && !string.IsNullOrEmpty(downloadItem.MediaChoice.AudioFormat)) ? "a.mp3" : "v.mp4"));
				string text3 = icons.KeyFor(fileName);
				if (value.ImageKey != text3)
				{
					value.ImageKey = text3;
				}
			}
			list.EndUpdate();
		}

		private static void SetText(ListViewItem row, int column, string text)
		{
			if (row.SubItems[column].Text != text)
			{
				row.SubItems[column].Text = text;
			}
		}

		private static string ProgressText(DownloadItem item, long done)
		{
			if (item.Status == DownloadStatus.Completed)
			{
				return "100%";
			}
			if (item.TotalSize > 0)
			{
				return (100.0 * (double)done / (double)item.TotalSize).ToString("0.0") + "%";
			}
			if (done <= 0)
			{
				return "";
			}
			return Util.FormatSize(done);
		}

		public static string StatusText(DownloadItem item)
		{
			switch (item.Status)
			{
			case DownloadStatus.Queued:
				return "Queued";
			case DownloadStatus.Paused:
				return "Paused";
			case DownloadStatus.Stopped:
				return "Waiting";
			case DownloadStatus.Completed:
				return "Complete";
			case DownloadStatus.Error:
				return "Error: " + item.ErrorMessage;
			default:
			{
				if (item.StatusDetail != null)
				{
					return item.StatusDetail;
				}
				int connections = item.Connections;
				if (connections <= 0)
				{
					return "Connecting...";
				}
				return "Downloading (" + connections + ((connections == 1) ? " connection)" : " connections)");
			}
			}
		}

		private static Color StatusColor(DownloadStatus status)
		{
			switch (status)
			{
			case DownloadStatus.Completed:
				return Color.FromArgb(46, 160, 67);
			case DownloadStatus.Error:
				return Theme.Bad;
			case DownloadStatus.Downloading:
				return Theme.Accent;
			default:
				return Theme.Warn;
			}
		}

		private void DrawSubItem(object sender, DrawListViewSubItemEventArgs e)
		{
			if (e.ColumnIndex != 2)
			{
				if (e.ColumnIndex == 3 && e.Item.Tag is DownloadItem)
				{
					DownloadStatus status = ((DownloadItem)e.Item.Tag).Status;
					e.SubItem.ForeColor = ((status == DownloadStatus.Error) ? Theme.Bad : ((status == DownloadStatus.Completed) ? Theme.Good : ((status == DownloadStatus.Downloading) ? Theme.Accent : list.ForeColor)));
				}
				Theme.DrawCell(e, list);
				return;
			}
			DownloadItem downloadItem = (DownloadItem)e.Item.Tag;
			Ui.DrawProgressCell(e, list, downloadItem.GetProgress(), StatusColor(downloadItem.Status));
		}

		private List<DownloadItem> SelectedItems()
		{
			if (list == null)
			{
				return new List<DownloadItem>();
			}
			return (from ListViewItem r in list.SelectedItems
				select (DownloadItem)r.Tag).ToList();
		}

		private void ForSelected(Action<DownloadItem> action)
		{
			foreach (DownloadItem item in SelectedItems())
			{
				action(item);
			}
			RefreshRows();
			UpdateCommands();
		}

		private void UpdateCommands()
		{
			List<DownloadItem> list = SelectedItems();
			bool enabled = list.Count > 0;
			foreach (ToolStripItem item in needsSelection)
			{
				item.Enabled = enabled;
			}
			foreach (ToolStripItem item2 in needsResumable)
			{
				item2.Enabled = list.Any((DownloadItem d) => d.Status != DownloadStatus.Completed && d.Status != DownloadStatus.Downloading && d.Status != DownloadStatus.Queued);
			}
			foreach (ToolStripItem item3 in needsPausable)
			{
				item3.Enabled = list.Any((DownloadItem d) => d.Status == DownloadStatus.Downloading || d.Status == DownloadStatus.Queued);
			}
			foreach (ToolStripItem item4 in needsCompleted)
			{
				item4.Enabled = list.Count == 1 && list[0].Status == DownloadStatus.Completed;
			}
		}

		private void OnTimer()
		{
			if (bridge.Port == 0)
			{
				StartBridge();
			}
			manager.Tick();
			if (pendingUpdate != null)
			{
				TryInstallPending();
			}
			RefreshRows();
			UpdateCommands();
			int activeCount = manager.ActiveCount;
			int num = manager.Items.Count((DownloadItem i) => i.Status == DownloadStatus.Queued);
			int num2 = manager.Items.Count((DownloadItem i) => i.Status == DownloadStatus.Completed);
			countsLabel.Text = string.Format("{0} download{1}   ·   {2} active   ·   {3} queued   ·   {4} finished", manager.Items.Count, (manager.Items.Count == 1) ? "" : "s", activeCount, num, num2);
			string text = Util.FormatSpeed(manager.TotalSpeed);
			speedLabel.Text = ((text.Length > 0) ? ("Total: " + text) : "");
			if (settings.SpeedLimitKB > 0)
			{
				ToolStripStatusLabel toolStripStatusLabel = speedLabel;
				object text2 = toolStripStatusLabel.Text;
				toolStripStatusLabel.Text = string.Concat(text2, "  (limit ", settings.SpeedLimitKB, " KB/s)");
			}
			tray.Text = ((activeCount > 0) ? Truncate("A-Z Downloader - " + activeCount + " active " + text, 63) : "A-Z Downloader");
		}

		private static string Truncate(string s, int max)
		{
			if (s.Length > max)
			{
				return s.Substring(0, max);
			}
			return s;
		}

		private void ShowAddDialog(AddRequest request)
		{
			AddUrlForm dialog = new AddUrlForm(settings, request);
			try
			{
				if (!base.Visible)
				{
					dialog.StartPosition = FormStartPosition.CenterScreen;
					dialog.ShowInTaskbar = true;
					dialog.TopMost = true;
				}
				dialog.Shown += delegate
				{
					NativeMethods.ForceForeground(dialog.Handle);
					dialog.Activate();
				};
				if (dialog.ShowDialog(base.Visible ? this : null) != DialogResult.OK)
				{
					return;
				}
				try
				{
					if (dialog.Requests != null && dialog.Requests.Count > 1)
					{
						foreach (AddRequest request2 in dialog.Requests)
						{
							manager.Add(request2, dialog.StartNow);
						}
						tray.ShowBalloonTip(3000, dialog.Requests.Count + " videos added", (dialog.StartNow ? "Downloading into " : "Waiting in the list, saved to ") + dialog.Requests[0].SaveDir, ToolTipIcon.Info);
						return;
					}
					DownloadItem item = manager.Add(dialog.Request, dialog.StartNow);
					if (dialog.StartNow)
					{
						PopDownloadWindow(item);
					}
				}
				catch (ArgumentException ex)
				{
					MessageBox.Show(ex.Message, "A-Z Downloader", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
				}
			}
			finally
			{
				if (dialog != null)
				{
					((IDisposable)dialog).Dispose();
				}
			}
		}

		private void OnBrowserAdd(AddRequest request)
		{
			if (settings.ShowDialogForBrowser && !request.StartDirectly)
			{
				ShowAddDialog(request);
				return;
			}
			DownloadItem downloadItem = manager.Add(request, startNow: true);
			if (!PopDownloadWindow(downloadItem))
			{
				string text = ((request.MediaChoice != null && request.StartDirectly) ? ("\n" + request.MediaChoice.Label) : "");
				tray.ShowBalloonTip(3000, "Download started", downloadItem.DisplayName + text, ToolTipIcon.Info);
			}
		}

		private bool PopDownloadWindow(DownloadItem item)
		{
			if (!settings.ShowProgressWindow || item == null)
			{
				return false;
			}
			ShowDetails(item);
			if (detailWindows.TryGetValue(item.Id, out var value) && !value.IsDisposed)
			{
				value.PopToFront();
			}
			if (base.Visible)
			{
				Hide();
			}
			return true;
		}

		private void CheckClipboard()
		{
			if (!settings.MonitorClipboard)
			{
				return;
			}
			string text;
			try
			{
				if (!Clipboard.ContainsText())
				{
					return;
				}
				text = Clipboard.GetText().Trim();
			}
			catch (Exception)
			{
				return;
			}
			if (!(text == lastClipboardText))
			{
				lastClipboardText = text;
				if (text.Length <= 2048 && text.IndexOfAny(new char[3] { '\r', '\n', ' ' }) < 0 && Util.IsSupportedUrl(text) && (Categories.IsKnownFileUrl(text) || Media.IsStreamUrl(text)))
				{
					ShowAddDialog(new AddRequest
					{
						Url = text
					});
				}
			}
		}

		private void OpenSelected()
		{
			List<DownloadItem> list = SelectedItems();
			if (list.Count != 1)
			{
				return;
			}
			DownloadItem downloadItem = list[0];
			if (downloadItem.Status != DownloadStatus.Completed)
			{
				ShowDetails(downloadItem);
				return;
			}
			if (!File.Exists(downloadItem.FullPath))
			{
				MessageBox.Show(this, "The file was moved or deleted:\n" + downloadItem.FullPath, "A-Z Downloader", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
				return;
			}
			try
			{
				Util.OpenFile(downloadItem.FullPath);
			}
			catch (Exception ex)
			{
				MessageBox.Show(this, ex.Message, "A-Z Downloader");
			}
		}

		private static void ShowInFolder(DownloadItem item)
		{
			string text = ((item.Status == DownloadStatus.Completed) ? item.FullPath : item.TempPath);
			if (text == null)
			{
				text = Path.Combine(item.SaveDir ?? "", "x");
			}
			Util.ShowInFolder(text);
		}

		private void ShowDetails(DownloadItem item)
		{
			if (detailWindows.TryGetValue(item.Id, out var value) && !value.IsDisposed)
			{
				value.ShowAgain();
				return;
			}
			value = new DetailsForm(manager, item);
			value.Notify = delegate(string title, string text)
			{
				tray.ShowBalloonTip(4000, title, text, ToolTipIcon.Info);
			};
			value.OpenMainWindow = delegate
			{
				ShowFromTray();
				if (base.WindowState != FormWindowState.Maximized)
				{
					base.WindowState = FormWindowState.Maximized;
				}
				BringToFront();
			};
			value.FormClosed += delegate
			{
				detailWindows.Remove(item.Id);
			};
			detailWindows[item.Id] = value;
			value.Show();
			value.Activate();
		}

		private void OnItemStarted(DownloadItem item)
		{
			if (!settings.ShowProgressWindow || (detailWindows.TryGetValue(item.Id, out var value) && !value.IsDisposed))
			{
				return;
			}
			ShowDetails(item);
			if (base.Visible)
			{
				Hide();
				if (!trayHintShown)
				{
					trayHintShown = true;
					tray.ShowBalloonTip(4000, "A-Z Downloader", "Running in the notification area. Click \"Open A-Z Downloader\" in the progress window to see all downloads.", ToolTipIcon.Info);
				}
			}
		}

		private void DeleteSelected()
		{
			List<DownloadItem> list = SelectedItems();
			if (list.Count == 0)
			{
				return;
			}
			bool flag = list.Any((DownloadItem i) => i.Status == DownloadStatus.Completed);
			string text = ((list.Count == 1) ? ("\"" + list[0].DisplayName + "\"") : (list.Count + " downloads"));
			bool deleteFile = false;
			if (flag)
			{
				DialogResult dialogResult = MessageBox.Show(this, "Remove " + text + " from the list.\n\nAlso delete the downloaded files from disk?\n\nYes = remove and delete files\nNo = remove from list only", "A-Z Downloader", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
				if (dialogResult == DialogResult.Cancel)
				{
					return;
				}
				deleteFile = dialogResult == DialogResult.Yes;
			}
			else if (MessageBox.Show(this, "Remove " + text + " from the list? Partially downloaded data will be deleted.", "A-Z Downloader", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
			{
				return;
			}
			manager.Remove(list, deleteFile);
		}

		private void DeleteCompleted()
		{
			List<DownloadItem> list = manager.Items.Where((DownloadItem i) => i.Status == DownloadStatus.Completed).ToList();
			if (list.Count > 0)
			{
				manager.Remove(list, deleteFile: false);
			}
		}

		private void CopyUrls()
		{
			string text = string.Join(Environment.NewLine, from i in SelectedItems()
				select i.Url);
			if (text.Length != 0)
			{
				lastClipboardText = text;
				Clipboard.SetText(text);
			}
		}

		private void ShowOptions(int tab)
		{
			using (SettingsForm settingsForm = new SettingsForm(settings, tab))
			{
				if (settingsForm.ShowDialog(this) == DialogResult.OK)
				{
					int bridgePort = settings.BridgePort;
					settings.CopyFrom(settingsForm.Result);
					settings.Save();
					Media.BrowserForSignIns = settings.CookiesFromBrowser;
					Media.BrowserCookiesBroken = false;
					Media.CookiesFile = settings.CookiesFile ?? "";
					YtDlpUpdater.Enabled = settings.AutoUpdateVideoEngine;
					manager.Limiter.LimitKB = settings.SpeedLimitKB;
					manager.Pump();
					if (settings.BridgePort != bridgePort || !bridge.IsRunning)
					{
						StartBridge();
					}
					Program.SetStartWithWindows(settings.StartWithWindows);
				}
			}
		}

		private void ShowConverter(IEnumerable<string> files)
		{
			if (converter != null && !converter.IsDisposed)
			{
				if (files != null)
				{
					converter.AddFiles(files);
				}
				if (converter.WindowState == FormWindowState.Minimized)
				{
					converter.WindowState = FormWindowState.Normal;
				}
				converter.Activate();
			}
			else
			{
				converter = new ConverterForm(settings, files);
				converter.Show(base.Visible ? this : null);
			}
		}

		private void ShowComponents()
		{
			using (ComponentsForm componentsForm = new ComponentsForm(settings, null))
			{
				componentsForm.ShowDialog(this);
			}
		}

		private void ShowBrowserHelp()
		{
			string text = Path.Combine(Application.StartupPath, "extension");
			DialogResult dialogResult = MessageBox.Show(this, "Chrome, Edge, Brave, Opera:\n  1. Open chrome://extensions (or edge://extensions) and turn on \"Developer mode\".\n  2. Click \"Load unpacked\" and choose:  " + Path.Combine(text, "chrome") + "\n\nFirefox:\n  Open about:addons > gear menu > \"Install Add-on From File\" and pick\n  " + Path.Combine(text, "azdownloader-firefox.xpi") + "\n  (Firefox only installs unsigned add-ons in Developer Edition/Nightly/ESR with\n  xpinstall.signatures.required = false; otherwise use about:debugging > \"Load Temporary Add-on\").\n\nDownloads you start in the browser then open here, video on a page can be sent with the\ntoolbar button, and links get a \"Download with A-Z Downloader\" menu.\n\nOpen the extension folder now?", "Browser integration", MessageBoxButtons.YesNo, MessageBoxIcon.Asterisk);
			if (dialogResult == DialogResult.Yes && Directory.Exists(text))
			{
				Process.Start("explorer.exe", "\"" + text + "\"");
			}
		}

		private void ShowAbout()
		{
			string text = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "extension", "chrome");
			string text2 = "unknown";
			try
			{
				text2 = Tools.GetVersion(Tools.YtDlp) ?? "not installed";
			}
			catch (Exception)
			{
			}
			MessageBox.Show(this, "A-Z Downloader " + Program.Version + "\n\nMulti-connection download manager with resume, queue, scheduler, speed limit,\nFTP, video downloads (YouTube, Google Drive, HLS, DASH), audio/video converter and browser integration.\n\nVideo engine (yt-dlp): " + text2 + "\nBrowser extension in this folder: " + AppUpdater.ExtensionVersion("chrome") + "\n" + text + "\n(In chrome://extensions > Load unpacked, pick this folder so the extension updates with the app.)\n\nUpdates from: github.com/" + settings.UpdateRepo + "\nData folder: " + Settings.DataDir, "About", MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
		}

		private void OnItemFinished(DownloadItem item)
		{
			RefreshRows();
			if (item.Status == DownloadStatus.Error && item.IsMedia && AppUpdater.ReportFailure())
			{
				System.Threading.Thread thread = new System.Threading.Thread((System.Threading.ThreadStart)delegate
				{
					YtDlpUpdater.TryUpdate(afterFailure: false);
					CheckForUpdate(force: true, report: false);
				});
				thread.IsBackground = true;
				thread.Start();
			}
			if (item.Status == DownloadStatus.Completed)
			{
				lastCompleted = item;
				if (settings.ShowCompleteDialog)
				{
					new CompleteForm(item, settings).Show();
				}
				else if (settings.NotifyOnComplete)
				{
					tray.ShowBalloonTip(5000, "Download complete", item.FileName + "\nClick to show in folder.", ToolTipIcon.Info);
				}
				if (!shutdownWhenDone.Checked || !manager.IsIdle)
				{
					return;
				}
				shutdownWhenDone.Checked = false;
				using (ShutdownForm shutdownForm = new ShutdownForm())
				{
					if (shutdownForm.ShowDialog() == DialogResult.OK)
					{
						manager.Save();
						ProcessStartInfo processStartInfo = new ProcessStartInfo("shutdown", "/s /t 0");
						processStartInfo.CreateNoWindow = true;
						processStartInfo.UseShellExecute = false;
						Process.Start(processStartInfo);
					}
					return;
				}
			}
			if (item.Status == DownloadStatus.Error && !base.Visible)
			{
				tray.ShowBalloonTip(5000, "Download failed", item.DisplayName + "\n" + item.ErrorMessage, ToolTipIcon.Error);
			}
		}
	}
}
