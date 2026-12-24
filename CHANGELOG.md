# Changelog

## 2.3.0
- New: **Recipe search [Ctrl+F]**. A search field above the recipe list at every crafting station, for crafting and upgrading. Type part of a name and only matching recipes stay, the x clears it. While you type, no other keys react. Settings in "23 - Inventory helpers".
- New: **Gear sets [Ctrl+1 to Ctrl+4]**. **Ctrl+Shift+1 to 4** saves what you are wearing (armor, weapons, shield, utility items, accessories, ammo), **Ctrl+1 to 4** puts it on again at once. Missing items are named in a message, upgraded items are still recognized, and the tooltip shows which set an item belongs to. Saved per character. Settings in "23 - Inventory helpers".

## 2.2.0
- New: **Shopping list [B]**. Select a recipe (craft or upgrade) or, with the hammer, a building piece and press B. A list at the right edge below the minimap shows every material you still need as "have/need" (green = enough, yellow = some, red = none), chests nearby included. B again = one more, **Shift+B** removes it (with nothing selected: clears the list). Crafted and built things leave the list on their own. Saved per character. Settings in "23 - Inventory helpers" (key, left or right, size).
- New: **Pickup filter [U]**. Point at an item in the inventory or on the ground and press U: it is no longer picked up automatically (E still picks it up). U again on it = picked up again, U with no item in view = filter off/on. Marked items show a hint in the tooltip. Settings in "23 - Inventory helpers".
- Ballistas: stray bolts now fly through players and tamed animals instead of hurting them, tames are also safe when a trophy target is set. Enemy ballistas (e.g. in Ashlands fortresses) shoot at players again as in vanilla.

## 2.1.3
- Fix: with "Kein Rauch" (no smoke) on, fires kept going out and coming back on every few seconds. They now stay lit. Smelters and kilns use the same smoke check and no longer pause because of it.

## 2.1.2
- Mod page: the website link and the support section now lead to our Discord instead of GitHub.

## 2.1.1
- Fix: armor in the first three armor slots (helmet, chest, legs) was taken off on every login since 2.1.0.
- Fix: after dying several times in a row, items from the older tombstones now also go back into their extra slots.
- Extra slots: the shield is no longer equipped automatically together with staffs (Elemental and Blood Magic weapons, e.g. one-handed staffs from other mods).

## 2.1.0
- New: **3 accessory slots** in the extra slots, between the wishbone/belt/trinket column and the food. Rings, necklaces, spellbooks, earrings and other utility items from magic mods (e.g. Wizardry, Jewelcrafting, MagicPlugin, Magic Supremacy) go there with a right-click and work **at the same time**, in addition to wishbone, wisp and belt. Other mods see them as equipped. Switch "Zubehör-Slots: Aktiv" in "20 - Extra slots", takes effect after re-login.
- Extra slots: the shield slot now sits below the accessory slots (below the food when they are off).

## 2.0.7
- Mod page: Discord link at the very top.

## 2.0.6
- New: **Move furniture and full chests [N]**. Hammer in hand, look at a piece of furniture, chest, item stand or crafting station, press N, click to place it somewhere else (mouse wheel rotates). Contents, name, owner and fill level stay. Costs no material, N again cancels. Settings in "08 - Building".
- New: **Chest contents on hover**. Look at a chest and its contents are listed without opening it (largest amounts first, 10 lines). Settings in "14 - Chests".
- New: **Faster teleport**. Portals and dungeon entrances continue as soon as the destination is fully loaded instead of always waiting 8 or 2 seconds, and the destination loads much faster while the screen is black. Switch in "16 - Portals".

## 2.0.5
- Mod page: new **Preview** section with pictures and short videos (chest search, cultivator grid, planting, mass harvest, chest labels, extra slots).

## 2.0.4
- New: **Chest search [J]**. Press J and type an item name (part of the name is enough), or point at an item in the open inventory and press J. All chests within 30 m that contain it glow for 15 seconds, with the item name and amount above them, plus a message how many chests and how many items in total. Settings in "14 - Chests" (on/off, key, range, duration).

## 2.0.3
- Config: all skill settings are now next to each other – 09 Skills (XP factors + skill loss on death), 10 Own skills, 11 Skill bonuses (was 28). Comfort to Quick access moved down by one (Comfort is now 12, Death 25 …). Your old values are taken over automatically.
- "Skill loss on death" moved from the Death section to 09 Skills and now follows the Skills on/off switch.

## 2.0.2
- Recipe groups: tankards and the horn of celebration are listed under "Other" instead of "Swords" (also any other "weapon" without combat damage).
- Recipe groups: "Bows and crossbows" is now called "Ranged weapons".

## 2.0.1
- New: **Skill bonuses** (section 28). Extra perks at skill level 25 / 50 / 75 / 100 for every skill you can level in Valheim – on top of what the skill does anyway. Master switch plus one switch per skill (each melee weapon type and both magic schools on their own).
  - Jump: less fall damage, **double jump** (free at 100).
  - Pickaxes: chance for extra ore (double at 100), **explosion** that blasts away part of the deposit (toggle with Ctrl+T).
  - Run, Swim, Sneak, Ride: faster, less stamina, no drowning at Swim 100, sneak attacks +50 % at Sneak 75, mount takes less damage.
  - Woodcutting: extra wood, more damage to trees, falling trees and logs don't hurt you, chance for a one-hit tree.
  - Fishing: faster reeling, line breaks less, chance for a second fish, bait back.
  - Cooking: food lasts longer (shown in the tooltip), chance for an extra portion at cooking stations.
  - Farming: chance for extra harvest (with message), cheaper planting.
  - Crafting: chance to get each ingredient back (with message).
  - Blocking: less block stamina, **bigger parry window** (0.4 s instead of 0.25 s), +20 % damage for 5 s after a parry.
  - Bows and crossbows: faster draw / reload, 20 % chance to keep the arrow or bolt, more damage, free bow draw at 100.
  - Swords, knives, clubs, spears, polearms, axes, unarmed: attacks cost less stamina, **critical hits** (double damage, bold red damage number).
  - Elemental and blood magic: spells cost less eitr, eitr regenerates faster.
- New: **Raids** (section 29). Master switch "Alle Überfälle" plus one switch for each of the 19 raids. Boss events and Hildir's quest are never blocked. Raids are started by the server, so the mod must be installed there too.
- New: **3 ammo slots** to the right of the food slots (arrows, bolts, bullets …). With no ammo selected, bow and crossbow use the topmost matching slot first. Switch ammo with the arrow keys up / down, the active ammo is shown briefly.

## 1.2.1
- New icon (Team Pscht, Pscht QoL).

## 1.2.0
- Trophies: one drop chance for all monsters, Vanilla or 0–100 % (default Vanilla).
- Death tweaks: skill loss factor, keep equipped gear (default on), optionally keep hotbar (also the 2nd hotbar), food (also the food slots) or the whole inventory (no tombstone).
- Sea serpents: spawn chance in % (0 = never, 5 = normal, 100 = always), max number, optionally also during the day and in any weather.
- Steam achievements: work with mods and cheats, unlock already earned achievements on login, clear cheated item marks.
- Quick connect: main menu button that joins a server address from the config, optional saved password.

## 1.1.1
- Name: now simply "All in One QoL" (by Team Pscht).
- Cultivator: thistles can be planted too (5 thistles), bushes grow back after harvesting. Fix: bushes/mushrooms no longer disappear from the cultivator when another mod (e.g. More Vanilla Build Prefabs) disables them. Harvested bushes, mushrooms and thistles stay (mushrooms/thistles as a small dark stump) and show when they regrow. Regrow time adjustable in the config (default 300 minutes). Plant growth time is now set in minutes with a real default (67 minutes) instead of seconds and 0 (old values are converted).
- Cultivator grid: visible grid lines on the ground (green = will be planted, red = not enough seeds, grey = spot taken or ground not cultivated), seed counter on screen (e.g. "Carrot seeds: 7 / 9"), plants you lack seeds for glow red. Grid size also with Ctrl + mouse wheel (width) and Alt + mouse wheel (length), the mouse wheel alone rotates the whole grid. The grid no longer flips sides while you walk.
- Extra slots: new key slot below the trinket (swamp crypt key and every other door key, also from mods). Picked up keys move in by themselves, doors open as usual.
- Extra slots: after death, food, second hotbar, armor, shield, trinket and key go back into their slots when you loot your tombstone. The second hotbar on screen looks like the normal one again (was too opaque), opacity adjustable.
- Player: bigger inventory, up to 5 extra rows (rows bought from the trader come on top, max 9).

## 1.1.0
- New icon (Team Pscht, Deep North style).
- README: Team Pscht branding, links to other Team Pscht mods, support section with bug report and idea forms on GitHub.

## 1.0.0
- First public release. All-in-one quality of life for Valheim, every feature can be switched on/off in the config (sections 00–22), with server sync.
- Taming & breeding, planting in every biome, cultivator grid, bushes/mushrooms with the cultivator.
- Craft from containers, fill stations from chests, smart chests, chest labels/signs/icons, quick stack, sort.
- Portal names, targets and default portal; day/night length and clock; timers; radar.
- Extra slots (armor, utility, belt, trinket, shield, food) and a second hotbar (Alt+1 … Alt+8).
- Craft multiple items at once, favorites refilled from nearby chests, tooltip comparison, colored durability bars.
- Own skills: Exploring (map reveal radius), Sailing (ship speed), Taming (stronger tames).
- English and German: follows Valheim's language automatically, or choose it in the config (section 00).
