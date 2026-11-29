using System;
using System.Drawing;
using System.Windows.Forms;

namespace AZDownloader
{
	internal static class Ui
	{
		private static float scale = -1f;

		public static readonly Font Font = new Font("Segoe UI", 9f);

		public static Color Blue => Theme.Accent;

		public static Color Green => Theme.Dark ? Color.FromArgb(46, 160, 67) : Color.FromArgb(46, 160, 67);

		public static Color Red => Theme.Bad;

		public static Color Amber => Theme.Warn;

		public static Icon AppIcon
		{
			get
			{
				try
				{
					return Icon.ExtractAssociatedIcon(Application.ExecutablePath);
				}
				catch (Exception)
				{
					return SystemIcons.Application;
				}
			}
		}

		public static int S(int pixels)
		{
			if (scale < 0f)
			{
				using (Graphics graphics = Graphics.FromHwnd(IntPtr.Zero))
				{
					scale = graphics.DpiX / 96f;
				}
			}
			return (int)Math.Round((float)pixels * scale);
		}

		public static void DrawProgressCell(DrawListViewSubItemEventArgs e, ListView list, double progress, Color color)
		{
			Graphics graphics = e.Graphics;
			if (Theme.Dark)
			{
				using (SolidBrush brush0 = new SolidBrush(Theme.RowBack(e.Item, list)))
				{
					graphics.FillRectangle(brush0, e.Bounds);
				}
			}
			else
			{
				graphics.FillRectangle((!e.Item.Selected) ? SystemBrushes.Window : (list.Focused ? SystemBrushes.Highlight : SystemBrushes.Control), e.Bounds);
			}
			Rectangle rectangle = Rectangle.Inflate(e.Bounds, -S(4), -S(3));
			if (rectangle.Width < 4 || rectangle.Height < 4)
			{
				return;
			}
			using (SolidBrush brush = new SolidBrush(Theme.Track))
			{
				if (Theme.Dark)
				{
					using (System.Drawing.Drawing2D.GraphicsPath path = Theme.Rounded(rectangle, S(3)))
					{
						graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
						graphics.FillPath(brush, path);
					}
				}
				else
				{
					graphics.FillRectangle(brush, rectangle);
				}
			}
			int num = (int)((double)rectangle.Width * Math.Max(0.0, Math.Min(1.0, progress)));
			if (num > 0)
			{
				using (SolidBrush brush2 = new SolidBrush(color))
				{
					if (Theme.Dark)
					{
						using (System.Drawing.Drawing2D.GraphicsPath path2 = Theme.Rounded(new Rectangle(rectangle.X, rectangle.Y, Math.Max(num, S(6)), rectangle.Height), S(3)))
						{
							graphics.FillPath(brush2, path2);
						}
					}
					else
					{
						graphics.FillRectangle(brush2, rectangle.X, rectangle.Y, num, rectangle.Height);
					}
				}
			}
			graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.Default;
			if (!Theme.Dark)
			{
				using (Pen pen = new Pen(Color.FromArgb(200, 205, 210)))
				{
					graphics.DrawRectangle(pen, rectangle.X, rectangle.Y, rectangle.Width - 1, rectangle.Height - 1);
				}
			}
			Color foreColor = ((Theme.Dark || num > rectangle.Width / 2) ? Color.White : Color.FromArgb(36, 41, 47));
			TextRenderer.DrawText(graphics, e.SubItem.Text, list.Font, rectangle, foreColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
		}

		public static void SetCueBanner(TextBox box, string text)
		{
			if (box.IsHandleCreated)
			{
				try
				{
					NativeMethods.SendMessage(box.Handle, 5377, (IntPtr)1, text);
				}
				catch (Exception)
				{
				}
				return;
			}
			box.HandleCreated += delegate
			{
				try
				{
					NativeMethods.SendMessage(box.Handle, 5377, (IntPtr)1, text);
				}
				catch (Exception)
				{
				}
			};
		}

		public static Label Label(string text)
		{
			Label label = new Label();
			label.Text = text;
			label.AutoSize = true;
			label.Anchor = AnchorStyles.Left;
			label.Margin = new Padding(0, S(6), S(8), S(6));
			return label;
		}

		public static Button Button(string text, EventHandler click)
		{
			Button button = new Button();
			button.Text = text;
			button.AutoSize = true;
			button.MinimumSize = new Size(S(88), S(28));
			button.Padding = new Padding(S(6), 0, S(6), 0);
			Button button2 = button;
			if (click != null)
			{
				button2.Click += click;
			}
			return button2;
		}

		public static TableLayoutPanel Grid(int columns)
		{
			TableLayoutPanel tableLayoutPanel = new TableLayoutPanel();
			tableLayoutPanel.ColumnCount = columns;
			tableLayoutPanel.AutoSize = true;
			tableLayoutPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
			return tableLayoutPanel;
		}

		public static FlowLayoutPanel ButtonRow(params Control[] buttons)
		{
			FlowLayoutPanel flowLayoutPanel = new FlowLayoutPanel();
			flowLayoutPanel.FlowDirection = FlowDirection.RightToLeft;
			flowLayoutPanel.WrapContents = false;
			flowLayoutPanel.AutoSize = true;
			flowLayoutPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
			flowLayoutPanel.Anchor = AnchorStyles.Right;
			flowLayoutPanel.Padding = new Padding(S(8));
			FlowLayoutPanel flowLayoutPanel2 = flowLayoutPanel;
			for (int num = buttons.Length - 1; num >= 0; num--)
			{
				flowLayoutPanel2.Controls.Add(buttons[num]);
			}
			return flowLayoutPanel2;
		}

		public static void Stack(Form form, params Control[] parts)
		{
			form.AutoSize = true;
			form.AutoSizeMode = AutoSizeMode.GrowAndShrink;
			TableLayoutPanel tableLayoutPanel = new TableLayoutPanel();
			tableLayoutPanel.ColumnCount = 1;
			tableLayoutPanel.AutoSize = true;
			tableLayoutPanel.AutoSizeMode = AutoSizeMode.GrowAndShrink;
			TableLayoutPanel tableLayoutPanel2 = tableLayoutPanel;
			foreach (Control value in parts)
			{
				tableLayoutPanel2.Controls.Add(value);
			}
			form.Controls.Add(tableLayoutPanel2);
		}

		public static void StandardDialog(Form form, string title)
		{
			form.Text = title;
			form.Font = Font;
			form.Icon = AppIcon;
			form.FormBorderStyle = FormBorderStyle.FixedDialog;
			form.MaximizeBox = false;
			form.MinimizeBox = false;
			form.ShowInTaskbar = false;
			form.StartPosition = FormStartPosition.CenterParent;
			form.AutoScaleMode = AutoScaleMode.None;
		}
	}
}
