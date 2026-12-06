using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MinView;

internal static class WicDecoder
{
	public static Image Decode(byte[] bytes)
	{
		using MemoryStream bitmapStream = new MemoryStream(bytes);
		BitmapSource bitmapSource = BitmapDecoder.Create(bitmapStream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0];
		int num = 1;
		try
		{
			if (bitmapSource.Metadata is BitmapMetadata bitmapMetadata && bitmapMetadata.GetQuery("System.Photo.Orientation") is ushort num2)
			{
				num = num2;
			}
		}
		catch
		{
		}
		FormatConvertedBitmap formatConvertedBitmap = new FormatConvertedBitmap(bitmapSource, PixelFormats.Pbgra32, null, 0.0);
		int pixelWidth = formatConvertedBitmap.PixelWidth;
		int pixelHeight = formatConvertedBitmap.PixelHeight;
		Bitmap bitmap = new Bitmap(pixelWidth, pixelHeight, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
		BitmapData bitmapData = bitmap.LockBits(new Rectangle(0, 0, pixelWidth, pixelHeight), ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
		try
		{
			formatConvertedBitmap.CopyPixels(Int32Rect.Empty, bitmapData.Scan0, bitmapData.Stride * pixelHeight, bitmapData.Stride);
		}
		finally
		{
			bitmap.UnlockBits(bitmapData);
		}
		switch (num)
		{
		case 2:
			bitmap.RotateFlip(RotateFlipType.RotateNoneFlipX);
			break;
		case 3:
			bitmap.RotateFlip(RotateFlipType.Rotate180FlipNone);
			break;
		case 4:
			bitmap.RotateFlip(RotateFlipType.Rotate180FlipX);
			break;
		case 5:
			bitmap.RotateFlip(RotateFlipType.Rotate90FlipX);
			break;
		case 6:
			bitmap.RotateFlip(RotateFlipType.Rotate90FlipNone);
			break;
		case 7:
			bitmap.RotateFlip(RotateFlipType.Rotate270FlipX);
			break;
		case 8:
			bitmap.RotateFlip(RotateFlipType.Rotate270FlipNone);
			break;
		}
		return bitmap;
	}
}
