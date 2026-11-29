using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AZDownloader
{
	// Dark look for the whole app (default). Options > General > "Light theme" brings back the classic look.
	internal static class Theme
	{
		public static bool Dark = true;

		private static readonly ConditionalWeakTable<Control, object> hooked = new ConditionalWeakTable<Control, object>();

		public static Color Back => Dark ? Color.FromArgb(15, 17, 22) : SystemColors.Control;

		public static Color Surface => Dark ? Color.FromArgb(22, 25, 32) : SystemColors.Window;

		public static Color Raised => Dark ? Color.FromArgb(32, 36, 45) : SystemColors.Window;

		public static Color Hover => Dark ? Color.FromArgb(44, 50, 62) : Color.FromArgb(229, 241, 251);

		public static Color Border => Dark ? Color.FromArgb(50, 56, 70) : Color.FromArgb(200, 205, 210);

		public static Color Text => Dark ? Color.FromArgb(232, 236, 242) : SystemColors.ControlText;

		public static Color Muted => Dark ? Color.FromArgb(142, 151, 168) : SystemColors.GrayText;

		public static Color Accent => Dark ? Color.FromArgb(47, 129, 247) : Color.FromArgb(9, 105, 218);

		public static Color AccentHover => Dark ? Color.FromArgb(76, 148, 255) : Color.FromArgb(30, 125, 235);

		public static Color Selection => Dark ? Color.FromArgb(30, 64, 118) : SystemColors.Highlight;

		public static Color SelectionInactive => Dark ? Color.FromArgb(38, 45, 58) : SystemColors.Control;

		public static Color Good => Dark ? Color.FromArgb(63, 185, 80) : Color.FromArgb(26, 127, 55);

		public static Color Warn => Dark ? Color.FromArgb(214, 160, 40) : Color.FromArgb(191, 135, 0);

		public static Color Bad => Dark ? Color.FromArgb(248, 81, 73) : Color.FromArgb(207, 34, 46);

		public static Color Track => Dark ? Color.FromArgb(38, 43, 54) : Color.FromArgb(234, 238, 242);

		public static Color TrackAlt => Dark ? Color.FromArgb(34, 52, 82) : Color.FromArgb(226, 232, 244);

		[DllImport("dwmapi.dll")]
		private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

		[DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
		private static extern int SetWindowTheme(IntPtr hwnd, string app, string idList);

		[DllImport("user32.dll")]
		private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

		public static void Init(bool dark)
		{
			Dark = dark;
			if (Dark)
			{
				ToolStripManager.Renderer = new DarkRenderer();
			}
		}

		public static void AccentButton(Button button)
		{
			if (!Dark || button == null)
			{
				return;
			}
			button.FlatStyle = FlatStyle.Flat;
			button.UseVisualStyleBackColor = false;
			button.BackColor = Accent;
			button.ForeColor = Color.White;
			button.FlatAppearance.BorderColor = Accent;
			button.FlatAppearance.MouseOverBackColor = AccentHover;
			button.FlatAppearance.MouseDownBackColor = Color.FromArgb(31, 102, 210);
			button.Font = new Font(button.Font, FontStyle.Bold);
		}

		public static void Apply(Control root)
		{
			if (!Dark || root == null)
			{
				return;
			}
			Style(root);
			foreach (Control control in root.Controls)
			{
				Apply(control);
			}
			if (root.ContextMenuStrip != null)
			{
				StyleStrip(root.ContextMenuStrip);
			}
			object obj;
			if (!hooked.TryGetValue(root, out obj))
			{
				hooked.Add(root, null);
				root.ControlAdded += delegate(object s, ControlEventArgs e)
				{
					Apply(e.Control);
				};
			}
			Form form = root as Form;
			if (form != null && form.AcceptButton is Button)
			{
				AccentButton((Button)form.AcceptButton);
			}
		}

		private static void OnHandle(Control c, Action<IntPtr> action)
		{
			if (c.IsHandleCreated)
			{
				Safe(action, c.Handle);
			}
			c.HandleCreated += delegate
			{
				Safe(action, c.Handle);
			};
		}

		private static void Safe(Action<IntPtr> action, IntPtr handle)
		{
			try
			{
				action(handle);
			}
			catch (Exception)
			{
			}
		}

		private static Color MapFore(Color c)
		{
			if (c == SystemColors.GrayText || c == SystemColors.InactiveCaptionText)
			{
				return Muted;
			}
			if (c == SystemColors.ControlText || c == SystemColors.WindowText || c == Color.Black || c.ToArgb() == Color.FromArgb(36, 41, 47).ToArgb())
			{
				return Text;
			}
			if (c.ToArgb() == Color.FromArgb(26, 127, 55).ToArgb())
			{
				return Good;
			}
			if (c.ToArgb() == Color.FromArgb(191, 135, 0).ToArgb())
			{
				return Warn;
			}
			if (c.ToArgb() == Color.FromArgb(207, 34, 46).ToArgb())
			{
				return Bad;
			}
			if (c.ToArgb() == Color.FromArgb(9, 105, 218).ToArgb())
			{
				return Accent;
			}
			return c;
		}

		private static void Style(Control c)
		{
			c.ForeColor = MapFore(c.ForeColor);
			if (c is Form)
			{
				c.BackColor = Back;
				c.ForeColor = Text;
				OnHandle(c, delegate(IntPtr h)
				{
					int value = 1;
					if (DwmSetWindowAttribute(h, 20, ref value, 4) != 0)
					{
						DwmSetWindowAttribute(h, 19, ref value, 4);
					}
					int value2 = ColorTranslator.ToWin32(Back);
					DwmSetWindowAttribute(h, 35, ref value2, 4);
				});
			}
			else if (c is TextBoxBase)
			{
				TextBoxBase textBoxBase = (TextBoxBase)c;
				bool flag = textBoxBase.ReadOnly && textBoxBase.BorderStyle == BorderStyle.None;
				c.BackColor = (flag ? c.Parent?.BackColor ?? Back : Raised);
				c.ForeColor = Text;
				if (!flag)
				{
					textBoxBase.BorderStyle = BorderStyle.FixedSingle;
				}
				OnHandle(c, delegate(IntPtr h)
				{
					SetWindowTheme(h, "DarkMode_Explorer", null);
				});
			}
			else if (c is ComboBox)
			{
				ComboBox comboBox = (ComboBox)c;
				comboBox.FlatStyle = FlatStyle.Flat;
				c.BackColor = Raised;
				c.ForeColor = Text;
				OnHandle(c, delegate(IntPtr h)
				{
					SetWindowTheme(h, "DarkMode_CFD", null);
				});
			}
			else if (c is NumericUpDown)
			{
				c.BackColor = Raised;
				c.ForeColor = Text;
				((NumericUpDown)c).BorderStyle = BorderStyle.FixedSingle;
			}
			else if (c is ListBox)
			{
				c.BackColor = Raised;
				c.ForeColor = Text;
				((ListBox)c).BorderStyle = BorderStyle.FixedSingle;
			}
			else if (c is Button)
			{
				Button button = (Button)c;
				button.FlatStyle = FlatStyle.Flat;
				button.UseVisualStyleBackColor = false;
				button.BackColor = Raised;
				button.ForeColor = Text;
				button.FlatAppearance.BorderColor = Border;
				button.FlatAppearance.MouseOverBackColor = Hover;
				button.FlatAppearance.MouseDownBackColor = Selection;
			}
			else if (c is ListView)
			{
				ListView listView = (ListView)c;
				c.BackColor = Surface;
				c.ForeColor = Text;
				listView.BorderStyle = BorderStyle.None;
				if (!listView.OwnerDraw)
				{
					listView.OwnerDraw = true;
					listView.DrawItem += delegate(object s, DrawListViewItemEventArgs e)
					{
						e.DrawDefault = false;
					};
					listView.DrawSubItem += delegate(object s, DrawListViewSubItemEventArgs e)
					{
						DrawCell(e, listView);
					};
				}
				listView.DrawColumnHeader += delegate(object s, DrawListViewColumnHeaderEventArgs e)
				{
					DrawHeader(e, listView);
				};
				OnHandle(c, delegate(IntPtr h)
				{
					SetWindowTheme(h, "DarkMode_Explorer", null);
				});
			}
			else if (c is TreeView)
			{
				TreeView treeView = (TreeView)c;
				c.BackColor = Surface;
				c.ForeColor = Text;
				treeView.LineColor = Border;
				if (treeView.DrawMode == TreeViewDrawMode.Normal)
				{
					treeView.DrawMode = TreeViewDrawMode.OwnerDrawAll;
					treeView.DrawNode += delegate(object s, DrawTreeNodeEventArgs e)
					{
						DrawNode(e, treeView);
					};
				}
				OnHandle(c, delegate(IntPtr h)
				{
					SetWindowTheme(h, "DarkMode_Explorer", null);
				});
			}
			else if (c is ToolStrip)
			{
				StyleStrip((ToolStrip)c);
			}
			else if (c is SplitContainer)
			{
				c.BackColor = Border;
				((SplitContainer)c).Panel1.BackColor = Surface;
				((SplitContainer)c).Panel2.BackColor = Surface;
			}
			else if (c is TabControl)
			{
				TabControl tabs = (TabControl)c;
				tabs.DrawMode = TabDrawMode.OwnerDrawFixed;
				tabs.SizeMode = TabSizeMode.Fixed;
				tabs.ItemSize = new Size(Ui.S(108), Ui.S(28));
				tabs.DrawItem += delegate(object s, DrawItemEventArgs e)
				{
					DrawTab(e, tabs);
				};
			}
			else if (c is TabPage)
			{
				TabPage tabPage = (TabPage)c;
				tabPage.UseVisualStyleBackColor = false;
				tabPage.BackColor = Back;
				tabPage.ForeColor = Text;
			}
			else if (c is ProgressBar)
			{
				OnHandle(c, delegate(IntPtr h)
				{
					SetWindowTheme(h, "", "");
					SendMessage(h, 1033, IntPtr.Zero, (IntPtr)ColorTranslator.ToWin32(Accent));
					SendMessage(h, 8193, IntPtr.Zero, (IntPtr)ColorTranslator.ToWin32(Track));
				});
			}
			else if (c is LinkLabel)
			{
				LinkLabel linkLabel = (LinkLabel)c;
				linkLabel.LinkColor = Accent;
				linkLabel.ActiveLinkColor = AccentHover;
				linkLabel.VisitedLinkColor = Accent;
			}
			else if (c is GroupBox)
			{
				c.ForeColor = Text;
			}
			else if (c is DateTimePicker)
			{
				DateTimePicker dateTimePicker = (DateTimePicker)c;
				dateTimePicker.CalendarMonthBackground = Raised;
				dateTimePicker.CalendarForeColor = Text;
			}
			else if (c is CheckBox || c is RadioButton)
			{
				c.ForeColor = Text;
			}
		}

		private static void StyleStrip(ToolStrip strip)
		{
			if (!(strip.Renderer is DarkRenderer))
			{
				strip.RenderMode = ToolStripRenderMode.ManagerRenderMode;
				strip.Renderer = new DarkRenderer();
			}
			strip.BackColor = (strip is StatusStrip) ? Surface : Back;
			strip.ForeColor = Text;
			foreach (ToolStripItem item in strip.Items)
			{
				StyleItem(item);
			}
		}

		private static void StyleItem(ToolStripItem item)
		{
			item.ForeColor = Text;
			ToolStripDropDownItem toolStripDropDownItem = item as ToolStripDropDownItem;
			if (toolStripDropDownItem == null)
			{
				return;
			}
			toolStripDropDownItem.DropDown.BackColor = Raised;
			toolStripDropDownItem.DropDown.ForeColor = Text;
			if (!(toolStripDropDownItem.DropDown.Renderer is DarkRenderer))
			{
				toolStripDropDownItem.DropDown.Renderer = new DarkRenderer();
			}
			foreach (ToolStripItem dropDownItem in toolStripDropDownItem.DropDownItems)
			{
				StyleItem(dropDownItem);
			}
		}

		public static void DrawHeader(DrawListViewColumnHeaderEventArgs e, ListView list)
		{
			if (!Dark)
			{
				e.DrawDefault = true;
				return;
			}
			e.DrawDefault = false;
			using (SolidBrush brush = new SolidBrush(Back))
			{
				e.Graphics.FillRectangle(brush, e.Bounds);
			}
			using (Pen pen = new Pen(Border))
			{
				e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
				e.Graphics.DrawLine(pen, e.Bounds.Right - 1, e.Bounds.Top + Ui.S(6), e.Bounds.Right - 1, e.Bounds.Bottom - Ui.S(6));
			}
			Rectangle bounds = Rectangle.Inflate(e.Bounds, -Ui.S(6), 0);
			TextFormatFlags textFormatFlags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
			if (e.Header.TextAlign == HorizontalAlignment.Right)
			{
				textFormatFlags |= TextFormatFlags.Right;
			}
			else if (e.Header.TextAlign == HorizontalAlignment.Center)
			{
				textFormatFlags |= TextFormatFlags.HorizontalCenter;
			}
			using (Font font = new Font(list.Font, FontStyle.Bold))
			{
				TextRenderer.DrawText(e.Graphics, e.Header.Text, font, bounds, Muted, textFormatFlags);
			}
		}

		public static Color RowBack(ListViewItem item, ListView list)
		{
			if (item.Selected)
			{
				return list.Focused ? Selection : SelectionInactive;
			}
			return (item.Index % 2 == 1) ? Color.FromArgb(Math.Min(255, list.BackColor.R + 4), Math.Min(255, list.BackColor.G + 4), Math.Min(255, list.BackColor.B + 5)) : list.BackColor;
		}

		// Full replacement for default cell painting in dark mode (default painting uses light system colors).
		public static void DrawCell(DrawListViewSubItemEventArgs e, ListView list)
		{
			if (!Dark)
			{
				e.DrawDefault = true;
				return;
			}
			e.DrawDefault = false;
			Rectangle bounds = e.Bounds;
			using (SolidBrush brush = new SolidBrush(RowBack(e.Item, list)))
			{
				e.Graphics.FillRectangle(brush, bounds);
			}
			int num = bounds.Left + Ui.S(6);
			if (e.ColumnIndex == 0 && list.SmallImageList != null)
			{
				Image image = null;
				if (!string.IsNullOrEmpty(e.Item.ImageKey) && list.SmallImageList.Images.ContainsKey(e.Item.ImageKey))
				{
					image = list.SmallImageList.Images[e.Item.ImageKey];
				}
				else if (e.Item.ImageIndex >= 0 && e.Item.ImageIndex < list.SmallImageList.Images.Count)
				{
					image = list.SmallImageList.Images[e.Item.ImageIndex];
				}
				if (image != null)
				{
					int y = bounds.Top + (bounds.Height - image.Height) / 2;
					e.Graphics.DrawImage(image, num, y, image.Width, image.Height);
					num += image.Width + Ui.S(6);
				}
			}
			Rectangle bounds2 = new Rectangle(num, bounds.Top, Math.Max(0, bounds.Right - num - Ui.S(6)), bounds.Height);
			TextFormatFlags textFormatFlags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
			HorizontalAlignment textAlign = list.Columns[e.ColumnIndex].TextAlign;
			if (textAlign == HorizontalAlignment.Right)
			{
				textFormatFlags |= TextFormatFlags.Right;
			}
			else if (textAlign == HorizontalAlignment.Center)
			{
				textFormatFlags |= TextFormatFlags.HorizontalCenter;
			}
			Color foreColor = MapFore((e.SubItem != null && e.ColumnIndex > 0) ? e.SubItem.ForeColor : e.Item.ForeColor);
			if (foreColor == list.ForeColor || foreColor == SystemColors.WindowText)
			{
				foreColor = ((e.ColumnIndex == 0) ? Text : Color.FromArgb(196, 202, 212));
			}
			TextRenderer.DrawText(e.Graphics, e.SubItem?.Text ?? "", list.Font, bounds2, foreColor, textFormatFlags);
		}

		private static void DrawNode(DrawTreeNodeEventArgs e, TreeView tree)
		{
			if (e.Node == null || e.Bounds.Height <= 0)
			{
				return;
			}
			Rectangle rect = new Rectangle(0, e.Bounds.Top, tree.ClientSize.Width, e.Bounds.Height);
			bool flag = (e.State & TreeNodeStates.Selected) != 0 || e.Node == tree.SelectedNode;
			using (SolidBrush brush = new SolidBrush(tree.BackColor))
			{
				e.Graphics.FillRectangle(brush, rect);
			}
			if (flag)
			{
				Rectangle r = new Rectangle(Ui.S(6), rect.Top + Ui.S(2), rect.Width - Ui.S(12), rect.Height - Ui.S(4));
				e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
				using (SolidBrush brush2 = new SolidBrush(tree.Focused ? Selection : SelectionInactive))
				{
					using (GraphicsPath path = Rounded(r, Ui.S(5)))
					{
						e.Graphics.FillPath(brush2, path);
					}
				}
				using (SolidBrush brush3 = new SolidBrush(Accent))
				{
					e.Graphics.FillRectangle(brush3, r.Left, r.Top + Ui.S(5), Ui.S(3), r.Height - Ui.S(10));
				}
				e.Graphics.SmoothingMode = SmoothingMode.Default;
			}
			int num = Ui.S(28) + e.Node.Level * Ui.S(14);
			if (e.Node.Nodes.Count > 0)
			{
				TextRenderer.DrawText(e.Graphics, e.Node.IsExpanded ? "▾" : "▸", tree.Font, new Rectangle(num - Ui.S(16), rect.Top, Ui.S(16), rect.Height), Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
			}
			Font font = ((e.Node.Level == 0) ? new Font(tree.Font, FontStyle.Bold) : tree.Font);
			TextRenderer.DrawText(e.Graphics, e.Node.Text, font, new Rectangle(num + Ui.S(2), rect.Top, rect.Width - num, rect.Height), flag ? Color.White : ((e.Node.Level == 0) ? Text : Color.FromArgb(196, 202, 212)), TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
			if (font != tree.Font)
			{
				font.Dispose();
			}
		}

		private static void DrawTab(DrawItemEventArgs e, TabControl tabs)
		{
			bool flag = e.Index == tabs.SelectedIndex;
			Rectangle bounds = e.Bounds;
			using (SolidBrush brush = new SolidBrush(Back))
			{
				e.Graphics.FillRectangle(brush, Rectangle.Inflate(bounds, 2, 2));
			}
			using (SolidBrush brush2 = new SolidBrush(flag ? Raised : Back))
			{
				e.Graphics.FillRectangle(brush2, bounds);
			}
			if (flag)
			{
				using (SolidBrush brush3 = new SolidBrush(Accent))
				{
					e.Graphics.FillRectangle(brush3, bounds.Left, bounds.Bottom - Ui.S(3), bounds.Width, Ui.S(3));
				}
			}
			TextRenderer.DrawText(e.Graphics, tabs.TabPages[e.Index].Text, tabs.Font, bounds, flag ? Text : Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
		}

		public static GraphicsPath Rounded(Rectangle r, int radius)
		{
			GraphicsPath graphicsPath = new GraphicsPath();
			int num = radius * 2;
			if (num <= 0 || r.Width < num || r.Height < num)
			{
				graphicsPath.AddRectangle(r);
				return graphicsPath;
			}
			graphicsPath.AddArc(r.X, r.Y, num, num, 180f, 90f);
			graphicsPath.AddArc(r.Right - num, r.Y, num, num, 270f, 90f);
			graphicsPath.AddArc(r.Right - num, r.Bottom - num, num, num, 0f, 90f);
			graphicsPath.AddArc(r.X, r.Bottom - num, num, num, 90f, 90f);
			graphicsPath.CloseFigure();
			return graphicsPath;
		}

		private class DarkColors : ProfessionalColorTable
		{
			public override Color ToolStripGradientBegin => Back;

			public override Color ToolStripGradientMiddle => Back;

			public override Color ToolStripGradientEnd => Back;

			public override Color ToolStripBorder => Back;

			public override Color MenuStripGradientBegin => Back;

			public override Color MenuStripGradientEnd => Back;

			public override Color StatusStripGradientBegin => Surface;

			public override Color StatusStripGradientEnd => Surface;

			public override Color ToolStripDropDownBackground => Raised;

			public override Color ImageMarginGradientBegin => Raised;

			public override Color ImageMarginGradientMiddle => Raised;

			public override Color ImageMarginGradientEnd => Raised;

			public override Color MenuBorder => Border;

			public override Color MenuItemBorder => Hover;

			public override Color MenuItemSelected => Hover;

			public override Color MenuItemSelectedGradientBegin => Hover;

			public override Color MenuItemSelectedGradientEnd => Hover;

			public override Color MenuItemPressedGradientBegin => Raised;

			public override Color MenuItemPressedGradientMiddle => Raised;

			public override Color MenuItemPressedGradientEnd => Raised;

			public override Color ButtonSelectedBorder => Hover;

			public override Color ButtonSelectedHighlight => Hover;

			public override Color ButtonSelectedGradientBegin => Hover;

			public override Color ButtonSelectedGradientMiddle => Hover;

			public override Color ButtonSelectedGradientEnd => Hover;

			public override Color ButtonPressedGradientBegin => Selection;

			public override Color ButtonPressedGradientMiddle => Selection;

			public override Color ButtonPressedGradientEnd => Selection;

			public override Color ButtonCheckedGradientBegin => Selection;

			public override Color ButtonCheckedGradientMiddle => Selection;

			public override Color ButtonCheckedGradientEnd => Selection;

			public override Color SeparatorDark => Border;

			public override Color SeparatorLight => Back;

			public override Color CheckBackground => Selection;

			public override Color CheckSelectedBackground => Selection;

			public override Color CheckPressedBackground => Selection;
		}

		private class DarkRenderer : ToolStripProfessionalRenderer
		{
			public DarkRenderer()
				: base(new DarkColors())
			{
				base.RoundedEdges = false;
			}

			protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
			{
				Color textColor = e.TextColor;
				if (!e.Item.Enabled)
				{
					e.TextColor = Color.FromArgb(90, 98, 112);
				}
				else if (textColor == SystemColors.ControlText || textColor == SystemColors.MenuText || textColor == Color.Black || textColor == SystemColors.HighlightText || textColor == SystemColors.WindowText)
				{
					e.TextColor = Text;
				}
				else
				{
					e.TextColor = MapFore(textColor);
				}
				base.OnRenderItemText(e);
			}

			protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
			{
				e.ArrowColor = Muted;
				base.OnRenderArrow(e);
			}

			protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
			{
				Rectangle rect = new Rectangle(e.ImageRectangle.Left - 2, e.ImageRectangle.Top - 2, e.ImageRectangle.Width + 4, e.ImageRectangle.Height + 4);
				using (SolidBrush brush = new SolidBrush(Selection))
				{
					e.Graphics.FillRectangle(brush, rect);
				}
				TextRenderer.DrawText(e.Graphics, "✓", e.Item.Font, rect, Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
			}

			protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
			{
				Rectangle contentRectangle = e.Item.ContentRectangle;
				using (Pen pen = new Pen(Border))
				{
					if (e.Vertical)
					{
						int num = contentRectangle.Left + contentRectangle.Width / 2;
						e.Graphics.DrawLine(pen, num, contentRectangle.Top + 4, num, contentRectangle.Bottom - 4);
					}
					else
					{
						int num2 = contentRectangle.Top + contentRectangle.Height / 2;
						e.Graphics.DrawLine(pen, contentRectangle.Left + 4, num2, contentRectangle.Right - 4, num2);
					}
				}
			}

			protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
			{
				if (e.ToolStrip is ToolStripDropDown)
				{
					using (Pen pen = new Pen(Border))
					{
						e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
					}
				}
			}
		}
	}
}
