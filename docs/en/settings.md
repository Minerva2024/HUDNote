# Settings and overlay behavior

> PerfOverlay v2.4.5 docs. Back to [README](../../README.en.md).

## Overlay and groups

The overlay is split into four groups: Frame rate, CPU, GPU and Other, with those names shown by default. In horizontal layout a vertical bar separates the groups; in vertical layout each group title gets its own row. If a group has no checked item, the whole group hides along with its title.

## Display items

Display items live in Settings > Display items, split into the same four sections, with memory usage placed in the CPU group. Click a group pill to rename the group; an empty name restores the default. A small eye toggle to the right of the group title hides only that group's title on the overlay when crossed out, while its items, and the separator between groups, stay as they are. Items inside a group can be dragged as a block to reorder (left column top to bottom, then the right column). They cannot move to another group, and the four groups keep their fixed order. Each item shows its name once. The switch, name, ⓘ hint and eye icon each sit in a fixed column, so rows line up across both columns. Click the name to rename the item on the overlay or restore its default; long names are cut off with an ellipsis.

Each item has a small eye toggle on the right. When open (accent color), the overlay shows that item's label prefix; when crossed out (gray), only the value remains and the line gets more compact. Custom names are kept and come back when the eye opens again. The settings window can be resized larger by hand, but not smaller than its default 960×764.

The 真实帧 and FPS checkboxes each have an ⓘ icon explaining how they are calculated: 真实帧 comes from the Present layer and is the rate the game actually submits; FPS is the total presented frame rate with DLSS Frame Generation on, equal to the real frame rate times the generation multiplier. With frame generation off, both show the same number.

After upgrading, items you never renamed switch to the new default names (the old FPS is now 真实帧, the old generated-frames item is now FPS, and the rest follow [the feature table in the README](../../README.en.md#features)); names you set yourself stay untouched.

## Overlay interaction and tray

The overlay is display-only. It is always click-through and ignores mouse input: no dragging, no double-click, no context menu. Position is limited to three presets (top-left, top-center, top-right), all anchored to the top edge. Show/hide and exit are in the tray icon's context menu; the control panel also opens from the tray, by double-clicking the icon or choosing "控制面板" in that menu.

The tray menu holds the control panel, show/hide overlay, the startup toggle and exit. You cannot turn off the tray icon while the overlay is hidden; the two never go off together.

## Appearance

Appearance options: theme (Light / Dark / Follow system, applied instantly), font size (S / M / L), opacity 30–100%, text color (white / yellow / cyan / green / orange / near-black), text outline, refresh interval (0.25 / 0.5 / 1 / 2 s), horizontal or vertical layout, and which monitor to follow on multi-monitor setups.

## Behavior

Behavior options: start with Windows, show tray icon, follow capture target (on by default), enable whitelist (on by default), overlay position, whitelist hotkey, and adding or managing whitelist programs. See [Process whitelist and capture target](whitelist.md) for the whitelist and follow-target details.

## Color thresholds

Values turn red at temperatures ≥ 80 °C or memory / VRAM usage ≥ 90%, and go back to normal once they drop.
