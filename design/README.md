# OpalShell design notes

How OpalShell should look, why, and what a review of it found on 29 December 2026. The pictures show the program's own drawing code over a made-up wallpaper: before at the top, after below.

## The idea

An opal is a quiet stone. Its colors show only where the light catches it. So surfaces stay calm, and color marks one thing: what is in use.

That mark is **the glint**, a short line of light. It always means the same:

| Where | What it marks |
|---|---|
| Menu bar | The open item, at the edge its panel comes from |
| Dock | The active app. Other running apps have a dot |
| Launcher | The selected app |
| Settings | The page you are on |

Don't use the glint for decoration, for the pointer, or for more than one thing on a surface.

## What the review found

| Part | Problem | Now |
|---|---|---|
| Menu bar | Eleven items read as one long line: the same weight and spacing for all | Four groups with room between them: tray, system information, controls, clock |
| Menu bar | Nothing stood out | The time and the active app are semibold. The date and the system symbols are quieter |
| Menu bar | Open and under the pointer looked the same | Open has a stronger plate and the glint |
| Menu bar | Lit icons were narrow and high, and the island almost touched the edges | Square plates, and an even margin around the island |
| Menu bar | A long app name was cut in the middle of a letter | It ends with "…" |
| Menu bar | A blue accent almost vanished on Onyx's lighter bar | Thin lines take the text's color if the accent has a contrast below 3 |
| Dock | The name above an icon had no edge on a dark wallpaper | A thin edge |
| Launcher | A bright frame around the first app was the loudest thing on opening it | A soft plate with the glint |
| Launcher | The search box and the button beside it looked equally important | The button has a plate only while it is in use |
| Settings | The chosen page was a solid block of the accent color | A soft plate, semibold, with the glint |
| Opal | A plum gradient lay over every surface | Almost one color. The full range of an opal is in the glint |

## Rules

- **Text:** 13 pixels in the menu bar, medium weight. Semibold only for the one thing in a group that matters most.
- **Contrast:** at least 4.5 for text, also over a white or black wallpaper, and 3 for the glint. The tests check the themes for both.
- **Plates:** the label's color at 11% under the pointer and 17% when open.
- **Space:** 10 between groups in the menu bar. It grows with the user's own setting for the space between items. While an item is dragged there is none, so that places don't change under the pointer.
- **Movement:** only as an answer to something the user does, and never if Windows' animation effects are off.

## Symbols

The menu bar, its panels and menus, and the launcher have symbols of our own. They are drawn in [Symbols.cs](../src/OpalShell.Core/Symbols.cs) as paths like those of SVG files, and [SymbolArt.cs](../src/OpalShell.Core/SymbolArt.cs) turns them into pixels.

- **Grid:** 24 by 24, with about 2 free on each side.
- **Lines:** 1.5 wide with round ends and corners, and never thinner than 1.2 pixels.
- **Corners:** 3 to 4 for a body, 1 to 2 for what is inside it.
- **Detail:** one small thing inside at most. If it can't be read at 19 pixels, leave it out.
- **Solid** only for amounts and dots: the charge of a battery, or the dot of a wireless network.
- **Not reached is faint, not missing:** the outer waves of a low volume or a weak network stay at 32%, so the symbol keeps its shape.
- **A gap** goes around what lies on top, such as the line through a muted microphone.
- **Sharp:** straight lines move to the nearest whole pixel, and sizes are chosen so that both halves match.

The style takes after the "stroke rounded" set of [Hugeicons](https://hugeicons.com). Every shape was drawn for OpalShell and none was copied.

To add one, give it the character that the same symbol has in Windows' font "Segoe Fluent Icons". A character without a drawing shows the one from that font.

![All symbols](images/symbols.png)

At 100%, 125% and 150%, Windows' symbols above ours:

![Symbols at real sizes](images/symbols-sizes.png)

## Colors of the glint

| Theme | Colors |
|---|---|
| Opal | `#6FD3FF` `#B79CFF` `#FF9CC8` `#FFC08A` `#8CEBC0` |
| Pearl | `#1F7FE0` `#7A55D8` `#CC4A93` |
| Onyx, and themes without a `glint` | The theme's `activeIndicator` |

An accent color chosen by the user replaces it. So does the highlight color of a Windows contrast theme.

## Pictures

![Menu bar in Opal](images/menu-bar-opal.png)
![Menu bar in Onyx](images/menu-bar-onyx.png)
![Menu bar in Pearl](images/menu-bar-pearl.png)
![Dock in Opal](images/dock-opal.png)
![Launcher in Opal](images/launcher.png)
![Settings in Opal](images/settings.png)

## Not done yet

- **A launcher button at the left end of the menu bar.** That side is nearly empty, and it would open the launcher while the Dock is hidden. It needs an item of its own that can be turned off.
- **Our symbols in Settings and on window previews.** They still show those of Windows' font, as do the icons for web links and missing files.
- **A shadow below the Dock.** Its edge is weak on a busy wallpaper.
