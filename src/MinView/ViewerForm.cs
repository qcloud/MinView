using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;

namespace MinView;

internal sealed class ViewerForm : Form
{
	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct SHELLEXECUTEINFO
	{
		public int cbSize;

		public uint fMask;

		public IntPtr hwnd;

		public string lpVerb;

		public string lpFile;

		public string lpParameters;

		public string lpDirectory;

		public int nShow;

		public IntPtr hInstApp;

		public IntPtr lpIDList;

		public string lpClass;

		public IntPtr hkeyClass;

		public uint dwHotKey;

		public IntPtr hIcon;

		public IntPtr hProcess;
	}

	private static readonly Color Bg = Color.FromArgb(24, 24, 24);

	private const int MinW = 240;

	private const int MinH = 160;

	private const float MinZoom = 0.01f;

	private const float MaxZoom = 50f;

	private const string SettingsKey = "Software\\MinView";

	private List<string> _files = new List<string>();

	private int _index = -1;

	private LoadedImage _current;

	private readonly Dictionary<string, Task<LoadedImage>> _cache = new Dictionary<string, Task<LoadedImage>>(StringComparer.OrdinalIgnoreCase);

	private int _loadToken;

	private float _zoom = 1f;

	private bool _fit = true;

	private int _rotation;

	private PointF _pan;

	private bool _fullScreen;

	private bool _windowSized;

	private bool _enlargeSmall = true;

	private Rectangle _normalBounds;

	private bool _settingBounds;

	private Bitmap _scaled;

	private Image _scaledSource;

	private float _scaledZoom;

	private int _scaledRotation;

	private readonly Timer _hqTimer = new Timer
	{
		Interval = 120
	};

	private bool _buttonsVisible;

	private int _hoverButton;

	private int _pressedButton;

	private readonly Timer _hoverTimer = new Timer
	{
		Interval = 100
	};

	// Transition between images
	private TransitionKind _transitionKind = TransitionKind.Crossfade;

	private int _transitionMs = 260;

	private GdiSurface _tFrom;

	private GdiSurface _tTo;

	private System.Diagnostics.Stopwatch _tClock;

	private int _tDir = 1;

	private GdiSurface _tBack;

	private bool _animating;

	private bool _mouseDown;

	private bool _panning;

	private Point _downPos;

	private PointF _panAtDown;

	private readonly ContextMenuStrip _menu = new ContextMenuStrip();

	private ToolStripMenuItem _infoItem;

	private ToolStripMenuItem _fullItem;

	private ToolStripMenuItem _topItem;

	private ToolStripMenuItem _enlargeItem;

	private Image Img => _current?.Image;

	private Rectangle WorkArea => Screen.FromRectangle(base.Bounds).WorkingArea;

	private Rectangle CloseRect => new Rectangle(base.ClientSize.Width - Px(46), 0, Px(46), Px(32));

	private Rectangle MinimizeRect => new Rectangle(base.ClientSize.Width - Px(92), 0, Px(46), Px(32));

	private Rectangle ButtonZone => new Rectangle(base.ClientSize.Width - Px(140), 0, Px(140), Px(72));

	protected override CreateParams CreateParams
	{
		get
		{
			CreateParams createParams = base.CreateParams;
			createParams.Style |= 262144;
			createParams.Style |= 131072;
			return createParams;
		}
	}

	public ViewerForm(string path)
	{
		ViewerForm viewerForm = this;
		Text = "MinView";
		base.FormBorderStyle = FormBorderStyle.None;
		base.StartPosition = FormStartPosition.Manual;
		base.AutoScaleMode = AutoScaleMode.None;
		BackColor = Bg;
		base.KeyPreview = true;
		AllowDrop = true;
		MinimumSize = new Size(120, 90);
		SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, value: true);
		try
		{
			base.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
		}
		catch
		{
		}
		base.TopMost = ReadSetting("TopMost") == 1;
		_enlargeSmall = ReadSetting("NoEnlarge") != 1;
		_transitionKind = (TransitionKind)ReadSetting("Transition", (int)TransitionKind.Crossfade);
		_transitionMs = ReadSetting("TransitionMs", 260);
		BuildMenu();
		ContextMenuStrip = _menu;
		_hqTimer.Tick += delegate
		{
			viewerForm._hqTimer.Stop();
			viewerForm.BuildScaledCopy();
			viewerForm.Invalidate();
			viewerForm.PrepareNeighbours(); // zoom settled: get the next/previous images ready at it
		};
		_hoverTimer.Tick += delegate
		{
			viewerForm.UpdateButtons(Cursor.Position);
		};
		Rectangle workingArea = Screen.FromPoint(Cursor.Position).WorkingArea;
		base.Bounds = new Rectangle(workingArea.Left + (workingArea.Width - 720) / 2, workingArea.Top + (workingArea.Height - 480) / 2, 720, 480);
		if (path != null)
		{
			_files = ImageFiles.InFolderOf(path);
			_index = Math.Max(0, _files.FindIndex((string f) => string.Equals(f, path, StringComparison.OrdinalIgnoreCase)));
			LoadedImage loadedImage = ImageLoader.Load(path);
			_cache[path] = Task.FromResult(loadedImage);
			SetCurrent(loadedImage);
			LayoutForNewImage();
			BuildScaledCopy();
		}
	}

	protected override void OnHandleCreated(EventArgs e)
	{
		base.OnHandleCreated(e);
		int value = 1;
		DwmSetWindowAttribute(base.Handle, 33, ref value, 4);
		int value2 = -2;
		DwmSetWindowAttribute(base.Handle, 34, ref value2, 4);
	}

	protected override void OnShown(EventArgs e)
	{
		base.OnShown(e);
		Prefetch();
	}

	private async void OpenFile(string path)
	{
		_files = ImageFiles.InFolderOf(path);
		_index = Math.Max(0, _files.FindIndex((string f) => string.Equals(f, path, StringComparison.OrdinalIgnoreCase)));
		ClearCache();
		await ShowIndex(_index);
	}

	private async Task ShowIndex(int i, int dir = 1)
	{
		int count = _files.Count;
		if (count != 0)
		{
			i = (i % count + count) % count;
			_index = i;
			string path = _files[i];
			int token = ++_loadToken;
			Task<LoadedImage> orLoad = GetOrLoad(path);
			LoadedImage loadedImage = ((!orLoad.IsCompleted) ? (await orLoad) : orLoad.Result);
			LoadedImage current = loadedImage;
			Task pending = current.PrepareTask;
			if (pending != null && !pending.IsCompleted)
			{
				await pending; // a background rescale is still using it
			}
			if (token == _loadToken && !base.IsDisposed)
			{
				// Keep the magnification (and the spot being looked at) of the image being left.
				bool keepZoom = Img != null && !_fit;
				float zoom = _zoom;
				SizeF oldSize = (Img != null) ? DisplaySize() : SizeF.Empty;
				PointF spot = (oldSize.Width > 0f && oldSize.Height > 0f) ? new PointF(_pan.X / oldSize.Width, _pan.Y / oldSize.Height) : PointF.Empty;
				// What's on screen now (mid-animation, if one is running), to animate from.
				GdiSurface from = null;
				if (_transitionKind != TransitionKind.None && _current != null && base.IsHandleCreated && base.Visible
					&& base.WindowState != FormWindowState.Minimized && base.ClientSize.Width > 0 && base.ClientSize.Height > 0)
				{
					from = CaptureScreen();
					EndTransition();
				}
				SetCurrent(current);
				LayoutForNewImage();
				if (keepZoom && Img != null)
				{
					_fit = false;
					_zoom = zoom;
					SizeF newSize = DisplaySize();
					_pan = new PointF(spot.X * newSize.Width, spot.Y * newSize.Height);
					ClampPan();
				}
				BuildScaledCopy();
				if (from != null)
				{
					StartTransition(from, dir);
				}
				else
				{
					Invalidate();
				}
				Prefetch();
				PrepareNeighbours();
			}
		}
	}

	private void Next()
	{
		_ = ShowIndex(_index + 1, 1);
	}

	private void Previous()
	{
		_ = ShowIndex(_index - 1, -1);
	}

	private void SetCurrent(LoadedImage img)
	{
		if (_current?.Image != null && _current.Animated)
		{
			ImageAnimator.StopAnimate(_current.Image, OnFrameChanged);
		}
		LoadedImage old = _current;
		_current = img;
		if (old != null && old != img && !_cache.Values.Any((Task<LoadedImage> t) => t.Status == TaskStatus.RanToCompletion && t.Result == old))
		{
			old.Dispose();
		}
		_rotation = 0;
		_fit = true;
		_pan = PointF.Empty;
		_scaled?.Dispose();
		_scaled = null;
		_scaledSource = null;
		if (img?.Image != null && img.Animated)
		{
			ImageAnimator.Animate(img.Image, OnFrameChanged);
		}
		Text = ((img == null) ? "MinView" : (Path.GetFileName(img.Path) + " - MinView"));
	}

	private void OnFrameChanged(object sender, EventArgs e)
	{
		if (base.IsHandleCreated && !base.IsDisposed)
		{
			BeginInvoke(new Action(base.Invalidate));
		}
	}

	private Task<LoadedImage> GetOrLoad(string path)
	{
		if (!_cache.TryGetValue(path, out var value))
		{
			Size area = base.ClientSize;
			bool enlarge = _enlargeSmall;
			float fixedZoom = KeptZoom();
			value = Task.Run(delegate
			{
				LoadedImage loaded = ImageLoader.Load(path);
				// Ready-made at the zoom it will be shown at, so showing it is instant.
				loaded.PrepareCopy(loaded.TargetZoom(area, enlarge, fixedZoom));
				return loaded;
			});
			_cache[path] = value;
		}
		return value;
	}

	/// <summary>The magnification the next image will be shown at, or 0 for "fit to window".</summary>
	private float KeptZoom()
	{
		return (Img != null && !_fit) ? _zoom : 0f;
	}

	/// <summary>Rescales the already-loaded next/previous images in the background for the current zoom.</summary>
	private void PrepareNeighbours()
	{
		int count = _files.Count;
		if (count < 2)
		{
			return;
		}
		Size area = base.ClientSize;
		bool enlarge = _enlargeSmall;
		float fixedZoom = KeptZoom();
		foreach (string path in new[] { _files[(_index + 1) % count], _files[(_index - 1 + count) % count] })
		{
			if (!_cache.TryGetValue(path, out var task) || task.Status != TaskStatus.RanToCompletion)
			{
				continue;
			}
			LoadedImage li = task.Result;
			if (li == _current || li.Image == null || li.Animated || (li.PrepareTask != null && !li.PrepareTask.IsCompleted))
			{
				continue;
			}
			float zoom = li.TargetZoom(area, enlarge, fixedZoom);
			if (zoom >= 0.999f || li.HasCopyFor(zoom))
			{
				continue;
			}
			li.PrepareTask = Task.Run(delegate
			{
				li.PrepareCopy(zoom);
			});
		}
	}

	private void Prefetch()
	{
		int count = _files.Count;
		if (count == 0)
		{
			return;
		}
		HashSet<string> keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			_files[_index],
			_files[(_index + 1) % count],
			_files[(_index - 1 + count) % count]
		};
		foreach (string item in keep)
		{
			GetOrLoad(item);
		}
		foreach (string item2 in _cache.Keys.Where((string k) => !keep.Contains(k)).ToList())
		{
			DisposeLater(_cache[item2]);
			_cache.Remove(item2);
		}
	}

	private void ClearCache()
	{
		foreach (Task<LoadedImage> value in _cache.Values)
		{
			DisposeLater(value);
		}
		_cache.Clear();
	}

	private void DisposeLater(Task<LoadedImage> task)
	{
		task.ContinueWith(delegate(Task<LoadedImage> t)
		{
			if (t.Status == TaskStatus.RanToCompletion && t.Result != _current)
			{
				t.Result.Dispose();
			}
		}, TaskScheduler.FromCurrentSynchronizationContext());
	}

	private Size RotatedImageSize()
	{
		Image img = Img;
		if (img == null)
		{
			return Size.Empty;
		}
		if (_rotation % 180 != 0)
		{
			return new Size(img.Height, img.Width);
		}
		return img.Size;
	}

	private SizeF DisplaySize()
	{
		Size size = RotatedImageSize();
		return new SizeF((float)size.Width * _zoom, (float)size.Height * _zoom);
	}

	private float FitZoom(Size area)
	{
		Size size = RotatedImageSize();
		if (size.Width == 0 || size.Height == 0 || area.Width <= 0 || area.Height <= 0)
		{
			return 1f;
		}
		float num = Math.Min((float)area.Width / (float)size.Width, (float)area.Height / (float)size.Height);
		if (!_enlargeSmall)
		{
			return Math.Min(1f, num);
		}
		return num;
	}

	private float CurrentFitZoom()
	{
		return FitZoom(base.ClientSize);
	}

	private PointF ImageCentreOnScreen()
	{
		Point point = (base.IsHandleCreated ? PointToScreen(Point.Empty) : base.Location);
		return new PointF((float)point.X + (float)base.ClientSize.Width / 2f + _pan.X, (float)point.Y + (float)base.ClientSize.Height / 2f + _pan.Y);
	}

	private PointF WindowCentreOnScreen()
	{
		return new PointF((float)base.Left + (float)base.Width / 2f, (float)base.Top + (float)base.Height / 2f);
	}

	private void LayoutForNewImage()
	{
		if (Img == null)
		{
			Invalidate();
			return;
		}
		if (!_windowSized && !_fullScreen && base.WindowState == FormWindowState.Normal)
		{
			SizeWindowToImage();
			return;
		}
		_fit = true;
		_zoom = CurrentFitZoom();
		_pan = PointF.Empty;
		Invalidate();
	}

	private void SizeWindowToImage()
	{
		EndTransition();
		if (Img != null)
		{
			if (_fullScreen)
			{
				ToggleFullScreen();
			}
			if (base.WindowState != 0)
			{
				base.WindowState = FormWindowState.Normal;
			}
			PointF value = WindowCentreOnScreen();
			Rectangle workingArea = Screen.FromPoint(Point.Round(value)).WorkingArea;
			Size size = RotatedImageSize();
			float num = Math.Min(1f, Math.Min((float)workingArea.Width * 0.92f / (float)size.Width, (float)workingArea.Height * 0.92f / (float)size.Height));
			int num2 = Clamp((int)Math.Round((float)size.Width * num), 240, workingArea.Width);
			int num3 = Clamp((int)Math.Round((float)size.Height * num), 160, workingArea.Height);
			int x = Clamp((int)Math.Round(value.X - (float)num2 / 2f), workingArea.Left, workingArea.Right - num2);
			int y = Clamp((int)Math.Round(value.Y - (float)num3 / 2f), workingArea.Top, workingArea.Bottom - num3);
			_settingBounds = true;
			base.Bounds = new Rectangle(x, y, num2, num3);
			_settingBounds = false;
			_windowSized = true;
			_fit = true;
			_zoom = CurrentFitZoom();
			_pan = PointF.Empty;
			BuildScaledCopy();
			Invalidate();
		}
	}

	private void ClampPan()
	{
		SizeF sizeF = DisplaySize();
		Size clientSize = base.ClientSize;
		float num = Math.Max(0f, (sizeF.Width - (float)clientSize.Width) / 2f);
		float num2 = Math.Max(0f, (sizeF.Height - (float)clientSize.Height) / 2f);
		_pan = new PointF(Math.Max(0f - num, Math.Min(num, _pan.X)), Math.Max(0f - num2, Math.Min(num2, _pan.Y)));
	}

	private bool CanPan()
	{
		SizeF sizeF = DisplaySize();
		if (!(sizeF.Width > (float)base.ClientSize.Width + 0.5f))
		{
			return sizeF.Height > (float)base.ClientSize.Height + 0.5f;
		}
		return true;
	}

	private static int Clamp(int v, int min, int max)
	{
		if (max >= min)
		{
			return Math.Max(min, Math.Min(max, v));
		}
		return min;
	}

	private void ZoomAt(float newZoom, Point anchor)
	{
		EndTransition();
		if (Img != null)
		{
			newZoom = Math.Max(0.01f, Math.Min(50f, newZoom));
			if (!(Math.Abs(newZoom - _zoom) < 1E-05f))
			{
				PointF pointF = ImageCentreOnScreen();
				float num = newZoom / _zoom;
				PointF pointF2 = new PointF((float)anchor.X + (pointF.X - (float)anchor.X) * num, (float)anchor.Y + (pointF.Y - (float)anchor.Y) * num);
				_zoom = newZoom;
				_fit = false;
				Point point = WindowCentre();
				_pan = new PointF(pointF2.X - (float)point.X, pointF2.Y - (float)point.Y);
				ClampPan();
				Invalidate();
				_hqTimer.Stop();
				_hqTimer.Start();
			}
		}
	}

	private Point WindowCentre()
	{
		if (!base.IsHandleCreated)
		{
			return Point.Round(WindowCentreOnScreen());
		}
		return PointToScreen(new Point(base.ClientSize.Width / 2, base.ClientSize.Height / 2));
	}

	private void ZoomBy(float factor)
	{
		ZoomAt(_zoom * factor, WindowCentre());
	}

	private void FitToWindow()
	{
		EndTransition();
		if (Img != null)
		{
			_fit = true;
			_zoom = CurrentFitZoom();
			_pan = PointF.Empty;
			BuildScaledCopy();
			Invalidate();
		}
	}

	private void ToggleZoom(Point anchor)
	{
		if (Img == null)
		{
			ShowOpenDialog();
			return;
		}
		float num = CurrentFitZoom();
		if (_fit || Math.Abs(_zoom - num) < 0.001f)
		{
			ZoomAt((Math.Abs(_zoom - 1f) < 0.001f) ? 2f : 1f, anchor);
		}
		else
		{
			FitToWindow();
		}
	}

	private void Rotate(int degrees)
	{
		EndTransition();
		if (Img != null)
		{
			_rotation = (_rotation + degrees + 360) % 360;
			if (_fit)
			{
				FitToWindow();
			}
			else
			{
				ClampPan();
				Invalidate();
			}
			BuildScaledCopy();
		}
	}

	private void ToggleFullScreen()
	{
		EndTransition();
		_settingBounds = true;
		if (!_fullScreen)
		{
			_normalBounds = base.Bounds;
			_fullScreen = true;
			base.Bounds = Screen.FromRectangle(base.Bounds).Bounds;
		}
		else
		{
			_fullScreen = false;
			base.Bounds = _normalBounds;
		}
		_settingBounds = false;
		if (_fit)
		{
			_zoom = CurrentFitZoom();
			_pan = PointF.Empty;
		}
		ClampPan();
		BuildScaledCopy();
		Invalidate();
	}

	private void ToggleEnlargeSmall()
	{
		_enlargeSmall = !_enlargeSmall;
		WriteSetting("NoEnlarge", (!_enlargeSmall) ? 1 : 0);
		if (_fit)
		{
			FitToWindow();
		}
	}

	protected override void OnPaint(PaintEventArgs e)
	{
		if (TransitionReady())
		{
			int w = base.ClientSize.Width;
			int h = base.ClientSize.Height;
			DrawTransitionFrame(BackBuffer(w, h), withButtons: true);
			IntPtr hdc = e.Graphics.GetHdc();
			try
			{
				TransitionPainter.Copy(hdc, _tBack, w, h);
			}
			finally
			{
				e.Graphics.ReleaseHdc(hdc);
			}
			return;
		}
		PaintImage(e.Graphics);
		if (_buttonsVisible)
		{
			e.Graphics.ResetTransform();
			DrawButtons(e.Graphics);
		}
	}

	private void PaintImage(Graphics g)
	{
		g.Clear(_fullScreen ? Color.Black : Bg);
		if (_current == null)
		{
			DrawHint(g, "Right-click to open an image\nor drop one here");
			return;
		}
		Image img = Img;
		if (img == null)
		{
			DrawHint(g, (_current.Error ?? "Can't open this image") + "\n" + Path.GetFileName(_current.Path));
			return;
		}
		if (_current.Animated)
		{
			ImageAnimator.UpdateFrames(img);
		}
		SizeF sizeF = DisplaySize();
		float num = (float)Math.Round((float)base.ClientSize.Width / 2f + _pan.X - sizeF.Width / 2f);
		float num2 = (float)Math.Round((float)base.ClientSize.Height / 2f + _pan.Y - sizeF.Height / 2f);
		if (_zoom < 0.999f && !_current.Animated && ScaledCopyValid())
		{
			g.InterpolationMode = InterpolationMode.NearestNeighbor;
			g.DrawImage(_scaled, (int)num, (int)num2, _scaled.Width, _scaled.Height);
			return;
		}
		bool flag = Math.Abs(_zoom - 1f) < 0.001f;
		g.InterpolationMode = ((flag || (!_fit && _zoom >= 3f)) ? InterpolationMode.NearestNeighbor : ((_zoom < 1f) ? InterpolationMode.Bilinear : InterpolationMode.HighQualityBilinear));
		g.PixelOffsetMode = PixelOffsetMode.Half;
		g.TranslateTransform(num + sizeF.Width / 2f, num2 + sizeF.Height / 2f);
		g.RotateTransform(_rotation);
		g.ScaleTransform(_zoom, _zoom);
		g.DrawImage(img, (float)(-img.Width) / 2f, (float)(-img.Height) / 2f, img.Width, img.Height);
		if (_zoom < 0.999f && !_current.Animated && !_hqTimer.Enabled)
		{
			_hqTimer.Start();
		}
	}

	private int Px(int px)
	{
		return px * base.DeviceDpi / 96;
	}

	private int ButtonAt(Point client)
	{
		if (!_buttonsVisible)
		{
			return 0;
		}
		if (CloseRect.Contains(client))
		{
			return 2;
		}
		if (MinimizeRect.Contains(client))
		{
			return 1;
		}
		return 0;
	}

	private void UpdateButtons(Point screen)
	{
		Point pt = PointToClient(screen);
		bool flag = base.Bounds.Contains(screen) && ButtonZone.Contains(pt) && base.WindowState != FormWindowState.Minimized;
		int num = (flag ? (CloseRect.Contains(pt) ? 2 : (MinimizeRect.Contains(pt) ? 1 : 0)) : 0);
		if (flag != _buttonsVisible || num != _hoverButton)
		{
			_buttonsVisible = flag;
			_hoverButton = num;
			Invalidate(ButtonZone);
		}
		if (flag)
		{
			if (!_hoverTimer.Enabled)
			{
				_hoverTimer.Start();
			}
		}
		else
		{
			_hoverTimer.Stop();
			_pressedButton = 0;
		}
	}

	private void DrawButtons(Graphics g)
	{
		Rectangle closeRect = CloseRect;
		Rectangle minimizeRect = MinimizeRect;
		using (SolidBrush brush = new SolidBrush(Color.FromArgb(150, 20, 20, 20)))
		{
			g.FillRectangle(brush, Rectangle.Union(minimizeRect, closeRect));
		}
		if (_hoverButton == 2)
		{
			using SolidBrush brush2 = new SolidBrush((_pressedButton == 2) ? Color.FromArgb(241, 112, 122) : Color.FromArgb(232, 17, 35));
			g.FillRectangle(brush2, closeRect);
		}
		else if (_hoverButton == 1)
		{
			using SolidBrush brush3 = new SolidBrush(Color.FromArgb((_pressedButton == 1) ? 90 : 60, 255, 255, 255));
			g.FillRectangle(brush3, minimizeRect);
		}
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.PixelOffsetMode = PixelOffsetMode.Default;
		float num = (float)base.DeviceDpi / 96f;
		using (Pen pen = new Pen(Color.White, Math.Max(1f, num)))
		{
			float num2 = (float)minimizeRect.Left + (float)minimizeRect.Width / 2f;
			float num3 = (float)minimizeRect.Top + (float)minimizeRect.Height / 2f;
			g.DrawLine(pen, num2 - 5f * num, num3, num2 + 5f * num, num3);
			num2 = (float)closeRect.Left + (float)closeRect.Width / 2f;
			num3 = (float)closeRect.Top + (float)closeRect.Height / 2f;
			g.DrawLine(pen, num2 - 5f * num, num3 - 5f * num, num2 + 5f * num, num3 + 5f * num);
			g.DrawLine(pen, num2 - 5f * num, num3 + 5f * num, num2 + 5f * num, num3 - 5f * num);
		}
		g.SmoothingMode = SmoothingMode.Default;
	}

	private void DrawHint(Graphics g, string text)
	{
		TextRenderer.DrawText(g, text, Font, base.ClientRectangle, Color.FromArgb(150, 150, 150), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
	}

	private bool ScaledCopyValid()
	{
		if (_scaled != null && _scaledSource == Img && _scaledRotation == _rotation)
		{
			return Math.Abs(_scaledZoom - _zoom) < 1E-05f;
		}
		return false;
	}

	private void BuildScaledCopy()
	{
		Image img = Img;
		if (img == null || _current.Animated || _zoom >= 0.999f || ScaledCopyValid())
		{
			return;
		}
		_scaled?.Dispose();
		// Made in the background while prefetching? Use it instead of rescaling now.
		_scaled = ((_rotation == 0) ? _current.TakeCopy(_zoom) : null) ?? ImageLoader.Scaled(img, _zoom, _rotation);
		_scaledSource = img;
		_scaledZoom = _zoom;
		_scaledRotation = _rotation;
	}

	// ------------------------------------------------------------------
	// Transitions
	// ------------------------------------------------------------------

	/// <summary>The window as it would be painted now, as a GDI bitmap.</summary>
	private GdiSurface Snapshot()
	{
		using (Bitmap bmp = new Bitmap(base.ClientSize.Width, base.ClientSize.Height, PixelFormat.Format32bppRgb))
		{
			using (Graphics g = Graphics.FromImage(bmp))
			{
				PaintImage(g);
			}
			return new GdiSurface(bmp);
		}
	}

	/// <summary>Exactly what's on screen now: the current animation frame if one is running, otherwise the image.</summary>
	private GdiSurface CaptureScreen()
	{
		if (!TransitionReady())
		{
			return Snapshot();
		}
		using (Bitmap bmp = new Bitmap(base.ClientSize.Width, base.ClientSize.Height, PixelFormat.Format32bppRgb))
		{
			GdiSurface surface = new GdiSurface(bmp);
			DrawTransitionFrame(surface.Dc, withButtons: false);
			return surface;
		}
	}

	private bool TransitionReady()
	{
		if (_tFrom != null && _tTo != null && _tTo.Width == base.ClientSize.Width && _tTo.Height == base.ClientSize.Height)
		{
			return _tFrom.Width == _tTo.Width && _tFrom.Height == _tTo.Height;
		}
		return false;
	}

	private void StartTransition(GdiSurface from, int dir)
	{
		_tFrom = from;
		_tTo = Snapshot();
		_tDir = ((dir >= 0) ? 1 : (-1));
		if (!TransitionReady())
		{
			EndTransition();
			return;
		}
		_tClock = System.Diagnostics.Stopwatch.StartNew();
		if (!_animating)
		{
			_animating = true;
			timeBeginPeriod(1);
			Application.Idle += AnimateWhileIdle;
		}
		RenderTransitionFrame();
	}

	/// <summary>Draws animation frames whenever there's no input to handle, one per screen
	/// refresh (DwmFlush waits for the next one), straight to the window.</summary>
	private void AnimateWhileIdle(object sender, EventArgs e)
	{
		while (_animating && !base.IsDisposed && !PeekMessage(out _, IntPtr.Zero, 0, 0, 0))
		{
			if (!TransitionReady() || _tClock.ElapsedMilliseconds >= _transitionMs)
			{
				EndTransition();
				break;
			}
			RenderTransitionFrame();
			if (DwmFlush() != 0)
			{
				System.Threading.Thread.Sleep(4); // no desktop compositor: pace by time instead
			}
		}
	}

	private void RenderTransitionFrame()
	{
		if (!TransitionReady() || !base.IsHandleCreated)
		{
			return;
		}
		int w = base.ClientSize.Width;
		int h = base.ClientSize.Height;
		DrawTransitionFrame(BackBuffer(w, h), withButtons: true);
		IntPtr dc = GetDC(base.Handle);
		try
		{
			TransitionPainter.Copy(dc, _tBack, w, h);
		}
		finally
		{
			ReleaseDC(base.Handle, dc);
		}
	}

	/// <summary>The frame is built off-screen, then shown in one copy, so it never appears half-drawn.</summary>
	private IntPtr BackBuffer(int w, int h)
	{
		if (_tBack == null || _tBack.Width != w || _tBack.Height != h)
		{
			_tBack?.Dispose();
			using (Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppRgb))
			{
				_tBack = new GdiSurface(bmp);
			}
		}
		return _tBack.Dc;
	}

	private void DrawTransitionFrame(IntPtr dc, bool withButtons)
	{
		float t = _tClock.ElapsedMilliseconds / (float)Math.Max(1, _transitionMs);
		TransitionPainter.Draw(dc, base.ClientSize.Width, base.ClientSize.Height, _tFrom, _tTo, _transitionKind, t, _tDir, _fullScreen ? Color.Black : Bg);
		if (withButtons && _buttonsVisible)
		{
			using (Graphics g = Graphics.FromHdc(dc))
			{
				DrawButtons(g);
			}
		}
	}

	/// <summary>Jumps to the end of a running transition (also used when the user does something else).</summary>
	private void EndTransition()
	{
		if (_animating)
		{
			_animating = false;
			Application.Idle -= AnimateWhileIdle;
			timeEndPeriod(1);
		}
		if (_tFrom != null || _tTo != null || _tBack != null)
		{
			_tFrom?.Dispose();
			_tTo?.Dispose();
			_tBack?.Dispose();
			_tFrom = (_tTo = (_tBack = null));
			Invalidate();
		}
	}

	private void SetTransition(TransitionKind kind)
	{
		EndTransition();
		_transitionKind = kind;
		WriteSetting("Transition", (int)kind);
	}

	private void SetTransitionSpeed(int ms)
	{
		_transitionMs = ms;
		WriteSetting("TransitionMs", ms);
	}

	protected override void OnMouseDown(MouseEventArgs e)
	{
		base.OnMouseDown(e);
		if (e.Button == MouseButtons.Left)
		{
			EndTransition();
			int num = ButtonAt(e.Location);
			if (num != 0)
			{
				_pressedButton = num;
				Invalidate(ButtonZone);
				return;
			}
			_mouseDown = true;
			_downPos = e.Location;
			_panAtDown = _pan;
			_panning = CanPan();
		}
	}

	protected override void OnMouseMove(MouseEventArgs e)
	{
		base.OnMouseMove(e);
		UpdateButtons(PointToScreen(e.Location));
		if (!_mouseDown)
		{
			Cursor = ((ButtonAt(e.Location) != 0) ? Cursors.Default : (CanPan() ? Cursors.SizeAll : Cursors.Default));
			return;
		}
		int num = e.X - _downPos.X;
		int num2 = e.Y - _downPos.Y;
		if (_panning)
		{
			_pan = new PointF(_panAtDown.X + (float)num, _panAtDown.Y + (float)num2);
			ClampPan();
			Invalidate();
		}
		else if (!_fullScreen && (Math.Abs(num) > SystemInformation.DragSize.Width || Math.Abs(num2) > SystemInformation.DragSize.Height))
		{
			_mouseDown = false;
			ReleaseCapture();
			SendMessage(base.Handle, 161, (IntPtr)2, IntPtr.Zero);
		}
	}

	protected override void OnMouseUp(MouseEventArgs e)
	{
		base.OnMouseUp(e);
		_mouseDown = false;
		if (_pressedButton == 0)
		{
			return;
		}
		int pressedButton = _pressedButton;
		_pressedButton = 0;
		Invalidate(ButtonZone);
		if (ButtonAt(e.Location) == pressedButton)
		{
			if (pressedButton == 2)
			{
				Close();
			}
			else
			{
				base.WindowState = FormWindowState.Minimized;
			}
		}
	}

	protected override void OnMouseDoubleClick(MouseEventArgs e)
	{
		base.OnMouseDoubleClick(e);
		if (ButtonAt(e.Location) == 0 && e.Button == MouseButtons.Left)
		{
			ToggleZoom(PointToScreen(e.Location));
		}
	}

	protected override void OnMouseWheel(MouseEventArgs e)
	{
		base.OnMouseWheel(e);
		ZoomAt(_zoom * (float)Math.Pow(1.2, (double)e.Delta / 120.0), PointToScreen(e.Location));
	}

	protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
	{
		switch (keyData)
		{
		case Keys.Space:
		case Keys.Next:
		case Keys.Right:
			Next();
			return true;
		case Keys.Back:
		case Keys.Prior:
		case Keys.Left:
			Previous();
			return true;
		case Keys.Home:
			_ = ShowIndex(0, -1);
			return true;
		case Keys.End:
			_ = ShowIndex(_files.Count - 1);
			return true;
		case Keys.Escape:
			if (_fullScreen)
			{
				ToggleFullScreen();
			}
			else
			{
				Close();
			}
			return true;
		case Keys.Return:
		case Keys.F:
		case Keys.F11:
			ToggleFullScreen();
			return true;
		case Keys.Up:
		case Keys.Add:
		case Keys.Oemplus:
		case Keys.Oemplus | Keys.Shift:
			ZoomBy(1.25f);
			return true;
		case Keys.Down:
		case Keys.Subtract:
		case Keys.OemMinus:
			ZoomBy(0.8f);
			return true;
		case Keys.D0:
		case Keys.NumPad0:
			FitToWindow();
			return true;
		case Keys.D1:
		case Keys.NumPad1:
			ZoomAt(1f, WindowCentre());
			return true;
		case Keys.R:
			Rotate(90);
			return true;
		case Keys.L:
		case Keys.R | Keys.Shift:
			Rotate(-90);
			return true;
		case Keys.T:
			ToggleTopMost();
			return true;
		case Keys.O | Keys.Control:
			ShowOpenDialog();
			return true;
		case Keys.C | Keys.Control:
			CopyImage();
			return true;
		case Keys.Delete:
			DeleteCurrent();
			return true;
		default:
			return base.ProcessCmdKey(ref msg, keyData);
		}
	}

	protected override void WndProc(ref Message m)
	{
		// WM_NCCALCSIZE: no visible frame, the whole window is the image.
		if (m.Msg == 131 && m.WParam != IntPtr.Zero)
		{
			m.Result = IntPtr.Zero;
			return;
		}
		// WM_NCACTIVATE: when the window gains or loses focus, Windows repaints the (hidden)
		// frame, which showed a title-bar strip over the image while inactive. lParam = -1
		// tells it to handle activation without repainting the frame.
		if (m.Msg == 134)
		{
			m.LParam = new IntPtr(-1);
		}
		base.WndProc(ref m);
		if (m.Msg == 132 && !_fullScreen && base.WindowState == FormWindowState.Normal)
		{
			Point point = PointToClient(new Point((short)(long)m.LParam, (short)((long)m.LParam >> 16)));
			int num = Math.Max(8, base.DeviceDpi * 8 / 96);
			int num2 = num * 2;
			int width = base.ClientSize.Width;
			int height = base.ClientSize.Height;
			bool flag = point.X < num2;
			bool flag2 = point.X >= width - num2;
			bool flag3 = point.Y < num2;
			bool flag4 = point.Y >= height - num2;
			bool flag5 = point.X < num;
			bool flag6 = point.X >= width - num;
			bool flag7 = point.Y < num;
			bool flag8 = point.Y >= height - num;
			int num3 = ((!(flag7 && flag) && !(flag5 && flag3)) ? ((!(flag7 && flag2) && !(flag6 && flag3)) ? ((!(flag8 && flag) && !(flag5 && flag4)) ? (((flag8 && flag2) || (flag6 && flag4)) ? 17 : (flag7 ? 12 : (flag8 ? 15 : (flag5 ? 10 : ((!flag6) ? 1 : 11))))) : 16) : 14) : 13);
			m.Result = (IntPtr)num3;
		}
	}

	protected override void OnResizeEnd(EventArgs e)
	{
		base.OnResizeEnd(e);
		BuildScaledCopy();
		Invalidate();
	}

	protected override void OnResize(EventArgs e)
	{
		base.OnResize(e);
		if (_tFrom != null)
		{
			EndTransition();
		}
		if (!_settingBounds && Img != null && base.WindowState != FormWindowState.Minimized)
		{
			if (_fit)
			{
				_zoom = FitZoom(base.ClientSize);
				_pan = PointF.Empty;
			}
			ClampPan();
			Invalidate();
		}
	}

	protected override void OnDragEnter(DragEventArgs e)
	{
		base.OnDragEnter(e);
		if (e.Data.GetDataPresent(DataFormats.FileDrop))
		{
			e.Effect = DragDropEffects.Copy;
		}
	}

	protected override void OnDragDrop(DragEventArgs e)
	{
		base.OnDragDrop(e);
		if (e.Data.GetData(DataFormats.FileDrop) is string[] source)
		{
			string text = source.FirstOrDefault(ImageFiles.IsImage) ?? source.FirstOrDefault(File.Exists);
			if (text != null)
			{
				OpenFile(text);
			}
		}
	}

	private void BuildMenu()
	{
		_infoItem = new ToolStripMenuItem
		{
			Enabled = false
		};
		_fullItem = Item("Full screen", "F11", ToggleFullScreen);
		_topItem = Item("Always on top", "T", ToggleTopMost);
		_enlargeItem = Item("Enlarge small images to fit", "", ToggleEnlargeSmall);
		ToolStripMenuItem transitions = new ToolStripMenuItem("Transition between images");
		var kindItems = new List<(ToolStripMenuItem Item, TransitionKind Kind)>();
		foreach (var (kind, name) in TransitionInfo.All)
		{
			TransitionKind k = kind;
			ToolStripMenuItem it = new ToolStripMenuItem(name);
			it.Click += delegate { SetTransition(k); };
			kindItems.Add((it, kind));
			transitions.DropDownItems.Add(it);
		}
		transitions.DropDownItems.Add(new ToolStripSeparator());
		var speedItems = new List<(ToolStripMenuItem Item, int Ms)>();
		foreach (var (ms, name) in TransitionInfo.Speeds)
		{
			int m = ms;
			ToolStripMenuItem it = new ToolStripMenuItem(name);
			it.Click += delegate { SetTransitionSpeed(m); };
			speedItems.Add((it, ms));
			transitions.DropDownItems.Add(it);
		}
		transitions.DropDownOpening += delegate
		{
			foreach (var (it, kind) in kindItems) it.Checked = kind == _transitionKind;
			foreach (var (it, ms) in speedItems)
			{
				it.Checked = ms == _transitionMs;
				it.Enabled = _transitionKind != TransitionKind.None;
			}
		};
		ToolStripMenuItem defaults = new ToolStripMenuItem("Default image viewer");
		defaults.DropDownItems.Add(Item("Choose file types for MinView…", "", MakeDefault));
		defaults.DropDownItems.Add(Item("Remove MinView from Windows' app list", "", RemoveDefault));
		_menu.Items.AddRange(new ToolStripItem[28]
		{
			_infoItem,
			new ToolStripSeparator(),
			Item("Open…", "Ctrl+O", ShowOpenDialog),
			Item("Next image", "→", Next),
			Item("Previous image", "←", Previous),
			new ToolStripSeparator(),
			Item("Zoom in", "+ / wheel", delegate
			{
				ZoomBy(1.25f);
			}),
			Item("Zoom out", "−", delegate
			{
				ZoomBy(0.8f);
			}),
			Item("Fit", "0", FitToWindow),
			Item("Actual size (100%)", "1", delegate
			{
				ZoomAt(1f, WindowCentre());
			}),
			Item("Size window to image", "", SizeWindowToImage),
			_enlargeItem,
			Item("Rotate right", "R", delegate
			{
				Rotate(90);
			}),
			Item("Rotate left", "L", delegate
			{
				Rotate(-90);
			}),
			new ToolStripSeparator(),
			_fullItem,
			_topItem,
			transitions,
			new ToolStripSeparator(),
			Item("Copy image", "Ctrl+C", CopyImage),
			Item("Copy file path", "", delegate
			{
				if (_current != null)
				{
					Clipboard.SetText(_current.Path);
				}
			}),
			Item("Show in folder", "", ShowInFolder),
			Item("File properties", "", ShowProperties),
			Item("Delete to Recycle Bin", "Del", DeleteCurrent),
			new ToolStripSeparator(),
			defaults,
			new ToolStripSeparator(),
			Item("Close", "Esc", base.Close)
		});
		_menu.Opening += delegate
		{
			_infoItem.Text = InfoText();
			_fullItem.Checked = _fullScreen;
			_topItem.Checked = base.TopMost;
			_enlargeItem.Checked = _enlargeSmall;
			bool flag = Img != null;
			foreach (ToolStripItem item in _menu.Items)
			{
				if (item is ToolStripMenuItem toolStripMenuItem && toolStripMenuItem != _infoItem && toolStripMenuItem.Text != "Open…" && toolStripMenuItem.Text != "Close" && toolStripMenuItem != defaults && toolStripMenuItem != _topItem && toolStripMenuItem != _enlargeItem && toolStripMenuItem != transitions)
				{
					toolStripMenuItem.Enabled = _current != null && (flag || toolStripMenuItem.Text.Contains("image") || toolStripMenuItem.Text.Contains("folder") || toolStripMenuItem.Text.Contains("path") || toolStripMenuItem.Text.Contains("Delete") || toolStripMenuItem.Text.Contains("properties"));
				}
			}
		};
		static ToolStripMenuItem Item(string text, string keys, Action action)
		{
			ToolStripMenuItem toolStripMenuItem2 = new ToolStripMenuItem(text);
			toolStripMenuItem2.ShortcutKeyDisplayString = keys;
			toolStripMenuItem2.Click += delegate
			{
				action();
			};
			return toolStripMenuItem2;
		}
	}

	private string InfoText()
	{
		if (_current == null)
		{
			return "MinView";
		}
		string text = Path.GetFileName(_current.Path);
		if (text.Length > 48)
		{
			text = text.Substring(0, 45) + "…";
		}
		string text2 = ((Img != null) ? $"   {Img.Width} × {Img.Height}   {Math.Round(_zoom * 100f)}%" : "");
		return $"{text}{text2}   ({_index + 1} / {_files.Count})";
	}

	private void ShowOpenDialog()
	{
		using OpenFileDialog openFileDialog = new OpenFileDialog();
		string text = string.Join(";", ImageFiles.All.Select((string x) => "*" + x));
		openFileDialog.Filter = "Images|" + text + "|All files|*.*";
		if (_current != null)
		{
			openFileDialog.InitialDirectory = Path.GetDirectoryName(_current.Path);
		}
		if (openFileDialog.ShowDialog(this) == DialogResult.OK)
		{
			OpenFile(openFileDialog.FileName);
		}
	}

	private void ToggleTopMost()
	{
		base.TopMost = !base.TopMost;
		WriteSetting("TopMost", base.TopMost ? 1 : 0);
	}

	private void CopyImage()
	{
		if (Img == null)
		{
			return;
		}
		using Bitmap bitmap = new Bitmap(Img);
		if (_rotation == 90)
		{
			bitmap.RotateFlip(RotateFlipType.Rotate90FlipNone);
		}
		else if (_rotation == 180)
		{
			bitmap.RotateFlip(RotateFlipType.Rotate180FlipNone);
		}
		else if (_rotation == 270)
		{
			bitmap.RotateFlip(RotateFlipType.Rotate270FlipNone);
		}
		Clipboard.SetImage(bitmap);
	}

	private void ShowInFolder()
	{
		if (_current != null)
		{
			Process.Start("explorer.exe", "/select,\"" + _current.Path + "\"");
		}
	}

	private void ShowProperties()
	{
		if (_current != null)
		{
			SHELLEXECUTEINFO sHELLEXECUTEINFO = default(SHELLEXECUTEINFO);
			sHELLEXECUTEINFO.cbSize = Marshal.SizeOf(typeof(SHELLEXECUTEINFO));
			sHELLEXECUTEINFO.lpVerb = "properties";
			sHELLEXECUTEINFO.lpFile = _current.Path;
			sHELLEXECUTEINFO.nShow = 5;
			sHELLEXECUTEINFO.fMask = 12u;
			SHELLEXECUTEINFO info = sHELLEXECUTEINFO;
			ShellExecuteEx(ref info);
		}
	}

	private void DeleteCurrent()
	{
		if (_current == null || _files.Count == 0)
		{
			return;
		}
		string path = _current.Path;
		if (MessageBox.Show(this, "Move \"" + Path.GetFileName(path) + "\" to the Recycle Bin?", "MinView", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1) != DialogResult.Yes)
		{
			return;
		}
		try
		{
			FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
		}
		catch (Exception ex)
		{
			MessageBox.Show(this, ex.Message, "MinView", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
			return;
		}
		int index = _index;
		_files.RemoveAt(index);
		if (_cache.TryGetValue(path, out var _))
		{
			_cache.Remove(path);
		}
		LoadedImage old = _current;
		if (_files.Count == 0)
		{
			SetCurrent(null);
			old?.Dispose();
			Invalidate();
		}
		else
		{
			_ = ShowIndex((index < _files.Count) ? index : 0).ContinueWith(delegate
			{
				old?.Dispose();
			}, TaskScheduler.FromCurrentSynchronizationContext());
		}
	}

	private void MakeDefault()
	{
		List<string> selectedExtensions;
		using (FileTypesDialog fileTypesDialog = new FileTypesDialog(FileAssociations.RegisteredExtensions()))
		{
			if (fileTypesDialog.ShowDialog(this) != DialogResult.OK)
			{
				return;
			}
			selectedExtensions = fileTypesDialog.SelectedExtensions;
		}
		try
		{
			FileAssociations.Register(selectedExtensions);
		}
		catch (Exception ex)
		{
			MessageBox.Show(this, "Couldn't register MinView: " + ex.Message, "MinView", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
			return;
		}
		if (selectedExtensions.Count == 0)
		{
			MessageBox.Show(this, "MinView is no longer registered for any file type.", "MinView", MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
			return;
		}
		MessageBox.Show(this, "MinView is registered for: " + string.Join(" ", selectedExtensions) + "\n\nWindows asks you to confirm the default yourself. Settings will open next:\n\n• Windows 11: click \"Set default\" at the top of MinView's page (it only covers the types you chose), or click individual types there.\n• Windows 10: choose \"Choose default apps by file type\" and pick MinView for each type.\n\nIf you move MinView.exe later, do this again.", "MinView", MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
		FileAssociations.OpenDefaultAppsSettings();
	}

	private void RemoveDefault()
	{
		try
		{
			FileAssociations.Unregister();
			MessageBox.Show(this, "MinView was removed from Windows' list of image viewers.", "MinView", MessageBoxButtons.OK, MessageBoxIcon.Asterisk);
		}
		catch (Exception ex)
		{
			MessageBox.Show(this, ex.Message, "MinView", MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
		}
	}

	private static int ReadSetting(string name, int fallback = 0)
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\MinView");
			return (registryKey?.GetValue(name) is int num) ? num : fallback;
		}
		catch
		{
			return fallback;
		}
	}

	private static void WriteSetting(string name, int value)
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\MinView");
			registryKey.SetValue(name, value, RegistryValueKind.DWord);
		}
		catch
		{
		}
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_hqTimer.Dispose();
			_hoverTimer.Dispose();
			EndTransition();
			if (_current?.Image != null && _current.Animated)
			{
				ImageAnimator.StopAnimate(_current.Image, OnFrameChanged);
			}
			foreach (Task<LoadedImage> value in _cache.Values)
			{
				if (value.Status == TaskStatus.RanToCompletion)
				{
					value.Result.Dispose();
				}
			}
			_current?.Dispose();
			_scaled?.Dispose();
			_menu.Dispose();
		}
		base.Dispose(disposing);
	}

	[DllImport("winmm.dll")]
	private static extern uint timeBeginPeriod(uint ms);

	[DllImport("winmm.dll")]
	private static extern uint timeEndPeriod(uint ms);

	[DllImport("dwmapi.dll")]
	private static extern int DwmFlush();

	[DllImport("user32.dll")]
	private static extern bool PeekMessage(out NativeMsg msg, IntPtr hWnd, uint min, uint max, uint remove);

	[DllImport("user32.dll")]
	private static extern IntPtr GetDC(IntPtr hWnd);

	[DllImport("user32.dll")]
	private static extern int ReleaseDC(IntPtr hWnd, IntPtr dc);

	[StructLayout(LayoutKind.Sequential)]
	private struct NativeMsg
	{
		public IntPtr hwnd;
		public uint message;
		public IntPtr wParam;
		public IntPtr lParam;
		public uint time;
		public int x;
		public int y;
	}

	[DllImport("dwmapi.dll")]
	private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

	[DllImport("user32.dll")]
	private static extern bool ReleaseCapture();

	[DllImport("user32.dll")]
	private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

	[DllImport("shell32.dll", CharSet = CharSet.Unicode)]
	private static extern bool ShellExecuteEx(ref SHELLEXECUTEINFO info);
}
