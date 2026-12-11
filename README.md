# MinView

A tiny, minimal image viewer for Windows 10/11. A single 80 KB `MinView.exe`, built on .NET Framework 4.8, which is already part of Windows, so there's nothing to install.

- **No frame, no bars.** The window is just the image. Drag the image to move the window, and drag any edge or corner to resize it: width and height independently, with the image scaling to fit the window. Close and minimise buttons appear only when you hover over the top-right corner.
- **Everything else is in the right-click menu.**

## Controls

| Action | How |
|---|---|
| Next / previous image in the folder | **→ / ←**. Always, even when zoomed, and wraps around at the ends. Also Page Down / Page Up, Space / Backspace. If you've zoomed in or out, the next image opens at the **same magnification**, showing the same part of the picture (handy for comparing photos). In fit mode, each image is fitted to the window. |
| First / last image | Home / End |
| Zoom | **Mouse wheel**, zooming around the cursor. Also + / − or ↑ / ↓. |
| Fit ⇄ actual size (100%) | **Double-click**, zooming at the clicked point |
| Resize the window | Drag any edge or corner. The window keeps the size you give it, and the image scales to fit. **Size window to image** (right-click) snugs it back around the picture. Small images are enlarged to fit unless you untick **Enlarge small images to fit**. |
| Fit / 100% | 0 / 1 |
| Rotate right / left | R / L (view only, the file isn't changed) |
| Pan a zoomed image | Drag with the left mouse button |
| Move the window | Drag when the whole image is visible |
| Full screen | F11, F or Enter. Esc leaves full screen. |
| Always on top | T (remembered) |
| Transition between images | Right-click › **Transition between images**: None, Crossfade (default), Slide, Push, Wipe, Zoom & fade or Fade through background, at Fast / Normal / Slow speed (remembered). Animations are drawn in step with your screen's refresh, and pressing an arrow mid-animation carries on smoothly from where it is. The next image is prepared in the background at the size it will be shown, so switching doesn't stutter. |
| Open | Ctrl+O, or drop a file on the window |
| Copy image | Ctrl+C |
| Delete to Recycle Bin | Del (asks first) |
| Close / minimise | Move the mouse to the **top-right corner**: close and minimise buttons appear there, and hide again when the mouse leaves. Esc also closes. |

The right-click menu also has: file name, size and position in the folder, **Size window to image**, Copy file path, Show in folder, File properties, and **Default image viewer**.

## Make it the default viewer

Right-click the image, then choose **Default image viewer › Choose file types for MinView…**. Tick the types MinView should open (for example, only JPEG and PNG) and click **Save and open Windows Settings**.

MinView registers itself only for the ticked types, for your Windows account (no admin needed). Windows makes you confirm a new default app yourself:

- **Windows 11:** click **Set default** at the top of MinView's page (it covers only the types you chose), or click individual types.
- **Windows 10:** choose **Choose default apps by file type** and pick MinView for each type.

Available types: JPEG, PNG, GIF, Bitmap, TIFF, Icon, WebP, HEIC/HEIF, AVIF and JPEG XR. Run it again any time to change your choice.

- **Unticking a type:** if MinView is already the default for it, choose another app for that type in Settings. Windows doesn't let apps undo a default.
- **After moving it:** if you move `MinView.exe` to another folder, run this again.
- **Remove:** **Remove MinView from Windows' app list** removes the registration completely.

## Formats

- **Built into Windows:** JPG, PNG, GIF (animated), BMP, TIFF and ICO always work.
- **Via Windows' own codecs:** WebP, HEIC/HEIF, AVIF and JPEG XR are read the same way the Photos app reads them. WebP works out of the box. HEIC and AVIF need the free *HEIF Image Extensions* / *AV1 Video Extension* from the Microsoft Store, which most PCs already have.
- **Orientation:** phone photos are shown the right way up.
- **No file locking:** files aren't locked while shown, so you can rename or delete them in Explorer.

## Build

On Windows with the .NET SDK (any OS works, thanks to the reference-assemblies package):

```bash
dotnet build src/MinView/MinView.csproj -c Release
```

The exe is in `src/MinView/bin/Release/net48/`.
