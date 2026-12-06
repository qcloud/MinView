using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace MinView;

internal static class ImageFiles
{
	public static readonly string[] Native = new string[11]
	{
		".jpg", ".jpeg", ".jpe", ".jfif", ".png", ".gif", ".bmp", ".dib", ".tif", ".tiff",
		".ico"
	};

	public static readonly string[] ViaWindowsCodecs = new string[6] { ".webp", ".heic", ".heif", ".avif", ".jxr", ".wdp" };

	public static readonly (string Name, string[] Extensions, string Note)[] Groups = new(string, string[], string)[10]
	{
		("JPEG", new string[4] { ".jpg", ".jpeg", ".jpe", ".jfif" }, ""),
		("PNG", new string[1] { ".png" }, ""),
		("GIF", new string[1] { ".gif" }, ""),
		("Bitmap", new string[2] { ".bmp", ".dib" }, ""),
		("TIFF", new string[2] { ".tif", ".tiff" }, ""),
		("Icon", new string[1] { ".ico" }, ""),
		("WebP", new string[1] { ".webp" }, ""),
		("HEIC / HEIF (iPhone photos)", new string[2] { ".heic", ".heif" }, "needs HEIF Image Extensions from the Microsoft Store"),
		("AVIF", new string[1] { ".avif" }, "needs AV1 Video Extension from the Microsoft Store"),
		("JPEG XR", new string[2] { ".jxr", ".wdp" }, "")
	};

	public static IEnumerable<string> All => Native.Concat(ViaWindowsCodecs);

	public static bool IsImage(string path)
	{
		return All.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
	}

	public static List<string> InFolderOf(string path)
	{
		List<string> list = new List<string>();
		try
		{
			foreach (string item in Directory.EnumerateFiles(Path.GetDirectoryName(path)))
			{
				if (!IsImage(item))
				{
					continue;
				}
				try
				{
					if ((File.GetAttributes(item) & FileAttributes.Hidden) != 0)
					{
						continue;
					}
				}
				catch
				{
					continue;
				}
				list.Add(item);
			}
		}
		catch
		{
		}
		if (!list.Contains(path, StringComparer.OrdinalIgnoreCase))
		{
			list.Add(path);
		}
		list.Sort((string a, string b) => StrCmpLogicalW(Path.GetFileName(a), Path.GetFileName(b)));
		return list;
	}

	[DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
	private static extern int StrCmpLogicalW(string a, string b);
}
