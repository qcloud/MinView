using System;
using System.Drawing;
using System.Threading.Tasks;

namespace MinView;

internal sealed class LoadedImage : IDisposable
{
	public string Path;

	public Image Image;

	public string Error;

	public bool Animated;

	/// <summary>High-quality downscaled copy made in the background at the zoom this image
	/// will be shown at, so switching to it doesn't have to stop and rescale it.
	/// Guarded by locking this object.</summary>
	public Bitmap FitCopy;

	public float FitCopyZoom;

	/// <summary>A background rescale of this image that is still running, if any.</summary>
	public Task PrepareTask;

	public void Dispose()
	{
		Task pending = PrepareTask;
		if (pending != null && !pending.IsCompleted)
		{
			// Still being read by a background rescale: free it once that's done.
			pending.ContinueWith(_ => Dispose());
			return;
		}
		lock (this)
		{
			Image?.Dispose();
			Image = null;
			FitCopy?.Dispose();
			FitCopy = null;
		}
	}

	/// <summary>The zoom this image will be shown at: <paramref name="fixedZoom"/> when the
	/// viewer keeps a set magnification, otherwise the zoom that fits it into <paramref name="area"/>.</summary>
	public float TargetZoom(Size area, bool enlargeSmall, float fixedZoom)
	{
		if (Image == null) return 1f;
		if (fixedZoom > 0f) return fixedZoom;
		if (area.Width <= 0 || area.Height <= 0) return 1f;
		float z = Math.Min(area.Width / (float)Image.Width, area.Height / (float)Image.Height);
		return enlargeSmall ? z : Math.Min(1f, z);
	}

	public bool HasCopyFor(float zoom)
	{
		lock (this)
		{
			return FitCopy != null && Math.Abs(FitCopyZoom - zoom) < 1E-05f;
		}
	}

	/// <summary>Background thread: make the high-quality copy for this zoom.</summary>
	public void PrepareCopy(float zoom)
	{
		Image img = Image;
		if (img == null || Animated || zoom >= 0.999f) return; // 100% or larger: drawn directly
		Bitmap copy = ImageLoader.Scaled(img, zoom, 0);
		Bitmap old;
		lock (this)
		{
			if (Image == null)
			{
				copy.Dispose();
				return;
			}
			old = FitCopy;
			FitCopy = copy;
			FitCopyZoom = zoom;
		}
		old?.Dispose();
	}

	/// <summary>Hands over the prepared copy if it matches this zoom (the caller then owns it).</summary>
	public Bitmap TakeCopy(float zoom)
	{
		lock (this)
		{
			if (FitCopy == null || Math.Abs(FitCopyZoom - zoom) >= 1E-05f) return null;
			Bitmap copy = FitCopy;
			FitCopy = null;
			return copy;
		}
	}
}
