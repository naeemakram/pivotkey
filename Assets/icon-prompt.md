# Display Rotator icon

The app icon was generated with Google Gemini on 2026-11-29 from the prompt below.

## Files

| File | What it is |
|---|---|
| `icon-source-gemini.jpg` | Original Gemini output. It has a painted "transparency" checkerboard, not real transparency. |
| `icon.png` | 1024x1024 PNG with a real transparent background, cropped and centred. |
| `../DisplayRotator.ico` | Multi-size Windows icon (16, 24, 32, 48, 64, 128, 256). `build.bat` embeds it in the exe. |
| `make_icon.py` | Removes the checkerboard and builds `icon.png` and the `.ico` (needs Pillow). |

To regenerate after replacing the source image:

```bat
python Assets\make_icon.py Assets\icon-source-gemini.jpg Assets\icon.png DisplayRotator.ico preview.png
build.bat
```

## Prompt

> Design a flat, modern app icon for a Windows desktop utility called "Display Rotator", which switches a computer monitor between landscape and portrait orientation.
>
> Subject: a simple computer monitor shown front-on, slightly tilted mid-rotation, with one bold curved arrow wrapping around part of it to suggest a 90-degree turn. The screen area is a single solid colour, with no content, text or reflections.
>
> Style: flat vector look in the style of Windows 11 Fluent icons. Clean geometric shapes, thick lines and a soft subtle gradient at most. No photorealism, no 3D render, no drop shadow outside the shape, no text or letters.
>
> Colours: a deep blue monitor (#1E5AA8 range) with a bright accent arrow in orange or teal, so it stands out on both light and dark taskbars.
>
> Composition: centred, filling about 85% of a square canvas, with even padding. It must still be recognisable when shrunk to 16x16 pixels, so keep details minimal and shapes chunky.
>
> Output: a square 1024x1024 PNG with a fully transparent background.

## Tips

- Gemini usually paints a fake checkerboard instead of real transparency. Either run `make_icon.py`
  (it removes light grey or white pixels, so the artwork itself must not use those colours) or ask for
  "a plain solid magenta (#FF00FF) background" and key that out.
- Ask for 3-4 variations and pick the one that still reads well at 16x16.
