using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace MinView;

internal enum TransitionKind
{
	None = 0,
	Crossfade = 1,
	Slide = 2,
	Push = 3,
	Wipe = 4,
	ZoomFade = 5,
	FadeThroughBlack = 6
}

internal static class TransitionInfo
{
	public static readonly (TransitionKind Kind, string Name)[] All =
	{
		(TransitionKind.None, "None (instant)"),
		(TransitionKind.Crossfade, "Crossfade"),
		(TransitionKind.Slide, "Slide"),
		(TransitionKind.Push, "Push"),
		(TransitionKind.Wipe, "Wipe"),
		(TransitionKind.ZoomFade, "Zoom && fade"),
		(TransitionKind.FadeThroughBlack, "Fade through background"),
	};

	public static readonly (int Ms, string Name)[] Speeds =
	{
		(150, "Fast"),
		(260, "Normal"),
		(450, "Slow"),
	};
}

/// <summary>A GDI bitmap selected into a memory DC, ready for fast BitBlt / AlphaBlend.</summary>
internal sealed class GdiSurface : IDisposable
{
	public readonly IntPtr Dc;
	public readonly int Width, Height;
	private IntPtr _hbmp, _old;

	public GdiSurface(Bitmap bmp)
	{
		Width = bmp.Width;
		Height = bmp.Height;
		_hbmp = bmp.GetHbitmap(Color.Black);
		Dc = CreateCompatibleDC(IntPtr.Zero);
		_old = SelectObject(Dc, _hbmp);
	}

	public void Dispose()
	{
		if (_hbmp == IntPtr.Zero) return;
		SelectObject(Dc, _old);
		DeleteDC(Dc);
		DeleteObject(_hbmp);
		_hbmp = IntPtr.Zero;
	}

	[DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hdc);
	[DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
	[DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
	[DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
}

internal static class TransitionPainter
{
	private const int SRCCOPY = 0x00CC0020;
	private const int HALFTONE = 4;

	/// <param name="t">0..1 progress</param>
	/// <param name="dir">+1 = moving to the next image, -1 = previous</param>
	public static void Draw(IntPtr hdc, int w, int h, GdiSurface from, GdiSurface to, TransitionKind kind, float t, int dir, Color bg)
	{
		t = Math.Max(0f, Math.Min(1f, t));
		float smooth = t * t * (3f - 2f * t);
		float outCubic = 1f - (1f - t) * (1f - t) * (1f - t);

		switch (kind)
		{
			case TransitionKind.Slide:
				Blit(hdc, from, 0, w, h);
				Blit(hdc, to, (int)Math.Round(dir * w * (1f - outCubic)), w, h);
				break;
			case TransitionKind.Push:
			{
				int x = (int)Math.Round(dir * w * outCubic);
				Blit(hdc, from, -x, w, h);
				Blit(hdc, to, dir * w - x, w, h);
				break;
			}
			case TransitionKind.Wipe:
			{
				Blit(hdc, from, 0, w, h);
				int edge = (int)Math.Round(w * smooth);
				if (dir > 0) BitBlt(hdc, w - edge, 0, edge, h, to.Dc, w - edge, 0, SRCCOPY);
				else BitBlt(hdc, 0, 0, edge, h, to.Dc, 0, 0, SRCCOPY);
				break;
			}
			case TransitionKind.ZoomFade:
			{
				Blit(hdc, from, 0, w, h);
				float s = 0.92f + 0.08f * outCubic;
				int dw = (int)Math.Round(w * s), dh = (int)Math.Round(h * s);
				SetStretchBltMode(hdc, HALFTONE);
				Blend(hdc, to, (w - dw) / 2, (h - dh) / 2, dw, dh, smooth);
				break;
			}
			case TransitionKind.FadeThroughBlack:
				Fill(hdc, w, h, bg);
				if (t < 0.5f) Blend(hdc, from, 0, 0, w, h, 1f - Ease(t * 2f));
				else Blend(hdc, to, 0, 0, w, h, Ease((t - 0.5f) * 2f));
				break;
			default: // Crossfade
				Blit(hdc, from, 0, w, h);
				Blend(hdc, to, 0, 0, w, h, smooth);
				break;
		}
	}

	/// <summary>Copies a whole surface onto a DC.</summary>
	public static void Copy(IntPtr hdc, GdiSurface s, int w, int h) => BitBlt(hdc, 0, 0, w, h, s.Dc, 0, 0, SRCCOPY);

	private static float Ease(float t) => t * t * (3f - 2f * t);

	private static void Blit(IntPtr hdc, GdiSurface s, int x, int w, int h)
		=> BitBlt(hdc, x, 0, w, h, s.Dc, 0, 0, SRCCOPY);

	private static void Blend(IntPtr hdc, GdiSurface s, int x, int y, int dw, int dh, float alpha)
	{
		byte a = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(alpha * 255f)));
		if (a == 0) return;
		var bf = new BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = a, AlphaFormat = 0 };
		AlphaBlend(hdc, x, y, dw, dh, s.Dc, 0, 0, s.Width, s.Height, bf);
	}

	private static void Fill(IntPtr hdc, int w, int h, Color c)
	{
		IntPtr brush = CreateSolidBrush(c.R | (c.G << 8) | (c.B << 16));
		var r = new RECT { Right = w, Bottom = h };
		FillRect(hdc, ref r, brush);
		DeleteObject(brush);
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

	[StructLayout(LayoutKind.Sequential)]
	private struct RECT { public int Left, Top, Right, Bottom; }

	[DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr hdc, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);
	[DllImport("msimg32.dll")] private static extern bool AlphaBlend(IntPtr hdc, int x, int y, int w, int h, IntPtr src, int sx, int sy, int sw, int sh, BLENDFUNCTION bf);
	[DllImport("gdi32.dll")] private static extern int SetStretchBltMode(IntPtr hdc, int mode);
	[DllImport("gdi32.dll")] private static extern IntPtr CreateSolidBrush(int color);
	[DllImport("user32.dll")] private static extern int FillRect(IntPtr hdc, ref RECT r, IntPtr brush);
	[DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
}
