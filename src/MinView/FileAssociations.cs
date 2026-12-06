using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MinView;

internal static class FileAssociations
{
	private const string ProgId = "MinView.Image";

	private const string AppName = "MinView";

	private const string CapabilitiesKey = "Software\\MinView\\Capabilities";

	public static HashSet<string> RegisteredExtensions()
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\MinView\\Capabilities\\FileAssociations");
			if (registryKey != null)
			{
				string[] valueNames = registryKey.GetValueNames();
				foreach (string item in valueNames)
				{
					hashSet.Add(item);
				}
			}
		}
		catch
		{
		}
		return hashSet;
	}

	public static void Register(ICollection<string> extensions)
	{
		if (extensions.Count == 0)
		{
			Unregister();
			return;
		}
		string executablePath = Application.ExecutablePath;
		string value = "\"" + executablePath + "\" \"%1\"";
		using (RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\Classes\\MinView.Image"))
		{
			registryKey.SetValue("", "Image (MinView)");
			registryKey.SetValue("FriendlyTypeName", "Image");
			using (RegistryKey registryKey2 = registryKey.CreateSubKey("DefaultIcon"))
			{
				registryKey2.SetValue("", "\"" + executablePath + "\",0");
			}
			using RegistryKey registryKey3 = registryKey.CreateSubKey("shell\\open\\command");
			registryKey3.SetValue("", value);
		}
		using (RegistryKey registryKey4 = Registry.CurrentUser.CreateSubKey("Software\\Classes\\Applications\\MinView.exe"))
		{
			registryKey4.SetValue("FriendlyAppName", "MinView");
			using (RegistryKey registryKey5 = registryKey4.CreateSubKey("shell\\open\\command"))
			{
				registryKey5.SetValue("", value);
			}
			registryKey4.DeleteSubKeyTree("SupportedTypes", throwOnMissingSubKey: false);
			using RegistryKey registryKey6 = registryKey4.CreateSubKey("SupportedTypes");
			foreach (string extension in extensions)
			{
				registryKey6.SetValue(extension, "");
			}
		}
		using (RegistryKey registryKey7 = Registry.CurrentUser.CreateSubKey("Software\\MinView\\Capabilities"))
		{
			registryKey7.SetValue("ApplicationName", "MinView");
			registryKey7.SetValue("ApplicationDescription", "Minimal image viewer");
			registryKey7.SetValue("ApplicationIcon", "\"" + executablePath + "\",0");
			registryKey7.DeleteSubKeyTree("FileAssociations", throwOnMissingSubKey: false);
			using RegistryKey registryKey8 = registryKey7.CreateSubKey("FileAssociations");
			foreach (string extension2 in extensions)
			{
				registryKey8.SetValue(extension2, "MinView.Image");
			}
		}
		using (RegistryKey registryKey9 = Registry.CurrentUser.CreateSubKey("Software\\RegisteredApplications"))
		{
			registryKey9.SetValue("MinView", "Software\\MinView\\Capabilities");
		}
		foreach (string item in ImageFiles.All)
		{
			if (extensions.Contains(item))
			{
				using RegistryKey registryKey10 = Registry.CurrentUser.CreateSubKey("Software\\Classes\\" + item + "\\OpenWithProgids");
				registryKey10.SetValue("MinView.Image", new byte[0], RegistryValueKind.None);
			}
			else
			{
				using RegistryKey registryKey11 = Registry.CurrentUser.OpenSubKey("Software\\Classes\\" + item + "\\OpenWithProgids", writable: true);
				registryKey11?.DeleteValue("MinView.Image", throwOnMissingValue: false);
			}
		}
		SHChangeNotify(134217728, 0, IntPtr.Zero, IntPtr.Zero);
	}

	public static void Unregister()
	{
		Registry.CurrentUser.DeleteSubKeyTree("Software\\Classes\\MinView.Image", throwOnMissingSubKey: false);
		Registry.CurrentUser.DeleteSubKeyTree("Software\\Classes\\Applications\\MinView.exe", throwOnMissingSubKey: false);
		Registry.CurrentUser.DeleteSubKeyTree("Software\\MinView\\Capabilities", throwOnMissingSubKey: false);
		using (RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\RegisteredApplications", writable: true))
		{
			registryKey?.DeleteValue("MinView", throwOnMissingValue: false);
		}
		foreach (string item in ImageFiles.All)
		{
			using RegistryKey registryKey2 = Registry.CurrentUser.OpenSubKey("Software\\Classes\\" + item + "\\OpenWithProgids", writable: true);
			registryKey2?.DeleteValue("MinView.Image", throwOnMissingValue: false);
		}
		SHChangeNotify(134217728, 0, IntPtr.Zero, IntPtr.Zero);
	}

	public static void OpenDefaultAppsSettings()
	{
		try
		{
			Process.Start(new ProcessStartInfo("ms-settings:defaultapps?registeredAppUser=MinView")
			{
				UseShellExecute = true
			});
		}
		catch
		{
			Process.Start(new ProcessStartInfo("ms-settings:defaultapps")
			{
				UseShellExecute = true
			});
		}
	}

	[DllImport("shell32.dll")]
	private static extern void SHChangeNotify(int eventId, int flags, IntPtr item1, IntPtr item2);
}
