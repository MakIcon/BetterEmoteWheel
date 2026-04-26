BetterEmoteWheel
================

Content Warning workshop-style source project for Rider.

Changes in this version:
- Tracks emote books when the player actually uses/equips them via PlayerEmotes.DoBookEquipEffect/RPC_DoBookEquipEffect.
- Keeps multiple used emotes in the wheel instead of only PlayerInventory.emote (which stores only the last one).
- Does not scan PlayerEmotes internal animation fields, so choked/child/strangle service emotes should not appear.
- UI cards/backgrounds remain transparent; selected emote is border-only.
- Layout setting supports Circle, Grid 3x3, Horizontal List, and Vertical List.

Build in Rider, then copy the compiled BetterEmoteWheel.dll to the game's Mods folder.


## Latest change
- The wheel is cleared automatically when a new local player/world is loaded. Emotes must be added again by using emote books in that world/session.
