using System;
using System.Drawing;

namespace MinView;

internal sealed class LoadedImage : IDisposable
{
	public string Path;

	public Image Image;

	public string Error;

	public bool Animated;

	/// <summary>High-quality downscaled copy made in the background for the window size at the time,
	/// so switching to this image doesn't have to stop and rescale it.</summary>
	public Bitmap FitCopy;

	public float FitCopyZoom;

	public void Dispose()
	{
		Image?.Dispose();
		Image = null;
		FitCopy?.Dispose();
		FitCopy = null;
	}

	/// <summary>Background thread: prepare the copy for fitting into a window of this size.</summary>
	public void PrepareFitCopy(Size area, bool enlargeSmall)
	{
		if (Image == null || Animated || area.Width <= 0 || area.Height <= 0) return;
		float z = Math.Min(area.Width / (float)Image.Width, area.Height / (float)Image.Height);
		if (!enlargeSmall) z = Math.Min(1f, z);
		if (z >= 0.999f) return; // shown at 100% or larger: no copy needed
		FitCopy = ImageLoader.Scaled(Image, z, 0);
		FitCopyZoom = z;
	}
}
