using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace MinView;

internal sealed class FileTypesDialog : Form
{
	private readonly List<(CheckBox Box, string[] Extensions)> _boxes = new List<(CheckBox, string[])>();

	public List<string> SelectedExtensions { get; private set; } = new List<string>();

	public FileTypesDialog(ICollection<string> current)
	{
		Text = "MinView: choose file types";
		base.FormBorderStyle = FormBorderStyle.FixedDialog;
		base.MaximizeBox = false;
		base.MinimizeBox = false;
		base.ShowInTaskbar = false;
		base.StartPosition = FormStartPosition.CenterParent;
		base.AutoScaleMode = AutoScaleMode.Dpi;
		base.AutoScaleDimensions = new SizeF(96f, 96f);
		Font = SystemFonts.MessageBoxFont;
		AutoSize = true;
		base.AutoSizeMode = AutoSizeMode.GrowAndShrink;
		base.Padding = new Padding(16);
		TableLayoutPanel tableLayoutPanel = new TableLayoutPanel
		{
			ColumnCount = 1,
			AutoSize = true,
			Dock = DockStyle.Fill
		};
		tableLayoutPanel.Controls.Add(new Label
		{
			Text = "Open these file types with MinView:",
			AutoSize = true,
			Font = new Font(Font, FontStyle.Bold),
			Margin = new Padding(0, 0, 0, 8)
		});
		bool flag = current.Count == 0;
		(string, string[], string)[] groups = ImageFiles.Groups;
		for (int i = 0; i < groups.Length; i++)
		{
			(string, string[], string) tuple = groups[i];
			string item = tuple.Item1;
			string[] item2 = tuple.Item2;
			string item3 = tuple.Item3;
			string text = item + "   (" + string.Join(" ", item2) + ")";
			if (item3.Length > 0)
			{
				text = text + "\n      " + item3;
			}
			CheckBox checkBox = new CheckBox
			{
				Text = text,
				AutoSize = true,
				Checked = (flag || item2.Any(current.Contains)),
				Margin = new Padding(0, 2, 0, 2)
			};
			_boxes.Add((checkBox, item2));
			tableLayoutPanel.Controls.Add(checkBox);
		}
		FlowLayoutPanel flowLayoutPanel = new FlowLayoutPanel
		{
			AutoSize = true,
			Margin = new Padding(0, 8, 0, 0)
		};
		LinkLabel linkLabel = new LinkLabel
		{
			Text = "Select all",
			AutoSize = true
		};
		linkLabel.LinkClicked += delegate
		{
			_boxes.ForEach(delegate((CheckBox Box, string[] Extensions) b)
			{
				b.Box.Checked = true;
			});
		};
		LinkLabel linkLabel2 = new LinkLabel
		{
			Text = "Select none",
			AutoSize = true,
			Margin = new Padding(16, 3, 3, 3)
		};
		linkLabel2.LinkClicked += delegate
		{
			_boxes.ForEach(delegate((CheckBox Box, string[] Extensions) b)
			{
				b.Box.Checked = false;
			});
		};
		flowLayoutPanel.Controls.Add(linkLabel);
		flowLayoutPanel.Controls.Add(linkLabel2);
		tableLayoutPanel.Controls.Add(flowLayoutPanel);
		tableLayoutPanel.Controls.Add(new Label
		{
			Text = "Windows then asks you to confirm in Settings.\nIf MinView is already the default for a type you untick, pick\nanother app for it in Settings (Windows doesn't let apps undo that).",
			AutoSize = true,
			ForeColor = SystemColors.GrayText,
			Margin = new Padding(0, 10, 0, 10)
		});
		FlowLayoutPanel flowLayoutPanel2 = new FlowLayoutPanel
		{
			AutoSize = true,
			FlowDirection = FlowDirection.RightToLeft,
			Dock = DockStyle.Fill
		};
		Button button = new Button
		{
			Text = "Cancel",
			DialogResult = DialogResult.Cancel,
			AutoSize = true
		};
		Button button2 = new Button
		{
			Text = "Save and open Windows Settings",
			AutoSize = true
		};
		button2.Click += delegate
		{
			SelectedExtensions = _boxes.Where(((CheckBox Box, string[] Extensions) b) => b.Box.Checked).SelectMany(((CheckBox Box, string[] Extensions) b) => b.Extensions).ToList();
			base.DialogResult = DialogResult.OK;
		};
		flowLayoutPanel2.Controls.Add(button);
		flowLayoutPanel2.Controls.Add(button2);
		tableLayoutPanel.Controls.Add(flowLayoutPanel2);
		base.Controls.Add(tableLayoutPanel);
		base.AcceptButton = button2;
		base.CancelButton = button;
	}
}
