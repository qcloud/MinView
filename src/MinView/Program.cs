using System;
using System.IO;
using System.Windows.Forms;

namespace MinView;

internal static class Program
{
	[STAThread]
	private static void Main(string[] args)
	{
		Application.EnableVisualStyles();
		Application.SetCompatibleTextRenderingDefault(defaultValue: false);
		string path = null;
		foreach (string path2 in args)
		{
			if (File.Exists(path2))
			{
				path = Path.GetFullPath(path2);
				break;
			}
		}
		Application.Run(new ViewerForm(path));
	}
}
