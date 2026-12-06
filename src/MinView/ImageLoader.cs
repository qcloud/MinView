using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;

namespace MinView;

internal static class ImageLoader
{
	private const int ExifOrientation = 274;

	public static LoadedImage Load(string path)
	{
		LoadedImage loadedImage = new LoadedImage
		{
			Path = path
		};
		try
		{
			byte[] array = File.ReadAllBytes(path);
			Image image = null;
			try
			{
				image = Image.FromStream(new MemoryStream(array), useEmbeddedColorManagement: false, validateImageData: false);
			}
			catch (ArgumentException)
			{
			}
			if (image == null)
			{
				loadedImage.Image = LoadWithWindowsCodecs(array);
				return loadedImage;
			}
			loadedImage.Animated = image.RawFormat.Equals(ImageFormat.Gif) && image.FrameDimensionsList.Contains(FrameDimension.Time.Guid) && image.GetFrameCount(FrameDimension.Time) > 1;
			if (loadedImage.Animated)
			{
				loadedImage.Image = image;
				return loadedImage;
			}
			ApplyExifOrientation(image);
			loadedImage.Image = ToFastFormat(image);
		}
		catch (Exception ex2)
		{
			loadedImage.Image?.Dispose();
			loadedImage.Image = null;
			loadedImage.Error = ((ex2 is FileNotFoundException) ? "File not found" : "Can't open this image");
		}
		return loadedImage;
	}

	private static void ApplyExifOrientation(Image img)
	{
		if (img.PropertyIdList.Contains(274))
		{
			PropertyItem propertyItem = img.GetPropertyItem(274);
			RotateFlipType? rotateFlipType = OrientationToFlip((propertyItem.Value == null || propertyItem.Value.Length == 0) ? 1 : propertyItem.Value[0]);
			if (rotateFlipType.HasValue)
			{
				img.RotateFlip(rotateFlipType.Value);
				img.RemovePropertyItem(274);
			}
		}
	}

	private static RotateFlipType? OrientationToFlip(int orientation)
	{
		return orientation switch
		{
			2 => RotateFlipType.RotateNoneFlipX, 
			3 => RotateFlipType.Rotate180FlipNone, 
			4 => RotateFlipType.Rotate180FlipX, 
			5 => RotateFlipType.Rotate90FlipX, 
			6 => RotateFlipType.Rotate90FlipNone, 
			7 => RotateFlipType.Rotate270FlipX, 
			8 => RotateFlipType.Rotate270FlipNone, 
			_ => null, 
		};
	}

	private static Image ToFastFormat(Image img)
	{
		if (img.PixelFormat == PixelFormat.Format32bppPArgb)
		{
			return img;
		}
		Bitmap bitmap = new Bitmap(img.Width, img.Height, PixelFormat.Format32bppPArgb);
		float horizontalResolution = img.HorizontalResolution;
		float verticalResolution = img.VerticalResolution;
		if (horizontalResolution > 0f && verticalResolution > 0f)
		{
			bitmap.SetResolution(horizontalResolution, verticalResolution);
		}
		using (Graphics graphics = Graphics.FromImage(bitmap))
		{
			graphics.CompositingMode = CompositingMode.SourceCopy;
			graphics.DrawImage(img, new Rectangle(0, 0, img.Width, img.Height), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel);
		}
		img.Dispose();
		return bitmap;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static Image LoadWithWindowsCodecs(byte[] bytes)
	{
		return WicDecoder.Decode(bytes);
	}
}
