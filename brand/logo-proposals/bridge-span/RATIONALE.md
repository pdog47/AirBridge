# AirBridge logo proposal: bridge span

Not wired in. The app still draws the old icon. Nothing in `outputs/` was changed.

## What the app uses today

There is no logo file. `MakeIcon()` in `outputs/AirBridge.cs` builds a 64×64 bitmap:

- DodgerBlue circle, inset 1px (`Brushes.DodgerBlue`, `#1E90FF`)
- Two white shapes, each a round head and a stem (`x` at 19 and 39)

That bitmap becomes the only `Icon`, through `GetHicon`, clone, and `DestroyIcon`. Line 181 assigns it to the tray form, `tray.Icon`, `Home`, and `Macros`. Home shows the same icon in a 56×56 picture (`outputs/Home.cs`). `outputs/Build.ps1` compiles the `.cs` files and copies no images.

## Proposal

One white bridge: a thick arch and a deck wider than the arch, clipped to a circle. The opening under the arch is the gap. No stems, no pair of buds.

| File | Use |
| --- | --- |
| `svg/span.svg` | Source. Tray pick. Circle `#1E90FF`, same blue as today. |
| `svg/span-deep.svg` | Same drawing. Circle `#0067B2`, the Home accent (`Color.FromArgb(0, 103, 178)`). |
| `svg/span-audio.svg` | Same bridge plus three bars in the opening (short, tall, short). |

`render.ps1` writes the PNGs with System.Drawing from the same geometry (a cubic stand-in for the SVG quadratic). Sizes: 16, 20, 24, 32, 48, 64, 256. Preview: `preview/compare-sheet.png` (current code redrawn beside the three proposals, on `#F3F7FB` and `#1A252E`, including the 16px icon blown up 4× with nearest-neighbor).

Use **span** for the shared icon. The 16×4 cell still reads as an arch on a bar. Span-deep is the same silhouette if you want the icon to match the Home blue. Do not use span-audio for this shared icon. One `Icon` feeds the tray and the Home picture. At 16px the bars do not resolve, and they tint the opening: center pixel of `span-audio-16.png` is `189,209,255`, while `span-16.png` stays `30,144,255`. The bars only separate on the sheet around 48px and up.

## Measured

`MEASUREMENTS.txt`. All checked files are `Format32bppArgb`. Corner pixel alpha is 0. A fully opaque white pixel exists in each file. The circle interior is opaque. Edges are soft: `span-16.png` is 156 opaque, 55 clear, 45 partial (256 pixels). Same pattern at 32, 64, and 256. `GetHicon` can harden that fringe. The current icon already goes through `GetHicon`, so a PNG loaded the same way matches today's pipeline.

## Replacement, after one variant is approved

Do this only after a pick. Recommended pick: `png/span-64.png`, copied beside the exe as `span-64.png`. 64px matches `MakeIcon` today. Windows scales that for the tray, which is what already happens.

In `outputs/Build.ps1`, after `Set-Location`:

```powershell
Copy-Item "..\brand\logo-proposals\bridge-span\png\span-64.png" "span-64.png" -Force
```

Replace the body of `MakeIcon()` and keep the `GetHicon` lines:

```csharp
static Icon MakeIcon(){
 var file=System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.ExecutablePath),"span-64.png");
 using(var bmp=new Bitmap(file)){
  IntPtr h=bmp.GetHicon();var ic=(Icon)Icon.FromHandle(h).Clone();DestroyIcon(h);return ic;}}
```

For span-deep, copy `png/span-deep-64.png` instead. No other call site changes. Tray, form, Home picture, and Macros all use this icon.

## Still needs a decision

1. Span (`#1E90FF`) or span deep (`#0067B2`).
2. Confirm span-audio stays a sample and is not the tray icon.
3. Then, and only then, edit `MakeIcon` and `Build.ps1`.
