using System;
using System.Drawing;

namespace MinView;

internal sealed class LoadedImage : IDisposable
{
	public string Path;

	public Image Image;

	public string Error;

	public bool Animated;

	public void Dispose()
	{
		Image?.Dispose();
		Image = null;
	}
}
